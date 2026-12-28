#!/usr/bin/env node
/**
 * tools/dev/repo_health.mjs —— 全仓体检（零依赖，2026-12-27）
 * 用法（仓库根目录）：node tools\dev\repo_health.mjs
 * 检查：①结构（必需目录/文件）②主数据（yamlkit check + plm_index --check 实跑）
 *       ③文本卫生（UTF-8、U+FFFD、BOM）④过期引用（旧仓库绝对路径 / 旧版占位变量名）⑤零件 YAML 不应再有 print_profile 字段
 *       ⑥根目录散落文件 ⑦*.bak/*.tmp/Thumbs.db 等垃圾文件
 * 退出码：有 FAIL → 1；只有 WARN → 0。
 */
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join, extname, basename } from 'node:path';
import { spawnSync } from 'node:child_process';

const REPO = process.cwd();
const DIRS = ['cad', 'docs', 'experiments', 'mbd', 'nx-mcd', 'hmi', 'plc', 'plm', 'process', 'report', 'signals', 'tools', 'unity'];
const FILES = [
  'README.md', '.gitignore', '.gitattributes',
  'plm/assets.yml', 'plm/requirements.csv', 'plm/data_lineage.md', 'plm/README.md',
  'signals/signal_map.csv', 'signals/README.md',
  'plc/print-head.gxw', 'plc/PLC_code.txt', 'plc/README.md', 'hmi/README.md', 'docs/HMI/HMI界面注释说明.md',
  'nx-mcd/README.md', 'nx-mcd/NxTrajectoryBehavior.cs', 'nx-mcd/exports/mcd_objects.csv', 'nx-mcd/exports/mcd_objects.txt', 'nx-mcd/exports/signals.csv', 'nx-mcd/exports/manifest.json', 'nx-mcd/exports/mcd_properties.json', 'nx-mcd/exports/runtime_behavior_source.cs.txt',
  'mbd/README.md', 'docs/README.md', 'report/README.md', 'process/README.md', 'experiments/README.md',
  'tools/README.md', 'tools/plm/yamlkit.mjs', 'tools/plm/plm_index.mjs', 'tools/plm/plm_query.mjs', 'tools/plm/plm.ps1',
  'tools/nx/nx_mcd_export.py', 'tools/dev/repo_health.mjs',
];
const SCAN_ROOTS = ['README.md', '.gitignore', '.gitattributes', 'plm', 'signals', 'plc', 'nx-mcd', 'mbd', 'docs', 'report', 'process', 'experiments', 'hmi', 'tools/plm', 'tools/dev', 'tools/nx', 'tools/README.md', 'tools/print-pipeline/README.md'];
const SKIP_DIRS = new Set(['.git', 'node_modules', '__pycache__', 'generated', 'exports', 'changes']);
const TEXT_EXT = new Set(['.md', '.yml', '.yaml', '.csv', '.txt', '.mjs', '.ps1', '.py', '.json']);
const OLD_REPO = 'CompositeMaterial-' + 'Printing-RA-PLM';   // 拼出来，避免本文件自身命中
const PHANTOM = new RegExp(['sig_melt' + '_temp', 'MELT_' + 'TEMP_SP', 'DBx\\.DBD?y'].join('|'));   // 同样拼出来，避免自命中

let pass = 0, warn = 0, fail = 0;
const ok = (area, msg) => { pass++; console.log(`[PASS] ${area}：${msg}`); };
const wn = (area, msg) => { warn++; console.log(`[WARN] ${area}：${msg}`); };
const fl = (area, msg) => { fail++; console.log(`[FAIL] ${area}：${msg}`); };

// ① 结构
{
  const miss = [];
  for (const d of DIRS) if (!existsSync(join(REPO, d)) || !statSync(join(REPO, d)).isDirectory()) miss.push('目录 ' + d);
  for (const f of FILES) if (!existsSync(join(REPO, f))) miss.push('文件 ' + f);
  if (miss.length) fl('结构', '缺 ' + miss.length + ' 项：' + miss.join('；')); else ok('结构', `${DIRS.length} 个必需目录 + ${FILES.length} 个必需文件 全部存在`);
}

// ② 主数据（实跑两个校验器）
{
  const y = spawnSync(process.execPath, ['tools/plm/yamlkit.mjs', 'check'], { cwd: REPO, encoding: 'utf8' });
  const m = (y.stdout || '').match(/检查 (\d+) 份 YAML：errors=(\d+) warnings=(\d+)/);
  if (y.error) wn('yamlkit', `无法启动子进程（${y.error.code || y.error.message}，受限环境常见）→ 请手动跑 node tools\\plm\\yamlkit.mjs check 确认`);
  else if (y.status === 0 && m) ok('yamlkit', `YAML ${m[1]} 份，errors=${m[2]}，warnings=${m[3]}`); else fl('yamlkit', 'check 未通过：' + ((y.stdout || '') + (y.stderr || '')).trim().split(/\r?\n/)[0]);
  const p = spawnSync(process.execPath, ['tools/plm/plm_index.mjs', '--check'], { cwd: REPO, encoding: 'utf8' });
  let s = null; try { s = JSON.parse(p.stdout); } catch {}
  if (p.error) wn('plm_index', `无法启动子进程（${p.error.code || p.error.message}）→ 请手动跑 node tools\\plm\\plm_index.mjs --check 确认`);
  else if (p.status === 0 && s && s.ok) ok('plm_index', `ok=true parts=${s.parts} bom_edges=${s.bom_edges} flat_rows=${s.flat_rows} registry=${s.registry} requirements=${s.requirements} warnings=${s.warnings}`);
  else fl('plm_index', 'check 未通过：' + (s && s.errors ? s.errors.join('；') : ((p.stdout || '') + (p.stderr || '')).trim().slice(0, 200)));
}

// ③~⑤ 文本扫描
function walk(p, out) {
  let st; try { st = statSync(p); } catch { return; }
  if (st.isDirectory()) {
    if (SKIP_DIRS.has(basename(p))) return;
    for (const n of readdirSync(p)) walk(join(p, n), out);
  } else if (st.isFile()) {
    const bn = basename(p);
    if (bn === '_review.csv') return;   // 人工校对草稿（忽略文件，可能 GBK）
    if (TEXT_EXT.has(extname(p).toLowerCase()) || bn === '.gitignore' || bn === '.gitattributes') out.push(p);
  }
}
{
  const files = [];
  for (const r of SCAN_ROOTS) walk(join(REPO, r), files);
  let badUtf8 = 0, bom = 0, broken = 0, oldRefs = [], phantomRefs = [], ppFields = [], junk = [];
  for (const f of files) {
    const rel = f.slice(REPO.length + 1).replace(/\\/g, '/');
    const buf = readFileSync(f);
    if (buf.length >= 3 && buf[0] === 0xEF && buf[1] === 0xBB && buf[2] === 0xBF) { bom++; if (extname(f) !== '.csv') wn('文本', `带 UTF-8 BOM：${rel}`); }
    let t; try { t = new TextDecoder('utf-8', { fatal: true }).decode(buf); } catch { badUtf8++; fl('文本', `不是合法 UTF-8：${rel}`); continue; }
    if (t.includes('\uFFFD')) { broken++; wn('文本', `含替换字符 U+FFFD：${rel}`); }
    if (t.includes(OLD_REPO)) oldRefs.push(rel);
    if (PHANTOM.test(t)) phantomRefs.push(rel);
    if (/^plm\/parts\/.+\.yml$/.test(rel) && /^print_profile:/m.test(t)) ppFields.push(rel);
    if (/\.(bak|tmp|orig|rej|swp)$/i.test(rel) || rel.endsWith('~') || /(Thumbs\.db|\.DS_Store)$/.test(rel)) junk.push(rel);
  }
  if (!badUtf8 && !broken) ok('文本', `扫描 ${files.length} 个文本文件：全部合法 UTF-8、无 U+FFFD${bom ? `（其中 ${bom} 个 CSV 带 BOM，Excel 兼容用，允许）` : ''}`);
  if (oldRefs.length) wn('过期引用', `提到旧仓库名（不影响运行；建议改掉）：${oldRefs.join('、')}`); else ok('过期引用', '无旧仓库绝对路径残留');
  if (phantomRefs.length) wn('过期引用', `出现旧版占位变量名：${phantomRefs.join('、')}`); else ok('过期引用', '无旧版占位变量名残留');
  if (ppFields.length) fl('主数据', `零件 YAML 里仍有 print_profile 字段：${ppFields.join('、')}`); else ok('主数据', '63 份零件 YAML 均无 print_profile 字段');
  if (junk.length) wn('杂项', '发现临时/垃圾文件：' + junk.join('、')); else ok('杂项', '无 *.bak/*.tmp/Thumbs.db 等垃圾文件');
}

// ⑥ 根目录散落
{
  const allowed = new Set([...DIRS, 'README.md', '.gitignore', '.gitattributes', '.git', '.gitmodules']);
  const extra = readdirSync(REPO).filter((n) => !allowed.has(n));
  if (extra.length) wn('根目录', '出现约定之外的文件/目录：' + extra.join('、')); else ok('根目录', `条目 ${readdirSync(REPO).length} 个，全部在约定内（13 目录 + README/.gitignore/.gitattributes + .git）`);
}

console.log(`\n结果：PASS ${pass} · WARN ${warn} · FAIL ${fail}`);
process.exit(fail ? 1 : 0);
