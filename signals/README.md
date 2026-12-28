# signals —— 三方信号总表（v3，2026-12-28 按 HMI 工程 + NX-MCD v3 导出 + Unity v8 重写）

| 文件 | 内容 |
|---|---|
| `signal_map.csv` | **唯一权威**：**58 条**（SG-01~SG-58）信号/寄存器/软元件对照 |

列（14 列）：

| 列 | 说明 |
|---|---|
| `signal_id` | `SG-NN`，引用用 |
| `area` | 分区：`频率`(3) / `电机控制`(7) / `内部继电器`(12) / `温度/PID`(19) / `输出`(8) / `定时器`(5) / `通讯`(1) / `MCD 本地`(3) |
| `name` / `meaning` | 中文名 / 做什么（含梯形图步号依据） |
| `direction` | 谁写谁读 |
| `modbus_type` | `coil`（线圈 N⇄M N）/ `holding`（保持寄存器 N⇄D N）/ `local`（MCD 本地信号，不映射 Modbus）/ `—`（非 Modbus，如 Y 输出、T 定时器） |
| `modbus_addr` | **0 基地址 = 软元件号**（D301 → 301；M10 → 10） |
| `plc_device` | 软元件（M/D/Y/T） |
| `mcd_signal` | MCD 信号名（`nx-mcd/exports/signals.csv` 的 13 个之一）：`plc_m10/12/14/16/18/19/22`、`plc_hz_drive/feed/spool`、`btn_motion/stop/reset`；空 = MCD 未建模 |
| `unity_member` | Unity 脚本字段（`类.字段=默认值`） |
| `unit` / `scale` | 单位 / 换算 |
| `source` | 证据来源（梯形图步号 / 源码文件 / 导出物 / 实测记录） |
| `verified` | `梯形图已核` / `梯形图已核＋实测` / `MCD 映射已核（2026-12-28 manifest）` / `待核`… |

## 架构（2026-12-28 起）

```
HMI（hmi/ 工程，Modbus TCP/RTU 客户端）
  写 → M100 M10 M12 M14 M19 M16 M22 M11 M13 M15（线圈）+ D301 D302 D303 D4 D154（保持寄存器）
       ↓
PLC 梯形图（plc/print-head.gxw）：M100→M0；M22→M21；M16→M17→T11(15s)→M18；PLSY D301/D302/D303→Y001/Y003/Y002
  读（只读）→ Unity：PlcLink 轮询 → PlcBevelDriver v3（齿轮/料盘角速度）、PlcThermalSim（D100/D250→温度显示）、PlcHmiBridge v7（臂演示状态机）
  读（只读）→ NX MCD v3：plc_m10…plc_m22 + plc_hz_drive/feed/spool（MCD 是 Modbus TCP 客户端，只读镜像，不写 PLC）
```

- **HMI 写的是真实 PLC 输入**（M100/M10/M12/M14/M19/M16/M22/M11/M13/M15，D301/D302/D303/D4/D154）；**Unity 默认只读**（`PlcMotorPanel.hmiWriteEnabled=false`；仅勾选后 Unity 面板才写）。
- **MCD 只读**：`plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22`（线圈）+ `plc_hz_drive / plc_hz_feed / plc_hz_spool`（保持寄存器 301/302/303）；另有 3 个 MCD 本地信号 `btn_motion / btn_stop / btn_reset`（不映射 Modbus）。
- **已废弃**：M600~M603（旧“HMI 四按钮”）与 D7100~D7105（旧 PlcPrintBridge 打印桥）——梯形图从未引用，Unity 旧版已重写/`PlcPrintBridge` 已删除。`signal_map.csv` 里不再保留这两组。

## 2026-12-28 本轮修订

- 删除旧 SG-01~04（M600~M603）、SG-26~31（D7100~D7105）共 10 行。
- 频率 D301/D302/D303：`mcd_signal` = `plc_hz_drive / plc_hz_feed / plc_hz_spool`；Unity 字段 = `PlcBevelDriver.bevelSpeedRegister / gearSpeedRegister / spoolSpeedRegister`。
- M10/M12/M14/M16/M18/M19/M22：`mcd_signal` = `plc_m10 / plc_m12 / plc_m14 / plc_m16 / plc_m18 / plc_m19 / plc_m22`；Unity 字段同步（PlcBevelDriver v3 / PlcHmiBridge v7）。
- 新增 **M19 快速进丝**（原表漏列；步353 `M19` 为 Y003 的 OR 支路）；新增 3 条 **MCD 本地** 行（btn_motion / btn_stop / btn_reset）。
- 温度/PID：Unity `PlcThermalSim` 读 D2/D152（PV）、D100/D250（MV）、D4/D154（SV）已标在 `unity_member`；D4/D154 由 HMI 写。
- 证据：`nx-mcd/exports/manifest.json`（contract：`required_signals_plc_missing: []`、`obsolete_signals_present: []`、10 条 SignalMappingConnections 全在）、`nx-mcd/exports/signals.csv`、`hmi/HMI界面注释说明.md`、`unity/Assets/Script/PlcLink/*.cs`。

## 仍未定 / 待核（不做假账）

- **待定（第二阶段再说）**：温度量纲是否 0.1 ℃；第三轴（D303→Y002、M14）是否实机接线。
- **待核**：T10/T12/T13 的用意、D8200/D8420/D8434 的语义、Y004 的含义；M100 现在有 HMI 写（“总控/PID 总使能”）但梯形图里没有别的来源说明。
- **实测状态**：D301/D302 写 300 读回 300、M10/M12 站稳 36 s 是旧版 Unity 写通路时测的；2026-12-28 之后改由 HMI 写、Unity/MCD 只读，**三方同时在线（HMI+Unity+MCD）的连接路数未实测**（手册 2 路 / 另一本 4 路）。

改 PLC 程序 / HMI / Unity 脚本 / MCD 信号后，**同批更新本表**（走 `plm.ps1 change`）。