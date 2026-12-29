# 数据血缘：设计参数的一生

> **用途**：回应大赛「使设计数据贯穿于产品生命周期（PLM）」——这张表逐行证明：一个参数**从哪产生、被哪些阶段引用、最后有没有影响下一版设计**。评审问「你们的数据是改完就丢吗」，翻这一页就够了。
> **只登记对作品性能有显著影响的 7 个核心参数**。
> **填表纪律**：①「①产生」必须指到仓库里的真实文件/字段；还没有就写 `待建` 并写清缺什么 ②不知道写 `待定`/`未接入`，**不许留空** ③变量名与 PLC/MCD/Unity 里的**一字不差**。
> **修订记录**：2026-12-29 v6——按 `unity/Assets/twinModel-roboticArm.unity` 场景序列化值更正：脚本默认 `mirrorToPlc=false`（D400/D401），但入库场景 `mirrorToPlc=1`、`mirrorChamberReg=2`、`mirrorResinReg=152`，写 D2/D152 模拟 PV 并按默认 `mirrorHeartbeat=true` 写 D402 心跳（台架验收配置；真实加热前须关闭或改独立寄存器）；v5 的脚本默认口径已由 v6 取代。2026-12-28 v4——按新 PLC 程序（`plc/PLC_code.txt`，2026-12-28 22:24:43 版，130 条指令 / 步 0~458）重写第 1、2、3 行：温度改为**自定义 PI**（D320~D331 / D340~D351）+ **PWM**（T200/T201）+ 看门狗（D402/D403、T21）；v3（2026-12-27）：按旧梯形图文本（388 步，已由新程序替换）重写第 1~3 行；v2：把 v1 里与真实工程无关的占位变量名全部换成实有信号/字段。信号全表见 `signals/signal_map.csv`。

## 一、贯穿链（本仓库实际版）

```
MBD 模型（mbd/EXE-001~003，几何/公差/材料）
      ↓ 设计依据
工艺参数：process/01-打印工艺/打印链默认参数.md；可复用参数在 tools/print-pipeline/profiles.json（界面“参数配置”）。切片临时配置落 %TEMP%\print-pipeline-<guid>\ 并在切片后删除，不再使用 output/config/<零件>.config.json
           └→ tools/print-pipeline 生成轨迹 traj_*.csv
      ↓ 轨迹 × PLC 频率
NX MCD（cad/nx-parts/0复合材料打印机械臂.prt：17 刚体/13 铰链/3 速度控制/6 位置控制/4 齿轮/13 信号；2026-12-28 导出）
      ↓ Modbus TCP（0 基；线圈 N⇄M N，保持寄存器 N⇄D N）
PLC 程序（plc/print-head.gxw ↔ plc/PLC_code.txt，459 步：D301/D302/D303 → Y001/Y003/Y002 PLSY；自定义 PI 两路（D320~D331 / D340~D351）→ D100/D250 → PWM（T200/T201）→ Y000 铜圈 / Y007 加热棒；看门狗 D402/D403、T21 K30 → M0 = M100 ∧ ¬T21）
      ↕ 同一 Modbus（HMI / Unity / NX MCD 均为客户端，PLC 为服务器）
Unity 场景（Assets/Script/PlcLink/*：PlcLink、PlcBevelDriver、PlcHmiBridge、PlcThermalSim、PlcMotorPanel、PlcModbusClient；Assets/Script/TrajectoryPlayer 等）
      ↓ 实测
实验数据 experiments/（2026-12-28 已汇入：MBD 标注 / PLC-HMI / NX-MCD / Unity / 逆解与打印管线）
      ↓ 结论
下一版设计（rev A01→A02，记 plm/changes/CHG-*.md + plm/baselines/BL-*.yaml）
```

## 二、核心参数血缘表

| # | 参数 | 单位 | ①产生（源文件/字段） | ②设计依据 | ③MCD 变量 | ④Unity 变量/字段 | ⑤PLC 信号（软元件/步号） | ⑥验证实验 | ⑦第二阶段决策 | 责任 |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 融腔温度 T_melt | 0.1 ℃（PLC 指令注释） | PLC 目标温度：路1 铜圈/熔腔 `D4`=3200、路2 加热棒/树脂预热 `D154`=3100（M8002 初始化，步 1/6；HMI 写、PlcThermalSim 读） | 树脂熔融窗口（牌号待定） | 未建模（MCD 13 信号中无温度；热工不镜像进 MCD） | PlcThermalSim：`usePlcPower=true`，PV `D2`/`D152`、SV `D4`/`D154`、MV `D100`/`D250`（场景 `mirrorToPlc=1` 写 D2/D152 模拟 PV、D402 心跳）（功率来源，仅热模拟显示）；默认 `mirrorToPlc=false` 不回写；开启后写 `D400`/`D401`+`D402` | SV `D4`/`D154`；PV `D2`/`D152`；**自定义 PI**：`D320`（OUT1，0.1%）/`D340`（OUT2）→ 百分比 `D100`/`D250`（0..100 %）；**PWM**：`T200<D100 → Y000`（铜圈发热）、`T201<D250 → Y007`（加热棒）；使能 `M0 = M100 ∧ ¬T21`；心跳 `D402`/`D403`、`T21 K30`=3.0 s（步 56~76 / 122~378） | 待补（`experiments/`）；实机 AD 未接时 PV（`D2`/`D152`）读 0；Unity 默认不回写温度/心跳（`mirrorToPlc=false`） | 温度窗口→浸润质量/拉丝缺陷 → 调温策略 | 罗雨田 |
| 2 | 锥齿轮1频率（轴1 驱动）f_drive | Hz | 运行设定：HMI 写 `D301`（docs/HMI/HMI界面注释说明.md）；Unity 只读；MCD 信号 `plc_hz_drive` | 挤出量 Q≈k·f；EXE-002 几何 | `plc_hz_drive` → `SPD_DRIVE`（2026-12-28 导出已核） | `PlcBevelDriver.bevelSpeedRegister=301`；0.225°/s per Hz（360/1600） | **`D301`**（Modbus 301）→ `PLSY D301 K0 Y001`；启动 `(M10 或 M21) 且 非M18`（步 390~393） | 实测写 300 读回 300；`D301=D302=5、M10=M12=1` 保持 36.35 s（旧版 Unity 写通路；2026-12-28 起 HMI 写、Unity/MCD 只读） | 转速→共混均匀度/纤维损伤 → 转速窗口 | 团队 |
| 3 | 送料齿轮2频率（轴2 送料）f_feed | Hz | 运行设定：HMI 写 `D302`；`D303` 料盘（M14，`plc_hz_spool`→`SPD_SPOOL`）；Unity 只读；MCD 信号 `plc_hz_feed` | 送料量匹配挤出量；`D302` 与 `D301` 关系 | `plc_hz_feed` → `SPD_FEED`（2026-12-28 导出已核） | `PlcBevelDriver.gearSpeedRegister=302` | **`D302`**（Modbus 302）→ `PLSY D302 K0 Y003`；启动 `(M12 或 M21) 且 非T1 且 非M18`（步 403~408；M19 快速进丝并支路绕过 T1、仍受 M18 限制）；`非T1→T1 K5`（步 418~419） | 同上实测 | 送料/驱动转速比→出料稳定性 | 团队 |
| 4 | 第六轴进给速度 v_tcp | mm/s | `tools/print-pipeline` 生成的轨迹 `traj_*.csv`（时间—关节角序列） | KUKA 速度上限 + 轨迹曲率 | `POS_J1`~`POS_J6`（6 位置控制，轨迹驱动） | `TrajectoryPlayer`（`speed` 倍率，读 traj CSV） | 无 PLC 信号（不走 PLC；MCD 虚拟轴） | 待补 | 节拍/层间热积累 | 团队 |
| 5 | 层高 h_layer | mm | `tools/print-pipeline/README.md` §参数默认值：`layer_height` 0.2、`bead` 1.5、`hatch` 1.2、`step` 0.76（process/01-打印工艺/打印链默认参数.md） | 喷嘴直径（待确认） | 未建模 | `TrajectoryPlayer` 播放的轨迹 | 无 | 试打印件（待补） | 外观/尺寸精度/时间 | 团队 |
| 6 | 碳纤维张紧力 F_tension | N | 待建 `process/`（机械设定：EXE-001 滚轮 + 滚轮弹簧 EXE-108） | EXE-001 张紧机构几何 | 未建模（无张力信号） | 无 | 无闭环信号（人工设定） | 打印件拉伸强度（待补） | 纤维伸直度/含胶量 | 团队 |
| 7 | 加压压力 p_press | MPa | 待建 `process/`（机械/结构决定，无传感器） | 浸渍压力窗（防树脂反溢/防空隙） | 未建模 | 无 | 无 | 待补（孔隙率） | 孔隙率与层间结合 | 团队 |

> `未建模` / `未接入` / `待补` 不是偷懒——就是当前真实状态。每补一格，在 `plm/changes/` 记一条变更，这是报告里最值钱的素材。

## 三、怎么用这张表（反向查）

- **从参数找零件**：`grep -n "EXE-002\|D301" plm/parts/EXE-002.yml`、`grep -rn "D301" --include=*.cs unity/`、`grep -n "D301" plc/PLC_code.txt`。
- **从信号找三方**：`signals/signal_map.csv`（SG-01~SG-59；列 `plc_device` / `mcd_signal` / `unity_member` / `verified`）。
- **看某参数改过几版**：`plm/changes/CHG-*.md`；当前基线指纹：`plm/baselines/BL-*.yaml`（含模型 sha256）。
- **PLC 程序细节**：`plc/README.md`（结构化摘要，含步号）↔ `plc/PLC_code.txt`（指令表纯文本，130 条 / 459 步）↔ `plc/print-head.gxw`（原件）。
