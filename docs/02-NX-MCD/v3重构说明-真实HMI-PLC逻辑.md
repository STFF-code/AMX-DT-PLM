# MCD v3 重构说明 · PlcMode=true 改为「真实 HMI→PLC→MCD」只读镜像（2026-12-28）

> 依据：你给的 4 份材料 + 我读过的仓库现状
> - `会话\PTC模式-20261228-HMI软件理解\输出\HMI实现方案与纯PC实验指南.md`（§2 对象/地址表、§5 实测对账）
> - `会话\PTC模式-20261228-打印喷头PLC校对\输出\打印喷头PLC程序校对报告.md`（F06 步329–408 能流关系，最关键的硬事实）
> - `unity\Assets\Script\PlcLink\PlcHmiBridge.cs`（v7 只读桥：读 M10/M12/M14/M16/M18/M19/M22）
> - `unity\Assets\Script\PlcLink\PlcBevelDriver.cs`（v7 齿轮换算/公式）、`PlcMotorPanel.cs`（HMI 写真实 M/D）、`PlcThermalSim.cs`
> - 当前 `nx-mcd\NxTrajectoryBehavior.cs`（470 行 = 我的 v2 精简合并版，`.prt` 内嵌同源）与 `.prt`（12-28 03:13 版，335,512 B）
> 产出：本目录 `NxTrajectoryBehavior_v3.cs`（525 行，纯 ASCII，**csc 对 NXOpen.Utilities.dll 编译 exit 0**，6 条 CS0162 警告来自 PlcMode 常量导致的不可达分支；**未在 NX 内运行**）＋ `nx_mcd_export.py`（v3 导出脚本，见 §7）＋ 更新后的 `audit-20261227\暂不管登记-20261228.md`

---

## 0. 一句话：这次改了什么

**旧设计（作废）**：MCD 的 6 个信号 = 4 个虚拟按钮（M600–M603 信箱）+ 2 个频率，脚本自己 toggle、自己算暂停。
**真实结构（现在）**：**HMI/PlcMotorPanel 直接写真实 PLC 的输入位与寄存器 → PLC 梯形图做逻辑 → 产出 M10/M12/…/M18 等状态 → MCD 作为 Modbus TCP 客户端只读这些真实状态并镜像动作。**
⇒ **MCD 变成一个只读显示端**（和 Unity 的 `PlcHmiBridge + PlcBevelDriver` 同构）；**MCD 不再写 PLC 任何位**；M600–M603、`btn_feed` 全部退出历史。旧的"写入方/方向打架"（P0-3）与"PLC 不参与"（P0-4）在设计上被消掉。

六轴机械臂：**真实 PLC 不控制六轴**（Unity v7 也明确写"机械臂演示（非 PLC）"）→ MCD 里把 `btn_motion / btn_stop / btn_reset` 改成**本地演示按钮**（不映射 Modbus，在 Runtime Inspector 里点），逻辑完全照 `PlcHmiBridge`：`wantRun = twinMotionOn && !twinPaused && !pausedByPlc(raw M16)`。齿轮则严格按 PLC 实际输出逻辑。

---

## 1. 真实逻辑（从报告/Unity 读到的硬事实，代码就按这个写）

### 1.1 HMI 写什么（来源：HMI 指南 §2.2）
- 线圈（HMI→PLC，电平保持）：**M100** 总控/PID使能；**M10** 搅拌/BevelGear1；**M12** 送料/Gear1；**M14** 纤维料盘；**M19** 快速进丝；**M16** 暂停；**M22** 双电机；**M11/M13/M15** 方向/使能/辅助。
- 保持寄存器（HMI→PLC）：**D301** 搅拌 Hz、**D302** 送料 Hz、**D303** 料盘 Hz、**D4** 铜圈/熔腔目标温度、**D154** 加热棒/预热目标温度。
- 读回：D2/D152 PV、D100/D250 MV 等（只显示）。

### 1.2 PLC 程序实际输出逻辑（来源：PLC校对报告 F06，步329–408；以 `.gxw` 当前内容为准）
| 输出/中间量 | 能流表达式（`!`=取反） |
|---|---|
| M21 | `M21 = M22` |
| M17 | `M17 = M16` |
| M18 | `M18 = M17 AND (T11 当前值 > 20)`；T11 自复位 K150 → M17 持续时 **周期门控**（约前2.1 s OFF / 约13 s ON，周期约15 s） |
| Y001 脉冲（PLSY D301） | `(M10 OR M21) AND NOT M18` → **搅拌/BevelGear1** |
| Y003 脉冲（PLSY D302） | `(((M12 OR M21) AND NOT T1) OR M19) AND NOT M18` → **送料/Gear1**；T1 每 0.5 s 自复位（M12/M21 支路被短暂打断）；**M19 绕过 T1、仍受 M18** |
| Y002 脉冲（PLSY D303） | `M14`（**不受 M18/M17/T1 门控**）→ **纤维料盘** |
| Y005 / Y006 / Y004 | `M11 OR M17` / `M13 OR M17` / `M15`（方向/使能/辅助；Unity 不用于转向） |

### 1.3 Unity v7 的显示口径（MCD 照抄）
`PlcHmiBridge.cs`：`bevelRunning = (M10 || M22) && !M18`；`gearRunning = ((M12 || M22) || M19) && !M18`；`spoolRunning = M14`；`pausedByPlc = M16`；臂演示 `wantRun = twinMotionOn && !twinPaused && !pausedByPlc`。
`PlcBevelDriver.cs`：速度 = `Hz × 360/1600 = Hz × 0.225 °/s`，上限 `maxDegPerSecond=900`；**忽略 T1（0.5 s 断，视觉可忽略）**；`M11/M13/M15` 不参与。
> MCD 的 `SpeedControl.Speed` 单位此前验证为 rad/s（脚本里 ×Deg2Rad）；v3 沿用。

---

## 2. 新 MCD 信号集（v3 契约）

### 2.1 PLC 状态输入（Modbus TCP，**全部 MCD 读 / Input**）
| MCD 信号名 | 类型 | Modbus 地址（0 基） | 来源软元件 | 含义 |
|---|---|---|---|---|
| `plc_m10` | Bool | Coil 10 | M10 | 搅拌/BevelGear1 命令 |
| `plc_m12` | Bool | Coil 12 | M12 | 送料/Gear1 命令 |
| `plc_m14` | Bool | Coil 14 | M14 | 纤维料盘命令 |
| `plc_m16` | Bool | Coil 16 | M16 | 暂停（用于**机械臂演示**门控；也写进 diag） |
| `plc_m18` | Bool | Coil 18 | M18 | **PLC 派生**的门控（M16→M17→T11）；只门控 Y001/Y003，**MCD 直接读，不自己计时** |
| `plc_m19` | Bool | Coil 19 | M19 | 快速进丝（Gear1 的 OR 支路） |
| `plc_m22` | Bool | Coil 22 | M22 | 双电机（M21=M22） |
| `plc_hz_drive`（沿用旧名） | Int/Word | Holding 301 | D301 | 搅拌频率 Hz |
| `plc_hz_feed`（沿用旧名） | Int/Word | Holding 302 | D302 | 送料频率 Hz |
| `plc_hz_spool`（**可选**） | Int/Word | Holding 303 | D303 | 料盘频率 Hz — 仅当启用 `UseSpoolAxis` |

> 不读：M11/M13/M15（Unity 也不参与转向）；M100（无机械显示）；D4/D154/D2/D152/D100/D250（MCD 无热工显示，见 §6 未解决）。  
> 旧 `btn_feed`：**废弃**（代码不再 Connect；可从 NX 删除或留作未映射，导出脚本 contract 会把它列在 `obsolete_signals_present` 提醒清理）。

### 2.2 本地演示按钮（**不映射 Modbus**，在 Runtime Inspector 手点；名字沿用旧的）
| 信号 | 类型 | 作用（= Unity `PlcHmiBridge`） |
|---|---|---|
| `btn_motion` | Bool（电平） | 机械臂演示 开始/运行 开关（`twinMotionOn`） |
| `btn_stop` | Bool（电平） | 机械臂演示 暂停 开关（`twinPaused`） |
| `btn_reset` | Bool（上升沿） | 机械臂演示复位：回 home、停、`btn_motion/btn_stop` 置 false（= `TwinReset()`）；**不动齿轮**（齿轮仍听 PLC） |

> 现有旧 `btn_motion/btn_stop/btn_reset` 可以继续用，但**必须删掉它们的 Modbus 映射**（原映射到线圈 601/602/603）。`btn_feed` 的映射也删。  
> 注意：六轴臂只有 `btn_motion=1` 且在 Runtime Inspector 里点了、并且 `btn_stop=0`、`M16=0` 才会走；默认 Play 后臂停在 home（与 Unity `forceIdleOnStart=true` 一致）。想演示臂 → 到 Runtime Inspector 把 `btn_motion` 改 true。若想一 Play 自动演示，可在属性里把 `btn_motion` 初值设 true（或告诉我加个 `TwinAutoStart` 常量）。

---

## 3. NX 里要做的修改（按顺序；先备份 .prt，并先点 Stop 退出仿真态）

> ⚠️ 先备份：`0复合材料打印机械臂.prt` 另存一份；所有改动保存后走仓库的 `plm.ps1 change`（按你们规矩）。
> ⚠️ 以下只读镜像：MCD 不会写 PLC。HMI 仍然可能在写真实 PLC —— 做写入类验证前请确认机械/加热安全，最好先只读观察。

### 步骤 A：External Signal Configuration（信号配置）
打开方式见上一轮回答：MCD 应用 → 命令查找器搜 **外部信号配置 / External Signal Configuration**（或 Home 功能区同名按钮）。
1. **线圈通道**（原来 start=600、4 tags）：
   - 起始地址 **600 → 10**；长度 → **13**（覆盖地址 10..22，共 13 位）；
   - 删掉原 4 个 tag：`btn_feed`、`btn_motion`、`btn_stop`、`btn_reset`；
   - 新建 7 个 Bool tag（若界面地址是绝对值就填 M 号；若显示相对偏移就填括号里的）：  
     | tag 名 | 绝对 M | 相对通道起始(10)的位偏移 |
     |---|---|---|
     | `plc_m10` | 10 | 0 |
     | `plc_m12` | 12 | 2 |
     | `plc_m14` | 14 | 4 |
     | `plc_m16` | 16 | 6 |
     | `plc_m18` | 18 | 8 |
     | `plc_m19` | 19 | 9 |
     | `plc_m22` | 22 | 12 |
   - 通道方向保持**读**（Read Coils / 0x 区）；IP/端口/endian 保持原样（192.168.1.18、502、原来工作过的 endian）。
2. **保持寄存器通道**（start=301）：
   - 保留 `plc_hz_drive`（D301，偏移 0）与 `plc_hz_feed`（D302，偏移 2——照旧写法）；
   - 仅当启用 `UseSpoolAxis` 时：长度加 1，新增 `plc_hz_spool` 指向 D303（偏移按同规律应是 4；即第三个 Word）。
3. 确认所有 `plc_*` tag 的类型：`plc_m*`=Bool；`plc_hz_*`=Word（仍是 MCD 读）。

### 步骤 B：MCD 全局信号（Physics 导航器 → Signals）
- 新建 7 个 Bool：`plc_m10` `plc_m12` `plc_m14` `plc_m16` `plc_m18` `plc_m19` `plc_m22`。
- 保留 `plc_hz_drive`、`plc_hz_feed`（原来就是 Int）。
- 保留 `btn_motion`、`btn_stop`、`btn_reset`（仅名字，供本地演示）；删掉/忽略 `btn_feed`。
- 可选：`plc_hz_spool`（若 `UseSpoolAxis=true`）。

### 步骤 C：Signal Mapping（信号映射）
- 新增 9 条映射：`plc_m10↔线圈通道.plc_m10` … `plc_m22↔线圈通道.plc_m22`；`plc_hz_drive↔保持寄存器通道.plc_hz_drive`、`plc_hz_feed↔…plc_hz_feed`（后两条原来就有，可保留）。
- **删除**原 4 条 `Global_btn_feed_* / Global_btn_motion_* / Global_btn_stop_* / Global_btn_reset_*` 映射（btn_* 不再接 Modbus）。
- 建议命名（导出时便于看）：保持原样 `Global_<信号>_<tag>`（NX 自动起名即可）。

### 步骤 D：粘贴 RuntimeBehavior v3
1. Physics 导航器 → Runtime Behaviors → 编辑 `RuntimeCode(1)`。
2. 用本目录 **`NxTrajectoryBehavior_v3.cs`** 全文替换现有 C# 源码（文件纯 ASCII；`const bool PlcMode = true;` 已设）。
3. 确认对象映射：v3 的 `Define` 会 Connect：
   - 恒连：`POS_J1..J6`、`SPD_DRIVE`、`SPD_FEED`
   - PlcMode=true 还连：`plc_m10` `plc_m12` `plc_m14` `plc_m16` `plc_m18` `plc_m19` `plc_m22` `plc_hz_drive` `plc_hz_feed` `btn_motion` `btn_stop` `btn_reset`
   - `UseSpoolAxis=false` 时**不**连 `SPD_SPOOL`/`plc_hz_spool`（不必建）。
4. OK → 保存 .prt。
5. 仓库里的 `nx-mcd\NxTrajectoryBehavior.cs` 也同步替换成 v3（建议直接把 `.prt` 里版本保持与仓库一致）。

### 步骤 E：第一次 Play 验证（先只读）
1. 看 `C:\Users\stffs\nx_hil\diag_plc.txt` 开头：应是  
   `start PlcMode=true (v3, read-only mirror); null? m10=False m12=False ... hzDrive=False hzFeed=False btn_motion=False btn_stop=False btn_reset=False spool=True/True`（spool 两项为 True 正常，因为 UseSpoolAxis=false 不连）；若某个必需项 =True → 名字没对上/信号没建。
2. 看 `diag.txt`：`loaded=True n=...`、`mappedPos=6`、`plcMode=True`（旧 diag 行写 plcMode 布尔值）。
3. 看 `diag_plc.txt` 的追加行（每当输入变化写一行）：`M10=... M12=... ... D301=... | bevel=... gear=... spool=... | armState=...`。拿它与 HMI/Unity 侧同刻读到的 M/D 对账。
4. **只读观察**：不点任何 HMI 按钮时，核对 `diag_plc.txt` 里的 `M10/M12/M14/M16/M18/M19/M22/D301/D302` 与 PLC 实际值一致（可用 Unity 的 HUD 或 HMI 画面）。若不一致 → 看是不是 Modbus 标签地址/通道长度/映射没改对。
5. 若要在 HMI 上做动作测试（**确认安全**）：按 §4 表逐项验。
6. 臂演示：Runtime Inspector 里把 `btn_motion` 改 true → 2.5 s 平滑到起点→播放轨迹→回 home；`btn_stop` true 暂停；PLC 的 `M16` 变 1 也会暂停（`M16` 撤销恢复）；`btn_reset` 上升沿 → 回 home 并清 `btn_motion`/`btn_stop`。

---

## 4. v3 行为验收表（预期）

| HMI/PLC 状态 | MCD 齿轮（`SPD_DRIVE`/`SPD_FEED`） | 备注 |
|---|---|---|
| 全 0 / HMI 全关 | 0 / 0 | 臂也停在 home（若 `btn_motion=0`） |
| `M10=1`，`M18=0`，`D301=300` | SPD_DRIVE = 300×0.225 = **67.5 °/s** | `BevelGear1` 及其耦合系转 |
| `M12=1`，`M18=0`，`D302=300` | SPD_FEED = **67.5 °/s** | Gear1 和后续被 Gear 耦合的齿轮跟转（MCD 里已有 4 个 Gear 对象；若发现某齿轮不跟转，是 MCD 耦合设置问题，不是本脚本） |
| `M22=1`（其他 0） | 两轴都 = D301/D302×0.225 | M21=M22 → 两路都允许（若 M18=1 仍被禁） |
| `M19=1`（M12=0，M18=0） | SPD_FEED = D302×0.225 | 快速进丝 OR 支路：仍用 D302；不受 T1（MCD 忽略 T1） |
| `M16=1`（暂停）→ PLC 的 M18 按 2.1 s/13 s 节拍变化 | 每个 M18=1 的时段 SPD_DRIVE/SPD_FEED 被禁为 0；M18=0 时按上式恢复；**MCD 只忠实跟随读到的 M18** | 不要拿 M16 自己算定时器；`plc_m18` 必须真读 PLC M18 |
| `M14=1`，`D303=300` | 若 `UseSpoolAxis=false`：**无动作（MCD 还没这个轴）**；若启用并有 SPD_SPOOL：300×0.225=67.5°/s | 见 §6 未解决 #1 |
| 臂演示：`btn_motion=1`、`btn_stop=0`、`M16=0` | 齿轮照 PLC 独立；臂进入 APPROACH→PRINT→RETREAT→DONE | 从 home 缓动 2.5 s 到 CSV 第 1 帧，×10 播轨迹，结束 2.5 s 缓回 home |
| 臂演示中 `M16=1` | 齿轮照 PLC(M18)；臂**冻结**（当前阶段暂停），M16=0 继续 | 与 Unity `pausedByPlc` 相同（raw M16） |
| `btn_reset` 上升沿 | 不清齿轮（齿轮仍由 PLC 决定）；臂回 home，state→IDLE；`btn_motion`、`btn_stop` 被写 false | 若想让齿轮停：HMI/PLC 清 M10/M12 等 |

---

## 5. 和 Unity v7 的一处差异（诚实说明）
- Unity `PlcBevelDriver` 用 `SmoothDamp(smoothTime=0.15s)` 平滑齿轮速度；**MCD v3 直接阶跃写 SpeedControl.Speed**（老代码也是直接写）。视觉可能略硬；先接受，若要加平滑后续再说。
- Unity 有 `fresh`（>1s 无新数据 → 速度归零）看门狗；**MCD v3 没有**（`MCDSignal` 是最后读到的值，断线后保持旧值 → 齿轮可能继续转）。见 §6 #4。
- Unity 读 M10/M12/M14/M16/M18/M19/M22 的同一组；M11/M13/M15 都不读 → 一致。

---

## 6. 仍未解决 / 待办（v3 后）

1. **【未解决】纤维料盘轴（Y002 / M14 / D303）在 MCD 没有运动件**：当前 `UseSpoolAxis=false`，`SPD_SPOOL`/`plc_hz_spool` 不存在 → 料盘在 MCD 上看不到转。要补：在 NX 给 `纤维料盘` 建 RigidBody + HingeJoint（沿欧拉 z 轴）+ SpeedControl `SPD_SPOOL`；建信号 `plc_hz_spool`（D303）；把 `UseSpoolAxis=true` 并重新粘代码/保存。方向符号/速度需实测。**本轮没做（需要你在 NX 建模操作）**。
2. **【未解决】热工显示不在 MCD**：D100/D250/D2/D152/D4/D154 等未进 MCD 信号；MCD 没有温度场显示（Unity PlcThermalSim 是 Unity 侧的）。若答辩要 MCD 里也看温度，只能另加信号+文本/颜色（MCD 无热场）——与本次无关，先记着。
3. **【未解决】方向/使能位 M11/M13/M15 未读**：与 Unity 一致被忽略；MCD 里各齿轮转向由几何/耦合比/轴定义决定；若发现某个齿轮转向反了，调 MCD 的 Gear 比例符号或（以后）加 `AxisSign`；不是本脚本能自动知道的。
4. **【未解决】无数据新鲜度看门狗**：PLC 断线/停更时 MCD 信号保持最后值（可能继续转）。要跟 Unity 一样 1 s 归零，需要信号里带心跳（如让 PLC 写一个递增计数/或读 D7105？那是 Unity 写的不要抢）或接受现状。**未做**。
5. **【未验证】Modbus 连接数**：现在 HMI simulator（或实屏）、Unity、MCD 三方都作客户端连 PLC:502。手册写 M32M 支持 4 路 502（旧注释说 2 路）——请实测；若被拒/超时，只保留必要两个（例如 HMI+MCD，或 Unity+MCD）。**未验证**。
6. **【未验证】v3 代码只在 csc 编译通过、未在 NX 内运行**；需要你按 §3 执行 + §4 验收 + 重导。
7. **【待你】仓库文档同步**（旧的 M600–M603 / 6 信号口径已过时）：
   - `signals/signal_map.csv`：删/改 SG-01~04 的 `mcd_signal=btn_feed…` 与 `HMI/MCD→PLC线圈` 口径；新增 `plc_m10..plc_m22` 与 `plc_hz_*` 对应行（`mcd_signal` 列填新名；方向都是 PLC→MCD 读）。`SG-05/06` 的 mcd_signal 旧名 `plc_hz_drive/feed` 沿用。`SG-08..SG-25`（M10/M12/M14/M16/M18/M19/M22 等）可把 `mcd_signal` 补上 `plc_mXX`（18→plc_m18 等）。`SG-07` D303→可选 `plc_hz_spool`。
   - `signals/README.md`、`nx-mcd/README.md`（对象统计：Signals 从 6→13（7+2+可选1+3本地）等，等重导后按 export 的 manifest 填）、根 `README.md` 的"MCD 对象/信号 6"数字、`plc/README.md` 与 `plc/hmi/README.md` 里"M600–M603 是 Unity/HMI 约定"段落（已不适用——现在 HMI 写真实 M10 等）。`requirements.csv` REQ-09 的 MCD 6 信号描述也要改。
   - `tools/print-pipeline/README` 里"NX 只做可行性验证、不改 NX 脚本"已过时（现在改了）；可顺手更新。
8. **【仍未解决·旧】** 碰撞体建不了（你那边）；传感器/限位/反馈信号；P1-1a 全部；`diag*.txt` 写死 `C:\Users\stffs\nx_hil\`（未改）；P2-1/3/4。
9. **【旧·已闭合】**：P0-1、P0-3、P0-4（架构层）；P1-4（PlcMode 下无 fallback；hz≤0→0 速）；P2-2 撤回。

---

## 7. 新导出脚本 `nx_mcd_export.py`（v3）说明

**位置**：本目录 `audit-20261228\nx_mcd_export.py`。请**直接复制覆盖** `D:\Users\stffs\file\AMX-DT-PLM\tools\nx\nx_mcd_export.py`（我无你仓库写权限，只能放这里）。
**运行**：NX 打开 `.prt`（先保存）→ MCD 应用 → 工具 → Journal → 播放 → Python → 选它。脚本用 `__file__` 推导仓库路径（= 脚本所在 `tools\nx\` 上三级 → `nx-mcd\exports\`）。

### 输出（都在 `nx-mcd\exports\`）
| 文件 | 内容 |
|---|---|
| `mcd_objects.csv` | 兼容旧格式 5 列：collection,type,name,external_signal_name,display_name |
| `mcd_objects.txt` | 人读：时间/路径/脚本/part sha256、每个集合计数（含 0）、每对象非空属性、contract 结论 |
| `mcd_properties.json` | 结构化全量：schema、时间、part 指纹、script sha256、**每个对象 props**（对 NXOpen 属性做 best-effort getattr，含向量/对象引用转换）、contract 检查、错误/警告 |
| `signals.csv` | 同旧 `pm.ExportSignalsToCsv(OUT_SIG, [],…,True,True)`（10 参，v1 已验证） |
| `runtime_behavior_source.cs.txt` | **从 .prt 字节里提取内嵌 RuntimeBehavior C# 全文**（与我在会话里用的同一 UTF-8 扫描法；实测当前 .prt 可提取 19458 字符；提取失败会写原因不崩） |
| `manifest.json` | 精简汇总：script/part 指纹、collection 计数、contract、runtime_source 状态、errors/warnings、signals_csv_ok |

**contract 检查**（针对 v3）：输出 `required_signals_plc_missing`（应为空）、`expected_local_signals_missing`、`required_position/speed_controls_missing`、`obsolete_signals_present`（若还有 btn_feed 会列出，提醒删）、`mapping_connections`、`collision_bodies`/`collision_sensors`、sensor 集合计数。**重导后先看 manifest.json 的 contract 是否全空**。

**已验证/未验证**：用本机 DSH python 做了 **mock NXOpen 自测**：假对象运行 → 6 个输出文件 + runtime source 正常（exit 0, errors=0）；`py_compile` 通过；提取函数对当前真实 `.prt` 输出 19458 字符与先前一致。**未在 NX Journal 内实跑**（我无 NX 会话）；若某属性 getattr 抛错已逐个 try/except，不会中断整体；`ExportSignalsToCsv` 仍用旧 10 参签名（旧版验证过）。
> 说明：NXOpen 的设计态 MCD 对象经查在 `NXOpen.xml` 里几乎只有 `Name`/继承属性（没有公开 Base/Attach/比例等属性读口）→ `props` 能读到的可能不多（这是 NX API 的边界，不是脚本偷懒）；脚本如实导出能读到的 + 从 .prt 提源码 + 契约核对。若需要齿轮比例等"值"，可在 NX 里截图/用 NXOpen builder 另查（未做）。

---

## 8. 复核依据（今天读到的）
- HMI 指南 §2.2 对象表：21 个对象（10 开关+5 数值+4 只读+2 指示灯）；地址 0x100=M100 …；§5.1 现场复验 `M0=1,M10=1,M100=1…`、`D154=2428` 变化证明 PLC 实时在变。
- PLC 校对报告 F06 表（步 329–386）：M21/M17/M18/T11/T1/Y1/Y3/Y2/Y4/Y5/Y6 公式；F06 说明 T11 自复位导致 M18 周期门控；T1 0.5 s 使 Y003（M12/M21 支路）短暂重启；M19 绕过 T1；Y2 不受门控。
- `PlcHmiBridge.cs` v7 L1–5 设计（只读 PLC 状态；机械臂仅演示）；L21–28 读取线圈清单；L96–114 公式。
- `PlcBevelDriver.cs` v7 L1–6 公式、L48–54 换算/上限、L107–109 逻辑、L120–126 速度。
- `PlcMotorPanel.cs` v7 L23–40 HMI 写入清单。
- 当前 `.prt` 内嵌代码（12-28 03:13 版）提取 19458 字符，与 `nx-mcd\NxTrajectoryBehavior.cs`（470 行 v2）同源。
