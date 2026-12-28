# nx-mcd · NX 机电概念设计（MCD）导出物与运行时脚本

> 真值在 NX 总装 `cad/nx-parts/0复合材料打印机械臂.prt`（= `plm/parts/ASM-001.yml` 的 `models.nx`）内部；本目录是它的**只读快照 + 运行时源码副本**，供不装 NX 的人/评审查阅。
> 重新导出：NX 打开该总装 → 切到 机电概念设计 → 工具 → Journal → 播放 → Python → 选 `tools/nx/nx_mcd_export.py`（v3，写 `nx-mcd/exports/` 的 7 个文件）。

## exports/（2026-12-28 07:44:53 重导，导出脚本 v3）

| 文件 | 内容 |
|---|---|
| `manifest.json` | 导出契约与自检：part/script 的 sha256、counts、contract（必需信号/位置控制/速度控制是否齐、废弃信号是否存在）、runtime_source 提取结果、errors/warnings（本次全空） |
| `mcd_objects.csv` / `.txt` | 全部 MCD 对象：`collection,type,name,external_signal_name,display_name`（txt 另含属性清单） |
| `mcd_properties.json` | 对象属性快照（齿轮/铰链/速度/位置控制等参数，362 行） |
| `signals.csv` | `ExportSignalsToCsv` 导出的 **10 条信号映射**（Name, Source, Target, External, Server Name） |
| `runtime_behavior_source.cs.txt` | 从 `.prt` 字节里提取的内嵌 Runtime Behavior C# 源码（23156 字符，含 `TwinAutoStart`/`PlcMode=true`/`UseSpoolAxis`） |

## 对象统计（2026-12-28，均来自本次 manifest.counts）

| 集合 | 数量 | 内容 |
|---|---|---|
| RigidBodies | **17** | 7 个未命名 `RB(0)..RB(6)` + 电机驱动机构装配、执行端、主动轴齿轮BevelGear1、从动轴齿轮BevelGear2、双螺旋螺杆、送料齿轮Gear3、送料齿轮副Gear4、送料齿轮1Gear2、送料齿轮2Gear1、纤维料盘 等 |
| CollisionBodies | **9** | `CB(0)..CB(6)`、`CB(8)`、`Floor`（2026-12-28 碰撞体修复后新增 8 个代理碰撞体） |
| HingeJoints | **13** | Link1~Link6（机械臂 6 轴）+ 6 个齿轮铰链副 + 料盘铰链 |
| FixedJoints | 4 | Link0、电机驱动机构固定、执行端固定、双螺旋螺杆连接 |
| SpeedControls | **3** | `SPD_DRIVE`（轴1 搅拌）、`SPD_FEED`（轴2 送料）、**`SPD_SPOOL`**（轴3 料盘） |
| PositionControls | 6 | `POS_J1`~`POS_J6`（机械臂六轴） |
| Gears | 4 | 熔腔齿轮组、Gear(1)~Gear(3)（齿轮耦合） |
| Signals | **13** | 只读 PLC 镜像 10 个：`plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22`（线圈）+ `plc_hz_drive / plc_hz_feed / plc_hz_spool`（保持寄存器 D301/D302/D303）；MCD 本地 3 个：`btn_motion / btn_stop / btn_reset` |
| SignalMappingConnections | **10** | 全部挂 `ModbusTCP_0`（IP 192.168.1.18；线圈通道起始 10 长度 13；保持寄存器通道起始 301） |
| ExternalSignalConfigurations | 1 | —（容器对象，无 Name，正常） |
| RuntimeBehaviors | 1 | `RuntimeCode(1)`（源码见 `NxTrajectoryBehavior.cs` / `exports/runtime_behavior_source.cs.txt`） |
| SymbolTables | 1 | SymbolTable(1) |
| 位置/速度/距离/碰撞传感器，角/线性限位 | **0** | 未建（第一阶段非硬性；碰撞靠 CollisionBody 自带 `HighlightOnCollision` + `PauseOnceCollide`） |

> ⚠️ `Measures` 79 是上面对象的重复列举（对象总数，含重复），**不要另算一类**。

## 运行时脚本 `NxTrajectoryBehavior.cs`（v3.1，纯 ASCII）

- **`PlcMode = true`**：MCD 只读镜像真实 PLC 状态（HMI→PLC→MCD），**不写 PLC 任何位**：
  - 机械臂：本地演示（`TwinAutoStart=true`，Play 即自动 2.5 s 缓入 → 按 `PlayRate=10` 播 `nx_traj.csv` → 2.5 s 缓回）；`btn_stop` 或 PLC `M16=1` 暂停，`btn_reset` 回 home。
  - 齿轮：`BevelGear1/2 = (M10 ∨ M22) ∧ ¬M18`，速度 `D301×0.225°/s`；`Gear1..4 = ((M12 ∨ M22) ∨ M19) ∧ ¬M18`，速度 `D302×0.225°/s`；料盘 `= M14`，速度 `D303×0.225°/s`（`UseSpoolAxis=true`；若模型无料盘轴则设 false）。
  - 轨迹文件 `CsvPath = D:\Users\stffs\file\AMX-DT-PLM\tools\print-pipeline\output\nx_traj\nx_traj.csv`（ASCII 文件名；每次 `run.ps1` 选 nx_csv 覆盖生成，**`t_s,q1..q6`，度**；NXOpen 写入用弧度，脚本已 ×π/180）。
  - 诊断：`C:\Users\stffs\nx_hil\diag*.txt`。
- 版本沿革与未决项：`docs/02-NX-MCD/`（v3 重构说明、v3.1、暂不管登记）。
- 仓库本文件与 `exports/runtime_behavior_source.cs.txt` 同代（差文件头注释块）；以 `.prt` 内嵌为准。

## 信号 ↔ PLC ↔ Unity 对照

见 `signals/signal_map.csv`（唯一权威）：MCD 列 `plc_m10…plc_m22 / plc_hz_drive / plc_hz_feed / plc_hz_spool / btn_*`。**MCD 侧地址已随 2026-12-28 导出核对（信号表 + manifest contract）**。