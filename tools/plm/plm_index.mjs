#!/usr/bin/env node
/**
 * plm_index.mjs —— 从 git 仓库生成「PLM 只读索引」（SQLite）+ 追溯体检
 *
 * 设计原则：
 *   1) git 是唯一真源；本脚本只读取 git 跟踪的文件与 git log，不写回仓库数据；
 *   2) 输出 SQLite（可用 DB Browser for SQLite / Grafana / metabase 直接看，
 *      也可由 CI 转成网页看板），满足大赛“构建数据库”的字面要求；
 *   3) 同时做“清单-文件”对账：manifest 里写了但仓库里没有的路径会被报出来。
 *
 * 依赖：Node.js >= 22.5（使用内置 node:sqlite，零第三方依赖）
 * 用法：
 *   node tools/plm_index.mjs                    # 默认 repo=. out=plm/plm_index.sqlite
 *   node tools/plm_index.mjs --check            # 只体检，不写库；有问题 exit 1
 *   node tools/plm_index.mjs --repo . --out plm/plm_index.sqlite --parts plm/parts
 *
 * 退出码：0 正常；1 有缺失文件/清单不合规；2 运行错误。
 */
import { spawnSync } from 'node:child_process';
import { readFileSync, existsSync, mkdirSync, statSync, openSync, closeSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { DatabaseSync } from 'node:sqlite';

const ROLES = ['source_model', 'related_mbd', 'related_sim', 'process_params', 'experiments', 'reports'];

function parseArgs(argv) {
  const a = { repo: '.', out: 'plm/plm_index.sqlite', parts: 'plm/parts', check: false };
  for (let i = 2; i < argv.length; i++) {
    const k = argv[i];
    if (k === '--repo') a.repo = argv[++i];
    else if (k === '--out') a.out = argv[++i];
    else if (k === '--parts') a.parts = argv[++i];
    else if (k === '--check') a.check = true;
    else if (k === '--help' || k === '-h') { console.log(readFileSync(new URL(import.meta.url)).toString().split('*/')[0]); process.exit(0); }
    else { console.error(`未知参数: ${k}`); process.exit(2); }
  }
  return a;
}

/**
 * 运行 git 并捕获 stdout。
 * 用“临时文件 + 文件描述符”而非管道：某些受限环境（企业策略 / DSH 沙箱）
 * 会禁止子进程创建命名管道，spawnSync(stdio:'pipe') 直接 EPERM；
 * 写文件描述符的方式在这些环境里仍可用（本仓库实测）。
 */
function git(repo, args) {
  const dir = mkdtempSync(join(tmpdir(), 'plm-index-'));
  const f = join(dir, 'out.txt');
  const fd = openSync(f, 'w+');
  let r;
  try {
    r = spawnSync('git', args, { cwd: repo, stdio: ['ignore', fd, fd] });
  } finally {
    closeSync(fd);
  }
  const out = readFileSync(f, 'utf8');
  try { rmSync(dir, { recursive: true, force: true }); } catch { /* 忽略清理失败 */ }
  if (r.error) throw r.error;
  if (r.status !== 0) {
    const e = new Error(`git ${args.join(' ')} 失败(status=${r.status}): ${out.trim()}`);
    e.status = r.status;
    throw e;
  }
  return out.trim();
}

function splitFrontMatter(text) {
  const m = text.match(/^---\r?\n([\s\S]*?)\r?\n---/);
  return m ? m[1] : null;
}

/** 极简 YAML front-matter 解析：只支持 key: value、[a, b]、"- " 列表 */
function parseFM(fm) {
  const obj = {};
  let current = null;
  for (const raw of fm.split(/\r?\n/)) {
    const line = raw.replace(/\t/g, '  ');
    if (!line.trim() || line.trim().startsWith('#')) continue;
    const listItem = line.match(/^\s*-\s+(.*)$/);
    if (listItem && current) {
      if (!Array.isArray(obj[current])) obj[current] = [];
      obj[current].push(unquote(listItem[1]));
      continue;
    }
    const kv = line.match(/^([A-Za-z_][\w-]*)\s*:\s*(.*)$/);
    if (!kv) continue;
    const key = kv[1];
    let val = kv[2].trim();
    if (val === '') { obj[key] = []; current = key; continue; }
    if (val.startsWith('[') && val.endsWith(']')) {
      obj[key] = val.slice(1, -1).split(',').map(s => unquote(s.trim())).filter(Boolean);
    } else {
      obj[key] = unquote(val);
      current = null;
    }
  }
  return obj;
}

function unquote(s) {
  s = s.trim();
  if ((s.startsWith('"') && s.endsWith('"')) || (s.startsWith("'") && s.endsWith("'"))) return s.slice(1, -1);
  return s;
}

function validate(m, warnings) {
  const errs = [];
  for (const k of ['part_no', 'name', 'rev', 'owner', 'status', 'source_model']) {
    if (m[k] === undefined || m[k] === '' || (Array.isArray(m[k]) && m[k].length === 0)) errs.push(`缺字段 ${k}`);
  }
  if (m.part_no && !/^[A-Z]{2,4}-[0-9]{3,4}$/.test(String(m.part_no))) errs.push(`part_no 格式不合规: ${m.part_no}`);
  if (m.rev && !/^[A-Z][0-9]{2}$/.test(String(m.rev))) errs.push(`rev 格式不合规: ${m.rev}`);
  if (m.status && !['draft', 'in_review', 'released', 'obsolete'].includes(m.status)) errs.push(`status 非法: ${m.status}`);
  for (const r of ['related_mbd', 'related_sim', 'process_params', 'experiments', 'reports']) {
    if (m[r] !== undefined && !Array.isArray(m[r])) errs.push(`${r} 应为数组`);
  }
  if (!m.notes) warnings.push('notes 为空（评审会问“为什么改”）');
  return errs;
}

function lastCommit(repo, path) {
  try {
    const out = git(repo, ['log', '-1', '--format=%h%x09%an%x09%aI', '--', path]);
    if (!out) return { last_commit: null, last_author: null, last_date: null };
    const [h, an, ai] = out.split('\t');
    return { last_commit: h, last_author: an, last_date: ai };
  } catch {
    return { last_commit: null, last_author: null, last_date: null };
  }
}

function main() {
  const args = parseArgs(process.argv);
  const repo = resolve(args.repo);
  const outPath = resolve(repo, args.out);
  const partsDir = args.parts.replace(/\/+$/, '');
  if (!existsSync(join(repo, '.git'))) { console.error(`不是 git 仓库: ${repo}`); process.exit(2); }

  const tracked = new Set(git(repo, ['ls-files']).split('\n').filter(Boolean).map(s => s.replace(/\\/g, '/')));
  const partFiles = [...tracked].filter(p => p.startsWith(partsDir + '/') && p.endsWith('.md') && !p.split('/').pop().startsWith('_')).sort();  // [教练补丁] 跳过 _TEMPLATE.md 等以 _ 开头的模板文件，否则模板里的占位值会被当成违规清单
  if (partFiles.length === 0) { console.error(`在 ${partsDir}/ 下没有找到已被 git 跟踪的 .md manifest`); process.exit(2); }

  const parts = [];
  const assets = [];
  const missing = [];
  const violations = [];
  const warnings = [];

  for (const pf of partFiles) {
    const text = readFileSync(join(repo, pf), 'utf8');
    const fm = splitFrontMatter(text);
    if (!fm) { violations.push({ file: pf, errors: ['没有 YAML front-matter（--- ... ---）'] }); continue; }
    const m = parseFM(fm);
    const errs = validate(m, warnings);
    if (errs.length) violations.push({ file: pf, part_no: m.part_no || null, errors: errs });
    if (!m.part_no) continue;
    parts.push({
      part_no: m.part_no, name: m.name || '', rev: m.rev || '', owner: m.owner || '',
      status: m.status || '', manifest_path: pf, notes: m.notes || '',
    });
    for (const role of ROLES) {
      const v = m[role];
      if (v === undefined) continue;
      const list = Array.isArray(v) ? v : [v];
      for (const p of list) {
        if (!p) continue;
        const norm = p.replace(/\\/g, '/').replace(/\/+$/, '');
        const isDir = tracked.has(norm) || [...tracked].some(t => t.startsWith(norm + '/'));
        const exists = tracked.has(norm) || isDir;
        if (!exists) missing.push({ part_no: m.part_no, role, path: norm });
        const size = exists && tracked.has(norm) ? (() => { try { return statSync(join(repo, norm)).size; } catch { return null; } })() : null;
        const lc = exists ? lastCommit(repo, norm) : { last_commit: null, last_author: null, last_date: null };
        assets.push({ part_no: m.part_no, role, path: norm, exists_in_repo: exists ? 1 : 0, size_bytes: size, ...lc });
      }
    }
  }

  // 可选：读取 plm/bom.csv（parent,child,qty）
  let bom = [];
  const bomPath = 'plm/bom.csv';
  if (tracked.has(bomPath)) {
    const rows = readFileSync(join(repo, bomPath), 'utf8').split(/\r?\n/).filter(l => l.trim() && !l.startsWith('#'));
    for (const row of rows.slice(1)) {
      const c = row.split(',').map(s => s.trim());
      if (c[0]) bom.push({ parent: c[0], child: c[1], qty: Number(c[2]) || 1 });
    }
  }

  // 可选：读取 plm/requirements.csv（req_id,part_no,description）：需求→零件
  let reqs = [];
  const reqPath = 'plm/requirements.csv';
  if (tracked.has(reqPath)) {
    const rows = readFileSync(join(repo, reqPath), 'utf8').split(/\r?\n/).filter(l => l.trim() && !l.startsWith('#'));
    for (const row of rows.slice(1)) {
      const c = row.split(',').map(s => s.trim());
      if (c[0] && c[1]) reqs.push({ req_id: c[0], part_no: c[1], description: c.slice(2).join(',') });
    }
  }

  let head = '(no commits)';
  try { head = git(repo, ['rev-parse', '--short', 'HEAD']); } catch { /* 空仓库 */ }
  const now = new Date().toISOString();
  const summary = {
    ok: missing.length === 0 && violations.length === 0,
    repo, head, parts: parts.length, assets: assets.length, bom_rows: bom.length, req_rows: reqs.length,
    missing, violations, warnings, out: args.check ? null : outPath, generated_at: now,
  };

  if (!args.check) {
    mkdirSync(dirname(outPath), { recursive: true });
    const db = new DatabaseSync(outPath);
    db.exec(`
      PRAGMA journal_mode=WAL;
      CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT);
      CREATE TABLE IF NOT EXISTS parts (
        part_no TEXT PRIMARY KEY, name TEXT NOT NULL, rev TEXT NOT NULL,
        owner TEXT, status TEXT CHECK (status IN ('draft','in_review','released','obsolete')),
        manifest_path TEXT NOT NULL, notes TEXT
      );
      CREATE TABLE IF NOT EXISTS assets (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        part_no TEXT NOT NULL REFERENCES parts(part_no),
        role TEXT NOT NULL,
        path TEXT NOT NULL,
        exists_in_repo INTEGER NOT NULL,
        size_bytes INTEGER,
        last_commit TEXT, last_author TEXT, last_date TEXT
      );
      CREATE TABLE IF NOT EXISTS bom (
        parent TEXT NOT NULL, child TEXT NOT NULL, qty INTEGER NOT NULL DEFAULT 1,
        PRIMARY KEY (parent, child)
      );
      CREATE TABLE IF NOT EXISTS requirements (
        req_id TEXT NOT NULL, part_no TEXT NOT NULL, description TEXT,
        PRIMARY KEY (req_id, part_no)
      );
      CREATE VIEW IF NOT EXISTS v_part_overview AS
        SELECT p.part_no, p.name, p.rev, p.status, p.owner,
               COUNT(a.id) AS asset_count,
               SUM(CASE WHEN a.exists_in_repo = 0 THEN 1 ELSE 0 END) AS broken_links,
               MAX(a.last_date) AS last_change
        FROM parts p LEFT JOIN assets a ON a.part_no = p.part_no
        GROUP BY p.part_no;
      CREATE VIEW IF NOT EXISTS v_requirement_trace AS
        SELECT r.req_id, r.description, r.part_no, p.name, p.status, p.rev
        FROM requirements r LEFT JOIN parts p ON p.part_no = r.part_no;
    `);
    db.exec('DELETE FROM parts; DELETE FROM assets; DELETE FROM bom; DELETE FROM requirements; DELETE FROM meta;');
    const insPart = db.prepare('INSERT INTO parts (part_no,name,rev,owner,status,manifest_path,notes) VALUES (?,?,?,?,?,?,?)');
    const insAsset = db.prepare(`INSERT INTO assets (part_no,role,path,exists_in_repo,size_bytes,last_commit,last_author,last_date)
                                 VALUES (?,?,?,?,?,?,?,?)`);
    const insBom = db.prepare('INSERT OR REPLACE INTO bom (parent,child,qty) VALUES (?,?,?)');
    const insReq = db.prepare('INSERT OR REPLACE INTO requirements (req_id,part_no,description) VALUES (?,?,?)');
    const insMeta = db.prepare('INSERT OR REPLACE INTO meta (key,value) VALUES (?,?)');
    for (const p of parts) insPart.run(p.part_no, p.name, p.rev, p.owner, p.status, p.manifest_path, p.notes);
    for (const a of assets) insAsset.run(a.part_no, a.role, a.path, a.exists_in_repo, a.size_bytes, a.last_commit, a.last_author, a.last_date);
    for (const b of bom) insBom.run(b.parent, b.child, b.qty);
    for (const r of reqs) insReq.run(r.req_id, r.part_no, r.description);
    for (const [k, v] of Object.entries({ generated_at: now, git_head: head, schema_version: '1' })) insMeta.run(k, v);
    db.close();
  }

  console.log(JSON.stringify(summary, null, 2));
  process.exit(summary.ok ? 0 : 1);
}

try {
  main();
} catch (e) {
  console.error('plm_index 运行失败:', e && e.stack ? e.stack : e);
  process.exit(2);
}
