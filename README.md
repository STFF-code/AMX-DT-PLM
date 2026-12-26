# AMX-DT-PLM · 复合材料打印机械臂数字孪生 数据仓库

> 原位浸渍加压共混连续碳纤维复合材料成形装备的**数字孪生 + PLM 数据库**：
> 一份 YAML 主数据（63 件）→ 自动派生 BOM / 索引库 / 看板；一次变更一条 `CHG` 记录 + 一个基线 tag；PLC、MCD、Unity、打印链的参数在 `signals/signal_map.csv` 里三方对得上。
> 更新：2026-12-27（P5 完成）。远端 `https://github.com/STFF-code/AMX-DT-PLM.git`（私有）。

---

## 1. 30 秒导航：我要找的东西在哪？

| 我要找… | 去哪 |
|---|---|
| 有哪些零件、多少件、谁装在谁下面 | **`plm/parts/<ID>.yml`**（63 份，唯一手写真源）→ `pwsh -File tools\plm\plm.ps1 bom` 或看板 `plm/generated/kanban.html` |
| 整机 BOM 树、单件用量、复用件 | `ASM-001` 递归：`plm.ps1 bom`；导出 `plm/generated/bom.csv` / `bom_flat.csv` |
| 三个关键件（MBD 标注成品） | `mbd/EXE-001_滚轮.SLDPRT`、`mbd/EXE-002_双螺旋加压送料螺杆改造.SLDPRT`、`mbd/EXE-003_锥齿轮.SLDPRT`；说明见 `docs/*mbd.md` |
| NX 机电概念（MCD）对象与信号 | `nx-mcd/README.md` + `nx-mcd/exports/`（`mcd_objects.csv/.txt`、`signals.csv`）；真值在 `cad/nx-parts/0复合材料打印机械臂.prt`（= `ASM-001` 的 `models.nx`） |
| PLC 程序、梯形图、IO | `plc/print-head.gxw`（GX Works2 原件）+ `plc/program_ladder.txt`（纯文本 388 步）+ `plc/program_notes.md`（整理稿）+ `plc/README.md` |
| 某个信号在 MCD / Unity / PLC 里叫什么 | **`signals/signal_map.csv`**（64 条 SG-01~SG-64，含 `verified` 核对状态） |
| Unity 数字孪生工程 | `unity/`（`Assets/Script/PlcLink/*`：PlcLink、PlcBevelDriver、PlcHmiBridge、PlcPrintBridge、TrajectoryPlayer…；模型 fbx 走 LFS） |
| 打印链（STL → 轨迹 CSV） | `tools/print-pipeline/`（说明见 `tools/README.md`）；参数在 `tools/print-pipeline/output/config/*.json` |
| 系统/软件资产（Unity/PLC/工具/文档…） | `plm/assets.yml`（11 项登记）+ `plm/README.md` |
| 需求 → 零件 → 证据 | `plm/requirements.csv`（10 条；`plm/generated/plm_index.sqlite` 的 `v_requirement_trace` 视图） |
| 参数血缘（参数从哪来、被谁用） | `plm/data_lineage.md` |
| 改过什么、为什么改 | `plm/changes/CHG-*.md`（每次变更一条） |
| 某版本的基线指纹 | `plm/baselines/BL-vX.Y.yaml` + git tag `rel/vX.Y` |
| 报告 / 实验 / 工艺参数 / 文档 | `report/`、`experiments/`、`process/`、`docs/` |
| 旧版本（旧 MBD、旧 NX-STEP、旧 md 清单） | `old/`（只读归档，不参与发布） |

---

## 2. 仓库结构

```
AMX-DT-PLM/
├── README.md              ← 你在这里
├── plm/                   ★ PLM 主数据与流程
│   ├── parts/<ID>.yml     63 份主数据（唯一手写真源，文件名=id）
│   ├── assets.yml         11 项系统/软件资产登记（Unity/PLC/MCD导出/工具/HMI…）
│   ├── requirements.csv   需求 → 零件 → 证据（10 条，6 列）
│   ├── data_lineage.md    核心参数血缘（7 个参数）
│   ├── changes/           CHG-YYYYMMDD-NN.md 变更记录
│   ├── baselines/         BL-vX.Y.yaml 基线清单（全部 id+rev+sha256）
│   ├── generated/         ← 派生（.gitignore；随时可再生）partmaster.csv / bom.csv /
│   │                         bom_flat.csv / plm_index.sqlite / kanban.html
│   └── README.md          字段表 + 工具用法 + 地雷
├── cad/
│   ├── sw-parts/          SolidWorks：58 SLDPRT + 4 SLDASM（FSU-004 只有 NX 件，无 SW 件）
│   └── nx-parts/          NX 零件 71 个（含 MCD 总装 0复合材料打印机械臂.prt）
├── mbd/                   MBD 标注成品 3 件（EXE-001~003）
├── nx-mcd/                MCD 导出物（exports/）+ 说明
├── plc/                   print-head.gxw + 梯形图纯文本 + 整理稿 + HMI 预留
├── signals/               signal_map.csv（三方信号总表）+ README
├── unity/                 Unity 数字孪生工程（LFS）
├── tools/
│   ├── plm/               yamlkit.mjs · plm_index.mjs · plm_query.mjs · plm.ps1
│   ├── nx/nx_mcd_export.py  NX Journal：重新导出 MCD 对象与信号
│   ├── print-pipeline/    打印链（STL→摆位→KRL/traj CSV→打印）
│   └── dev/               repo_health.mjs（全仓体检）· check_cs.py（C# 结构自检）
├── docs/                  文档（MBD 说明、stl转src 系列等）
├── experiments/           实验产出（目前：stl转src 校验图）
├── process/               工艺参数表（待建）
├── report/                研究报告/视频脚本（待建）
└── old/                   历史版本归档（mbd-v1 / nx-parts-v1-step / plm-md-v1）
```

---

## 3. 五分钟上手

> 需要：**Node ≥ 22**（用到内置 `node:sqlite`）、**PowerShell 7**、git（LFS）。仓库私有，clone 需授权。
> `plm/generated/`、`tools/print-pipeline/output/{csv,src,nx_traj}` 不入库，clone 后重新生成即可。

```powershell
git clone https://github.com/STFF-code/AMX-DT-PLM.git
Set-Location AMX-DT-PLM

node tools\plm\plm_index.mjs              # 生成 plm\generated\（CSV×3 + SQLite + 看板）
Start-Process plm\generated\kanban.html   # 看板：统计卡 / 可筛选主数据 / BOM 树 / 关键件 / 资产 / 需求
pwsh -File tools\plm\plm.ps1 bom          # 控制台打印整机 BOM 树（76 件）
pwsh -File tools\plm\plm.ps1 check        # yamlkit check + plm_index --check
node tools\dev\repo_health.mjs            # 全仓体检（结构/主数据/文档/过期引用）

# 查 SQLite（示例：各装配体直接子件）
node tools\plm\plm_query.mjs --db plm\generated\plm_index.sqlite "SELECT parent,COUNT(*) kinds,SUM(qty) qty_sum FROM bom GROUP BY parent ORDER BY parent"
```

**常用查询**（更多见各 README）：

```sql
-- 整机递归：各零件总用量 Top 12
WITH RECURSIVE t(id, qty) AS (
  SELECT child, qty FROM bom WHERE parent='ASM-001'
  UNION ALL SELECT b.child, t.qty*b.qty FROM bom b JOIN t ON b.parent=t.id)
SELECT p.part_no, p.name, p.category, SUM(t.qty) AS total
FROM t JOIN parts p ON p.part_no=t.id GROUP BY p.part_no ORDER BY total DESC, p.part_no LIMIT 12;

-- 关键件 / 需求追踪 / 资产登记
SELECT part_no,name,category,number,rev,status FROM parts WHERE type='mbdpart';
SELECT req_id,part_no,part_name,status FROM v_requirement_trace ORDER BY req_id;
SELECT id,kind,status,path FROM registry ORDER BY id;
```

---

## 4. 现状数字（2026-12-27，均可由工具复算）

| 项 | 数值 | 来源 |
|---|---|---|
| 主数据 | **63 份 YAML**：`ASM` 4 / `EXE` 44（含 3 个 `mbdpart`）/ `FSU` 7 / `LIN` 7 / `REU` 1 | `plm/parts/` |
| 分类（category） | 总装配体 1 · 子装配体FSU/EXE/LIN 各 1 · 打印件 11 · CNC件 14 · 标准件 16 · 外购件 18 | yamlkit |
| BOM | 直接边 63 条；展平 63 行；整机 **76 件**（ASM-001→ASM-002:8 + ASM-003:61 + ASM-004:7） | `plm/generated/bom*.csv` |
| 复用件 | `REU-001` 螺杆电机42×50（FSU 1 + EXE 1 = 整机 2） | BOM |
| MBD 成品 | 3 件（EXE-001 滚轮 / EXE-002 双螺旋加压送料螺杆改造 / EXE-003 锥齿轮） | `mbd/` |
| MCD 对象 | 16 刚体 · 12 铰链 · 4 固定 · 2 速度控制 · 6 位置控制 · 4 齿轮 · 1 碰撞体 · 6 信号 | `nx-mcd/exports/mcd_objects.csv` |
| 信号总表 | **64 条**（SG-01~SG-64，9 个分区） | `signals/signal_map.csv` |
| PLC 程序 | MAIN 388 步（步 0~408）；两路温度 PID；三轴 PLSY | `plc/program_ladder.txt` |
| 系统资产登记 | 11 项（含 HMI：pending） | `plm/assets.yml` |
| 需求 | 10 条（8 条已对应/已实现，2 条归属待定） | `plm/requirements.csv` |
| 变更记录 / 基线 | 2 条 CHG（01 notes 补全、02 P5 收口）；tag `rel/v1.0`、`rel/v1.1` | `plm/changes/` `plm/baselines/` |
| 已知 warnings | yamlkit：34 条 notes 为空（不影响校验） | `plm.ps1 check` |

---

## 5. 主数据模型（`plm/parts/<ID>.yml`）

```yaml
id: "EXE-001"          # 零件号：ASM 装配体 / EXE 执行端 / FSU 送料供料单元 / LIN 库卡机械臂段 / REU 跨装配复用
name: "滚轮"
type: "mbdpart"        # part | mbdpart（有关键 MBD 标注成品）| assembly
category: "打印件"     # 总装配体 / 子装配体LIN|FSU|EXE / 打印件 / CNC件 / 标准件 / 外购件
rev: "A01"             # 版次（人工递增；发布时进基线）
status: "draft"        # draft | in_review | released | obsolete
owner: "团队"
number: 1              # 整机单台用量
material: ""  process: ""  mass_g: null
models: { sw: "cad/sw-parts/滚轮.SLDPRT", sw_mbd: "mbd/EXE-001_滚轮.SLDPRT",
          nx: "cad/nx-parts/滚轮_sldprt.prt", nx_instances: [] }
children: {}           # 只对装配体：{ 子件id: 数量 } ← BOM 的唯一来源
tags: []  requires: []
refs: { experiments: [], reports: [], docs: [] }
notes: "用于张紧碳纤维丝"
updated: "2026-12-25"
```

- **一个事实只写一处**：BOM 只认 `children`；`partmaster.csv`/`bom.csv`/SQLite/看板全是派生。
- **改模型必须同批改 YAML**（`models.*`/`rev`/`notes`）；`plm.ps1 change status` 会自动列出"模型变了→必须同步的 YAML"。
- 详细字段表、枚举、坑：`plm/README.md`。

---

## 6. 工作流：改任何东西都走同一条路

```powershell
pwsh -File tools\plm\plm.ps1 change start fix-xxx       # 从干净 main 建 change/fix-xxx
# …改文件（模型 + YAML 同批）…
pwsh -File tools\plm\plm.ps1 change status              # 看改了哪些、模型→YAML 是否同步
pwsh -File tools\plm\plm.ps1 change finish `
  -Summary "一句话" -Why "为什么" -Impact "影响（装配/BOM/打印参数/MCD/Unity/文档）" -Verified "怎么验证的"
  #    → 自动跑 check → 写 plm/changes/CHG-YYYYMMDD-NN.md → 提交 → 回 main --no-ff 合并 → 删分支
  #    加 -Tag rel/v1.x 会在合并后生成 plm/baselines/BL-vX.Y.yaml 并打 tag
pwsh -File tools\plm\plm.ps1 change abort -Reason "…"   # 放弃：写 aborted 记录并提交，删分支
git push                                                # baseline 建了新 commit → 记得再 push 一次
git push origin rel/v1.x                                # tag 要单独推（push 分支不会推 tag）
```

- 发布 = **tag `rel/vX.Y`** + `plm/baselines/BL-vX.Y.yaml`（全部 id/rev/status/number + 模型 sha256）。已发布：`rel/v1.0` → `ae6956c`；`rel/v1.1` → `a730c2b`。
- 规则细节（分支命名、CHG 模板、abort 语义、基线字段）：`plm/README.md` §变更流程。

---

## 7. 竞赛任务 → 仓库证据对照

| 任务点 | 仓库里的证据 |
|---|---|
| ① 选 2–3 个关键零件（含一个运动件）做 MBD | `mbd/` 三件（EXE-001 运动件·滚轮；EXE-002 螺杆；EXE-003 锥齿轮）；`docs/*mbd.md`；`plm/parts/EXE-001~003.yml`（`type: mbdpart`，`models.sw_mbd`） |
| ② MCD 空间模型（刚体/运动副/信号） | `cad/nx-parts/0复合材料打印机械臂.prt`（`ASM-001.models.nx`）；导出物 `nx-mcd/exports/`；统计见 `nx-mcd/README.md` |
| ③ 数据库贯穿产品生命周期（PLM） | `plm/`（63 YAML → `generated/` 派生）；`plm/changes/`（CHG-20261227-01/02）；`plm/baselines/BL-v1.1.yaml` + tag `rel/v1.0`/`rel/v1.1`；`plm/data_lineage.md`（7 参数血缘）；`plm/requirements.csv`（10 条需求→零件→证据）；看板 `kanban.html` |
| ④ 硬件在环 / 行为模型（信号） | `signals/signal_map.csv`（64 条：MCD 6 信号 ↔ Unity 字段 ↔ PLC 软元件，带 `verified`）；`plc/README.md` |
| ⑤ 数字孪生分析迭代、提出改进 | `plc/program_notes.md` + `signals/README.md`（已记录的更正：D0/D150 语义、D303 第三轴、M21/M17/M18 逻辑）；`plm/changes/` 留痕；待补：`experiments/` 实测数据 |

> 第二项任务（传感器部署 / OPC·Modbus TCP·串口 / 信号映射 / 同步运行 / 原始数据 / 1–2 项改进）：**信号映射表已建**（`signals/signal_map.csv`，PLC 侧已按梯形图核实、MCD 地址已核对）；**原始数据与改进量化** 待 `experiments/` 补。

---

## 8. 已知待定 / 待补（不做假账）

| 项 | 状态 | 在哪标着 |
|---|---|---|
| 温度量纲（是否 0.1 ℃）、第三轴是否接线/使用 | **待定（第二阶段，问学长）** | `signals/signal_map.csv` SG-07、SG-32~37 的 `verified`；`signals/README.md` |
| T10/T12/T13 的用意、M100 的来源、D8200/D8420/D8434 语义、Y004 含义 | 待核（以 GX 注释/实机为准） | `plc/program_notes.md`、`signal_map.csv` |
| 两路加热/两轴电机与具体零件归属（REQ-06/07） | 归属不明 | `plm/requirements.csv` status |
| `requirements.csv` 的指标层需求（性能数值） | 未建（现为功能层） | 同上 |
| 34 个零件 `notes` 为空 | 不影响校验 | `yamlkit check` warnings |
| `experiments/` 实测数据、`report/` 报告正文、`process/` 工艺参数表 | 待补 | 各目录 README |
| HMI 触控屏 | 未到货（接口已预留 M600~M603、D7100~D7105） | `plc/hmi/README.md`、`plm/assets.yml` AST-HMI(pending) |
| 旧 GitHub 仓 `composite-dt-plm` | 档案，可留可删 | — |

---

## 9. 文档索引

- `plm/README.md` —— 主数据字段/枚举、yamlkit、plm_index、plm.ps1 变更流程、铁律
- `signals/README.md` —— 信号表 14 列说明、本轮梯形图核实/更正
- `plc/README.md` / `plc/program_notes.md` / `plc/hmi/README.md` —— PLC 事实、梯形图整理、HMI 预留
- `nx-mcd/README.md` —— MCD 导出物与对象统计、重导方法（`tools/nx/nx_mcd_export.py`）
- `mbd/README.md` —— MBD 三件与旧版归档
- `tools/README.md` —— 打印链 + PLM 工具 + 开发辅助；`tools/print-pipeline/README.md` —— 打印链详解
- `docs/README.md` —— 文档目录（MBD 说明 + stl转src 系列 5 篇）
- `report/README.md`、`experiments/README.md`、`process/README.md` —— 提交材料 / 实验 / 工艺参数 的落位规范

## 10. 协作约定（摘要）

1. 不在 `plm/parts/` 之外手写"零件事实"；派生文件不手改（`plm/generated/` 已忽略）。
2. 顺序：改 → `check` → `change finish`（写 CHG）→ `push`；发版加 `-Tag rel/vX.Y` 并 `git push origin <tag>`。
3. 大文件（模型/贴图/音频）走 LFS（`.gitattributes`），不要 `git add .` 把生成物带进去。
4. 任何"待核/待定"都如实标注在 `verified` / `status` 列或第 8 节，**核对后再改成"已核"**。
