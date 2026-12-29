# unity · 执行端 Unity 数字孪生工程

- **Unity 版本**：2022.3.62f3c1（`ProjectSettings/ProjectVersion.txt`）
- **主场景**：`Assets/twinModel-roboticArm.unity`（Build Settings 已指向它）
- **跟踪情况**：`git ls-files unity/` 约 260 个文件；FBX **56 个走 LFS**（`*.fbx filter=lfs`），`*.fbx.meta` 在普通 git 里（GUID 稳定，**不要删 .meta**）；`Library/ Temp/ Logs/ obj/ UserSettings/` 不入库。
- **2026-12-28 重构（v8 后清理）**：`Assets/Script/` 下 **17 个 .cs**（含 `PlcLink/` 6 个 + `PlcLink/Editor/PlcMotorPanelEditor.cs`）；`oldscript/`（第一代速度累加 controlL1..L6、mainControl、ControllerPCL）与 `PlcPrintBridge` 已删除；新增 `TubeMeshBuilder.cs`（碳纤维/树脂管共用扫掠）、`PlcThermalSim.cs`（温度显示模型）。

## 脚本职责（Assets/Script/）

| 文件 | 作用 |
|---|---|
| `PlcLink/PlcModbusClient.cs` | 纯 C# Modbus TCP 客户端（FC01/03/05/06） |
| `PlcLink/PlcLink.cs` | 后台线程轮询 PLC → 快照（D0–7, D96–103, D148–155, D248–255, D296–307；coils 0–31）；默认 host 192.168.1.18:502, unit 1, 200 ms |
| `PlcLink/PlcBevelDriver.cs` | 只读 PLC → 6 个齿轮 + 纤维料盘角速度：轴1 `(M10∨M22)∧¬M18`，D301×0.225°/s；轴2 `((M12∨M22)∨M19)∧¬M18`，D302×0.225°/s；料盘 `M14`，D303×0.225°/s |
| `PlcLink/PlcHmiBridge.cs` | 只读 PLC 状态（M10/M12/M14/M16/M18/M19/M22）→ 臂演示状态机：`feedActive` 门控粒子/轨迹；M16=1 暂停 |
| `PlcLink/PlcThermalSim.cs` | 读 D2/D152（PV）、D4/D154（SV）、D100/D250（MV）→ 两节点一阶热模型，HUD 显示温度/功率（`usePlcPower=true` 默认以 PLC MV 为功率源；可关闭手动）——**演示模型，非标定**。**脚本默认只读**：`mirrorToPlc=false`、`mirrorChamberReg=400`、`mirrorResinReg=401`；**但入库场景 `twinModel-roboticArm.unity` 序列化为 `mirrorToPlc=1`、`mirrorChamberReg=2`、`mirrorResinReg=152`**，每 0.2 s 向 **D2/D152 写模拟温度作为 PI 的 PV**，并按脚本默认 `mirrorHeartbeat=true` 写 D402 心跳——这是 2026-12-28 台架闭环验收的配置。真实加热/真实传感器模式启用前必须关闭回写或改用独立寄存器。 |
| `PlcLink/PlcMotorPanel.cs` + `Editor/PlcMotorPanelEditor.cs` | 虚拟 HMI 面板（Inspector 为主 UI）：HMI 读回（只读显示 PV/SV/MV/频率/M 位）+ 可选的“Unity 当 HMI”写入；**写总开关 `hmiWriteEnabled` 默认 false，场景中为 0（只读）**，`applyOnStart` / `stopMotionOnDisable` 也默认 false（避免 Play 覆盖外部 HMI）；Game 视图 HUD 为简版 |
| `TrajectoryPlayer.cs` | 读 `Assets/StreamingAssets/traj*.csv`（脚本默认 `traj.csv`；**场景 `fileName: traj_锥齿轮1.csv`，6410 帧**）按时间插值、经 `RobotArmController.SetJointAnglesDeg` 驱动六轴；Approach/Print/Retreat/Done；`feedEnabled` 门控 extrude；含 v3 PrintStart/Pause/Reset/ForceIdle 旧接口 |
| `RobotArmController.cs` | 六轴 FK 写 `Link1..Link6.localRotation`（**`useWristCompensation` 必须关**） |
| `PrintTrailLightup.cs` | 喷嘴轨迹点亮（LineRenderer 轨迹） |
| `NozzleSpray.cs` | 喷嘴粒子（World 空间；挂在根级，不要进 Links） |
| `FiberTubeMesh.cs` / `ResinTubeMesh.cs` / `TubeMeshBuilder.cs` | 碳纤维/树脂丝扫掠网格（共用 builder） |
| `FlowUV.cs` | 材料流动 UV 滚动（MaterialPropertyBlock） |
| `FiberPathRenderer.cs` | 纤维路径渲染辅助 |
| `FilePathAttribute.cs` | Inspector 文件路径选择属性 |

## StreamingAssets 轨迹文件（2026-12-29 实算）

| 文件 | 来源零件 | 帧数（不含表头） | 时长（末帧 time_ms） |
|---|---|---|---|
| `traj.csv` | 左右上下连接板（脚本默认名；**场景实际 fileName=traj_锥齿轮1.csv**） | 136051 | 51356.8 s |
| `traj_lianjieban.csv` | 左右上下连接板（与 `traj.csv` 同 SHA-256 `b13def71…`） | 136051 | 51356.8 s |
| `traj_C0.csv` | C0（报告 4.1 的 25534 帧轨迹） | 25534 | 11010.5 s |
| `traj_B0.csv` | B0 | 10305 | 3760.3 s |
| `traj_1.csv` | 件1 | 145670 | 73805.5 s |
| `traj_QQQQ.csv` | QQQQ | 39570 | 18855.3 s |
| `traj_锥齿轮1.csv` | 锥齿轮1 | 6410 | 2474.4 s |
| `traj_HBNTRETHNFD.csv` | HBNTRETHNFD | 109486 | 53707.8 s |
| `traj_尾部固定件-pro.csv` | 尾部固定件-pro | 189438 | 71492.5 s |

- 列契约：`time_ms,A1..A6,x,y,z,extrude,e_total,layer`；`extrude` 为 0/1 出料标志，`e_total` 为预留列（C0 全量实测恒 0）；`layer` 按 Z 排序近似（Unity 未消费 layer 列，只用 extrude/分段）。**场景配置**：`hmiWriteEnabled=0`（Unity 不写控制位）、`mirrorToPlc=1`、`mirrorChamberReg=2`、`mirrorResinReg=152`（写 D2/D152 模拟 PV）、`mirrorHeartbeat` 缺省 true（写 D402）、`clearWhenBackToStart=0`（换层误清在场景中关闭；若开启，QQQQ 的 layer 1~9 会误清 9 次）。`traj.csv` 可切换（改名或改 Inspector 的 `TrajectoryPlayer.fileName`）；文件名里带 `pro`/中文的为 LFS 跟踪的大文件。
- `traj.csv` 与 `traj_lianjieban.csv` 为同一文件的两个名字（同哈希），未删除重复件（删除须按 `秩序共识.md` 先报备）。

## 打开与运行（答辩 / 日常）

1. 用 Unity 2022.3.62f3c1 打开本目录（首次会重建 Library，等几分钟）。
2. 打开 `Assets/twinModel-roboticArm.unity`，点 Play。
3. **默认只读 PLC**：`PlcLink` 连接 `192.168.1.18:502`；PLC 需 RUN。Unity 不写 PLC 控制位（`PlcMotorPanel.hmiWriteEnabled=false`，场景 0）；但场景 `PlcThermalSim.mirrorToPlc=1`，会写 D2/D152 模拟 PV 与 D402 心跳（台架验收配置；真实加热前必须关闭或改独立寄存器）。
4. HMI（`hmi/` 工程，SmartManager 在线模拟）写真实 PLC 输入 M10/M12/M14/M16/M19/M22/M100… + D301–303/D4/D154；Unity 只读跟随；NX MCD 也同时只读跟随（三方同时在线连接路数未实测，被拒就少开一端）。
5. 臂演示（非 PLC 程序）：`PlcHmiBridge` 状态机 / 或面板快捷键 4/5/6/7。
6. **Unity 失焦会暂停 Play**：要边开 HMI 模拟器边看 Unity，请 Edit → Project Settings → Player → 勾 `Run In Background`（或脚本 `Application.runInBackground = true`）。

## 文档

- `docs/04-Unity数字孪生/Unity脚本整理与操作指南.md`（重构清单 + 旧组件清理步骤 + 回滚）
- `docs/04-Unity数字孪生/Unity读回显示与写冲突排查.md`（v8 只读默认、读回显示）
- `docs/04-Unity数字孪生/Unity线条锯齿诊断报告.md`
- `docs/05-逆运动学与打印管线/`（轨迹 CSV、逆解、UI 说明）
- `docs/02-NX-MCD/`（MCD 侧只读镜像，与 Unity 同一口径）