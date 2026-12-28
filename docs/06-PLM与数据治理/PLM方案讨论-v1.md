# PLM 方案讨论 v1（2026-12-24）

> 背景：项目接近完成；PLM 从"git+LFS 起步版"升级为"合格的 PLM"。
> 本文 = 对学员方案的检验/确认/补充 + NX MCD 导出 + 其他资产组织 + 分阶段路线。
> 依据：仓库实测（`D:\Users\stffs\file\CompositeMaterial-Printing-RA-PLM`，下称"仓库"）。

## 0. 实测现状（先对齐事实）

| 项 | 实测 |
|---|---|
| 仓库 | `D:\Users\stffs\file\CompositeMaterial-Printing-RA-PLM`；旧路径 `...\复合材料打印机械臂数据仓库PLM` 已不存在 |
| git | 最新提交 `2451639`（MBD→mbd/、说明→docs/）；`main...origin/main` 同步；工作区 **49 项未提交**（D7 / M12 / ??30） |
| 未跟踪大件 | `cad/nx-parts/` 71 个 `.prt`（19.3 MB，含总装 `0复合材料打印机械臂.prt`）；`cad/sw-parts/` 65 个（74.9 MB）；`tools/print-pipeline/`（32 文件）；`old/old-nx-parts/` 29 个；`tools/plm/`、`tools/dev/`、unity 新脚本/新 fbx、`experiments/stl转src实验产出/`、2 篇新文档 |
| plm/ | 仍只有 4 份 md 清单（EXE-001~003、EXE-100）+ `bom.csv`(3 行) + `data_lineage.md`；上次的 63 份生成器产物**未落库** |
| LFS | 61 个对象 203.3 MB；git 对象库 5.67 MiB |
| 外部 | `D:\Users\stffs\新建文件夹`：`滚轮.SLDPRT`(12/19)、`双螺旋加压送料螺杆改造.SLDPRT`(12/20)、`锥齿轮.SLDPRT`(12/20) —— 疑似**最终 MBD 成品**（无 mbd 后缀）；`D:\Users\stffs\file\PLC\TEXT.gxw` 922 KB；`D:\Users\stffs\file\sw` 989.6 MB 历史源 |
| 分享链接 | `chat.deepseek.com/share/xhuetd0dnexsim1y5h` 只拿到空壳（HTTP 200 仅 "DeepSeek" 字样，SPA 不渲染）→ **未读到内容，不评价** |

## 1. 方案检验

### 对的部分（保留）
1. 一件（或一个装配体）一份 YAML：机器可读、可校验、可派生视图；沿用"一件一文件、少冲突"的原则。
2. 以分支为**变更单元**、以 main 为**发布线**、tag **冻结基线** —— 这是 PLM 的"变更管理 + 基线"的 git 实现。
3. change record（变更记录）与 commit 互为正反面：git log 记"改了啥"，记录记"为什么"。
4. 脚本向导收口：降低"改模型漏改清单"的概率。

### 要改的 4 处
| # | 原方案 | 改为 | 理由 |
|---|---|---|---|
| 1 | 原则上隐藏配置文件、只暴露脚本 | **默认用脚本，YAML 永远可读可 diff**；不隐藏 | 评委/接手人第一眼看的是文本；脚本是便利不是门禁；脚本有 bug 时 YAML 是兜底 |
| 2 | 用户"声明"哪些配置要改 | 脚本**反推**：`git diff --name-only` 里变更的 `.SLDPRT/.SLDASM/.prt` → 反查 YAML 的 `models.*` → 列出必须更新的 YAML，人只填内容 | 靠人声明必然漏；自动反推漏不了 |
| 3 | YAML 里记"版本" | YAML 只放 `rev`（A01→A02，人工）；"哪个发布"由 **tag** 表示（`rel/phase1-2026-12-30`） | 版本号与 git 双写必不同步 |
| 4 | 废弃分支 = "废弃"的发布状态 | 发布 = tag；放弃的分支**删分支 + change_log 一条"废弃（原因）"**；零件/版本的作废用 `status: obsolete` | main 上每个提交是快照，但不都是发布；两者别混 |

### 要补的 3 处
1. **BOM 边放在装配体 YAML 的 `children`（父→子+数量）**，不要在零件里写单一 parent：一个零件常被多个装配/多次使用（实测：`L型连接件` 有 `_1.._5` 多个实例；螺钉、轴承、喷嘴均复用）。
2. **多模型对照字段**：`models: { sw, sw_mbd, nx, nx_instances }`（SW 设计件 / SW MBD 标注成品 / NX 件 / NX 内实例路径）。
3. **资产不止 SW 零件**：NX/MCD、Unity、PLC、print-pipeline、文档报告视频 → 用"资产登记"同一思路覆盖（见 §4）。

## 2. YAML schema v1（建议）

```yaml
# plm/parts/EXE-001.yml （file name = id）
id: EXE-001
name: 碳纤维张紧滚轮
type: part                 # part | assembly
category: 执行端          # 执行端 | 标准件 | 外购件 | 子装配
rev: A02                   # 人工版次
status: released           # draft | in_review | released | obsolete
owner: 罗雨田
project: AMX-DT
drawing_no: ""             # 图号（可空）
material: 7075-T6
process: CNC               # CNC | 3D打印 | 外购 …
mass_g: 12.5               # 可空
models:
  sw: cad/sw-parts/滚轮.SLDPRT
  sw_mbd: mbd/滚轮mbd.SLDPRT      # MBD 标注成品（关键件才有）
  nx: cad/nx-parts/滚轮_sldprt.prt
  nx_instances: []                # 可选：NX 装配里的实例路径
tags: [执行端, 喷头, 运动件]      # 关节/子系统标签
print_params: {}                 # 3D 打印件才填：layer_h, wall, infill…
refs:
  experiments: []
  reports: []
  docs: []
updated: 2026-12-24
notes: 为什么这一版（评审会问）
```

装配体 YAML（BOM 的源）：

```yaml
# plm/parts/ASM-001.yml
id: ASM-001
name: 0喷头加机械臂总成
type: assembly
rev: A01
status: draft
owner: 罗雨田
models: { sw: cad/sw-parts/0喷头加机械臂总成.SLDASM, nx: cad/nx-parts/0复合材料打印机械臂.prt }
children:
  - { id: EXE-001, qty: 2 }
  - { id: EXE-002, qty: 1 }
  - { id: ASM-002, qty: 1 }
  - { id: STD-001, qty: 4 }
```

派生（**永不手写**，脚本生成）：`plm/generated/partmaster.csv`（一行一零件）、`plm/generated/bom.csv`（展开所有装配体 children）、`plm/plm_index.sqlite`、看板 HTML。

## 3. NX MCD 怎么导出成 PLM 可读文档

**事实**：MCD 的刚体/碰撞体/运动副/传感器/信号/序列是 `.prt` 内部的 NX 特征，没有独立配置文件。唯一真值 = 该 `.prt`（`cad/nx-parts/0复合材料打印机械臂.prt`，71 个 .prt 里的总装）。

**三条路（推荐 1 先试、3 保底、2 补充）**：

| 路 | 做法 | 依赖/风险 | 产出 |
|---|---|---|---|
| ① NX Open journal 自动导出 | 在 NX 里录一段 journal（Python/C#），遍历 `NXOpen.Mechatronics` 命名空间对象（RigidBody/CollisionBody/Joint/Signal/Sequence…），导出 CSV | 需装 NX 的机器 + 许可证（郑俊灏）；**类名/属性随 NX 版本变，先用 20 行探针验证** | `nx-mcd/exports/mcd_objects.csv`、`signals.csv` |
| ② MCD 界面导出 | Signal 表导出、仿真动画/曲线导出 | 手工、易过时 | `nx-mcd/exports/*.csv|mp4` |
| ③ 人工登记表（保底） | `nx-mcd/mcd_objects.csv` + `nx-mcd/signals.csv` 固定字段：对象名/类型/所属组件/参数（轴、限位、速度）/信号名/方向/初始值/映射 PLC 地址/映射 Unity 变量 | 人写，会过时；但零依赖、评审可读 | 同左 |

**验收**：不看 NX，打开 `nx-mcd/` 能说出"几个刚体、几个运动副、几个信号、信号怎么连到 PLC 与 Unity"。
**打通**：`signals.csv` 就是 `data_lineage.md` 里 ③MCD 变量 / ⑤PLC 信号 两列的权威来源。

## 4. 其他资产怎么进 PLM

| 资产 | 载体 | 放哪 | 怎么登记 |
|---|---|---|---|
| SW 零件/装配体 | `.SLDPRT/.SLDASM`（LFS） | `cad/sw-parts/`（已就位，入库） | 每件一份 `plm/parts/<id>.yml` |
| **SW MBD 最终成品** | 三件无 mbd 后缀、12/19–12/20 | 进 `mbd/`，**取代**旧 `mbd/*mbd.SLDPRT`（旧版留历史） | EXE-001~003 的 `models.sw_mbd` 指向它；`docs/*mbd.md` 三句并入 YAML/说明 |
| NX 零件 | `cad/nx-parts/*.prt` | 原地（入库，LFS） | `models.nx`；命名 `*_sldprt.prt`/`*_sldasm.prt` 为 SW 转换件 |
| NX MCD | `0复合材料打印机械臂.prt` 内的 MCD 特征 | `nx-mcd/` 放导出物（见 §3） | `nx-mcd/mcd_objects.csv`、`signals.csv` |
| Unity | `unity/`（Assets/Scripts/Scenes/ProjectSettings/Packages；Library 已忽略） | 已入库 | 一张 `plm/assets.yml`：name/path/owner/status/笔记（27 个 .cs、主场景名称等） |
| PLC | `D:\Users\stffs\file\PLC\TEXT.gxw` 922 KB | `plc/TEXT.gxw`（LFS）+ 导出文本 `plc/TEXT_export.txt`（可 diff）+ `plc/io_map.csv` | `plm/assets.yml` 登记；IO 表与 signals.csv 对齐 |
| print-pipeline | `tools/print-pipeline/`（32 文件） | 原地（入库） | `plm/assets.yml` 登记；其产物（配置、轨迹 CSV）放 `process/` |
| 实验/报告/视频 | `experiments/`、`report/`、`docs/` | 已入库 | `refs.experiments/reports/docs`；最终交付 tag |
| DSH 会话文件夹里的东西 | 草稿/过程 | **只搬"产出物"进仓库**，不搬会话记录；文档里注明来源会话 | 仓库=交付物，会话=草稿 |

## 5. 脚本/工作流设计

- `tools/plm/plm_index.mjs`（升级为读 YAML → SQLite + `plm/generated/*.csv` + 校验：id 唯一、models 路径存在、children 引用的 id 存在、无循环）
- `tools/plm/plm.ps1` 子命令：
  - `status` / `bom` / `show <id>` / `check`
  - `change start -name fix/EXE-001-xxx`：建分支
  - `change check`：`git diff --name-only` 找变更模型 → 反查 YAML → 列"必须更新的文件"
  - `change edit`：逐份打开 YAML（编辑器）并校验必填
  - `change finish -tag rel/...`：写 `plm/changes/CHG-YYYYMMDD-NN.md`（改了啥/为什么/影响零件/commit）、commit（记录=提交信息）、回 main `--no-ff` 合并、打 tag、打印摘要
- 规则：main 只接受 `change finish` 的合并；分支名 `type/id-短语`；tag 仅 `rel/` 前缀；`plm/generated/` 不入库（或入库但标 generated）
- 看板：`plm_index` 额外输出 `plm/generated/kanban.html`（纯静态、无外网依赖），供评审双击打开。

## 6. 分阶段路线

| 阶段 | 内容 | 验收 |
|---|---|---|
| P0 清场 | 49 项未提交先入库（cad 71+65、tools、old、unity 新增、docs、experiments…）；决定 `old/` 去留；把 3 个最终 MBD 放进 `mbd/` | `git status` 干净；`git lfs ls-files` 含全部模型 |
| P1 schema + 迁移 | YAML schema v1 定稿；EXE-001~003 改 YAML；生成 60+ 份骨架；旧 md 清单迁 YAML | `plm/parts/*.yml` 全覆盖；`check` 通过 |
| P2 索引 | `plm_index.mjs` v3（读 YAML）+ `partmaster.csv`/`bom.csv` 派生 + 看板 | `SELECT` 出 64 件、BOM 树 |
| P3 变更流程 | `plm.ps1` 的 start/check/edit/finish + 用一次真实小改动 pilot | 一次完整变更：分支→记录→合并→tag，change_log 有行 |
| P4 其他资产 | NX/MCD 导出（先探针）、PLC 入库+IO 表、Unity/print-pipeline 登记、requirements.csv、data_lineage 补 MCD/PLC 列 | 评审能照 README 讲完整链 |
| P5 收尾 | 根 README 重写（交接文档）、tag `rel/phase1-2026-12-30`、四张图数据、演示脚本 | 新人/评审按 README 操作成功 |

## 7. 要你回答的问题（先讨论再动手）

1. 三份"无 mbd 后缀"的最终 MBD 成品是否**取代** `mbd/` 里的旧版？命名规则（建议 `EXE-001_滚轮_revA02.SLDPRT` 或保留原名）？
2. `old/old-nx-parts/`（29 个旧件）进库还是删？`cad/nx-parts` 里 71 个是否全部入库（含总装）？
3. YAML 字段用**英文键**？（建议；值可用中文）`plm/parts/` 下 `.yml` 与旧 `.md` 并存还是全迁？
4. MCD 导出：郑的 NX 机器能跑 journal 吗？先试 ① 还是直接 ③ 人工表？
5. `plc/TEXT.gxw` 是否复制进仓库（LFS）？IO 表谁给？
6. 分享链接内容（我未读到）里你觉得值得采纳的点，贴我 3–5 条。
