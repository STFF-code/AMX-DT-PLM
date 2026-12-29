# AMX-DT-PLM · 复合材料打印机械臂数字孪生 数据仓库

> 原位浸渍加压共混连续碳纤维复合材料成形装备的**数字孪生 + PLM 数据库**：
> 一份 YAML 主数据（63 件）→ 自动派生 BOM / 索引库 / 看板；一次变更一条 `CHG` 记录 + 一个基线 tag；PLC、MCD、Unity、打印链的参数在 `signals/signal_map.csv` 里三方对得上。
> 更新：2026-12-29（封版 `rel/v1.4`：63 件 + `assets_fingerprint` 全资产指纹；校正 PLC 温控参数、Unity 温度回写口径、59 条信号表、MCD v3、基线 v1.4）。远端 `https://github.com/STFF-code/AMX-DT-PLM.git`（私有）。 另：2026-12-29 二次文档校正——HMI v2 解绑同步（signals/plc/assets/requirements/hmi README）、RS485 寄存器“手册已核、实机未验”口径、MBD 入库工作件与文档状态索引、轨迹管线文档校订注记；不改基线/标签。 **再记（2026-12-29 晚，P12）**：按 tut 实测与 Unity 场景序列化事实校正——实物 AMX-MT070IE 已接入并写入 M100、D4 等；21:41 的 111 条版 PI 闭环台架验收（Unity 写 D2/D152 模拟 PV、Y000/Y007 未驱动）；22:24 的 130 条现行版未上机；入库场景 mirrorToPlc=1 写 D2/D152/D402、fileName=traj_锥齿轮1.csv；报告 v0.3 已形成（外部交付目录）。

---

## 1. 30 秒导航：我要找的东西在哪？

| 我要找… | 去哪 |
|---|---|
| 有哪些零件、多少件、谁装在谁下面 | **`plm/parts/<ID>.yml`**（63 份，唯一手写真源）→ `pwsh -File tools\plm\plm.ps1 bom` 或看板 `plm/generated/kanban.html` |
| 整机 BOM 树、单件用量、复用件 | `ASM-001` 递归：`plm.ps1 bom`；导出 `plm/generated/bom.csv` / `bom_flat.csv` |
| 三个关键件（MBD 入库工作件，draft 待签核） | `mbd/EXE-001_滚轮.SLDPRT`、`mbd/EXE-002_双螺旋加压送料螺杆改造.SLDPRT`、`mbd/EXE-003_锥齿轮.SLDPRT`；说明见 `mbd/README.md`、`docs/01-MBD标注/README.md` |
| NX 机电概念（MCD）对象与信号 | `nx-mcd/README.md` + `nx-mcd/exports/`（`mcd_objects.csv/.txt`、`signals.csv`）；真值在 `cad/nx-parts/0复合材料打印机械臂.prt`（= `ASM-001` 的 `models.nx`） |
| PLC 程序、指令表、IO | `plc/print-head.gxw`（GX Works2 原件，2026-12-28 22:24 版）+ `plc/PLC_code.txt`（指令表纯文本：130 条 / 459 步 / 步 0~458）+ `plc/README.md`（程序摘要、新旧差异、待核） |
| 某个信号在 MCD / Unity / PLC 里叫什么 | **`signals/signal_map.csv`**（59 条 SG-01~SG-59，含 `verified` 核对状态） |
| Unity 数字孪生工程 | `unity/`（`Assets/Script/` 17 个脚本：PlcLink、PlcBevelDriver、PlcHmiBridge、PlcThermalSim、PlcMotorPanel、TrajectoryPlayer…；模型 fbx 走 LFS；`unity/README.md`） |
| 打印链（STL → 轨迹 CSV） | `tools/print-pipeline/`（说明见 `tools/README.md`）；默认工艺参数见 `process/01-打印工艺/打印链默认参数.md` |
| 系统/软件资产（Unity/PLC/工具/文档…） | `plm/assets.yml`（11 项登记）+ `plm/README.md` |
| 需求 → 零件 → 证据 | `plm/requirements.csv`（10 条；`plm/generated/plm_index.sqlite` 的 `v_requirement_trace` 视图） |
| 参数血缘（参数从哪来、被谁用） | `plm/data_lineage.md` |
| 改过什么、为什么改 | `plm/changes/CHG-*.md`（每次变更一条） |
| 某版本的基线指纹 | `plm/baselines/BL-vX.Y.yaml`（63 件 + `assets_fingerprint` 全资产指纹）+ git tag `rel/vX.Y` |
| 报告 / 实验 / 工艺参数 / 文档 | `report/`（R1 报告 v0.3 已形成，待细改归档）、`experiments/`（按方向 5 类）、`process/`（3 张参数表）、`docs/`（按方向 7 类） |
| 旧版本（旧 MBD、旧 NX-STEP、旧 md 清单） | git 历史（`rel/v1.0` 及之前）；`old/` 归档已于 2026-12-28 移除 |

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
│   ├── baselines/         BL-vX.Y.yaml 基线清单（63 件 id+rev+模型 sha256 + assets_fingerprint 全资产指纹）
│   ├── generated/         ← 派生（.gitignore；随时可再生）partmaster.csv / bom.csv /
│   │                         bom_flat.csv / plm_index.sqlite / kanban.html
│   └── README.md          字段表 + 工具用法 + 地雷
├── cad/
│   ├── sw-parts/          SolidWorks：58 SLDPRT + 4 SLDASM（FSU-004 只有 NX 件，无 SW 件）
│   └── nx-parts/          NX 零件 71 个（含 MCD 总装 0复合材料打印机械臂.prt）
├── mbd/                   MBD 入库工作件 3 件（draft，待签核；EXE-001~003）
├── nx-mcd/                MCD 导出物（exports/）+ Runtime Behavior 源码 + 说明
├── plc/                   print-head.gxw + 梯形图纯文本 + 整理稿
├── hmi/                   HMI 工程（AMX SmartManager Pro：TCP + RS485 两版）
├── signals/               signal_map.csv（三方信号总表 59 条）+ README
├── unity/                 Unity 数字孪生工程（LFS）
├── tools/
│   ├── plm/               yamlkit.mjs · plm_index.mjs · plm_query.mjs · plm.ps1
│   ├── nx/nx_mcd_export.py  NX Journal：重新导出 MCD 对象与信号
│   ├── print-pipeline/    打印链（STL→摆位→KRL/traj CSV→打印）
│   └── dev/               repo_health.mjs（全仓体检）· check_cs.py（C# 结构自检）
├── docs/                  文档（按方向 7 类：00-总体 / 01-MBD标注 / 02-NX-MCD / 03-PLC与HMI / 04-Unity数字孪生 / 05-逆运动学与打印管线 / 06-PLM与数据治理）
├── experiments/           实验取证（按方向 5 类：01-MBD标注 / 02-PLC与HMI / 03-NX-MCD / 04-Unity / 05-逆解与打印管线）
├── process/               工艺参数表（01-打印工艺 / 02-PLC温控与脉冲 / 03-热模型）
└── report/                研究报告/视频脚本（R1 报告 v0.3 已形成，待细改归档）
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
.\tools\plm\plm.bat                       # 或者双击 tools\plm\plm.bat：菜单（刷新看板/体检/校验/BOM/变更/基线）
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

## 4. 现状数字（2026-12-29，均可由工具复算）

| 项 | 数值 | 来源 |
|---|---|---|
| 主数据 | **63 份 YAML**：`ASM` 4 / `EXE` 44（含 3 个 `mbdpart`）/ `FSU` 7 / `LIN` 7 / `REU` 1 | `plm/parts/` |
| 分类（category） | 总装配体 1 · 子装配体FSU/EXE/LIN 各 1 · 打印件 11 · CNC件 14 · 标准件 16 · 外购件 18 | yamlkit |
| BOM | 直接边 63 条；展平 63 行；整机 **76 件**（ASM-001→ASM-002:8 + ASM-003:61 + ASM-004:7） | `plm/generated/bom*.csv` |
| 复用件 | `REU-001` 螺杆电机42×50（FSU 1 + EXE 1 = 整机 2） | BOM |
| MBD 入库工作件（draft，待签核） | 3 件（EXE-001 滚轮 / EXE-002 双螺旋加压送料螺杆改造 / EXE-003 锥齿轮）；送审稿另有 22 条复核意见（3 条正面 + 19 条待澄清/整改） | `mbd/`、`docs/01-MBD标注/README.md` |
| MCD 对象 | **17 刚体 · 13 铰链 · 4 固定 · 3 速度控制 · 6 位置控制 · 4 齿轮 · 9 碰撞体 · 13 信号 · 10 条映射**（2026-12-28 导出） | `nx-mcd/exports/manifest.json` |
| 信号总表 | **59 条**（SG-01~SG-59，8 个分区：频率 3 / 电机控制 10 / 温度·PI 24 / 定时器 6 / 内部继电器 4 / 输出 8 / 通讯 1 / MCD 本地 3） | `signals/signal_map.csv` |
| PLC 程序 | MAIN **459 步**（步 0~458，130 条指令；2026-12-28 22:24 版）；两路**自定义 PI**（1 s 采样）+ **PWM**（T200/T201）+ **看门狗**（D402/D403 → T21 3 s）+ 三轴 PLSY（M19 快速进丝）。**实机记录**：21:41 的 111 条中间版曾在实物 PLC 运行并完成 PI 闭环台架验收（D2/D152 由 Unity 写模拟 PV、Y000/Y007 未驱动）；22:24 的 130 条现行版仅静态解码、未上机 | `plc/PLC_code.txt`、`plc/README.md` |
| 系统资产登记 | 11 项（含 HMI：active，`hmi/`） | `plm/assets.yml` |
| 需求 | 10 条（8 条已对应/已实现，2 条归属待定） | `plm/requirements.csv` |
| 变更记录 / 基线 | CHG 4 条（20261227-01 notes 补全、-02 P5 收口、-03 P6 收尾；20261228-01 P7 同步与整理）；tag `rel/v1.0`~`rel/v1.4`：**`rel/v1.4` → `31586b5`**，对应 `plm/baselines/BL-v1.4.yaml`（generated_at 2026-12-29 00:34；commit 字段 `0788acc`；`assets_fingerprint.count=54`；note“阶段一收尾：P5–P9 同步（新 PLC 程序 / MCD v3 / HMI 文档 / 全资产指纹）”） | `plm/changes/` `plm/baselines/` |
| 已知 warnings | yamlkit：34 条 notes 为空（不影响校验） | `plm.ps1 check` |

---

## 5. 主数据模型（`plm/parts/<ID>.yml`）

```yaml
id: "EXE-001"          # 零件号：ASM 装配体 / EXE 执行端 / FSU 送料供料单元 / LIN 库卡机械臂段 / REU 跨装配复用
name: "滚轮"
type: "mbdpart"        # part | mbdpart（有关键 MBD 入库工作件）| assembly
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

- 发布 = **tag `rel/vX.Y`** + `plm/baselines/BL-vX.Y.yaml`（全部 id/rev/status/number + 模型 sha256 + **assets_fingerprint 全资产指纹**：PLC .gxw/PLC_code、HMI 工程、MCD 导出与运行时、Unity 场景与脚本、print-pipeline、信号表、治理表、PLM 工具）。已发布：`rel/v1.0`（首个主数据基线）、`rel/v1.1`（P4 pilot）、`rel/v1.2`（P5+P6 收口）、`rel/v1.3`（P7 同步与整理）、`rel/v1.4`（阶段一收尾，→`31586b5`，`BL-v1.4.yaml` 含 `assets_fingerprint.count=54`）。
- 规则细节（分支命名、CHG 模板、abort 语义、基线字段）：`plm/README.md` §变更流程。

---

## 7. 竞赛任务 → 仓库证据对照

| 任务点 | 仓库里的证据 |
|---|---|
| ① 选 2–3 个关键零件（含一个运动件）做 MBD | `mbd/` 三件（EXE-001 运动件·滚轮；EXE-002 螺杆；EXE-003 锥齿轮）；`docs/01-MBD标注/`（整改/审查/审核报告）；`plm/parts/EXE-001~003.yml`（`type: mbdpart`，`models.sw_mbd`） |；MBD 送审稿于 2026-12-27 完成 22 条复核意见，现行入库件处于迭代/draft 待签核（文档状态见 `docs/01-MBD标注/README.md`）
| ② MCD 空间模型（刚体/运动副/信号） | `cad/nx-parts/0复合材料打印机械臂.prt`（`ASM-001.models.nx`）；导出物 `nx-mcd/exports/`（`manifest.json`：17 刚体/13 铰链/3 速度控制/6 位置控制/13 信号/10 映射）；运行时脚本 `nx-mcd/NxTrajectoryBehavior.cs`（PlcMode=true，只读镜像 PLC）；统计见 `nx-mcd/README.md` |
| ③ 数据库贯穿产品生命周期（PLM） | `plm/`（63 YAML → `generated/` 派生）；`plm/changes/`（CHG-20261227-01/02/03、CHG-20261228-01）；`plm/baselines/BL-v1.4.yaml` + tag `rel/v1.0`~`rel/v1.4`（`rel/v1.4`→`31586b5`）；`plm/data_lineage.md`（7 参数血缘）；`plm/requirements.csv`（10 条需求→零件→证据）；看板 `kanban.html` |
| ④ 硬件在环 / 行为模型（信号） | `signals/signal_map.csv`（59 条：HMI 写 PLC（实物屏已接入并写入 M100、D4 等）→ PLC 程序逻辑 → Unity `PlcThermalSim` 读 D100/D250；**场景配置 `mirrorToPlc=1`、`mirrorChamberReg=2`、`mirrorResinReg=152`，写 D2/D152 模拟 PV 并按默认 `mirrorHeartbeat=true` 写 D402 心跳（台架配置；脚本默认 mirrorToPlc=false、D400/D401）**；`hmiWriteEnabled=0` 不写控制位）/ NX MCD 只读镜像；21:41 的 111 条版完成模拟 PV 下 PI 闭环台架验收，22:24 的 130 条现行版未上机 |
| ⑤ 数字孪生分析迭代、提出改进 | `plc/README.md` + `signals/README.md`（已记录的更正：旧 PID → 自定义 PI/PWM/看门狗；M19 快速进丝；D303 第三轴为纤维料盘）；`docs/01-MBD标注/`、`docs/02-NX-MCD/`、`docs/03-PLC与HMI/`（校对与整改）；`experiments/`（已汇入现有取证，实机打印/实测仍待补）；`plm/changes/` 留痕 |

> 第二项任务（传感器部署 / OPC·Modbus TCP·串口 / 信号映射 / 同步运行 / 原始数据 / 1–2 项改进）：**信号映射表已建**（`signals/signal_map.csv` 59 条；HMI 控件绑定、PLC 程序、MCD 13 信号/10 映射均已核）；**实测级反馈（传感器、编码器）与改进量化** 待第二阶段；`experiments/` 已汇入现有取证。

---

## 8. 已知待定 / 待补（不做假账）

| 项 | 状态 | 在哪标着 |
|---|---|---|
| 温度 PV（`D2`/`D152`）：实机 AD 未接时读 0；Unity **脚本默认** `mirrorToPlc=false`（写 D400/D401 镜像，不写心跳），但**入库场景序列化为 `mirrorToPlc=1`、`mirrorChamberReg=2`、`mirrorResinReg=152`**，即向 D2/D152 写模拟温度作 PV 并按默认 `mirrorHeartbeat=true` 写 D402（台架配置；真实加热/真实传感器模式下必须关闭或改独立寄存器）；`hmiWriteEnabled=0` | 待真实传感器/带载验证（21:41 版台架验收见 plc/README.md） | `unity/README.md`、`signals/README.md`、`plc/README.md` |
| D8200/D8420/D8434 语义**已据《FX3U-M32M系列产品手册 V1.0》§5.2.2 核对**（RS485 切 Modbus RTU 从站 / 9600,8,N,1 / 站号 1），**实物 PLC 是否接受并执行待实机验证**；Y004 含义、轴3（D303→Y002 纤维料盘）是否接线 | 手册已核、实机未验（Y004/接线仍待核） | `plc/README.md`、`signal_map.csv` |
| REQ-07 与零件归属（螺杆电机 42×50 是否即两轴电机） | 待确认（REQ-06 已按新程序注释落到 路1 铜圈/熔腔、路2 加热棒/树脂预热） | `plm/requirements.csv` status |
| `requirements.csv` 的指标层需求（性能数值） | 未建（现为功能层） | 同上 |
| 34 个零件 `notes` 为空 | 不影响校验 | `yamlkit check` warnings |
| `experiments/` 实机实测（打印件/测温）、`report/` 报告正文 | 待补（`experiments/` 已汇入现有取证；`process/` 已建三张参数表）；`report/` 的 R1 研究报告 v0.3 已于 2026-12-29 形成（外部交付目录；见 `report/README.md`），待用户细改归档（见 `report/README.md`） | 各目录 README |
| HMI 触控屏 | **工程已组态/编译**（TCP 在线模拟 + RS485 两版，v2，2026-12-28 19:40/19:48）；v2 U盘负载已生成；**实物 AMX-MT070IE 已接入并实际写入 M100、D4 等（12-28 晚，探针）**；屏面为 v2 样式（7 开关/5 设定/4 只读/2 指示灯）；接口（TCP 或 RS485 COM3）、屏内版本与对 22:24 现行程序的端到端联调**尚无归档证据**；21:41 的 111 条版 PI 闭环台架验收（模拟 PV）完成 | `hmi/README.md`、`plc/README.md`、`plm/assets.yml` AST-HMI(active) |
| 旧 GitHub 仓 `composite-dt-plm` / 旧本地库备份 | 档案，可留可删（备份在 `D:\Users\stffs\file\备份与留根\PLM-旧库-20261224`） | — |

---

## 9. 文档索引

- `plm/README.md` —— 主数据字段/枚举、yamlkit、plm_index、plm.ps1 变更流程、铁律
- `signals/README.md` —— 信号表 14 列说明、本轮梯形图核实/更正
- `plc/README.md` / `plc/PLC_code.txt` / `hmi/README.md` / `docs/HMI/` —— PLC 事实与指令表、HMI 工程与说明
- `nx-mcd/README.md` —— MCD 导出物与对象统计、重导方法（`tools/nx/nx_mcd_export.py`）
- `mbd/README.md` —— MBD 三件与旧版归档
- `tools/README.md` —— 打印链 + PLM 工具 + 开发辅助；`tools/print-pipeline/README.md` —— 打印链详解
- `docs/README.md` —— 文档目录（按方向 7 类：总体 / MBD / NX-MCD / PLC与HMI / Unity / 逆解与管线 / PLM 方法）
- `report/README.md`、`experiments/README.md`、`process/README.md` —— 提交材料 / 实验（按方向 5 类）/ 工艺参数（3 张表） 的索引与规范

## 10. 协作约定（摘要）

1. 不在 `plm/parts/` 之外手写"零件事实"；派生文件不手改（`plm/generated/` 已忽略）。
2. 顺序：改 → `check` → `change finish`（写 CHG）→ `push`；发版加 `-Tag rel/vX.Y` 并 `git push origin <tag>`。
3. 大文件（模型/贴图/音频）走 LFS（`.gitattributes`），不要 `git add .` 把生成物带进去。
4. 任何"待核/待定"都如实标注在 `verified` / `status` 列或第 8 节，**核对后再改成"已核"**。
