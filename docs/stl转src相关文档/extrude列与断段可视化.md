# extrude 列与"沉积束"断段可视化

> 2026-12-03 · 承接 [`机器人轨迹逆解流水线.md`](机器人轨迹逆解流水线.md) 与 [`模型切片到轨迹.md`](模型切片到轨迹.md)

## 1. 动机

原来的 CSV 只有位姿，**看不出一小段到底有没有在出料**：

- 打印段（喷头压着走、出材料）
- 空走段（抬刀、换层、跨零件快速移动 —— 喷头不出材料）

如果可视化时把整条路径都画成管子，空走段也会"长出"一截根本不存在的材料。
所以 CSV 增加一列 `extrude`，让下游脚本按它**断段**。

## 2. CSV 契约（新）

```
time_ms,A1,A2,A3,A4,A5,A6,x,y,z,extrude,e_total,layer
0.0,-56.8474,-43.8040,-34.6658,-0.8005,-11.3804,1.1573,10.726,132.726,0.100,1,0,0
```

- **位置**：紧跟 `z` 之后（解析端全部按表头名找列，位置不影响兼容）
- **含义**：`extrude[i]` = **从第 i 帧走到第 i+1 帧**这一小段是否出料。`1` = 出料，`0` = 空走
- 最后一帧沿用前一帧的值（它没有"下一段"）
- 老 CSV 没有这一列时，播放器按"全程出料"处理（向后兼容）

## 3. 怎么判出来的（三段规则，任一命中即 `0`）

| 规则 | 阈值 | 命中场景 |
| --- | --- | --- |
| 抬刀/下刀 | `|ΔZ| > 0.02 mm` | NX 的层间回抽与俯冲；切片器的抬刀过渡 |
| 快速段 | 该段 `$VEL.CP > 打印速度 × 3` | NX 用 0.015 空走 vs 0.0017 打印；切片器同 |
| 长跨距 | 水平位移 `> 6 mm` | 没有速度信息的源程序兜底 |

实现在 `src2csv.py` 的 `compute_extrude()`，`add_extrude.py` 复用它给历史 CSV 补列。

三份成品的实测：

| CSV | 帧数 | 出料段 | 空走段 | 空走长度 | 视觉上会断成 |
| --- | --- | --- | --- | --- | --- |
| `traj_C0.csv` | 25534 | 25383 | 151 | 0.13 m | **50 束**（≈每层一条，中位 476 mm） |
| `traj_B0.csv` | 10305 | 10012 | 293 | 0.35 m | **17 束**（中位 380 mm） |
| `traj_lianjieban.csv` | 136051 | 130469 | 5582 | 64.4 m | **1947 束**（光栅每道一条，中位 15.5 mm） |

## 4. Unity 侧改动

### 4.1 `TrajectoryPlayer.cs`

- 解析 `extrude` 列（也认 `extruding` / `flow` / `deposit`），存成 `int[] _ext`
- 实现接口 `ITrailExtrude`，暴露 `bool CurrentExtrude`（当前所在段是否出料）
- 新增 `bool HasExtrude`；CSV 没有该列时 `CurrentExtrude` 恒为 `true`
- 在 `ApplyAt()` 里随播放位置更新

```csharp
// 别处可以直接问：
ITrailExtrude e = player as ITrailExtrude;
if (e != null && !e.CurrentExtrude) { /* 这一段没在出料 */ }
```

### 4.2 `PrintTrailLightup.cs`

两种模式都接上了：

| 模式 | 行为 |
| --- | --- |
| **CsvPath**（读 CSV 建管） | `extrude=0` 的点整点丢弃；恢复出料处**开新的一段**。开关：`useExtrudeColumn`（默认开） |
| **NozzleMotion**（跟喷嘴实时录制） | 播放器说不在出料，就**暂停记录**，恢复时开新段。开关：`requireExtrudeInRealtime`（默认开） |

日志会打出「空走丢弃 N / 成束 M 段」，方便核对。

### 4.3 本工程的坐标映射（**必须核对**）

CSV 是**基底系、mm、Z 向上**；场景里 `Links` 物体是 `Rot X = −90°`、`Scale = 0.001`。所以：

```
世界(m) = 0.001 × (x, z, −y)_基底  −  0.001 × (t0x, t0z, −t0y)
        = 0.001 × (x, z, −y)_基底  +  (0.3851972, 0.05, −0.125582425)
其中 t0 = (−385.1972, −125.582425, −50) 是基底系里 Link0 的位置
```

对应 Inspector 设置：

| 字段 | 值 |
| --- | --- |
| `csvUnitScale` | `0.001` |
| `csvMapZUpToYUp` | ✔（得到 `(x, z, y)`） |
| **`csvAxisSign`** | **`(1, 1, -1)`** ← 本次新增，把 `y` 翻成 `−y` |
| `csvWorldOrigin` | `(0.3851972, 0.05, -0.125582425)` |
| `surfaceOffsetMeter` | `0`（要管子略沉进已打层可给 −0.0001） |

校验一眼：C0 首帧 CSV `(10.726, 132.726, 0.1)` 应落在世界 `(0.39592, 0.05010, −0.25831)` —— 与机械臂喷嘴在该帧的实际位置重合。

`csvAxisSign` 是新增字段，默认 `(1,1,1)` 保持旧行为，不影响别人已有的配置。

## 5. 怎么用

```powershell
# 1) 直接用新 CSV（已装进 Assets/StreamingAssets/traj.csv 等三份）
# 2) 场景里给一个空物体挂 PrintTrailLightup：
#    mode = CsvPath
#    csvFileName = traj.csv        （或 traj_C0.csv / traj_B0.csv / traj_lianjieban.csv）
#    clockSource = 挂了 TrajectoryPlayer 的那个物体（已实现 ITrailClock）
#    坐标映射按 §4.3 填
# 3) Play
```

重新生成 CSV 时（`src2csv.py` 已内置该列）：

```powershell
& $py ..\print-pipeline\ik\src2csv.py --src 零件.src --out traj_零件.csv        # 直接带 extrude
& $py ..\print-pipeline\ik\add_extrude.py --src 零件.src --csv 旧traj.csv        # 给历史文件补列
```

## 5.5 改完脚本先自检（省得等 Unity 编译）

```
& $py tools\dev\check_cs.py unity\Assets\Script unity\Assets\Editor
```

它会剥掉字符串/注释后检查 ()[]{ } 是否配对，能抓住"少一个右括号"这类结构错误
（2026-12-03 就是这样抓到 PrintTrailLightup.cs:381 的 CS1026）。
它不替代编译器，但比打开 Unity 等重编译快得多。

## 6. 已知局限

1. 判定是**几何 + 速度**规则，不是真的"材料阀状态"。真机若有阀门信号，应该以信号为准。
2. `extrude=0` 的点被**整点丢弃**，所以每一束的两端会比真实沉积短一个点距（0.76 mm 量级）。
3. 抬刀段（`ΔZ`）也是 `0`：管子不会沿着"提起来的那条竖线"生长，符合直觉。
4. 若某段既没抬刀、速度也没变、跨距又 < 6 mm，却实际不出料（少见），需要在源程序里显式给速度或抬刀。
