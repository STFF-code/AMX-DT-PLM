# hmi · HMI 触控屏工程（AMX SmartManager Pro）

> 状态：**HMI 工程已建立并编译**（2026-12-28 从会话工作区整体迁入本目录）。真实触屏到货/接屏实测前，PC 在线模拟（MODBUS TCP）已可用。
> 权威表仍是 `signals/signal_map.csv`；本文件只做导航与要点。

## 目录

| 路径 | 内容 |
|---|---|
| `HMI工程/AMX_HMI_MotorPanel_TCP.hmi` / `.exhmi` | PC 在线模拟 / TCP 调试版：**MODBUS TCP/IP（Zero-based）192.168.1.18:502，站号 1**；已加中文界面注释并保存编译（2026-12-28 07:06） |
| `HMI工程/AMX_HMI_MotorPanel_RS485_COM3.hmi` / `.exhmi` | RS485 COM3 变体：**MODBUS RTU，9600, 8, N, 1，站号 1**（07:13 编译）；未接真实屏/串口实测 |
| `HMI界面注释说明.md` | 21 个控件注释 + 标题改版说明（**控件 ↔ PLC 地址对照看这份**） |
| `HMI实现方案与纯PC实验指南.md` | 纯 PC 在线模拟、RS485 配置（指南 §5.2）与实测方法 |
| `HMI软件理解报告.md` | SmartManager 软件/宏/工程结构理解报告 |
| `附录-Macro内建函数速查.md` | 宏内建函数速查附录 |
| `截图/` | 在线模拟取证（`运行截图_TCP在线模拟*.png`）、界面编辑器预览 |
| `HMI工程/**/*.bak`、同名子目录 | 组态软件自动备份 —— `.gitignore` 的 `*.bak` 规则已排除，不进库 |

## 屏上实际绑定的控件（2026-12-28，TCP/RS485 两版同界面）

**第1排 · 工艺使能 / 运动开关**（位状态切换开关：点一次翻转并保持）

| 控件 | PLC 地址（0 基） | 含义 |
|---|---|---|
| 总控 / PID 总使能 | **M100** | `M100 → M0`：两路温控 PID 使能（不是普通照明按钮） |
| 搅拌（熔腔搅拌电机） | **M10** | 轴1：`(M10 ∨ M21) ∧ ¬M18 → PLSY D301 → Y001` |
| 送料（树脂送料电机） | **M12** | 轴2：`(((M12 ∨ M21) ∧ ¬T1) ∨ M19) ∧ ¬M18 → PLSY D302 → Y003` |
| 料盘（纤维料盘电机） | **M14** | 轴3：`M14 → PLSY D303 → Y002`（不受暂停门控） |
| 快进（快速进丝） | **M19** | 轴2 的 OR 支路（绕过 T1，仍受 M18 限制；速度仍用 D302） |

**第2排 · 暂停、方向与辅助**

| 控件 | 地址 | 含义 |
|---|---|---|
| 打印暂停 | **M16** | `M16 → M17 → T11(15 s) → M18`：暂停门控 Y001/Y003 |
| 双电机 | **M22** | `M22 → M21`：两轴支路并联使能 |
| 方向1 / 方向2 / 辅助输出 | **M11 / M13 / M15** | → Y005 / Y006 / Y004（语义部分待核） |

**第3排 · 可编辑设定值（4x 保持寄存器，写 PLC）**

| 控件 | 地址 | 单位 |
|---|---|---|
| 搅拌频率 | **D301** | Hz（1 Hz ≈ 0.225 °/s） |
| 送料频率 | **D302** | Hz |
| 料盘频率 | **D303** | Hz |
| 铜圈目标（PID SV 路1） | **D4** | 0.1 ℃（3200 → 320.0 ℃；量纲待核） |
| 加热棒目标（PID SV 路2） | **D154** | 0.1 ℃（3100 → 310.0 ℃） |

**第4排 · 只读监视**：D2（铜圈实测 PV）、D100（铜圈 MV）、D152（预热实测 PV）、D250（加热棒 MV）、M17 / M18 指示圆灯。

## 架构（谁写谁读）

```
HMI（本目录工程，Modbus TCP/RTU 客户端）──写──▶ PLC 真实输入：M100/M10/M12/M14/M19/M16/M22/M11/M13/M15 + D301/D302/D303/D4/D154
PLC 梯形图（plc/program-ladder）──逻辑──▶ M21/M17/M18/T1/T11、PID、PLSY → Y001/Y003/Y002、Y000/Y007
Unity（PlcLink/PlcBevelDriver/PlcHmiBridge/PlcThermalSim）──只读──▶ 同上述 M/D，驱动孪生模型
NX MCD（NxTrajectoryBehavior.cs，PlcMode=true）──只读──▶ plc_m10…plc_m22 + D301/D302/D303（MCD 内部以 plc_hz_drive/feed/spool 映射）
```

- **Unity 默认只读**：`PlcMotorPanel.hmiWriteEnabled` 默认 `false`（v8 起）；要 Unity 面板当 HMI 才勾选，避免与外部 HMI 同时写同一批位。`PlcPrintBridge` 及其 D7100 打印桥协议已删除。
- **MCD 只读镜像**：`plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22`（线圈）+ `plc_hz_drive/feed/spool`（保持寄存器 301/302/303）；机械臂六轴是本地演示（`btn_motion/btn_stop/btn_reset` 为 MCD 本地信号，不映射 Modbus）。
- ⚠️ **旧的 M600–M603 / D7100–D7105 是早期预留草案，已废弃**（梯形图从未引用；Unity 的 PlcHmiBridge/PlcPrintBridge 旧版已重写/删除）。屏到货后按本页地址配即可，无需改 PLC 程序。

## 备注

- 屏也是 Modbus TCP 客户端；PLC 502 只作服务器，连接路数手册写 2 路（另一本写 4 路）——**HMI + Unity + MCD 同时在线前先实测路数**，GX Works2 在线调试时注意别挤掉长连接。
- RS485 路（COM3）需 PLC 侧先按梯形图步 387/394/401 配好从站参数并断电重启，且**未接实物实测**；优先用 TCP 路。