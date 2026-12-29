# hmi · HMI 触控屏工程（AMX SmartManager Pro）

> 状态：**HMI 工程 v2 已更新并重新编译**（2026-12-28 19:40–19:48）；v2 U 盘负载已生成；**实物 AMX-MT070IE 已接入并实际写入 M100、D4 等（2026-12-28 晚，tut-plc 探针）**；屏面为 v2 样式（7 开关/5 设定/4 只读/2 指示灯）；**实物屏的接入接口（TCP 或 RS485 COM3）、屏内工程版本与对 22:24 现行 PLC 程序的端到端联调尚无归档证据**；21:41 的 111 条版 PI 闭环台架验收（模拟 PV）完成
> `signals/signal_map.csv`作为统一父数据来源，本文件做导航与要点。
>
> **版本权威**：本页为现行 v2 控件权威；`docs/HMI/HMI界面注释说明.md`、`docs/HMI/HMI实现方案与纯PC实验指南.md` 为 v1 历史记录（已加版本横幅）。界面注释沿“PID”习惯称谓，现行 PLC 程序实际为增量式 PI（见 `plc/README.md`）。

## 目录

| 路径 | 内容 |
|---|---|
| `HMI工程/AMX_HMI_MotorPanel_TCP.hmi` / `.exhmi` | PC 在线模拟 / TCP 调试版：**MODBUS TCP/IP（Zero-based）192.168.1.18:502，站号 1**；已加中文界面注释；**v2 删除弃用控件并重排，已保存/编译（19:48）** |
| `HMI工程/AMX_HMI_MotorPanel_RS485_COM3.hmi` / `.exhmi` | RS485 COM3 变体：**MODBUS RTU，9600, 8, N, 1，站号 1**；实物屏已接入并实际写入 M100、D4 等（12-28 晚，探针）；接入接口（TCP/RS485）与屏内版本待归档；**v2 已保存/编译（19:40）** |
| `USB拷贝_RS485_COM3_注释/project.exhmi` | **v2 U盘/SD卡下载资料**，由 SmartManager 从带注释的 RS485 工程生成，直接复制到 FAT32 U 盘根目录；哈希与 RS485 `.exhmi` 一致 |
| `HMI工程/**/*.bak`、同名子目录 | 组态软件自动备份 |

## 屏上实际绑定的控件（TCP/RS485 两版同界面）

**第1排 · 工艺使能 / 运动开关**（位状态切换开关：点一次翻转并保持）

| 控件 | PLC 地址（0 基） | 含义 |
|---|---|---|
| 总控 / 温控总使能（界面注释沿“PID”习惯称谓，实际为增量式 PI） | **M100** | `M100 → M0`：两路温控 PI 使能 |
| 搅拌（熔腔搅拌电机） | **M10** | 轴1：`(M10 ∨ M21) ∧ ¬M18 → PLSY D301 → Y001` |
| 送料（树脂送料电机） | **M12** | 轴2：`(((M12 ∨ M21) ∧ ¬T1) ∨ M19) ∧ ¬M18 → PLSY D302 → Y003` |
| 料盘（纤维料盘电机） | **M14** | 轴3：`M14 → PLSY D303 → Y002`（不受暂停门控） |
| 快进（快速进丝） | **M19** | 轴2 的 OR 支路（绕过 T1，仍受 M18 限制；速度仍用 D302） |

**第2排 · 暂停 / 双电机（v2 只保留两项，居中排列）**

| 控件 | 地址 | 含义 |
|---|---|---|
| 打印暂停 | **M16** | `M16 → M17 → T11(15 s) → M18`：暂停门控 Y001/Y003 |
| 双电机 | **M22** | `M22 → M21`：两轴支路并联使能 |

> **v2 弃用说明**：M11、M13、M15 的功能逻辑不明确，已从 HMI 删除对应开关及文字标签，HMI 不再向这三个位写值；PLC 程序内的相关软元件/逻辑本次未改动。Unity 虚拟面板 `PlcMotorPanel` 仍保留这三个字段（`dir1Coil=11`/`dir2Coil=13`/`aux15Coil=15`），写总开关 `hmiWriteEnabled` 默认 false（只读），勾选后才可写。

**第3排 · 可编辑设定值（4x 保持寄存器，写 PLC）**

| 控件 | 地址 | 单位 |
|---|---|---|
| 搅拌频率 | **D301** | Hz（1 Hz ≈ 0.225 °/s） |
| 送料频率 | **D302** | Hz |
| 料盘频率 | **D303** | Hz |
| 铜圈目标（PID SV 路1） | **D4** | 0.1 ℃（3200 → 320.0 ℃；量纲待核） |
| 加热棒目标（PID SV 路2） | **D154** | 0.1 ℃（3100 → 310.0 ℃） |

**第4排 · 只读监视**：D2（铜圈实测 PV）、D100（铜圈 MV）、D152（预热实测 PV）、D250（加热棒 MV）、M17 / M18 指示圆灯。

## 架构

```
HMI（本目录工程，Modbus TCP/RTU 客户端）──写──▶ PLC 真实输入（v2）：M100/M10/M12/M14/M19/M16/M22 + D301/D302/D303/D4/D154（M11/M13/M15 已从 HMI 弃用）
PLC 程序（plc/PLC_code.txt，130 条指令/459 步）──逻辑──▶ M21/M17/M18/T1/T11、自定义增量式 PI + PWM + 看门狗、PLSY → Y001/Y003/Y002、Y000/Y007
Unity（PlcLink/PlcBevelDriver/PlcHmiBridge/PlcThermalSim）──只读──▶ 同上述 M/D，驱动孪生模型
NX MCD（NxTrajectoryBehavior.cs，PlcMode=true）──只读──▶ plc_m10…plc_m22 + D301/D302/D303（MCD 内部以 plc_hz_drive/feed/spool 映射）
```

- **Unity 默认只读**：`PlcMotorPanel.hmiWriteEnabled` 默认 `false`；避免与外部 HMI 同时写同一批位。`PlcPrintBridge` 及其 D7100 打印桥协议已删除。
- **MCD 只读镜像**：`plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22`（线圈）+ `plc_hz_drive/feed/spool`（保持寄存器 301/302/303）；机械臂六轴作为本地演示（`btn_motion/btn_stop/btn_reset` 为 MCD 本地信号，不映射 Modbus）。