# docs · 文档目录（按方向分类）

> 这里放“说明性 / 方法性 / 报告性”文档。**零件事实只在 `plm/parts/*.yml`，信号只在 `signals/signal_map.csv`**——文档不重复抄表，只指路。
> 整理：2026-12-28（从各会话 `输出/` 汇入；原文未改，只做分类归档）。实验截图 / 实测数据在 `experiments/`，工艺参数在 `process/`。

## 目录

| 目录 | 方向 | 内容 |
|---|---|---|
| `00-总体/` | 选题与总体设计 | `机创数字孪生挑战赛-第一阶段咨询报告-v0.4.md`（12 条结论 + Q1–Q5 + 路线图）、`第一阶段交付物结构-报告目录与视频分镜-v0.1.md` |
| `01-MBD标注/` | MBD 标注（EXE-001/002/003） | 滚轮：`滚轮MBD检查与整改报告.md`；锥齿轮：`锥齿轮MBD标注审查报告.md`；双螺旋螺杆：`双螺旋螺杆MBD标注流程报告.md`、`双螺旋螺杆MBD执行手册-v2.md`、`双螺旋螺杆_技术要求_可粘贴.txt`；三件总审：`MBD标注审核报告.md`、`MBD整改执行指导_用户执行版.md`、`审核发现清单.csv`；三份一句话说明：`滚轮mbd.md`、`锥齿轮mbd.md`、`双螺旋加压送料螺杆改造mbd.md`；文档状态索引：`README.md`、`现行入库件复核状态-20261229.md` |
| `02-NX-MCD/` | NX 机电概念设计（MCD）与 HIL | `MCD-全量体检报告.md`（2026-12-27 对 .prt 的离线体检）、`v3重构说明-真实HMI-PLC逻辑.md`（MCD 只读镜像真实 PLC 状态）、`v3.1-臂演示自动启动.md`、`v2-平滑插值入出补丁说明.md`、`碰撞体与路径监测-排查与设计.md`、`碰撞体无法建立_根因与修复报告.md`、`暂不管登记-20261228.md` |
| `03-PLC与HMI/` | PLC 程序、HMI、供电 | `打印喷头PLC程序校对报告.md`、`打印喷头PLC_解码指令表.md`、`PLC供电采购清单.md`、`数字孪生PLC教学案例-汇报稿.md`。HMI 工程在仓库根 `hmi/`；HMI 说明文档已迁至 `docs/HMI/`（`HMI界面注释说明.md`、`HMI软件理解报告.md`、`HMI实现方案与纯PC实验指南.md`、`附录-Macro内建函数速查.md`；其中两篇旧指南已加 v1 历史版本横幅，现行控件以 `hmi/README.md` 为准） |
| `04-Unity数字孪生/` | Unity 执行端 | `Unity线条锯齿诊断报告.md`、`Unity脚本整理与操作指南.md`（重构后的脚本清单与旧件清理步骤）、`Unity读回显示与写冲突排查.md`（v8 只读默认 + 读回显示） |
| `05-逆运动学与打印管线/` | 逆解 / 切片 / 轨迹 | `模型切片到轨迹.md`、`机器人轨迹逆解流水线.md`、`extrude列与断段可视化.md`、`支撑算法_报告.md`、`填充策略_报告.md`、`逆解管线-交付说明.md`、`打印流水线UI修改说明.md` |
| `HMI/` | HMI 工程与说明（2026-12-28 自 `hmi/` 迁入；工程本体仍在 `hmi/`） | `HMI界面注释说明.md`、`HMI软件理解报告.md`、`HMI实现方案与纯PC实验指南.md`、`附录-Macro内建函数速查.md` | `PLM-通俗说明与starter-v0.2.md`、`PLM方案讨论-v1.md`、`PLM实施方案-v2与阶段路径.md`、`盘点与整理方案.md` |

## 其他文档去哪找

| 主题 | 位置 |
|---|---|
| 主数据模型 / 字段 / 变更流程 / 发布基线 | `plm/README.md`、根 `README.md` |
| 信号总表（PLC ↔ MCD ↔ Unity） | `signals/signal_map.csv`、`signals/README.md` |
| PLC 程序与指令表 | `plc/README.md`（摘要/新旧差异/待核）、`plc/PLC_code.txt`（130 条 / 459 步，2026-12-28 22:24 版）；HMI 工程：`hmi/README.md`；HMI 说明文档：`docs/HMI/` |
| MCD 导出物与对象统计 | `nx-mcd/README.md`、`nx-mcd/exports/` |
| MCD 运行时脚本（Runtime Behavior C#） | `nx-mcd/NxTrajectoryBehavior.cs`（= `.prt` 内嵌源码的入库副本）、`nx-mcd/exports/runtime_behavior_source.cs.txt` |
| 打印链用法 | `tools/print-pipeline/README.md`、`tools/README.md` |
| 数据血缘（参数一生） | `plm/data_lineage.md` |
| 报告 / 实验 / 工艺参数 | `report/README.md`、`experiments/README.md`、`process/README.md` |
| MBD 入库工作件（draft，待签核） | `mbd/`（`mbd/README.md`）；文档状态索引 `docs/01-MBD标注/README.md`、`现行入库件复核状态-20261229.md` |

## 历史

- `old/` 归档目录（旧版 MBD v1、旧 NX STEP 件、旧 md 清单）已于 2026-12-28 移除；旧版本可在 git 历史（`rel/v1.0` 及之前）中取回。

## 说明

- 本目录文档为各会话产出原文（除少数历史文档已加版本横幅/校订注记外未改内容）；部分历史文档里的旧仓库路径/旧软件版本/旧寄存器口径（如 M600~M603、D7100~D7105、PlcPrintBridge）属当时事实，以本仓库现行 README 与 signals/signal_map.csv 为准。
