#!/usr/bin/env node
/**
 * plm_query.mjs —— 零依赖 SQL 查询小工具（本机没有 sqlite3 CLI 时用它）
 *
 * 用法：
 *   node tools/plm_query.mjs "SELECT part_no,name,status FROM parts"
 *   node tools/plm_query.mjs --db plm/plm_index.sqlite "SELECT * FROM bom"
 *
 * 说明：只读打开，不会改库；列宽按中文 2 字宽对齐，输出可直接贴报告。
 */
import { DatabaseSync } from 'node:sqlite';
import { existsSync } from 'node:fs';

const argv = process.argv.slice(2);
let dbPath = 'plm/plm_index.sqlite';
const di = argv.indexOf('--db');
if (di >= 0) { dbPath = argv[di + 1]; argv.splice(di, 2); }
const sql = argv.join(' ').trim();

if (!sql) { console.error('用法: node tools/plm_query.mjs "SELECT ..." [--db 路径]'); process.exit(2); }
if (!existsSync(dbPath)) { console.error(`找不到 ${dbPath}；先跑 node tools/plm_index.mjs 生成索引`); process.exit(2); }

const db = new DatabaseSync(dbPath, { readOnly: true });
let rows;
try { rows = db.prepare(sql).all(); }
catch (e) { console.error('SQL 执行失败:', e.message); db.close(); process.exit(1); }

if (rows.length === 0) { console.log('(0 行)'); db.close(); process.exit(0); }

const cols = Object.keys(rows[0]);
const w = (s) => [...String(s ?? '')].reduce((a, c) => a + (/[\u4e00-\u9fff\uff00-\uffef]/.test(c) ? 2 : 1), 0);
const widths = cols.map((c) => Math.max(w(c), ...rows.map((r) => w(r[c]))));
const pad = (s, n) => String(s ?? '') + ' '.repeat(Math.max(0, n - w(s)));
console.log(cols.map((c, i) => pad(c, widths[i])).join(' | '));
console.log(widths.map((n) => '-'.repeat(n)).join('-+-'));
for (const r of rows) console.log(cols.map((c, i) => pad(r[c], widths[i])).join(' | '));
console.log(`\n(${rows.length} 行)`);
db.close();
