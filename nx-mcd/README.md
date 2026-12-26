# nx-mcd · NX 机电一体化（MCD）导出物

> 真值在 NX 总装 `cad/nx-parts/0复合材料打印机械臂.prt`（= `plm/parts/ASM-001.yml` 的 `models.nx`）内部；本目录是它导出的**只读快照**，供不装 NX 的人/评审查阅。
> 重新导出：NX 打开该总装 → 切到 机电概念设计 → 工具 → Journal → 播放 → Python → 选 `tools/nx/nx_mcd_export.py`。

## exports/（2026-12-24 导出）

| 文件 | 内容 |
|---|---|
| `mcd_objects.csv` | 全部 MCD 对象：`collection,type,name,external_signal_name,display_name` |
| `mcd_objects.txt` | 同上 + 各集合属性清单（人读） |
| `signals.csv` | `ExportSignalsToCsv` 导出的 6 个信号 + 映射：Name,Source,Target,External,Server Name |

## 对象统计（实测）

| 集合 | 数量 | 内容 |
|---|---|---|
| RigidBodies | 16 | `RB(0)`~`RB(6)` + 电机驱动机构装配、执行端、主动轴齿轮BevelGear1、从动轴齿轮BevelGear2、双螺旋螺杆、送料齿轮Gear3、送料齿轮副Gear4、送料齿轮1Gear2、送料齿轮2Gear1 |
| HingeJoints | 12 | Link1~Link6（机械臂 6 轴）+ 6 个齿轮铰链副 |
| FixedJoints | 4 | Link0、电机驱动机构固定、执行端固定、双螺旋螺杆连接 |
| SpeedControls | 2 | `SPD_DRIVE`、`SPD_FEED` |
| PositionControls | 6 | `POS_J1`~`POS_J6` |
| Gears | 4 | 熔腔齿轮组、Gear(1)~Gear(3) |
| Signals | 6 | btn_feed / btn_motion / btn_stop / btn_reset / plc_hz_drive / plc_hz_feed |
| SignalMappingConnections | 6 | 均挂 `ModbusTCP_0`（线圈通道：btn_*；保持寄存器通道：plc_hz_*） |
| CollisionBodies | 1 | Floor |
| ExternalSignalConfigurations | 1 | — |
| RuntimeBehaviors | 1 | RuntimeCode(1) |
| SymbolTables | 1 | SymbolTable(1) |

> ⚠️ 探针里 `[Measures] 57` 是上面对象的重复列举，**不要另算一类**。
> 信号↔PLC 软元件/Unity 字段的完整对照见 `signals/signal_map.csv`（MCD 侧地址为推定，待 NX 配置核对）。
