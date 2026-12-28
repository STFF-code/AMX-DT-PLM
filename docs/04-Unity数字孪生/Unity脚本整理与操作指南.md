# P22 · Unity 脚本整理与操作指南

> 2026-12-28。范围：`D:\Users\stffs\file\AMX-DT-PLM\unity\Assets\Script` 全部脚本。
> 交付：`代码\amx-unity-refactor\`（`Script\` 为整理后的 17 个脚本、`apply-amx-unity-refactor.ps1`、`ManualTools\Editor\LegacyCleanup.cs`）。
> 说明：本次重写后的注释与 UI 不再出现版本号；历史版本说明留在讲义 P20/P21 中。

## 一、整理后的脚本结构

```
Assets\Script\
  PlcLink\
    PlcModbusClient.cs       Modbus TCP 客户端：只保留 FC01/03/05/06
    PlcLink.cs               后台轮询 + 主线程快照：只保留当前用的块（D0–7、D96–103、D148–155、D248–255、D296–307、M0–31）
    PlcMotorPanel.cs         虚拟 HMI：面板状态 → 写 PLC（写总开关默认关闭=只读）
    PlcHmiBridge.cs          PLC 实际状态 → 机械臂演示 / 出料门控 / 粒子
    PlcBevelDriver.cs        三轴输出逻辑 → 齿轮与纤维料盘旋转
    PlcThermalSim.cs         两路加热一阶热模拟 + 读回 HUD
    Editor\PlcMotorPanelEditor.cs   Inspector 虚拟 HMI 面板 + HMI 读回显示
  RobotArmController.cs      六轴绝对角驱动（腕部补偿逻辑去重）
  TrajectoryPlayer.cs        CSV 轨迹播放（注释/日志整理、去掉未用别名）
  PrintTrailLightup.cs       沉积轨迹可视化（仅整理头部注释，核心算法保持原样）
  FiberTubeMesh.cs           纤维丝束网格（改为调用公共 TubeMeshBuilder）
  ResinTubeMesh.cs           树脂通道网格（同上）
  TubeMeshBuilder.cs         新增：Catmull-Rom 沿曲线扫掠的公共网格生成
  FiberPathRenderer.cs       LineRenderer 连线（注释整理）
  FlowUV.cs                  UV 流动（去掉基于反射的旧 speedSource 机制）
  NozzleSpray.cs             出料粒子（注释/日志精简）
  FilePathAttribute.cs       路径特性（注释）
```

## 二、逐文件改了什么（行为影响）

| 文件 | 整理内容 | 行为是否变化 |
|---|---|---|
| `PlcLink.cs` | 删除旧打印协议轮询（`pollPrintBlock/printBlock*`）、旧 HMI 信箱轮询（`pollHmiCoils/hmiCoil*`）、未使用的 `OnData` 事件与 `RequestWriteMultiple`、版本常量；HUD 改为当前寄存器/线圈摘要 | 轮询少两次无关读；其余地址与快照行为不变。场景 YAML 里残留的旧字段会被 Unity 忽略 |
| `PlcModbusClient.cs` | 删除版本常量、`WriteMultipleRegisters`（FC16，无人使用）、`Host/Port` 只读属性；修正重复的"写"分区注释；保留 `IsConnected` | 无 |
| `PlcBevelDriver.cs` | 注释重写、去掉版本/日期；逻辑与阈值不变 | 无 |
| `PlcHmiBridge.cs` | 注释重写、去掉版本/历史；逻辑不变 | 无 |
| `PlcThermalSim.cs` | 注释重写；`Recompute` 简化（去掉多余局部变量） | 无 |
| `PlcMotorPanel.cs` | 注释重写、HUD 标题去版本；**保持默认只读**（`hmiWriteEnabled=false`）与全部映射 | 无 |
| `PlcMotorPanelEditor.cs` | 头部注释重写、帮助文字精简；⓪HMI 读回、写总开关、实时状态等保持 | 无 |
| `RobotArmController.cs` | 去掉对旧 `controlL1..L6` 的说明；`LateUpdate`/`ApplyNow` 的腕部补偿去重为 `ApplyWristCompensation()` | 无（字段名与序列化全部保留） |
| `TrajectoryPlayer.cs` | 去掉 v3/v4 历史注释；删除未被引用的别名 `Restart/Pause/Resume/SetSpeed`；保留 `AtIdle`（`PlcPrintBridge` 若暂留仍可编译）；日志文案精简；`Load` 的错误出口合并为 `Fail()` | 无；`PrintStart/PrintPause/PrintReset/ForceIdle/PrintAgain/SeekMs/feedEnabled/CurrentExtrude` 等全部保留 |
| `PrintTrailLightup.cs` | 仅替换文件头注释与接口注释；**网格/点亮/时钟反射等核心逻辑未改**（1300 行、风险高，保持稳定） | 无 |
| `FiberTubeMesh.cs` / `ResinTubeMesh.cs` / `TubeMeshBuilder.cs` | 两者约 90% 相同的 Catmull-Rom 扫掠代码抽到 `TubeMeshBuilder`；两个组件只保留自己的字段（字段名/默认值/场景序列化值不变）与 `Rebuild()`；`PathLength` 语义不变 | 无（同一份算法/公式原样搬迁） |
| `FiberPathRenderer.cs` | 注释与空行整理；逻辑不变 | 无 |
| `FlowUV.cs` | 删除 `speedSource`（MonoBehaviour）及反射查找 `GearSpeed` 的旧机制——场景里该字段本来就是空，且新 `PlcBevelDriver` 已无 `GearSpeed` 字段，这段是死代码；其余条纹纹理/MPB 渲染流不变 | 若旧场景里有人给 `speedSource` 赋过值：现在不再跟随，请直接调 `SetGearSpeed()`；当前场景无影响 |
| `NozzleSpray.cs` | 注释/日志精简；删除仅调试用的 `DumpDiag` 右键菜单；保留 `SetEmitting`/`ToggleEmit` 与全部字段 | 无 |
| `FilePathAttribute.cs` | 注释 | 无 |

### 已移出交付、建议删除的遗留文件（本次 apply 不自动删）

| 遗留 | 现状/依据 | 处理 |
|---|---|---|
| `Assets\Script\oldscript\`（controlL1–L6 / ControllerPCL / mainControl） | 场景中 controlL1–L6 各有一个 **m_Enabled=0** 的组件（挂在模型 prefab 实例上）；`ControllerPCL`、`mainControl` 已无引用；它们是被 `RobotArmController` 取代的第一代累加角脚本 | 按 §四 清理 |
| `Assets\Script\PlcLink\PlcPrintBridge.cs`（+ meta） | 旧 D7100–D7105 打印命令协议；v7 起 HMI 直接驱动 `TrajectoryPlayer`，此桥已无调用方；场景 `mainControl` 上仍挂着它（只写 D7102–D7105 心跳/状态，不碰 M/D 控制位）。整理后的 `PlcLink` 已不再轮询 D7100 区块 | 按 §四 清理 |

> 整理后即使暂不删除这两个遗留项，工程仍可编译（`PlcPrintBridge` 需要的 `AtIdle` 等 API 均保留）；但建议按指南清掉，Console 才不会有 Missing Script 残留。

## 三、应用整理后的脚本

1. **先关闭 Unity**（避免它同时写场景/资源库），并确认已保存场景。
2. 运行（会先把整个 `Assets\Script` 备份到 `unity\_backup_script_refactor_<时间>\`，再覆盖 17 个 .cs）：
```powershell
cd 'D:\Users\stffs\测试危险物品\DSH\会话\自进化模式-20261119-机创数字孪生咨询\输出\教学\06-PLC驱动Unity\代码\amx-unity-refactor'
powershell -ExecutionPolicy Bypass -File .\apply-amx-unity-refactor.ps1
```
3. 打开 Unity 等编译完成，Console 应无 error。`TubeMeshBuilder.cs` 为新增文件，Unity 会自动生成 `.meta`。

## 四、需要你在 Unity 里手动做的（脚本无法安全代劳的部分）

### 4.1 清理旧组件与旧脚本（推荐，一次性）

1. 把 `ManualTools\Editor\LegacyCleanup.cs` 拷到工程的 `Assets\Editor\LegacyCleanup.cs`（没有 `Editor` 文件夹就新建；**不要**放进 `Script` 子目录以外的地方也行，只要在 `Assets` 下叫 `Editor` 就会被编辑期编译）。
2. 打开场景 `Assets\twinModel-roboticArm.unity`。
3. 菜单 **Tools → AMX → 清理旧版控制组件**。Console 应输出：`[LegacyCleanup] 已移除 N 个旧版组件。请保存场景（Ctrl+S）。`
   - 它移除：所有 `controlL1..controlL6`（禁用遗留）与 `PlcPrintBridge`。
   - 如果提示"未发现旧版组件"，检查场景是否是活动场景。
4. **Ctrl+S 保存场景**，然后关闭 Unity。
5. 删除（可在 Unity Project 窗口删除，或关闭 Unity 后 PowerShell）：
   - `Assets\Script\oldscript\` 整个文件夹（含 `.meta` 与 8 个 .cs/.meta）
   - `Assets\Script\PlcLink\PlcPrintBridge.cs` 与 `PlcPrintBridge.cs.meta`
   - `Assets\Editor\LegacyCleanup.cs`（及 `.meta`）；若 `Assets\Editor` 是新建且空了可一并删。
6. 重新打开 Unity，Console 应无 error / 无 Missing Script。选中 `mainControl` 确认不再有 `PlcPrintBridge`；选中 `PlcLink` 物体确认面板为整理后的 `PlcMotorPanel`（顶部"允许本面板写 PLC"默认未勾选）。

> 如果不方便跑清理工具：也可在场景 Hierarchy 里逐个找到带 `controlL1..controlL6`、`PlcPrintBridge` 的物体，右键 Remove Component；但因为 controlL* 挂在 prefab 实例上且已禁用，手工找较麻烦，推荐用工具。

### 4.2 验证清单

| 检查 | 期望 |
|---|---|
| Console 编译 | 0 error；无 Missing Script 警告（清理后） |
| `PlcLink` 物体 | Inspector 显示 `PlcMotorPanel`：顶部"允许本面板写 PLC"未勾选（只读）；⓪ HMI 读回 显示 D2/D152 温度、D4/D154、D100/D250、M17/M18/M21 等 |
| PLC 只读孪生 | 外部 HMI 或 GX 写 M10/M12/M14/M19/M22 后，对应齿轮/料盘旋转；M16 暂停经 M18 节拍生效 |
| 纤维/树脂管 | 两条管状网格与整理前一致（粗细、平滑、UV 流动）：`TubeMeshBuilder` 搬运原算法，可对比 Play 前后截图 |
| 机械臂轨迹 | 不按"开始运动"时停在待机；演示按钮/复位/M16 暂停行为与整理前一致 |
| 出料/轨迹 | 供料时按 `CurrentExtrude` 记录/点亮；`PrintTrailLightup` 行为不变 |
| 旧脚本 | `oldscript` 与 `PlcPrintBridge` 已删除，场景引用已清 |

### 4.3 回滚

- 关闭 Unity，把 `unity\_backup_script_refactor_<时间>\` 整体拷回 `Assets\Script\`（覆盖），删除 `Assets\Script\TubeMeshBuilder.cs`（及 `.meta`，如果没被覆盖回去），重新打开 Unity。
- 场景回滚：若清理后想恢复旧组件，用 Unity 的 Undo/版本管理；本次 apply 不改场景文件。

## 五、编译与验证说明

- 已用 Roslyn（Unity 2022.3 引用集：NetStandard 2.1.0 + UnityEngine.Core/IMGUI/InputLegacy/ParticleSystem/TextRendering + UnityEditor.Core）编译整理后的运行时 16 个脚本与 Editor 1 个脚本：**runtime 0 error、editor 0 error**。
- `LegacyCleanup.cs` 为编辑器一次性工具，未纳入本次 runtime 编译（依赖 `UnityEditor.SceneManagement`，在 Unity 中编译；语法为标准 Editor API）。
- **未在 Unity 实跑**（沙箱不能启动编辑器/连模型），网格/轨迹等运行时表现请按 §4.2 核对；如发现异常，按 §4.3 回滚并把 Console 报错发我。
- 未改动：场景文件、Prefab、材质、Shader、StreamingAssets、CSV、`signals1\signal_map.csv`、`plc\` 下任何文件。
- 备注：`PrintTrailLightup.cs` 仍保留 CsvPath/Ribbon/时钟反射等既有分支（当前场景使用 NozzleMotion+Tube）；因逻辑复杂、风险高，本次只做注释层整理，未做结构裁剪。后续若确认 CsvPath/Ribbon 永不使用，可另起任务单独裁剪。
