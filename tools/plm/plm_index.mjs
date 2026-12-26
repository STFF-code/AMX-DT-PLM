#!/usr/bin/env node
/**
 * tools/plm/plm_index.mjs (v5, 2026-12-27) —— YAML 主数据 + assets.yml + requirements.csv → 派生索引/视图（零依赖）
 *
 * 输入（真源）：plm/parts/*.yml（yamlkit v2 生成的 63 份）
 * 输出（全部派生，重生成覆盖，均可删）：
 *   plm/generated/partmaster.csv   一行一零件（给评审/Excel）
 *   plm/generated/bom.csv          直接装配边（parent,child,qty,...）
 *   plm/generated/bom_flat.csv     从每个顶层装配展开的全量清单（含 total_qty）
 *   plm/generated/plm_index.sqlite 查询库（表+视图，见 --help）
 *   plm/generated/kanban.html      静态看板（双击打开，无外网依赖）
 *
 * 用法（仓库根目录）：
 *   node tools/plm/plm_index.mjs                 生成到 plm/generated/
 *   node tools/plm/plm_index.mjs --out <目录>    生成到指定目录（测试用）
 *   node tools/plm/plm_index.mjs --check         只校验不写盘；有错 exit 1
 */
import { readdirSync, readFileSync, writeFileSync, mkdirSync, existsSync, statSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import { DatabaseSync } from 'node:sqlite';

const REPO = process.cwd();
const PARTS_DIR = join(REPO, 'plm', 'parts');
const argv = process.argv.slice(2);
const CHECK = argv.includes('--check');
const outIdx = argv.indexOf('--out');
const OUT = outIdx >= 0 ? argv[outIdx + 1] : join(REPO, 'plm', 'generated');
const TODAY = new Date().toISOString();

const OK_TYPES = ['part', 'mbdpart', 'assembly'];

function parse(text) {
  const o = { models: {}, refs: {}, children: {} };
  let sect = null;
  const j = (s) => { try { return JSON.parse(s); } catch { return s; } };
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trimEnd();
    if (!line.trim() || line.trim().startsWith('#')) continue;
    if (!line.startsWith(' ')) {
      const i = line.indexOf(':'); if (i < 0) continue;
      const k = line.slice(0, i).trim(), v = line.slice(i + 1).trim();
      if (v === '') { sect = k; if (o[sect] === undefined) o[sect] = {}; continue; }
      sect = null; o[k] = j(v);
    } else if (sect) {
      const i = line.indexOf(':'); if (i < 0) continue;
      o[sect][line.slice(0, i).trim()] = j(line.slice(i + 1).trim());
    }
  }
  if (o.number !== undefined && /^\d+$/.test(String(o.number))) o.number = parseInt(o.number, 10);
  return o;
}

function git(args) {
  try {
    const r = spawnSync('git', args, { cwd: REPO, encoding: 'utf8' });
    return r.status === 0 ? r.stdout.trim() : '';
  } catch { return ''; }
}

const files = existsSync(PARTS_DIR) ? readdirSync(PARTS_DIR).filter((f) => f.endsWith('.yml') && !f.startsWith('_')).sort() : [];
const parts = files.map((f) => ({ file: f, ...parse(readFileSync(join(PARTS_DIR, f), 'utf8')) }));
const byId = new Map(parts.map((p) => [p.id, p]));

// ---------- 可选输入：plm/requirements.csv（需求→零件）、plm/assets.yml（系统/软件资产登记） ----------
function parseCsv(text) {
  text = text.replace(/^\uFEFF/, '');
  const rows = []; let row = [], cur = '', q = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (q) { if (c === '"') { if (text[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += c; }
    else if (c === '"') q = true;
    else if (c === ',') { row.push(cur); cur = ''; }
    else if (c === '\n') { row.push(cur); cur = ''; rows.push(row); row = []; }
    else if (c !== '\r') cur += c;
  }
  if (cur || row.length) { row.push(cur); rows.push(row); }
  return rows.filter((r) => r.length > 1 || (r[0] || '').trim());
}
const REQ_FILE = join(REPO, 'plm', 'requirements.csv');
let reqs = [];
if (existsSync(REQ_FILE)) {
  // 表头驱动：req_id, requirement, source, part_no, evidence, status（列序可变）
  const rr = parseCsv(readFileSync(REQ_FILE, 'utf8'));
  const rh = (rr.shift() || []).map((x) => x.trim().toLowerCase());
  const ri = (k) => rh.indexOf(k);
  for (const r of rr) {
    const g = (k) => (ri(k) >= 0 ? (r[ri(k)] || '').trim() : '');
    if (!g('req_id')) continue;
    reqs.push({ req_id: g('req_id'), part_no: g('part_no'), description: g('requirement'), source: g('source'), evidence: g('evidence'), status: g('status') });
  }
}
const ASSET_FILE = join(REPO, 'plm', 'assets.yml');
let registry = [];
if (existsSync(ASSET_FILE)) {
  const a = parse(readFileSync(ASSET_FILE, 'utf8'));
  for (const [id, v] of Object.entries(a.assets || {})) registry.push({ id, ...v });
}

// ---------- 校验 ----------
const errors = [], warns = [];
for (const p of parts) {
  const E = (m) => errors.push(`${p.file}: ${m}`), W = (m) => warns.push(`${p.file}: ${m}`);
  if (p.id + '.yml' !== p.file) E(`文件名与 id 不一致：${p.id}`);
  for (const k of ['id', 'name', 'type', 'category', 'rev', 'status', 'owner']) if (!p[k]) E(`缺字段 ${k}`);
  if (!OK_TYPES.includes(p.type)) E(`type 非法：${p.type}`);
  if (!['draft', 'in_review', 'released', 'obsolete'].includes(p.status)) E(`status 非法：${p.status}`);
  if (!/^[A-Z]\d{2}$/.test(p.rev || '')) E(`rev 非法：${p.rev}`);
  if (!Number.isInteger(p.number) || p.number < 1) E(`number 非法：${p.number}`);
  for (const k of ['sw', 'sw_mbd', 'nx']) { const path = p.models[k]; if (path && !existsSync(join(REPO, path))) E(`models.${k} 不存在：${path}`); }
  for (const x of p.models.nx_instances || []) if (!existsSync(join(REPO, x))) E(`nx_instances 不存在：${x}`);
  if (!p.models.sw && !p.models.nx) E('既无 sw 也无 nx 模型');
  for (const [cid, q] of Object.entries(p.children || {})) {
    if (!byId.has(cid)) E(`children 引用不存在：${cid}`);
    if (!Number.isInteger(q) || q < 1) E(`children.${cid} 数量非法：${q}`);
  }
  if (p.type !== 'assembly' && Object.keys(p.children || {}).length) W('非 assembly 却有 children');
  if (!p.notes) W('notes 为空');
}
for (const r of reqs) if (r.part_no && !byId.has(r.part_no)) errors.push(`requirements.csv: ${r.req_id} 引用了不存在的零件 ${r.part_no}`);
for (const g of registry) {
  if (!g.name || !g.kind || !g.path) { errors.push(`assets.yml: ${g.id || '?'} 缺 name/kind/path`); continue; }
  if (!existsSync(join(REPO, g.path))) errors.push(`assets.yml: ${g.id} 路径不存在：${g.path}`);
}

// ---------- BOM 展开 ----------
const bom = [];
for (const p of parts) for (const [cid, q] of Object.entries(p.children || {})) if (byId.has(cid)) bom.push({ parent: p.id, child: cid, qty: q });
const referenced = new Set(bom.map((e) => e.child));
const roots = parts.filter((p) => p.type === 'assembly' && !referenced.has(p.id)).map((p) => p.id).sort();
const flat = [];
function walk(root, p, qtyPer, total, depth, path, chain) {
  for (const [cid, q] of Object.entries(p.children || {})) {
    const c = byId.get(cid); if (!c) continue;
    const t = total * q;
    flat.push({ root, depth, parent: p.id, child: cid, child_name: c.name, qty_per: q, total_qty: t, path: path + ' > ' + cid + (q > 1 ? ' ×' + q : '') });
    if (chain.has(cid)) { errors.push(`BOM 循环：${root} 里再次遇到 ${cid}`); continue; }
    if (c.type === 'assembly') walk(root, c, q, t, depth + 1, path + ' > ' + cid, new Set([...chain, cid]));
  }
}
for (const r of roots) walk(r, byId.get(r) || {}, 1, 1, 1, r, new Set([r]));

const summary = {
  ok: errors.length === 0,
  parts: parts.length,
  by_type: Object.fromEntries([...new Set(parts.map((p) => p.type))].map((t) => [t, parts.filter((p) => p.type === t).length])),
  by_category: Object.fromEntries([...new Set(parts.map((p) => p.category))].map((t) => [t, parts.filter((p) => p.category === t).length])),
  bom_edges: bom.length,
  roots,
  flat_rows: flat.length,
  registry: registry.length,
  requirements: reqs.length,
  errors, warnings: warns.length,
};
console.log(JSON.stringify(summary, null, 1));
if (CHECK) process.exit(errors.length ? 1 : 0);
if (errors.length) { console.error('校验有错，不写盘。'); process.exit(1); }

// ---------- 写派生文件 ----------
mkdirSync(OUT, { recursive: true });
const esc = (v) => { v = v === null || v === undefined ? '' : String(v); return /[",\r\n]/.test(v) ? '"' + v.replace(/"/g, '""') + '"' : v; };
const toCsv = (rows) => '\uFEFF' + rows.map((r) => r.map(esc).join(',')).join('\r\n') + '\r\n';

const partRows = [['part_no', 'name', 'type', 'category', 'rev', 'status', 'owner', 'number', 'material', 'process', 'sw_model', 'sw_mbd_model', 'nx_model', 'nx_instances', 'children', 'tags', 'updated', 'notes']];
for (const p of parts) partRows.push([p.id, p.name, p.type, p.category, p.rev, p.status, p.owner, p.number, p.material, p.process, p.models.sw, p.models.sw_mbd, p.models.nx, (p.models.nx_instances || []).join(';'), Object.entries(p.children || {}).map(([k, v]) => `${k}:${v}`).join(';'), (p.tags || []).join(';'), p.updated, p.notes]);
writeFileSync(join(OUT, 'partmaster.csv'), toCsv(partRows), 'utf8');

const bomRows = [['parent', 'parent_name', 'child', 'child_name', 'qty']];
for (const e of bom) bomRows.push([e.parent, byId.get(e.parent)?.name || '', e.child, byId.get(e.child)?.name || '', e.qty]);
writeFileSync(join(OUT, 'bom.csv'), toCsv(bomRows), 'utf8');

const flatRows = [['root', 'root_name', 'depth', 'parent', 'child', 'child_name', 'qty_per', 'total_qty', 'path']];
for (const f of flat) flatRows.push([f.root, byId.get(f.root)?.name || '', f.depth, f.parent, f.child, f.child_name, f.qty_per, f.total_qty, f.path]);
writeFileSync(join(OUT, 'bom_flat.csv'), toCsv(flatRows), 'utf8');

// ---------- SQLite ----------
const dbPath = join(OUT, 'plm_index.sqlite');
for (const ext of ['', '-wal', '-shm', '-journal']) { try { if (existsSync(dbPath + ext)) rmSync(dbPath + ext); } catch {} }
const db = new DatabaseSync(dbPath);
db.exec(`
PRAGMA journal_mode=DELETE;
CREATE TABLE meta(key TEXT PRIMARY KEY, value TEXT);
CREATE TABLE parts(part_no TEXT PRIMARY KEY, name TEXT NOT NULL, type TEXT NOT NULL, category TEXT, rev TEXT, status TEXT, owner TEXT, number INTEGER, material TEXT, process TEXT, mass_g REAL, notes TEXT, updated TEXT);
CREATE TABLE assets(id INTEGER PRIMARY KEY AUTOINCREMENT, part_no TEXT NOT NULL, role TEXT NOT NULL, kind TEXT, path TEXT NOT NULL, exists_in_repo INTEGER NOT NULL, size_bytes INTEGER);
CREATE TABLE bom(parent TEXT NOT NULL, child TEXT NOT NULL, qty INTEGER NOT NULL, PRIMARY KEY(parent, child));
CREATE TABLE bom_flat(root TEXT NOT NULL, depth INTEGER, parent TEXT, child TEXT, child_name TEXT, qty_per INTEGER, total_qty INTEGER);
CREATE VIEW v_part_overview AS
  SELECT p.part_no, p.name, p.type, p.category, p.rev, p.status, p.owner, p.number,
         (SELECT COUNT(*) FROM assets a WHERE a.part_no = p.part_no) AS asset_count,
         (SELECT COALESCE(SUM(a.exists_in_repo = 0),0) FROM assets a WHERE a.part_no = p.part_no) AS broken_links,
         (SELECT COUNT(*) FROM bom b WHERE b.parent = p.part_no) AS child_kinds,
         (SELECT COALESCE(SUM(b.qty),0) FROM bom b WHERE b.parent = p.part_no) AS child_qty,
         (SELECT COUNT(*) FROM bom b WHERE b.child = p.part_no) AS used_in
  FROM parts p;
CREATE VIEW v_bom_children AS
  SELECT b.parent AS parent_no, pp.name AS parent_name, b.child AS child_no, cp.name AS child_name, b.qty
  FROM bom b JOIN parts pp ON pp.part_no=b.parent JOIN parts cp ON cp.part_no=b.child;
CREATE VIEW v_mbd_keys AS SELECT part_no, name, rev, status, number, notes FROM parts WHERE type='mbdpart';
CREATE TABLE requirements(req_id TEXT PRIMARY KEY, part_no TEXT, description TEXT, source TEXT, evidence TEXT, status TEXT);
CREATE TABLE registry(id TEXT PRIMARY KEY, name TEXT, kind TEXT, path TEXT, owner TEXT, status TEXT, notes TEXT, path_exists INTEGER);
CREATE VIEW v_requirement_trace AS SELECT r.req_id, r.part_no, p.name AS part_name, p.category, p.rev, r.description, r.source, r.evidence, r.status FROM requirements r LEFT JOIN parts p ON p.part_no = r.part_no;
`);
const insP = db.prepare('INSERT INTO parts VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?)');
for (const p of parts) insP.run(p.id, p.name, p.type, p.category || '', p.rev, p.status, p.owner, p.number, p.material || '', p.process || '', p.mass_g ?? null, p.notes || '', p.updated || '');
const insA = db.prepare('INSERT INTO assets(part_no, role, kind, path, exists_in_repo, size_bytes) VALUES (?,?,?,?,?,?)');
for (const p of parts) {
  for (const k of ['sw', 'sw_mbd', 'nx']) {
    const path = p.models[k]; if (!path) continue;
    const exists = existsSync(join(REPO, path));
    insA.run(p.id, k, p.type, path, exists ? 1 : 0, exists ? statSync(join(REPO, path)).size : null);
  }
  for (const path of p.models.nx_instances || []) {
    const exists = existsSync(join(REPO, path));
    insA.run(p.id, 'nx_instance', 'part', path, exists ? 1 : 0, exists ? statSync(join(REPO, path)).size : null);
  }
}
const insB = db.prepare('INSERT OR REPLACE INTO bom VALUES (?,?,?)');
for (const e of bom) insB.run(e.parent, e.child, e.qty);
const insF = db.prepare('INSERT INTO bom_flat(root, depth, parent, child, child_name, qty_per, total_qty) VALUES (?,?,?,?,?,?,?)');
for (const f of flat) insF.run(f.root, f.depth, f.parent, f.child, f.child_name, f.qty_per, f.total_qty);
const insM = db.prepare('INSERT OR REPLACE INTO meta VALUES (?,?)');
for (const [k, v] of Object.entries({ generated_at: TODAY, git_head: git(['rev-parse', '--short', 'HEAD']), schema_version: '5', parts: String(parts.length), bom_edges: String(bom.length), registry: String(registry.length), requirements: String(reqs.length) })) insM.run(k, v);
const insR = db.prepare('INSERT INTO requirements VALUES (?,?,?,?,?,?)');
for (const r of reqs) insR.run(r.req_id, r.part_no || '', r.description || '', r.source || '', r.evidence || '', r.status || '');
const insG = db.prepare('INSERT INTO registry VALUES (?,?,?,?,?,?,?,?)');
for (const g of registry) insG.run(g.id, g.name || '', g.kind || '', g.path || '', g.owner || '', g.status || '', g.notes || '', existsSync(join(REPO, g.path || '_')) ? 1 : 0);
db.close();

// ---------- 静态看板 ----------
const H = (s) => String(s ?? '').replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const html = [];
html.push('<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>AMX-DT PLM 看板</title>');
html.push('<style>body{font-family:system-ui,"Microsoft YaHei",sans-serif;margin:0;background:#f6f7f9;color:#222}header{background:#1f2937;color:#fff;padding:16px 24px}h1{font-size:20px;margin:0 0 4px}small{opacity:.75}main{padding:16px 24px}.grid{display:flex;flex-wrap:wrap;gap:10px;margin:10px 0 18px}.card{background:#fff;border:1px solid #e5e7eb;border-radius:8px;padding:10px 14px;min-width:110px}.card b{display:block;font-size:20px}table{border-collapse:collapse;width:100%;background:#fff;font-size:13px}th,td{border-bottom:1px solid #e5e7eb;padding:5px 8px;text-align:left;vertical-align:top}th{background:#f3f4f6;position:sticky;top:0}.tag{display:inline-block;background:#eef2ff;border-radius:4px;padding:0 6px;margin:0 2px 2px 0;font-size:12px}.muted{color:#888}input{padding:6px 10px;width:320px;margin-bottom:8px}ul.tree{list-style:none;padding-left:18px;margin:4px 0}details{background:#fff;border:1px solid #e5e7eb;border-radius:8px;padding:8px 12px;margin:8px 0}.bomroot{margin-top:16px}#q{max-width:100%}code{background:#eef0f3;padding:0 4px;border-radius:3px}</style>');
html.push('<header><h1>AMX-DT · PLM 看板（由 plm/parts/*.yml 派生）</h1><small>generated ' + H(TODAY) + ' · git ' + H(git(['rev-parse', '--short', 'HEAD']) || '?') + ' · 源：plm/parts • 工具：tools/plm/plm_index.mjs</small></header><main>');
const cnt = (arr, f) => arr.reduce((m, x) => (m[f(x)] = (m[f(x)] || 0) + 1, m), {});
const bt = cnt(parts, (p) => p.type), bc = cnt(parts, (p) => p.category);
html.push('<div class="grid">');
html.push(`<div class="card"><b>${parts.length}</b>零件/装配体</div>`);
for (const [k, v] of Object.entries(bt)) html.push(`<div class="card"><b>${v}</b>type: ${H(k)}</div>`);
html.push(`<div class="card"><b>${bom.length}</b>BOM 直接边</div><div class="card"><b>${flat.length}</b>展平行</div>`);
html.push('</div><div class="grid">');
for (const [k, v] of Object.entries(bc)) html.push(`<div class="card"><b>${v}</b>${H(k)}</div>`);
html.push('</div>');

html.push('<h3>全量主数据</h3><input id="q" placeholder="筛选：id / 名称 / 分类 / 备注 / 状态…"><table id="pt"><thead><tr><th>id</th><th>名称</th><th>类型</th><th>分类</th><th>版次</th><th>状态</th><th>数量</th><th>模型(sw/mbd/nx)</th><th>备注</th></tr></thead><tbody>');
for (const p of parts) {
  const flags = [p.models.sw ? 'SW' : '', p.models.sw_mbd ? 'MBD' : '', p.models.nx ? 'NX' : '', (p.models.nx_instances || []).length ? 'NXinst×' + p.models.nx_instances.length : ''].filter(Boolean).map((x) => `<span class="tag">${H(x)}</span>`).join('');
  html.push(`<tr data-k="${H([p.id, p.name, p.category, p.type, p.status, p.notes, (p.tags || []).join(' ')].join(' '))}"><td><code>${H(p.id)}</code></td><td>${H(p.name)}</td><td>${H(p.type)}</td><td>${H(p.category)}</td><td>${H(p.rev)}</td><td>${H(p.status)}</td><td>${p.number ?? ''}</td><td>${flags}</td><td>${H(p.notes || '')}</td></tr>`);
}
html.push('</tbody></table>');

html.push('<h3>BOM 树（从顶层装配展开，×N = 直接子件用量，合计 = 连乘）</h3>');
function tree(id, mult, seen) {
  const p = byId.get(id); if (!p) return '';
  const kids = Object.entries(p.children || {});
  if (!kids.length) return '';
  let s = '<ul class="tree">';
  for (const [cid, q] of kids) {
    const c = byId.get(cid); if (!c) continue;
    const t = mult * q;
    s += `<li><code>${H(cid)}</code> ${H(c.name)} <span class="muted">× ${q}${t > q ? '（全机 ' + t + '）' : ''}</span>`;
    if (c.type === 'assembly' && !seen.has(cid)) s += tree(cid, t, new Set([...seen, cid]));
    s += '</li>';
  }
  return s + '</ul>';
}
for (const r of roots) { const p = byId.get(r); html.push(`<details open><summary><b>${H(r)} ${H(p?.name || '')}</b> <span class="muted">— 子件合计 ${Object.values(p?.children || {}).reduce((a, b) => a + b, 0)} 件</span></summary>${tree(r, 1, new Set([r]))}</details>`); }

html.push('<h3>关键件（mbdpart / 有 MBD 标注成品）</h3><table><thead><tr><th>id</th><th>名称</th><th>版次</th><th>状态</th><th>MBD 文件</th><th>备注</th></tr></thead><tbody>');
for (const p of parts.filter((x) => x.type === 'mbdpart')) html.push(`<tr><td><code>${H(p.id)}</code></td><td>${H(p.name)}</td><td>${H(p.rev)}</td><td>${H(p.status)}</td><td>${H(p.models.sw_mbd || '')}</td><td>${H(p.notes || '')}</td></tr>`);
html.push('</tbody></table>');
html.push('<h3>系统 / 软件资产登记（plm/assets.yml）</h3><table><thead><tr><th>id</th><th>名称</th><th>kind</th><th>路径</th><th>状态</th><th>备注</th></tr></thead><tbody>');
for (const g of registry) html.push(`<tr><td><code>${H(g.id)}</code></td><td>${H(g.name)}</td><td>${H(g.kind)}</td><td><code>${H(g.path)}</code></td><td>${H(g.status)}</td><td>${H(g.notes || '')}</td></tr>`);
html.push('</tbody></table>');
html.push('<h3>需求 → 零件（plm/requirements.csv）</h3><table><thead><tr><th>需求</th><th>要求</th><th>来源</th><th>零件</th><th>名称</th><th>证据</th><th>状态</th></tr></thead><tbody>');
for (const r of reqs) { const p = byId.get(r.part_no); html.push(`<tr><td><code>${H(r.req_id)}</code></td><td>${H(r.description)}</td><td>${H(r.source || '')}</td><td><code>${H(r.part_no || '—')}</code></td><td>${H(p ? p.name : (r.part_no ? '?' : '（系统级）'))}</td><td>${H(r.evidence || '')}</td><td>${H(r.status || '')}</td></tr>`); }
html.push('</tbody></table>');
html.push('<script>const q=document.getElementById("q");q.addEventListener("input",()=>{const v=q.value.trim().toLowerCase();document.querySelectorAll("#pt tbody tr").forEach(tr=>{tr.style.display=!v||tr.dataset.k.toLowerCase().includes(v)?"":"none"})});</script>');
html.push('</main></html>');
writeFileSync(join(OUT, 'kanban.html'), html.join('\n'), 'utf8');

console.log(`\n写出：\n  ${join(OUT, 'partmaster.csv')} (${parts.length} 行)\n  ${join(OUT, 'bom.csv')} (${bom.length} 行)\n  ${join(OUT, 'bom_flat.csv')} (${flat.length} 行)\n  ${dbPath}\n  ${join(OUT, 'kanban.html')}`);
console.log('查询示例：node tools\\plm\\plm_query.mjs --db plm\\generated\\plm_index.sqlite "SELECT part_no,name,category,number FROM parts WHERE type=\'mbdpart\'"');
