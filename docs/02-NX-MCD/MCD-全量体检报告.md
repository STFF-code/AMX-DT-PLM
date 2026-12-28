# MCD 全量体检报告 · AMX-DT-PLM

> 体检对象：`D:\Users\stffs\file\AMX-DT-PLM\cad\nx-parts\0复合材料打印机械臂.prt`（248,346 B，2026-12-26 15:13:05）＋ `D:\Users\stffs\file\AMX-DT-PLM\nx-mcd\exports\`（2026-12-24 21:37:31 导出）＋ 周边：`signals/signal_map.csv`、`plc/program_ladder.txt`、`unity/.../PlcHmiBridge.cs`、`tools/print-pipeline`、`C:\Users\stffs\nx_hil\diag*.txt`
> 写于：2026-12-27 12:42（本机时钟）｜方法：**读 .prt 字节（从中提取到内嵌的 RuntimeBehavior C# 源码全文，见同目录 `RuntimeCode_from_prt.cs.txt`）+ 读导出物/信号表/梯形图/Unity 脚本/诊断日志 + 校验 nx_traj.csv**。**未启动 NX、未跑仿真求解**——凡属"运行态"的结论都标了依据等级。
> 口径：只认证据。"合格"= 能按赛题/自己的 REQ 拿出可复现证据；"看起来有对象"不等于"能跑/能闭环"。

---

## 0. 一句话体检结论

**底子不错，交付态不合格。**

- ✅ **MCD 模型素材基本齐**：16 刚体 / 12 铰链（6 臂 + 6 齿轮）/ 4 固定 / 6 位置控制 / 2 速度控制 / 4 齿轮耦合 / 1 碰撞体 / 6 信号 / 6 条 Modbus 映射 / 1 个 RuntimeBehavior——导出里 59 个唯一对象名**在当前 .prt 中全部能找到（59/59）**；Modbus 地址（线圈 600–603、保持寄存器 301/302、IP 192.168.1.18）在 .prt 字节里能读到，与 `signal_map.csv` 一致。
- ✅ **Level 1 单机动画曾经跑通**（2026-12-26 19:49 的 `diag*.txt`：CSV 6410 行加载成功、6 位置控制 + 2 速度控制全部接上、跑 24.383 s 墙钟推进 243.83 s 仿真时间、停时 6 轴角度回读与轨迹对应点差 <0.9°）。
- ❌ **当前一打开就会"不动"**：内嵌代码的 `CsvPath` 还指着**已不存在的旧仓库** `CompositeMaterial-Printing-RA-PLM\...\nx_traj.csv`（旧目录 `Test-Path=False`；新文件在 `AMX-DT-PLM\...\nx_traj.csv`，12-27 03:04 重新生成过，5985 行，与 12-26 测试用的 6410 行已不是同一份）。CSV 读不到 → `m_loaded=false` → `Start()` 直接 return → 轴不使能、齿轮不转、`Step()` 立即 return。
- ❌ **HIL / PLC 模式不在交付态**：内嵌代码 `const bool PlcMode = false;`。当前保存的模型里 6 个 MCD 信号**根本没有 `Connect`**，PLC/HMI 写什么都只改信号值、不影响运动。
- ❌ **HIL 闭环本身未成立**：①6 个信号全是"MCD 读"（4 按钮 + 2 频率），**没有任何 MCD→PLC 的状态反馈**；②4 个按钮线圈 M600–M603 **梯形图零引用**（PLC 程序不消费）；③D301/D302 在梯形图里**只做 PLSY 的频率源、程序自己不写**；④HMI 未到货、Unity 若关闭则没人在写 M600–M603。⇒ "PLC 作为主控去控制 MCD"目前证据不足，现在是"外部写手→空线圈→MCD 脚本自己 toggle"的半 HIL。
- ⚠️ 外加一批重要优化项：无传感器/无限位/无碰撞检测、`PlayRate=10` 与齿轮实际转速不匹配、启动会从零位快速甩到第一帧姿态、D301/D302 静默回退 300 Hz、导出物过期且不含属性、**RuntimeBehavior 源码不在仓库（只藏在 .prt 二进制里）**、诊断写死在 `C:\Users\stffs\nx_hil\`。

**体检分（10 分制，主观参考）**：对象模型 8.5 ｜ 控制脚本 6.5（能跑但绑定路径/模式开关）｜ HIL/闭环 3 ｜ 证据&可复现 5 ｜ 文档一致性 5.5。

---

## 1. 已核对为"好"的事实（先肯定）

### 1.1 对象清单（`mcd_objects.csv`，59 个唯一名，当前 .prt 全部命中）

| 集合 | 数量 | 名字 |
|---|---|---|
| RigidBodies | 16 | RB(0)~RB(6) ＋ 电机驱动机构装配、执行端、主动轴齿轮BevelGear1、从动轴齿轮BevelGear2、双螺旋螺杆、送料齿轮Gear3、送料齿轮副Gear4、送料齿轮1Gear2、送料齿轮2Gear1 |
| HingeJoints | 12 | Link1~Link6 ＋ 主动轴齿轮BevelGear1铰链副、从动轴齿轮BevelGear2铰链副、送料齿轮2Gear1铰链副、送料齿轮1Gear2铰链副、送料齿轮副Gear4铰链副、送料齿轮Gear3铰链副 |
| FixedJoints | 4 | Link0、电机驱动机构固定、执行端固定、双螺旋螺杆连接 |
| PositionControls | 6 | POS_J1~POS_J6 |
| SpeedControls | 2 | SPD_DRIVE、SPD_FEED |
| Gears（齿轮耦合） | 4 | 熔腔齿轮组、Gear(1)、Gear(2)、Gear(3) |
| CollisionBodies | 1 | Floor |
| Signals | 6 | btn_feed、btn_motion、btn_stop、btn_reset、plc_hz_drive、plc_hz_feed |
| SignalMappingConnections | 6 | Global_btn_feed_btn_feed … Global_plc_hz_feed_plc_hz_feed |
| ExternalSignalConfigurations | 1 | 名称空白（详见 §3 P2-2） |
| RuntimeBehaviors | 1 | RuntimeCode(1) |
| SymbolTables | 1 | SymbolTable(1) |
| **空集合（0）** | — | Sliding/Cylindrical/AngularLimit/LinearLimit/Ball/Screw/RackPinion/Planar/PointOnCurve/CurveOnCurve/PathConstraint 副；Position/Velocity/Distance/Collision 传感器、Accelerometer、Inclinometer；ForceTorqueControl；SpringDamper；RuntimeButton/Formula/NC；MotionProfile；Cam；TransportSurface；ReadWriteDevice；TagForm/TagTable；Tracer；VirtualAxis；Observer；LimitSwitch；GenericSensor |

> `Measures` 57 = 上面对象的重复列举，**不算第 13 类**（README 已注明，正确）。

### 1.2 Modbus 配置（从 .prt 字节读到，与 `signals/signal_map.csv` 一致）

- 外部连接名 `ModbusTCP_0`，服务器 IP **192.168.1.18**（与 Unity `PlcLink` 的 host 一致；端口/unit/endian 字符串未明文出现——待界面核）。
- 通道 `线圈通道`：起始 **600**；其中 `btn_feed`→线圈 600、`btn_motion`→601、`btn_stop`→602、`btn_reset`→603（Bool）。
- 通道 `保持寄存器通道`：起始 **301**；`plc_hz_drive` 偏移 0（Word）→ **D301**；`plc_hz_feed` 偏移 2 字节（Word）→ **D302**。
- SymbolTable 文本里逐条写着：`btn_feed→线圈 600`、`btn_motion→线圈 601`、`btn_stop→线圈 602`、`btn_reset→线圈 603`、`plc_hz_drive→保持寄存器 301`、`plc_hz_feed→保持寄存器 302` —— 与信号表吻合。
- 6 条 SignalMappingConnection 都是"全局信号 ↔ `Global_<名>_<名>`"。

### 1.3 内嵌 RuntimeBehavior 代码（全文已提取到 `RuntimeCode_from_prt.cs.txt`，378 行）

- 头部注释：`NxTrajectoryBehavior_ascii.cs — NX MCD Runtime Behavior Code (NX 2512), ASCII-only；Status: draft; not compiled inside NX here`（注：实际 12-26 已跑过）
- 关键常量：`PlcMode = false`；`CsvPath = @"D:\Users\stffs\file\CompositeMaterial-Printing-RA-PLM\tools\print-pipeline\output\nx_traj\nx_traj.csv"`；`DiagPlcPath = @"C:\Users\stffs\nx_hil\diag_plc.txt"`；`PlayRate = 10.0`；`SpeedPerHz = 0.225`；`MaxGearSpeed = 10000`；`StandaloneDriveSpeed = StandaloneFeedSpeed = 67.5`；`FallbackGearHz = 300`；`AxisMoveSpeed = 360`；`Deg2Rad = π/180`；`AxisSign = {+1 ×6}`。
- `Define`：恒连 `POS_J1..6`、`SPD_DRIVE`、`SPD_FEED`；**只有 `if (PlcMode)` 才连 6 个 `btn_*`/`plc_hz_*` 信号**。
- `Start`：写诊断到 `C:\Users\stffs\nx_hil\diag.txt`；`LoadCsv()`；**`if (!m_loaded) return;`**；否则给 6 个位置控制 `Speed=360°→rad`、关 Accel/Jerk/ForceTorque 限制、`Active=true`；两速度控制 `Active=true, Speed=0`；`Apply(0.0)`；若 `!PlcMode` → 立即 `Speed=67.5°/s(→rad)`、`m_state=1`（自动播放）。
- `Step(context, dt)`：`m_loaded` 否直接 return；首步写 `diag_step.txt`；若 `PlcMode`：读 6 信号 → 上升沿 toggle `feedOn/motionOn/paused`；`btn_reset` 清状态、`simT=0`、`Apply(0)`；`wantRun = motionOn && !paused` → 状态 1/2；读 `plc_hz_drive/feed`；`≤0` 或缺失回退 `FallbackGearHz=300`；`gearRun = feedOn && !paused` → `target=hz×0.225` deg/s（再 ×Deg2Rad 写入 `SpeedControl.Speed`，带 1e-9 变化去重 + 0..10000 夹紧）。状态 1 时 `m_simT += dt*PlayRate`，到末尾 `Apply` 后 `m_state=3`（DONE 保持）。
- `Stop`：写 `diag_stop.txt`（步数、simT、state、6 个 `((HingeJoint)m_pos[i].Axis).Angle` 的弧度值）；两速度控制 Speed 置 0。
- `Refresh/Repaint` 空；`LoadCsv` 要求首行以 `t_s` 开头、列数≥7、`t_s` 非空且 `m_tEnd>0`；`Apply` 二分 + 线性插值；`SetTargets` 写 `pc.Position = AxisSign[i] * deg * Deg2Rad`。
- 行为要点：**完全不做任何"到位前等待"**——`Start` 就先 `Apply(0)` 把 6 个伺服目标直接设到轨迹第一行；从保存的零位摆过去是瞬时的（见 P1-3）。

### 1.4 实测证据（`C:\Users\stffs\nx_hil\diag*.txt`，只记录、不是本报告生成）

| 文件 | 时间 | 内容 | 说明 |
|---|---|---|---|
| `diag.txt` | 2026-12-26 19:49:31 | `CsvPath=...CompositeMaterial-Printing-RA-PLM\...\nx_traj.csv`；`FileExists=True`；`loaded=True n=6410 tEnd=2474.368532 state=0`；`plcMode=False`；`mappedPos=6 spdDrive=True spdFeed=True`；`axes: J1..J6=ok spdDriveAxis=ok spdFeedAxis=ok` | Level 1 在**旧路径还在时**成功：CSV 6410 行加载、6+2 手柄/轴全部非空 |
| `diag_step.txt` | 2026-12-26 19:49:31 | `firstStep dt=0.001 state=1 simT=0 pos0=6.277147... m_pos0_null=False` | 首步 dt=1 ms；`PositionControl.Position` 回读≈6.277 rad≈−0.36°（初始接近零位，被 wrap 到 [0,2π)） |
| `diag_stop.txt` | 2026-12-26 19:49:55 | `steps=24383 simT=243.829999999923 state=1`；`angle_rad: J1=5.1871 J2=5.5118 J3=5.7132 J4=6.2722 J5=6.0567 J6=6.1964` | 24383 步×0.001=24.383 s 墙钟 → simT 243.83 s（×10 PlayRate 正好）；`state=1` 说明还没播完（总长 2474 s）。**
  角度回读**折回后＝ −62.80°, −44.20°, −32.66°, −0.63°, −12.98°, −4.97°；用**当前** `nx_traj.csv` 在 t=243.83 插值＝ −61.99°, −43.90°, −33.14°, −0.65°, −12.80°, −4.14°，差 0.81/0.30/−0.48/−0.02/0.18/0.84°（<0.9°）。但当前 CSV 5985 行/2469.89 s，与 12-26 那次的 6410 行/2474.37 s **不是同一份**——只能说明"上一版跟得住"，**当前版需重测** |
| `diag_plc.txt` | 2026-12-24 11:08:28 | `start PlcMode=true; null? btn_feed=False btn_motion=False btn_stop=False btn_reset=False plc_hz_drive=False plc_hz_feed=False`；随后仅 `0 feed=False ... state=0` 一行 | 仅证明 `PlcMode=true` 时 6 句柄非空；**没有**任何按钮置 1、频率非零后状态变化的后续记录；不能算 HIL 验证 |

---

## 2. 当前 `nx_traj.csv` 体检（`tools\print-pipeline\output\nx_traj\nx_traj.csv`，416,143 B，2026-12-27 03:04:04）

| 项 | 值 | 评价 |
|---|---|---|
| 表头/列 | `t_s,q1,q2,q3,q4,q5,q6`，7 列 | ✅ 符合 RuntimeCode 的 `LoadCsv` 契约 |
| 数据行 | 5985（无空行/注释；字段数/数值异常 0） | ✅ |
| 时间 | 0 → 2469.890691 s（41.16 min），单调不减，无倒序 | ✅ |
| dt | 均值 0.4127 s（≈2.42 Hz）；最大 27.53 s；**最小 0（3 处重复时间戳：t=2.389611、777.565829、2431.250053）** | ⚠️ 非均匀；3 处重复（`Apply` 里 `span>0` 有保护，不会除零，但属于生成瑕疵，建议去重） |
| 关节范围（°） | q1 −62.978~−61.648｜q2 −44.181~−37.432｜q3 −34.001~−32.285｜q4 −0.659~−0.454｜q5 −18.402~−12.496｜q6 −5.171~−3.815 | 幅度都小（最大 q2 6.75°），安全 |
| 与 12-26 测试版的关系 | 行数 6410→5985、tEnd 2474.37→2469.89 | ⚠️ 换了版本；且**固定文件名每次覆盖**（README 明示）→ 旧证据不可追溯；需要重新跑一次并留档 |
| 入库 | `.gitignore` 忽略 `tools/print-pipeline/output/nx_traj/` | 属生成物（可接受）；但意味着 clone 后必须重新生成，**旧 CsvPath 无解** |

---

## 3. 问题清单（P0 阻断 / P1 重要 / P2 打磨）

### P0-1 ❌ CsvPath 指向已不存在的旧仓库 → 当前必"加载失败→不动"
- **证据**：内嵌代码 §1.3；`Test-Path 'D:\Users\stffs\file\CompositeMaterial-Printing-RA-PLM'` = **False**；新文件 `D:\Users\stffs\file\AMX-DT-PLM\tools\print-pipeline\output\nx_traj\nx_traj.csv` 存在（12-27 03:04）。旧仓库在 12-26 19:49 测试时还存在（diag.txt 里 FileExists=True）。
- **影响**：`LoadCsv()` 抛 `FileNotFoundException` 被 `catch` 吞掉 → `m_loaded=false`（诊断只写 `diag.txt`，很容易看不见）；`Start()` 在 `if (!m_loaded) return;` 直接退出——**位置控制不激活、速度控制不设速**；代码注释自己说 "diagnostic: free rigid bodies keep swinging"（刚体会在重力下乱晃/掉）——不只是"不动"，是"失控态"。
- **修复**：改代码而不是搬文件回旧目录（旧名已废弃）。两选一：
  1. `CsvPath = @"D:\Users\stffs\file\AMX-DT-PLM\tools\print-pipeline\output\nx_traj\nx_traj.csv";`（纯 ASCII ✅，路径字母都合格）；
  2. 更稳：与仓库名解耦——固定 ASCII 目录如 `D:\nx_hil\nx_traj.csv`（本机已有 `C:\Users\stffs\nx_hil` 目录），`run.ps1` 生成后顺手拷过去；或 `Environment.GetEnvironmentVariable("AMX_NX_TRAJ")` 读环境变量（前提 NX 里允许环境变量，未验证）。任选，核心原则：**路径不随仓库改名而断、每次生成后能被校验存在**。
  3. 顺手：`if (!m_loaded)` 也要把诊断写到仓库固定位置（或加 `st_fault` 信号，见 P1-1）。
- **验收**：改后 NX 打开→Play→看 `diag.txt`：`loaded=True n=5985 tEnd=2469.89`、`mappedPos=6`；并且首步 `state=1`、几秒后 `diag_stop` 角度跟当前 CSV 对上。

### P0-2 ❌ `PlcMode = false`（交付态是 Level 1 单机自播，不是 HIL）
- **证据**：内嵌代码 `const bool PlcMode = false;`；`diag.txt`（最新一次运行）`plcMode=False`。`diag_plc.txt` 的 `PlcMode=true` 只到 12-24 11:08 的一次 smoke。
- **影响**：`Define()` 中 `if (PlcMode)` 整块不执行 → 6 个信号（btn_* / plc_hz_*）与脚本无连接。Modbus 映射还在、信号值还会被外部改，但**运动/齿轮完全不看它们**。所以按 `signals/README` "MCD 6 信号对应正确"只在"对象/地址"层面成立；按"用 PLC/HMI 控制 MCD"这个目标**不成立**。
- **修复**：`const bool PlcMode = true;` → 重跑验证（见下）→ 保存 → 重新导出 `nx-mcd/exports/*` → 同步 README 与 doc。若担心"评委现场没 PLC 怎么办"：保留两种模式没问题，但**交付的 .prt 必须是 PLC 模式**；单机自播可以作为另一个 .prt 副本/演示后备（如 `..._demo.prt`），不要用一个开关文件两头交差。
- **验收**：`PlcMode=true` 后 `diag_plc.txt` 出现"按一下 btn_motion 变真 → toggle motionOn→state=1"的记录（见 P0-3 的写入方问题先解决）；且未按按钮时**机械臂**应停在目标位（注意：Start 仍会 Apply(0)，见 P1-3）。

### P0-3 ❌ 按钮线圈 M600–M603 的"谁写谁读"三方口径打架（必须先定性）
- **证据**：
  - `signals/signal_map.csv` SG-01~04：`direction = "HMI/MCD→PLC线圈→Unity 读"`，`mcd_signal = btn_*`，`meaning`："HMI/虚拟按钮写 1 后 Unity 读并写回 0"。
  - `signals/README`："已核对：MCD 6 个信号对应正确——btn_feed→M600…"。
  - `hmi/README`：HMI 屏**未到货**，到货后照表配（屏是另一个 Modbus 客户端写 M600–603）。
  - `PlcHmiBridge.cs`（Unity）第 89–111 行：**读**线圈 600–603，上升沿后 `link.RequestWriteCoil(..., false)`（写回 0）→ Unity 是"读+清"，写 1 的是 HMI/虚拟按钮。
  - 内嵌 RuntimeCode：`btn_feed` 等被 `m_btn*.BoolValue` **读取**，注释写 "btn_feed BOOL <- coil 600 (M600)"；注释还写 "NX is the only Modbus TCP client (Unity closed)"。
  - `signals.csv` 导出：`Source=线圈通道.btn_feed, Target=btn_feed`（Source 是外部通道→像"输入"）。
- **矛盾**：①如果 MCD 信号是**输入**（MCD 读），那么"NX 是唯一 client（Unity 关闭）、HMI 未到货"时**没人写 600–603**；读到的永远是 0 → `Step` 里全是 false → `m_state=0` 永远不动（除了 Start 的 Apply(0) 到位）。②如果 MCD 信号是**输出**（MCD 写），那么 PlcMode 代码"读自己的输出"不会受外部按钮驱动；并且它与 Unity"读后写回 0"在争同一线圈（两个写者）。③若同时开 Unity + MCD：PLC 文档写 **Modbus TCP 服务器最多 2 路连接**（`plc/README`、`hmi/README`），GX Works2 在线调试+Unity+MCD 可能挤掉一路。
- **要做的（不是改代码，是先定性）**：在 NX → 机电概念设计 → 信号/信号映射/外部信号配置界面逐项确认这 6 个信号/标签的 **I/O 方向（Input 还是 Output）** 与 **通道访问类型（Read Coils / Write Coils …）**（导出物没有方向列，二进制里只有名字/地址/类型，读不出方向——必须你看界面或扩展导出）。然后三选一：
  - **(甲) MCD 当被控对象（推荐，符合赛题"控制器控制空间模型"）**：MCD 只**读**指令（线圈 600–603 改为由**真 PLC 程序**或 HMI 写）；Unity 不要同时去读/清；PLC 只作 server 不冲突——**MCD 占一路连接，GuX Works2 调试占另一路；Unity 关闭**（代码注释就是这个设定）。按钮必须有人写：HMI 到货前用 PC 上的 **Modbus Poll / Python pymodbus 测试写手**（写 M600=1 再写 0）模拟 HMI → 这才是可复现的测试法。
  - **(乙) MCD 当虚拟 HMI（写线圈）**：btn_* 信号设为 **Output**，MCD 的 Runtime Inspector 点按钮把线圈置 1；Unity（如开着）读后清零并按原逻辑驱动 Unity 里的孪生（此时 MCD 自己的臂不该由脚本去读这些线圈；要另配驱动）。→ 这条路线是"Unity 才是被控对象"，不是"MCD 是被控设备"。
  - **(丙) PLC 程序自己消费命令（真 HIL 闭环，工作量+1 天）**：在梯形图里让 M600（或改用一个 PLC 内部 M）参与逻辑：如 `M600↑→SET M10、MOV K300 D301`；`M601→运行使能位` 等。这样 M600–603 不再是 PLC 程序里的"死线圈"，才是**物理控制器在控制**。（见 P0-4）
  - 不管选哪条，**`signal_map.csv` 的 direction/meaning 必须与所选定性一致**，并把"已核对"限定为"地址已核"；方向另列一列 `mcd_io`。

### P0-4 ❌ 按现有梯形图，PLC 不是"主控"——它没读按钮、也没产出频率
- **证据**：`program_ladder.txt` 搜索 `M60[0-3]` = **0 命中**；`D301` 只在第 105 行 `PLSY D301 K0 Y001`、`D302` 只在第 113 行 `PLSY D302 K0 Y003` 出现（作为频率源），**梯形图没有任何 MOV 写 D301/D302**（否则 grep 会多行）；`plc/README` 第 38 行自认"未在梯形图出现：M600~M603、D7100~D7105"。
- **影响**：当前"控制"实际是：某人写 M600–603 与 D301/D302 → PLC 只是把这些字/位放在它的数据区 → MCD 读 M600–603 与 D301/D302。**PLC CPU 的控制逻辑（PID/PLSY 输出）没有因为 MCD 而参与**：Y001/Y003 是否发脉冲取决于 M10/M12，而 MCD 并没有让 M10/M12 变化（只读 D301/302，不写启动位）；MCD 的齿轮动画其实是自己 `Speed=67.5°/s`（`!PlcMode` 时固定）或 `PlcMode` 下 `hz×0.225`（hz 来自 D301/302，若没人写→回退 300Hz）。⇒ "硬件在环 = 用物理世界的控制器在工业软件中控制空间模型"这条：**目前拿不出"PLC 在控制"的证据**。
- **修复建议**（最小改动实现"真 HIL"）：
  1. 梯形图加一段：`M600↑ → MOV K300 D301; MOV K300 D302; SET M10; SET M12`（或用现有 M10/M12 派生）；`M602`（暂停）串入 PLSY 条件或复位 M10/M12；`M603` 复位。这样**PLC 程序真的响应 HMI 按钮**并输出脉冲；MCD 读 **D301/D302（频率）** 就反映 PLC 的状态机；
  2. MCD 的 `feedOn/motionOn` 判定改为**读 PLC 的实际状态位**（如 M10/M12 或另设的"运行中"线圈——注意 Modbus 线圈映射 M 区 0基，要确认 M10→线圈10 可读）；而不是自己 toggle 虚拟按钮；
  3. 或者退一步，如实改口径：现在的 6 信号=「外部命令镜像」而非「PLC 程序控制」；在报告里标清"当前 HIL 为半 HIL/上位按钮实验"。**不要**在答辩/报告里写"PLC 作为主控已控制 MCD"却不满足上两条。
  4. 若改梯形图，按仓库规矩走 `plm.ps1 change` + 更新 `program_ladder.txt`/`program_notes.md`/`signal_map.csv`。

### P1-1 ❌ 无传感器 / 无反馈 / 无限位 / 无碰撞检测
- **证据**：`mcd_objects.txt`：PositionSensors 0、VelocitySensors 0、DistanceSensors 0、CollisionSensors 0、Accelerometers/Inclinometers 0、AngularLimitJoints 0、LinearLimitJoints 0、SpringDampers 0、ForceTorqueControls 0；CollisionBodies 仅 `Floor` 1 个（无喷嘴/打印件/夹具的碰撞体）；Signals 6 个全是**被脚本读取的命令**，**没有一个是 MCD 写出的状态**。
- **影响**：①"行为模型"里传感器/信号闭环缺位（课程 M6、赛题"信号映射/同步"想看的反馈没有）；②MCD 状态对 PLC/Unity 不可见——没有 ready/running/paused/done/fault/progress，PLC 侧没法做联锁/看门狗/进度显示；③6 轴无角度限位，脚本或误操作给错值会穿模。
- **建议（最小增量）**：
  - 给 Link1..Link6 加 **AngularLimit**（按 nx_traj q 范围 ±5~10° 余量；如 q2 −44.2~−37.4 可用 −50~−30°）；至少防跑飞。
  - 加 1–2 个**传感器**当演示点：`PositionSensor`（POS_J1 或 Link1 角度）、`CollisionSensor`（执行端/喷嘴 vs Floor 或热床的 CollisionBody）→ 映射到信号。满足 M6。
  - 加**状态输出信号**（MCD→PLC，Int/Bool）：`st_ready`（CSV 已加载且初始化完成）、`st_running`（状态1）、`st_paused`（状态2）、`st_done`（状态3）、`st_fault`（CSV 缺失/映射缺失）、`progress_permille`(0..1000，=simT/tEnd×1000)。在 `Start`/`Step` 里顺手写（`MCDSignal.BoolValue/IntValue` 运行时**可写**，已反射验证）。映射到 PLC 未用的 D 区（避开 D0–D7/D96–D103/D296–D307/D7100–D7105），如 D7200–D7205；**注意 PLC server 只允许 2 连接**，MCD 作唯一 client 时 PLC 程序可读这些寄存器（GY 程序或监控可见）——若想让 PLC 逻辑用它们，同样需在梯形图里引用。
  - 若做 **冲突/安全** 演示：给喷嘴/执行端加简化 CollisionBody，Floor 已有；碰撞传感器的信号可直接接 `st_fault`。

### P1-2 ⚠️ `PlayRate = 10` 与齿轮实际速度不同源 → "打印"不同步
- 证据：代码 `PlayRate=10.0`（轨迹按仿真时间×10 快进）；`SpeedPerHz=0.225` 来自 PLC 真值 `360°/1600 脉冲`；Standalone 67.5°/s（=300Hz×0.225，真实速度）。⇒ MCD 里机械臂速度是设计的 **10 倍**，齿轮仍是 1×（或 PlcMode 下 PLC 给的 300Hz 也是 1×）。两者相对速度错 10 倍：切出的"层厚/道间"过程不再是计算出来的工艺。Unity 的 TrajectoryPlayer 是否也 ×10？不是则两套孪生对不上。
- 修复：①把 `PlayRate` 改回 1.0，演示用**截窗**（`--nx-start/--nx-end` 出 60–180 s 的 nx_traj 窗口；现文件是全程 2469.89 s 未截）；②或明确"演示快进模式"：齿轮速度也 ×10（把 hz 也乘 10/或在代码里把 targetDrive 乘 PlayRate）并写进 README「本模式为加速演示，不代表真实工艺节拍」；③`TrajectoryPlayer` 的 `playSpeed` 同步。
- 推荐 ①：PlayRate=1、窗口 60 s（约 101 mm，以前算过）——齿轮 67.5°/s 与关节速度 1.7 mm/s 的原设计一致。

### P1-3 ⚠️ `Start()` 无条件 `Apply(0.0)`：一按 Play 就从保存零位"甩"到轨迹起点
- 证据：代码 `Start` 里（成功加载后）`Apply(0.0)`；`AxisMoveSpeed=360°/s`；`m_pos[i].Speed = AxisMoveSpeed*Deg2Rad`；`AxisSign={+1}`, 零位=装配保存姿态（全0）；`nx_traj` 第一行 `q1=-62.14°…q5=-12.6°,q6=-4.28°`。diag_step `pos0=6.2771 rad`≈−0.36° → 起步确在零位附近。也就是说开局位置伺服以最高 360°/s 把 J1 从 0° 拉到 −62°（约 0.17 s），J2~J6 同理——**机械臂会甩一下**；而且按 P1-3 即使 `PlcMode=true`、没按"运动"按钮，这步也在 `Start` 发生（先摆到起点再等命令）——若本意是"待机=原位"则不成立；若被当作"自动回打印起点"就应在文档写明并确认不碰撞 Floor/件。
- 建议：a) 把装配保存姿态直接摆到 nx_traj 第一行姿态（或另存一个开局姿态），让零位=起点；b) 或加"回位"状态：限速 20–30°/s 缓动、到位后才 `st_ready`；c) PlcMode 下不要 `Start` 就 `Apply(0)`，等首个 `motionOn` 上升沿再开始追；在 README 写清启动行为。
- 另：`HingeJoint.Angle` 回读是 **[0,2π)** 包裹（diag_stop：−1.08 rad 显示成 5.19 rad）——做状态/进度显示时别把它当反向/错误值。

### P1-4 ⚠️ D301/D302 读不到就静默回退 300 Hz
- 代码：`if (!(hzDrive>0.0)) hzDrive = FallbackGearHz;`（300），同样 feed。`ReadSpeedFromPlc=true` 但 diag_plc 唯一一次记录里 `hzD=0 hzF=0` → 回退 300Hz。表面看"能转"，实则**掩盖"PLC 没写频率/信号没通"**。且 D301/D302 是 PLC 程序不写的（P0-4），所以回退几乎是必然发生。
- 建议：把回退值写进诊断/README；若新增 `st_fault` 可标 `D301=0` 告警；真 HIL 里应由 PLC 程序写 D301/D302，回退只在 Standalone 用。

### P1-5 ⚠️ 导出物过期、缺属性、文档口径打架
- 时间：`nx-mcd/exports/*` = **2026-12-24 21:37:31**；.prt = **2026-12-26 15:13:05**（.prt 晚 2 天）；`mcd_objects.txt` 第 1 行仍写旧路径 `...CompositeMaterial-Printing-RA-PLM\...`（`git log` 显示导出物最后提交 `7993f52`/12-24 22:12；之后 P5 才提交新 prt）。虽然**对象清单 59/59 仍对得上**，但"导出=当前模型快照"不成立。
- 导出深度：脚本只导出 `collection,type,name,external_signal_name,display_name` ＋ 每种类型第一次见到的 **`dir()` 属性名列表**（不是值）。所以**没有**：刚体质量/惯量、铰链 Base/Attach/Axis/Anchor、4 个齿轮耦合的 `MasterAxis/SlaveAxis/MasterMultiple/SlaveMultiple/AllowSlip`、PositionControl 的 Speed/偏差限、SpeedControl 的 Speed 初值、Modbus 通道的 cycle time/长度/方向/endian/端口/unit、Signal 类型（Bool/Int）、RuntimeBehavior 的源码/版本。⇒ 这些"是否真的合理"无法评审、无法回归；"全量检查"只能查到"对象存在"这一层。
- 文档打架：`nx-mcd/README.md` 末行 "MCD 侧地址为推定，待 NX 配置核对" ↔ `signals/README.md` "已核对（学员 2026-12-27）" ↔ `requirements.csv` REQ-09 同时含 "MCD 地址为推定待核对" 与 "已核对"；三处需统一（地址确实可从 .prt 读到已核对；**方向/写入方仍未核**，应单列）。
- 修复：a) 修完 P0 后重导一次；b) 扩展导出脚本为 **JSON**（对象+属性值+连接关系+Modbus 配置+RuntimeCode 源码/哈希）；c) README 更新日期 & 删除旧路径残留；d) 统一"已核/推定"口径。

### P1-6 ⚠️ RuntimeBehavior 源码不在仓库里（只在 .prt 二进制里）；诊断/路径硬编码在个人目录
- 证据：仓库全部 `.cs`（排除 unity）无、文本搜索 `UserBehavior|PlcMode|BehaviorDef` 0 命中；源码只以 UTF-8 嵌在 .prt 里（@96011 起 15226 字符），另 `C:\Users\stffs\nx_hil\` 只有 diag 与旧 x_traj.csv、无 .cs。
- 影响：**不能 code review、不能 diff、改丢就找不回、换机器/同事无从复现**；评审也看不到"控制逻辑"。路径 `C:\Users\stffs\nx_hil\diag*.txt` 写死个人目录（且 diag.txt 每次 Start 覆盖，history 丢失），换电脑/交付时诊断全无；`DiagPlcPath` 也写死。注释自称"ASCII-only draft not compiled inside NX"与已实际编译运行的现状不符。
- 修复：把源码正式入库 `nx-mcd/runtime/RuntimeBehavior.cs`（或 `.txt`）＋ README 写"如何粘进 NX"；导出时把它的 SHA256 写进 `nx-mcd/exports/manifest.json`；诊断改为可配（环境变量/固定 repo 外 ASCII 目录如 `D:\AMX-DT-LOGS\`）或干脆默认关闭写文件；保留 `diag*.txt` 的样例入库 `nx-mcd/evidence/`。

### P2 打磨
- **P2-1** `nx_traj.csv` 有 3 个重复时间戳（t=2.389611/777.565829/2431.250053，dt=0）——`Apply` 有 `span>0` 保护不出错，但建议 `src2csv.write_nx_csv` 去重；同时代码 `LoadCsv` 不校验 `t` 单调（仅成品保证），建议加一次单调检查，不单调就拒载并报 fault。
- **P2-2** ExternalSignalConfiguration 对象名空白（`mcd_objects.csv` 该行 name 为空）；建议命名 `ModbusTCP_0` 之类便于导出/引用。
- **P2-3** 6 个 Signal 的 `external_signal_name`/`display_name` 在导出里为空（可能未设置显示名）；不影响功能但不利评审。
- **P2-4** `diag.txt` 无时间戳/无 run id；多次 Start 覆盖。建议每次追加带时间戳的一行或文件名带 run id。
- **P2-5** `PlcMode=false` 的注释 "Status: draft; not compiled inside NX here" 与实况不符，更新注释以免误导。
- **P2-6** `m_lastGearDrive`/`m_lastGearFeed` 在 Start 置 -1；Standalone 下直接设速度且把 last 设 67.5 后 Step 不再写（状态 1 分支不进 SetGearSpeeds）——即 Standalone 下齿轮**始终 67.5°/s 不停**（直到 Stop 归 0）。如果希望 Standalone 也能演示"送料切换/暂停"，要么 PlcMode，要么把部分按钮在 Standalone 也接上——现状可接受但需知情。

---

## 4. 对照"合格线"

| 口径 | 现状 | 判定 |
|---|---|---|
| 大赛①「MCD 空间模型（刚体/运动副/信号）」 | 16 刚体/12 铰链/4 固定/6 位置/2 速度/4 齿轮/6 信号/1 Modbus/1 行为码 | ✅ 对象层合格；缺传感器/限位（P1-1）不致命但减分 |
| REQ-05「数字孪生体可动作」 | 12-26 曾 Level 1 跑通 24 s 墙钟；**当前 CsvPath 断链 → 不能跑** | ❌ 需修 P0-1 才合格；修后重测 |
| REQ-08「六轴 6 铰链 + 6 位置控制」 | Link1~6 + POS_J1~6 全在；对账 6+2 全 ok | ✅ |
| REQ-09「信号映射（三方）」 | 地址对（600–603、301/302、IP 192.168.1.18）；**方向未核、MCD 写入方打架、无 MCD 反馈信号** | ⚠️ 地址合格，闭环不合格 |
| 大赛第4条「用物理控制器在工业软件中控制空间模型（HIL）」 | PlcMode=false（信号不接）；PLC 程序不消费按钮/不写 D301、D302；HMI 未到货；只有 1 次 PlcMode smoke | ❌ **当前不成立**；需 P0-2/P0-3/P0-4 任一整条路线落地并留证 |
| 可复现/可审计 | 导出过期；源码只在 .prt；诊断写个人目录；固定文件名覆盖；candidate 路径绑定仓库名 | ⚠️ 需 P1-5/P1-6 |

---

## 5. 修复路线图（按顺序；每步一个验收判据）

0. **（先备份）** 把当前 .prt 复制一份 `..._before_fix_20261227.prt`（或靠 git）；改都在副本上做，改完走 `plm.ps1 change`。
1. **P0-1 修路径**：`CsvPath` 改到 `AMX-DT-PLM\...\nx_traj.csv`（或固定 `D:\nx_hil\nx_traj.csv` + run.ps1 拷贝）；重新载入脚本、保存。**验收**：NX→Play→`diag.txt`：`loaded=True n=5985 tEnd=2469.89`、`mappedPos=6`、`state=1`；`diag_stop` 角度回读与当前 nx_traj 同刻值差 <0.2°（当前版）。
2. **P0-2+P0-3 定方向、开 PlcMode**：在 NX 界面确认 6 个信号的 I/O 方向；按 (甲)/(乙)/(丙) 选定架构并把 `PlcMode` 置 `true`、保存。**验收**：用一个 Modbus 测试写手（pymodbus/Modbus Poll；Unity 关闭；GX Works2 若在线注意 2 连接上限）写 M601=1 再 0 → `diag_plc.txt` 出现 `motion=True → motionOn=True → state=1`；`st` 相关（若有）变化。留 `diag_plc*.txt` 入库。
3. **P0-4 让 PLC 真参与**（若选丙）：梯形图加 M600→D301/D302/M10/M12 的逻辑（按需先备份作 CHG 记录），重导梯形图文本与 signal_map 同步；**验收**：GX Works2 监视 M600 置 1 → D301=300、M10/M12 ON；MCD 读 D301/302 得到 300→齿轮 67.5°/s；再按暂停→脉冲停。把"硬在环"的时序（谁写、谁读、监控截图）留档。
4. **P1-2/P1-3**：PlayRate/窗口/启动姿态 三件一起调；**验收**：Start 后机械臂不"甩"（或按预期缓动到起点）；齿轮转速与轨迹速度同源；全程/窗口时长写进 README。
5. **P1-1**：加 2 个传感器 + 6 轴 AngularLimit + 状态反馈信号（约 0.5–1 天）；**验收**：Runtime Inspector 看得到 `st_ready/st_running/st_done/progress` 随状态变化；摆错角度会被限位挡住。
6. **P1-5/P1-6**：重导 exports + 把源码/诊断样例入库 + 改 `nx_mcd_export.py` 输出属性 JSON + 统一 README 口径（把"地址已核对"与"方向待核"分开写）。
7. 最后跑 `plm.ps1 change finish` 留 CHG（摘要：MCD 交付态修复；验证：上述 diag 文件名/数值）。

---

## 6. 你可以这样要求郑俊灏（附验收）

> 「MCD 现在**不能直接演示**：代码里 CSV 路径还指着旧仓库 `CompositeMaterial-Printing-RA-PLM`（目录已不存在）→ 一播就 `m_loaded=false` 什么都不动；并且 `PlcMode=false`，六个信号根本没接。按顺序改：①`CsvPath` 改到新仓库的 `output\nx_traj\nx_traj.csv`（或固定拷贝到 `D:\nx_hil\nx_traj.csv`），Play 后 `diag.txt` 必须出现 `loaded=True n=5985`；②在 NX 里确认 6 个信号的 I/O 方向，`PlcMode=true` 保存；③告诉我 M600–M603 到底谁写：HMI 没到货就别写"已核对可控制"，要么加个 Python 测试写手（写 601→1→0 看 `diag_plc` 里 `motionOn` 翻真），要么在梯形图里让 M600–M603 真的去置 M10/M12、写 D301/D302（那才是 PLC 主控）；④PLC 只容许 2 个 Modbus 连接，MCD 占一路就别同时开 Unity+调试器；⑤把内嵌在 .prt 里的 C# 源码另存一份到 `nx-mcd/runtime/`（现在仓库里找不到源码）；⑥改完重新导 `nx-mcd/exports/`（现在那份是 12-24 的，比 .prt 旧两天）。**六条没做完，不要对外说 MCD 已达标。**」

---

## 7. 本报告的证据文件

- 内嵌 C# 源码提取件：`审计目录\RuntimeCode_from_prt.cs.txt`（15226 字符 / 378 行，来自 .prt UTF-8 字节偏移 96011 起）
- 原始导出：`nx-mcd\exports\mcd_objects.csv`、`mcd_objects.txt`、`signals.csv`
- 诊断：`C:\Users\stffs\nx_hil\diag.txt`、`diag_step.txt`、`diag_stop.txt`、`diag_plc.txt`
- 对照：`signals\signal_map.csv`、`signals\README.md`、`plc\program_ladder.txt`（M600–603 0 命中；D301/D302 只在线 105/113）、`plc\README.md`、`plc\hmi\README.md`、`unity\Assets\Script\PlcLink\PlcHmiBridge.cs`、`tools\print-pipeline\README.md`、`tools\nx\nx_mcd_export.py`、`plm\requirements.csv`、`plm\assets.yml`
- 数值：`nx_traj.csv` 5985 行 × 7 列，t 0→2469.890691 s，dt 均值 0.4127 s，重复时间戳 3 处；.prt 248,346 B @2026-12-26 15:13:05；exports @2026-12-24 21:37:31。
