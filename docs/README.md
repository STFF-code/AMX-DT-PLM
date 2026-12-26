# docs · 文档目录

> 这里放"说明性/方法性"文档。**零件事实只在 `plm/parts/*.yml`，信号只在 `signals/signal_map.csv`**——文档里不重复抄表，只指路。

## 一、MBD 说明（三件关键件，各一句话）

| 文档 | 对应零件 | MBD 成品 |
|---|---|---|
| [`滚轮mbd.md`](滚轮mbd.md) | `EXE-001`（`plm/parts/EXE-001.yml`） | `mbd/EXE-001_滚轮.SLDPRT` |
| [`双螺旋加压送料螺杆改造mbd.md`](双螺旋加压送料螺杆改造mbd.md) | `EXE-002`（`plm/parts/EXE-002.yml`） | `mbd/EXE-002_双螺旋加压送料螺杆改造.SLDPRT` |
| [`锥齿轮mbd.md`](锥齿轮mbd.md) | `EXE-003`（`plm/parts/EXE-003.yml`） | `mbd/EXE-003_锥齿轮.SLDPRT` |

> 旧版 MBD（v1）与旧清单在 `old/mbd-v1/`、`old/plm-md-v1/`；MBD 文件总述见 `mbd/README.md`。

## 二、stl转src 系列（打印链方法文档，5 篇）

| 文档 | 内容 |
|---|---|
| [`stl转src相关文档/模型切片到轨迹.md`](stl转src相关文档/模型切片到轨迹.md) | 切片/摆放/朝向/填充的决策方法 |
| [`stl转src相关文档/机器人轨迹逆解流水线.md`](stl转src相关文档/机器人轨迹逆解流水线.md) | 逆运动学段：轨迹 → 关节角 |
| [`stl转src相关文档/extrude列与断段可视化.md`](stl转src相关文档/extrude列与断段可视化.md) | extrude 列与 Unity 断段可视化 |
| [`stl转src相关文档/支撑算法_报告.md`](stl转src相关文档/支撑算法_报告.md) | 树支撑选型调研 |
| [`stl转src相关文档/填充策略_报告.md`](stl转src相关文档/填充策略_报告.md) | 填充策略 |

## 三、其他文档去哪找

| 主题 | 位置 |
|---|---|
| 主数据模型/字段/变更流程 | `plm/README.md` |
| PLC 程序（梯形图整理、HMI 预留） | `plc/README.md`、`plc/program_notes.md`、`plc/hmi/README.md` |
| MCD 导出物与对象统计 | `nx-mcd/README.md` |
| 信号总表（三方） | `signals/README.md` |
| 打印链用法 | `tools/print-pipeline/README.md`、`tools/README.md` |
| 数据血缘（参数一生） | `plm/data_lineage.md` |
| 报告 / 实验 / 工艺参数 | `report/README.md`、`experiments/README.md`、`process/README.md` |

## 四、待补

- 本目录目前没有"说明书/会议记录/图纸"正式文档；后续放这里（命名：`<主题>.md` 或 `<主题>/`）。
