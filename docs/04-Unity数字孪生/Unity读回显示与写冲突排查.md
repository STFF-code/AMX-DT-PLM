# P21 · v8：HMI 读回显示增强 + "Unity 是否劫持 PLC" 排查

> 2026-12-28。背景：HMI 方向智能体的 SmartManager 在线模拟器做实验时，Unity Play 的模型没有相应表现。怀疑①Unity 脚本劫持 PLC ②HMI 模拟器没写进 PLC。同时要求 HMI 增加读回显示（传感器温度等）。

## 一、结论先说：Unity 确实会在两个时刻写 PLC（v7 实测场景值）

**只读代码审计**（`Assets\Script` 全 grep `RequestWrite|WriteSingle|WriteMultiple`）：
- **写控制地址（M10/M12/M14/M16/M19/M22/M11/M13/M15/M100 + D301/D302/D303/D4/D154）的只有 `PlcMotorPanel.cs`**。
- `PlcHmiBridge.cs v7`、`PlcBevelDriver.cs v3`、`PlcThermalSim.cs` 全部只读，不写。
- `PlcPrintBridge.cs` 只写 `D7102/D7103/D7104/D7105`（另带 `mirrorPauseToPlc` 可选写 M16，场景里 `mirrorPauseToPlc: 0`→ 不写）。
- `PlcLink.cs` 只有被 `RequestWrite*` 调用的队列写；自身不产生写入。

**但场景（`twinModel-roboticArm.unity`，mtime 04:33:58）里 `PlcMotorPanel` 的序列化值是**：
```
mainEnable: 0  bevelOn: 0  gearFeedOn: 0  fiberSpoolOn: 0  fastFeedOn: 0  paused: 0  dualMotorOn: 0 ...
bevelHz: 300   ringTarget: 3200   rodTarget: 3100
applyOnStart: 1      stopMotionOnDisable: 1
```
v7 的 `PlcMotorPanel.Update()` 在首次连上 PLC 时执行 `WriteAll()`：
- 写 **M100=M10=M12=M14=M16=M19=M22=M11=M13=M15=0**；
- 写 **D301=D302=D303=300、D4=3200、D154=3100**。
退出 Play（OnDisable，`stopMotionOnDisable=1`）时又写 **M10/M12/M14/M16/M19/M22/M11/M13/M15=0**（不写 M100）。

⇒ **可能①部分成立**：
- 如果 HMI 模拟器先拨好开关、再让 Unity 进入 Play → **Unity 一启动就把全部控制位清零、把 D154 改回 3100、D301–303 改回 300** → HMI 的设定被抹掉，看起来"没反应"。
- Unity **退出 Play** 时也会把运动线圈清零（HMI 若还开着，开关回读会全灭）。
- **持续劫持？没有**：Play 稳定后，`PlcMotorPanel` 只在 **Unity 面板字段变化** 时才写；外部 HMI 写后 Unity 的字段/缓存不变 → 不会回写覆盖。`PlcHmiBridge/PlcBevelDriver` 只读响应。所以只要"Unity 先 Play 且不碰 Unity Inspector 面板"，HMI 写入应能保持并被模型看到。
- 另：旧 `PlcHmiBridge v4` 的 M600–M603/D7100 逻辑在 v7 已不存在；当前没有别的写入口。

### 现场只读探测（我刚刚直接跑的 Modbus 只读，无写入）
```
D4=3200  D154=2428   D301=300 D302=300 D303=300
D2=0 D152=0 D100=0 D250=0
M0..M31 全 0（含 M10/M12/M14/M16/M17/M18/M19/M22/M100）  M600..615 全 0
D7105=225（1.5 s 后再读仍 225 → Unity 当前不在 Play；该值是上次心跳残留）
```
- **D154=2428 ≠ Unity 默认 3100** → 说明有一条外部写入（很可能是 HMI 数值框）成功落到 PLC 并保留了下来；**数值写入通路是通的**。
- 所有 M 位为 0：可能因 Unity 停 Play 的 `OnDisable` 清零（若 HMI 曾拨 M10/M12/M14…）——不能据此判断 HMI 开关没写；M100 未被 OnDisable 清，当前也是 0（说明 HMI 没拨过 M100，或拨前被清）。**位开关是否真的写进去了，需要用下面步骤当场验证。**

## 二、v8 修正：默认只读 + 主开关 `hmiWriteEnabled`

新文件：`代码\amx-hmi-v8\`（6 个脚本 + `apply-amx-hmi-v8.ps1`，运行/Editor 编译 0 error；可在 v7 基础上直接覆盖）。

`PlcMotorPanel.cs` 改动：
- 新增 **`public bool hmiWriteEnabled = false;`**（默认 **只读**）：`false` 时 `WriteAll()/Update() 变化写/OnDisable 清线圈` 全部不执行 → Unity Play **不会写 PLC 任何控制位/设定值**，也不会清。**这是新字段，场景里没有 → 默认 false 生效**；即便场景里旧的 `applyOnStart:1 / stopMotionOnDisable:1` 还在，也被总开关挡住。
- 默认值也改安全：`applyOnStart = false`、`stopMotionOnDisable = false`（新场景/重置时不会自动覆盖；场景中已序列化的旧值 1 仍在，等下面操作或手动取消勾选）。
- 要恢复 Unity 当虚拟 HMI：在 Inspector 勾选 **`允许本面板写 PLC（hmiWriteEnabled）`**；若要避免启动覆盖，同时取消 `applyOnStart`、`stopMotionOnDisable`（面板底部"其它"区）。
- HUD 也显示"写使能 ON/OFF"与读回温度。

**应用 v8**（覆盖前会备份到 `unity\_backup_amx_hmi_v8_<时间>\`）：
```powershell
cd 'D:\Users\stffs\测试危险物品\DSH\会话\自进化模式-20261119-机创数字孪生咨询\输出\教学\06-PLC驱动Unity\代码\amx-hmi-v8'
powershell -ExecutionPolicy Bypass -File .\apply-amx-hmi-v8.ps1
```
（若已应用过 v7，直接覆盖即可；`PlcLink v5.0` 等 4 个文件内容不变。）

## 三、v8：HMI 读回显示增强（你要的"部分参数显示"）

Editor 的 Inspector 在「引用」下面新增 **⓪ HMI 读回（只读 · 来自 PLC；含传感器温度）**，**不用展开、始终可见**：
- 大字号：**铜圈/熔腔 PV(D2) = xx.x °C　SV(D4)=xx.x °C**
- 大字号：**加热棒/预热 PV(D152) = xx.x °C　SV(D154)=xx.x °C**
- **PID 输出 D100(铜圈) / D250(加热棒)**、数据是否新鲜
- **D301 / D302 / D303 Hz**
- 中间位：**M17 暂停中继 / M18 暂停门控 / M21 双电机缓存 / M16 / M19**
- 备注：D2/D152 是 PLC 的 RD3A 原始 0.1°C 读数；**如果读回 0.0，是 PLC 侧没给出读数（校对报告 F01/F03：刷新自锁 54.6 min、RD3A 参数字/结果字重叠等），不是 panel 隐藏**。要修显示→得先修 PLC 的读取/刷新（或接真实模拟量）。
- `PlcMotorPanel` 新增只读属性：`PlcFresh`、`CopperTempC`(D2/10)、`RodTempC`(D152/10)、`CopperTargetC/RodTargetC`、`CopperMv/RodMv`，外部脚本也可读。
- Inspector 顶部有 **`允许本面板写 PLC（hmiWriteEnabled）`** 勾选框；未勾选显示"只读模式"提示；勾选且 `applyOnStart=true` 时显示黄色警告。
- 原「⑤ 实时状态」折叠区仍保留（含 D2/D4/D100/D152/D154/D250/M 位/孪生状态/热模拟）。

（HMI 方向智能体的 SmartManager 工程里已含 D2/D152 只读数值框——若想扩展显示更多参数，可按它们 `output\HMI实现方案与纯PC实验指南.md` §2.2 的表照加 `4x 2 / 4x 152 / 4x 100 / 4x 250 / 0x 17 / 0x 18`；本 v8 的 Unity 面板也已覆盖这些读回。）

## 四、给实验的干净验证步骤（排除① / 验证②）

1. 应用 v8，等 Unity 编译。选中 `PlcLink` 物体（挂 PlcMotorPanel 的那个）→ Inspector 确认 **`允许本面板写 PLC` 未勾选**（v8 默认 false）。
2. Unity 点 **Play**；记下 Inspector「⓪ HMI 读回」的温度/频率/中间位。
3. 另开一个终端跑只读探针（不要经 Unity）：
   ```powershell
   & 'C:\Users\stffs\.dsh\dsh-runtimes\primary-runtime\dependencies\python\python.exe' 'D:\Users\stffs\测试危险物品\DSH\会话\PTC模式-20261228-HMI软件理解\分析数据\modbus_readonly_probe.py'
   ```
4. 在 SmartManager **在线模拟器**里点 M10（搅拌）开关 → 立刻再跑探针看 `M10=1`？再点 M12 看 `M12=1`？点 M14 看 `M14=1`？点数值框写 D301=500 → 看 D301=500？
   - **M 位/数值在 PLC 里变了** → HMI 写入成功；Unity 面板「⓪ HMI 读回」也应立即显示 M10 ON 等。此时若 Unity 3D 仍不动，才是 Unity 显示侧问题（看 `PlcBevelDriver` 的 `fiberSpool` / `Gear1` 引用与 `showHud` 的 HUD 数值，或把 Console 报错发我）。
   - **探针里 M 位仍 0**（只有 D154 之类数值能写）→ HMI 模拟器的**位开关**没把写发出去（组态对象/属性/在线模拟器操作模式问题，属 HMI 方向）；与 Unity 无关。可用 GX Works2 软元件测试手动写 M10=1 对照：若 Unity 模型随 GX 的 M10 转起来，证明 Unity 读/显示链正常。
5. 若要 Unity 当 HMI 操作：勾选 `允许本面板写 PLC`，并建议把 `applyOnStart`、`stopMotionOnDisable` 取消（避免 Play 启动/退出时覆盖）；若只让 Unity 做只读孪生，保持不勾选即可。HMI 模拟器与 Unity 并存时，PLC 连接数足够（实测探针也能同时连上），主要问题是写覆盖而非连接数。

## 五、未确认 / 待你确认

- 我没有看到你实验时的时序（先开谁、点了哪些对象），因此"是否恰好被 Unity 启动时清零"只能从代码与序列化值判定为**完全可能的机制**；现场探针看到 D154=2428 说明至少数值写入成功过一次。
- HMI 模拟器的位开关是否真的发出 FC05 未验证（指南 §4 也写明未做写入测试）。用上面第 4 步可一刀切分清。
- v8 只改了 `PlcMotorPanel.cs` 与 `Editor/PlcMotorPanelEditor.cs`；其余同 v7。Roslyn 编译 runtime/editor 均 0 error；未在 Unity 实跑。

## 六、结案（2026-12-28，学员确认）

- 真实原因：**SmartManager 在线模拟器窗口一旦盖在 Unity 上方（Unity 在下面失去焦点），Unity 动画就暂停**；两个窗口不同时出现时一切正常。不是 HMI 没写进 PLC，也不是 Unity 持续劫持 PLC。
- 这是 Unity 的 **Run In Background** 行为：Editor 失去焦点时若未开启该选项，Play 的 Update/渲染会停（心跳 D7105 也会停），于是看不到模型响应。
- 修复：Unity 菜单 **Edit → Project Settings → Player → Resolution and Presentation → 勾选 `Run In Background`**（或 `其他设置` 里同名项）；或脚本 Start 里 `Application.runInBackground = true;`。之后 HMI 模拟器盖住 Unity，孪生仍继续跑。
- v8 的默认只读总开关（`hmiWriteEnabled=false`）仍建议保留：外部 HMI 做写入实验时 Unity 不碰控制位/设定值；要 Unity 当 HMI 时再勾选。
- 教训：排查"外部写入无响应"要同时考虑 **观察窗口是否还活着**（焦点/后台运行/心跳是否在跳），不能只看写入方/模型。
