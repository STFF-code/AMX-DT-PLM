# signals —— 三方信号总表（v4.2，2026-12-29：SG-05/07/09 按 HMI v2 解绑同步；D8200/D8420/D8434 改为手册已核/实机未验；地址/数值/缩放未变）

> v4（2026-12-28 深夜）：按新 PLC 程序 `PLC_code.txt` 重写。v4.1（2026-12-29）：仅同步 SG-16/17/36 的说明性字段（PV/心跳与 `PlcThermalSim.cs` 一致），信号地址、数值、缩放均未改。v4.2（2026-12-29）：SG-05/07/09 的 direction/source/verified 改为“HMI v2已解绑（PLC 内部逻辑输入；Unity 虚拟面板保留字段、默认只读）”；D8200/D8420/D8434 状态改为“手册已核、实机未验”；地址、数值、缩放均未改。

> 配套：`plc/PLC_code.txt`（2026-12-28 22:24:43 版 .gxw 的指令表，130 条 / 步 0~458）、`plc/README.md`、`nx-mcd/exports/manifest.json`（13 信号 / 10 映射）、`docs/HMI/HMI界面注释说明.md`、Unity `Assets/Script/PlcLink/*.cs`。
> **唯一权威 = `signal_map.csv`**；本页只解释。

## 表结构（14 列，**59 条** SG-01~SG-59）

| 列 | 说明 |
|---|---|
| `signal_id` | `SG-NN` |
| `area` | `频率`(3) / `电机控制`(10) / `温度/PI`(24) / `定时器`(6) / `内部继电器`(4) / `输出`(8) / `通讯`(1) / `MCD 本地`(3) |
| `name` / `meaning` | 中文名 / 做什么（含 `PLC_code.txt` 步号） |
| `direction` | 谁写谁读 |
| `modbus_type` | `coil`（线圈 N⇄M N）/ `holding`（保持寄存器 N⇄D N）/ `local`（MCD 本地，不映射 Modbus）/ `—`（非 Modbus：Y 输出、T 定时器） |
| `modbus_addr` | **0 基地址 = 软元件号**（D301→301；M10→10） |
| `plc_device` | 软元件（M/D/Y/T） |
| `mcd_signal` | MCD 信号名：只读 PLC 镜像 10 个（`plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22` + `plc_hz_drive / plc_hz_feed / plc_hz_spool`）；MCD 本地 3 个（`btn_motion / btn_stop / btn_reset`） |
| `unity_member` | Unity 字段（`类.字段=默认值`） |
| `unit` / `scale` | 单位 / 换算（Hz→°/s：0.225 = 360/1600） |
| `source` | 证据：`PLC_code.txt` 步号 / 源码 / 导出物 |
| `verified` | `新程序步号已核` / `MCD 映射已核（2026-12-28 manifest）` / `HMI v2已解绑` / `实测` / `待核`… |

## 这一版改了什么（v3 58 条 → v4 59 条）

2026-12-28 22:24 的 `print-head.gxw` 把旧程序（388 步，三菱 `PID` 指令 + RD3A + 加热门控）整体换成：**自定义增量式 PI + PWM + 心跳看门狗**；旧 `program_ladder.txt` / `program_notes.md` 已移除。信号表随之重写：

- **删除**（新程序里已不存在）：`D0 / D150 / D1 / D151 / D9 / M20`（RD3A 读取节拍与设定/下限）、`D5 / D155 / D62 / D212 / D6 / D156`（温差/阈值/上一秒温度）、`M90 / M93 / M240 / M243`（加热门控）、`T0 / T3 / T10 / T12 / T13`（旧加热时基）、`D10~D38` 与 `D160~D188`（PID 参数区）。
- **新增/改名**：
  - 温度：`D4`（路1 SV 铜圈/熔腔，初始 3200）、`D154`（路2 SV 加热棒/树脂预热，初始 3100）；`D2`/`D152`（PV）；`D100`/`D250`（输出百分比 0..100 %）；PI 中间量 `D320~D331`（路1）、`D340~D351`（路2）；`D402`（心跳输入，外部写；Unity 仅当 `mirrorToPlc=true` 且 `mirrorHeartbeat=true` 才写）/ `D403`（上次心跳）；`T21 K30`（3.0 s 看门狗）、`T20 K10`（1 s 采样）、`T200 K100` / `T201 K100`（10 ms 时基 → 1.0 s PWM 周期）。
  - 输出：`Y000` = 铜圈发热（`T200 < D100` 导通，占空比 = D100/100）；`Y007` = 加热棒（`T201 < D250`）。
  - 电机：`M0 = M100 ∧ ¬T21`（M100 总控/PID 总使能，来自 HMI；`M0=0` 时清 PI 状态与输出）；`M19` **快速进丝**并入射管轴2 支路：`((M12∨M21)∧¬T1 ∨ M19) ∧ ¬M18 → PLSY D302→Y003`。
  - 电机/脉冲逻辑本身不变（仅步号顺移：`M22→M21` 步 379~380；`M16→M17` 步 381~382；`M17∧T11>20→M18` 步 383~389；轴1 PLSY 步 390~393；Y005 步 400~402；轴2 PLSY 步 403~408；Y006 步 415~417；`T1 K5` 步 418~419；`T11 K150` 步 422~424；`M14→PLSY D303→Y002` 步 427~428；`M15→Y004` 步 435~436）。
- **不变**：频率 `D301/D302/D303`、电机/方向/暂停/双电机线圈、MCD 13 信号（10 映射 + 3 本地）、通讯 `M8411 → D8200/D8420/D8434`。
- **Unity 侧**（默认只读）：`PlcThermalSim` 默认 `usePlcPower=true`，读 `D2/D152`（PV）、`D4/D154`（SV）、`D100/D250`（MV，满量程 100）→ 只作两节点一阶热模型与 HUD 显示；**默认不回写温度、默认不写心跳**：`mirrorToPlc` 默认 `false` → `MirrorTemps()` 首行 `if (!mirrorToPlc || link == null || !link.IsFresh(1.0f)) return;` → 不写 `D400/D401`、不写 `D402`（`mirrorHeartbeat` 默认 true 但同受该门控）。仅当 `mirrorToPlc=true` 时才写 `D400/D401`（模拟温度镜像）与 `D402`（心跳）；代码注释明确“**不要写入 D2/D152**”。`PlcBevelDriver` 读 `D301/D302/D303`、`M10/M12/M14`、`M18` 门控、`M19` 快进、`M22` 双电机。`PlcMotorPanel` 可写 `M100/M10/M12/M14/M19/M16/M22/M11/M13/M15`（其中 M11/M13/M15 已从 HMI 弃用，Unity 虚拟面板保留字段、`hmiWriteEnabled` 默认 false 只读）、`D301/D302/D303/D4/D154`（写总开关 `hmiWriteEnabled` 默认 false=只读）。`PlcHmiBridge` 仍是臂演示状态机（按钮来自 MCD 本地 `btn_*`；`M16=1` 冻结臂演示）。

## 仍然待核 / 待修（不装懂）

- **温度 PV（`D2`/`D152`）**：实机 AD 未接时读 0；量纲按 `PLC_code.txt` 注释为 **0.1 ℃**（3200 = 320.0 ℃）。**Unity 默认不回写温度、默认不写心跳**（`PlcThermalSim.mirrorToPlc=false`；见上）；开启 `mirrorToPlc=true` 后回写 `D400`/`D401`（模拟温度镜像）+ `D402` 心跳，是否把 `D400`/`D401` 作为 PLC 的 PV 接入待按报告 4.4.1 实施验证。注：`signal_map.csv` 的 SG-16/17/36 说明性字段已按本 README 与 `PlcThermalSim.cs` 代码口径同步（2026-12-29；不改地址/数值/缩放）。
- `D8200 / D8420 / D8434` 语义已据《FX3U-M32M系列产品手册 V1.0》§5.2.2 核对（RS485 切 Modbus RTU 从站 / 9600,8,N,1 / 站号 1）；**实物 PLC 当前固件是否接受、保存并执行该配置，待实机验证**。`Y004` 含义；轴3（`D303→Y002`，纤维料盘）是否已接线仍待核。
- 新自定义 PI 实测效果（输出是否还会为负/不升温、1 s 一拍是否够）——待上机验证；旧报告说旧 PID 有负输出缺陷，新程序已加 0~1000 钳位。

改 PLC 程序 / Unity 脚本 / MCD 导出后：**同批更新本表**（走 `plm.ps1 change`）。
