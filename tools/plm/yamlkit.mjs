#!/usr/bin/env node
/**
 * tools/plm/yamlkit.mjs v2（2026-12-26）—— PLM 主数据（YAML）工具箱 · 零依赖
 *
 * v2 变更（按学员 2026-12-26 校对结果）：
 *   - 去掉 print_profile（移交给 print-pipeline 负责；plm/print_profiles.yml 暂留不引用）
 *   - 新增 number（数量，整数）
 *   - type 允许 part | mbdpart | assembly（mbdpart = 有关键 MBD 标注成品）
 *   - category 改为工艺/归属分类：总装配体 / 子装配体LIN / 子装配体FSU / 子装配体EXE / 打印件 / CNC件 / 标准件 / 外购件（其他值只告警）
 *   - 新增 rebuild：以 plm/parts/_review.csv 为人工校对结果（自动识别 UTF-8/GBK），
 *     结合当前 cad/ 文件重新生成全部 YAML；清理掉不在表里的旧 YAML
 *
 * 子命令：
 *   node tools/plm/yamlkit.mjs rebuild            演练：读 _review.csv → 显示将生成/删除的 YAML
 *   node tools/plm/yamlkit.mjs rebuild --write    写盘（覆盖同名 YAML；删除表里没有的旧 YAML）
 *   node tools/plm/yamlkit.mjs check              校验全部 YAML（必填/枚举/模型路径存在/children 引用/重复）
 *   node tools/plm/yamlkit.mjs review             从 YAML 导出 _review.csv（UTF-8 BOM）
 *   node tools/plm/yamlkit.mjs apply              把 _review.csv 的改动写回 YAML（不动 models/children）
 */
import { readdirSync, existsSync, readFileSync, writeFileSync, mkdirSync, unlinkSync } from 'node:fs';
import { join, basename, extname } from 'node:path';

const REPO = process.cwd();
const PARTS_DIR = join(REPO, 'plm', 'parts');
const SW_DIR = join(REPO, 'cad', 'sw-parts');
const NX_DIR = join(REPO, 'cad', 'nx-parts');
const MBD_DIR = join(REPO, 'mbd');
const TODAY = new Date().toISOString().slice(0, 10);
const REVIEW_CSV = join(PARTS_DIR, '_review.csv');
const COLS = ['id', 'name', 'type', 'category', 'rev', 'status', 'owner', 'number', 'material', 'process', 'tags', 'notes'];
const OK_TYPES = ['part', 'mbdpart', 'assembly'];
const OK_CATEGORIES = ['总装配体', '子装配体LIN', '子装配体FSU', '子装配体EXE', '子装配体', '打印件', 'CNC件', '标准件', '外购件', '其他'];
const normKey = (s) => s.replace(/[\[\]（）()【】\s_]/g, '').toLowerCase();

// 改名/别名（CAD 名或 NX 名不同）；值为 NX 文件名（cad/nx-parts/ 下）
const NX_ALIAS = {
  '执行端含滚轮版': '装配体滚轮版_sldasm.prt',
  '软管1': '软管1SLDPRT_sldprt.prt',
  '机械臂第一段': '执行端第一段_sldprt.prt', '机械臂第二段': '执行端第二段_sldprt.prt', '机械臂第三段': '执行端第三段_sldprt.prt',
  '机械臂第四段': '执行端第四段_sldprt.prt', '机械臂第五段': '执行端第五段_sldprt.prt', '机械臂第六段': '执行端第六段_sldprt.prt',
  '机械臂第七段': '执行端第七段_sldprt.prt',
  '0复合材料打印机械臂': '0复合材料打印机械臂.prt',
  'angular contact ball bearings gb': 'angular contact ball bearings gb_sldprt.prt',
};

// ---------------- 解码（UTF-8 严格 → 失败回退 GB18030）----------------
function decode(buf) {
  try { return new TextDecoder('utf-8', { fatal: true }).decode(buf).replace(/^\uFEFF/, ''); }
  catch { return new TextDecoder('gb18030').decode(buf); }
}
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

// ---------------- YAML 序列化/解析（本工具自用子集；JSON 超集）----------------
function ser(o) {
  const L = [];
  L.push('# PLM 主数据（tools/plm/yamlkit.mjs v2 生成/维护）');
  L.push(`id: ${JSON.stringify(o.id)}`);
  L.push(`name: ${JSON.stringify(o.name)}`);
  L.push(`type: ${JSON.stringify(o.type)}`);
  L.push(`category: ${JSON.stringify(o.category)}`);
  L.push(`rev: ${JSON.stringify(o.rev)}`);
  L.push(`status: ${JSON.stringify(o.status)}`);
  L.push(`owner: ${JSON.stringify(o.owner)}`);
  L.push(`number: ${Number.isInteger(o.number) ? o.number : JSON.stringify(o.number ?? 1)}`);
  L.push(`material: ${JSON.stringify(o.material || '')}`);
  L.push(`process: ${JSON.stringify(o.process || '')}`);
  L.push(`mass_g: ${o.mass_g === null || o.mass_g === undefined ? 'null' : JSON.stringify(o.mass_g)}`);
  L.push('models:');
  for (const k of ['sw', 'sw_mbd', 'nx']) L.push(`  ${k}: ${JSON.stringify(o.models?.[k] || '')}`);
  L.push(`  nx_instances: ${JSON.stringify(o.models?.nx_instances || [])}`);
  L.push(`children: ${JSON.stringify(o.children || {})}`);
  L.push(`tags: ${JSON.stringify(o.tags || [])}`);
  L.push(`requires: ${JSON.stringify(o.requires || [])}`);
  L.push('refs:');
  for (const k of ['experiments', 'reports', 'docs']) L.push(`  ${k}: ${JSON.stringify(o.refs?.[k] || [])}`);
  L.push(`notes: ${JSON.stringify(o.notes || '')}`);
  L.push(`updated: ${JSON.stringify(o.updated || TODAY)}`);
  return L.join('\n') + '\n';
}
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
      if (v === '') { sect = k; continue; }
      sect = null; o[k] = j(v);
    } else if (sect) {
      const i = line.indexOf(':'); if (i < 0) continue;
      o[sect][line.slice(0, i).trim()] = j(line.slice(i + 1).trim());
    }
  }
  if (o.number !== undefined && /^\d+$/.test(String(o.number))) o.number = parseInt(o.number, 10);
  return o;
}
const readAll = () => existsSync(PARTS_DIR)
  ? readdirSync(PARTS_DIR).filter((f) => f.endsWith('.yml') && !f.startsWith('_')).sort().map((f) => ({ file: f, o: parse(readFileSync(join(PARTS_DIR, f), 'utf8')) }))
  : [];

// ---------------- rebuild：CSV（人工校对结果）+ CAD 现状 → YAML ----------------
function resolveModels(row, swMap, nxAll, mbdSet, claimedNx) {
  const name = row.name;
  const swFile = swMap.get(name) || '';
  const sw = swFile ? `cad/sw-parts/${swFile}` : '';
  const mbdName = `${row.id}_${name}.SLDPRT`;
  const sw_mbd = mbdSet.has(mbdName) ? 'mbd/' + mbdName : '';
  let nxName = '';
  if (NX_ALIAS[name]) nxName = NX_ALIAS[name];
  if (!nxName) {
    const ext = swFile ? extname(swFile).toLowerCase() : '';
    const cands = [name + '_sldprt.prt', name + '_sldasm.prt'];
    for (const c of cands) if (nxAll.includes(c)) { nxName = c; break; }
  }
  if (!nxName) {
    const key = normKey(name);
    for (const g of nxAll) {
      if (claimedNx && claimedNx.has(g)) continue;
      const gb = g.replace(/_sld(prt|asm)\.prt$/i, '').replace(/\.prt$/i, '');
      if (normKey(gb) === key) { nxName = g; break; }
    }
  }
  if (nxName) claimedNx.add(nxName);
  const inst = [];
  const re = new RegExp('^' + name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '_(\\d+)_sldprt\\.prt$');
  for (const g of nxAll) {
    if (g === nxName) continue;
    const m = g.match(re);
    if (m) { inst.push('cad/nx-parts/' + g); claimedNx.add(g); }
  }
  return { sw, sw_mbd, nx: nxName ? 'cad/nx-parts/' + nxName : '', nx_instances: inst };
}

function rebuild(write) {
  if (!existsSync(REVIEW_CSV)) throw new Error('缺 plm/parts/_review.csv');
  const rawRows = parseCsv(decode(readFileSync(REVIEW_CSV)));
  const head = rawRows.shift().map((h) => h.trim().toLowerCase());
  const idx = Object.fromEntries(head.map((h, i) => [h, i]));
  for (const need of ['id', 'name', 'type', 'category', 'rev', 'status', 'owner']) if (idx[need] === undefined) throw new Error('_review.csv 缺列：' + need);
  const rows = rawRows.map((r) => {
    const g = (k) => (idx[k] === undefined ? '' : (r[idx[k]] || '').trim());
    return {
      id: g('id'), name: g('name'), type: g('type'), category: g('category'), rev: g('rev'), status: g('status'), owner: g('owner'),
      number: g('number') === '' ? 1 : parseInt(g('number'), 10), material: g('material'), process: g('process'),
      tags: g('tags').split(/[;；]/).map((s) => s.trim()).filter(Boolean), notes: g('notes'),
    };
  }).filter((r) => r.id);

  const swFiles = existsSync(SW_DIR) ? readdirSync(SW_DIR).filter((f) => /\.(sldprt|sldasm)$/i.test(f)) : [];
  const swMap = new Map(swFiles.map((f) => [basename(f, extname(f)), f]));
  const nxAll = existsSync(NX_DIR) ? readdirSync(NX_DIR).filter((f) => f.toLowerCase().endsWith('.prt')) : [];
  const mbdSet = new Set(existsSync(MBD_DIR) ? readdirSync(MBD_DIR) : []);
  const claimedNx = new Set();

  const old = new Map(readAll().map(({ file, o }) => [file, o]));
  const out = [];
  const miss = [];
  for (const r of rows) {
    const models = resolveModels(r, swMap, nxAll, mbdSet, claimedNx);
    if (!models.sw && !models.nx) miss.push(`${r.id} ${r.name}（既无 SW 也无 NX 模型）`);
    const prev = old.get(r.id + '.yml');
    const keepChildren = prev && prev.name === r.name && prev.children ? prev.children : {};
    out.push({
      ...r, mass_g: prev && prev.name === r.name ? prev.mass_g ?? null : null,
      models, children: keepChildren,
      requires: prev && prev.name === r.name ? prev.requires || [] : [],
      refs: prev && prev.name === r.name ? prev.refs || { experiments: [], reports: [], docs: [] } : { experiments: [], reports: [], docs: [] },
      updated: prev && prev.name === r.name ? prev.updated || TODAY : TODAY,
      _isNew: !prev || prev.name !== r.name,
    });
  }
  const newFiles = new Set(out.map((o) => o.id + '.yml'));
  const stale = [...old.keys()].filter((f) => !newFiles.has(f));

  const unclaimedNx = nxAll.filter((g) => !claimedNx.has(g));
  const swNotUsed = swFiles.filter((f) => !out.some((o) => o.models.sw === 'cad/sw-parts/' + f));
  console.log(`CSV ${rows.length} 行；将生成/更新 ${out.length} 份 YAML（其中新/改名 ${out.filter((o) => o._isNew).length} 份）`);
  console.log('删除（不在 _review.csv 里的旧 YAML）：' + (stale.length ? stale.join(', ') : '无'));
  if (miss.length) console.log('⚠ 缺模型：\n  ' + miss.join('\n  '));
  if (unclaimedNx.length) console.log('⚠ 未被任何零件认领的 NX 文件：\n  ' + unclaimedNx.join('\n  '));
  if (swNotUsed.length) console.log('⚠ 未被任何 YAML 引用的 SW 文件：\n  ' + swNotUsed.join('\n  '));
  const byType = {}; for (const o of out) byType[o.type] = (byType[o.type] || 0) + 1;
  console.log('type 分布：' + JSON.stringify(byType));
  const byCat = {}; for (const o of out) byCat[o.category] = (byCat[o.category] || 0) + 1;
  console.log('category 分布：' + JSON.stringify(byCat));
  out.filter((o) => o.models.nx_instances.length).forEach((o) => console.log(`  nx_instances: ${o.id} ${o.name} ×${o.models.nx_instances.length}`));
  out.filter((o) => o.models.sw_mbd).forEach((o) => console.log(`  sw_mbd: ${o.id} ${o.name} → ${o.models.sw_mbd}`));

  if (!write) { console.log('\n（演练，不写盘；确认后加 --write）'); return; }
  mkdirSync(PARTS_DIR, { recursive: true });
  for (const f of stale) { unlinkSync(join(PARTS_DIR, f)); console.log('  删除 ' + f); }
  for (const o of out) { const { _isNew, ...clean } = o; writeFileSync(join(PARTS_DIR, clean.id + '.yml'), ser(clean), 'utf8'); }
  console.log(`已写 ${out.length} 份 YAML。下一步：node tools/plm/yamlkit.mjs check`);
}

// ---------------- check ----------------
function check() {
  const all = readAll();
  const ids = new Set(all.map(({ o }) => o.id));
  const errs = [], warns = [];
  for (const { file, o } of all) {
    const E = (m) => errs.push(`${file}: ${m}`), W = (m) => warns.push(`${file}: ${m}`);
    if (o.id + '.yml' !== file) E(`文件名与 id 不一致（id=${o.id}）`);
    for (const k of ['id', 'name', 'type', 'category', 'rev', 'status', 'owner']) if (!o[k]) E(`缺字段 ${k}`);
    if (!/^[A-Z]{2,4}-\d{3}$/.test(o.id || '')) E(`id 不符合 PREFIX-NNN：${o.id}`);
    if (!OK_TYPES.includes(o.type)) E(`type 非法：${o.type}`);
    if (!OK_CATEGORIES.includes(o.category)) W(`category 不在已知枚举：${o.category}`);
    if (!['draft', 'in_review', 'released', 'obsolete'].includes(o.status)) E(`status 非法：${o.status}`);
    if (!/^[A-Z]\d{2}$/.test(o.rev || '')) E(`rev 非法：${o.rev}`);
    if (o.number === undefined || !Number.isInteger(o.number) || o.number < 1) E(`number 非法：${o.number}`);
    for (const k of ['sw', 'sw_mbd', 'nx']) {
      const p = o.models[k];
      if (p && !existsSync(join(REPO, p))) E(`models.${k} 文件不存在：${p}`);
    }
    for (const p of o.models.nx_instances || []) if (!existsSync(join(REPO, p))) E(`nx_instances 文件不存在：${p}`);
    for (const [cid, q] of Object.entries(o.children || {})) {
      if (!ids.has(cid)) E(`children 引用了不存在的 id：${cid}`);
      if (!Number.isInteger(q) || q < 1) E(`children.${cid} 数量非法：${q}`);
    }
    if (o.type !== 'assembly' && Object.keys(o.children || {}).length) W(`非 assembly 却有 children`);
    if (o.type === 'assembly' && !Object.keys(o.children || {}).length) W(`assembly 的 children 为空（BOM 待填）`);
    if (!o.notes) W('notes 为空');
  }
  console.log(`检查 ${all.length} 份 YAML：errors=${errs.length} warnings=${warns.length}`);
  errs.slice(0, 40).forEach((e) => console.log('  ✗ ' + e));
  warns.slice(0, 20).forEach((e) => console.log('  ! ' + e));
  process.exit(errs.length ? 1 : 0);
}

// ---------------- review / apply ----------------
const csvEsc = (s) => { s = s === null || s === undefined ? '' : String(s); return /[",\r\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s; };
function review() {
  const all = readAll();
  const rows = [COLS.join(',')];
  for (const { o } of all) rows.push(COLS.map((k) => csvEsc(k === 'tags' ? (o.tags || []).join(';') : o[k])).join(','));
  writeFileSync(REVIEW_CSV, '\uFEFF' + rows.join('\r\n') + '\r\n', 'utf8');
  console.log(`已写 ${REVIEW_CSV}（${all.length} 行，UTF-8 BOM）。可改列：name type category rev status owner number material process tags notes；别改 id 和列序。`);
  console.log('改完：node tools/plm/yamlkit.mjs apply → check');
}
function apply() {
  if (!existsSync(REVIEW_CSV)) throw new Error('没有 _review.csv，先跑 review 或 rebuild');
  const raw = parseCsv(decode(readFileSync(REVIEW_CSV)));
  const head = raw.shift().map((h) => h.trim().toLowerCase());
  const idx = Object.fromEntries(head.map((h, i) => [h, i]));
  let changed = 0;
  for (const r of raw) {
    const id = (r[idx.id] || '').trim(); if (!id) continue;
    const file = join(PARTS_DIR, id + '.yml');
    if (!existsSync(file)) { console.log('  跳过（无此 YAML）：' + id); continue; }
    const o = parse(readFileSync(file, 'utf8'));
    const before = JSON.stringify([o.name, o.type, o.category, o.rev, o.status, o.owner, o.number, o.material, o.process, o.tags, o.notes]);
    for (const k of ['name', 'type', 'category', 'rev', 'status', 'owner', 'material', 'process', 'notes']) if (idx[k] !== undefined) o[k] = (r[idx[k]] || '').trim();
    if (idx.number !== undefined) o.number = parseInt((r[idx.number] || '').trim(), 10) || 1;
    if (idx.tags !== undefined) o.tags = (r[idx.tags] || '').split(/[;；]/).map((s) => s.trim()).filter(Boolean);
    const after = JSON.stringify([o.name, o.type, o.category, o.rev, o.status, o.owner, o.number, o.material, o.process, o.tags, o.notes]);
    if (before !== after) { o.updated = TODAY; writeFileSync(file, ser(o), 'utf8'); changed++; }
  }
  console.log(`apply 完成：${changed} 份 YAML 有改动。建议接着：check`);
}

// ---------------- 入口 ----------------
const cmd = process.argv[2];
try {
  if (cmd === 'rebuild') rebuild(process.argv.includes('--write'));
  else if (cmd === 'check') check();
  else if (cmd === 'review') review();
  else if (cmd === 'apply') apply();
  else { console.log('用法：node tools/plm/yamlkit.mjs rebuild [--write] | check | review | apply'); process.exit(2); }
} catch (e) { console.error('yamlkit 失败：', e && e.message ? e.message : e); process.exit(2); }
