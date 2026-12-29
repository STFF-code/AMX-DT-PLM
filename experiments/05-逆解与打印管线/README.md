# experiments/05-逆解与打印管线 · 轨迹逆解校验图与试件统计

> 新增：2026-12-29。来源：标准模式-20261201-机械臂逆运动学轨迹CSV。本目录 5 张图：`割面_原样.png`、`割面_翻面.png`、`校验图_连接板.png`、`校验图_B0.png`、`校验图_C0.png`。

## 三种试件（2026-12-29 从入库 CSV 实算；正解误差引自流水线文档 §6）

| 项 | C0_05_100_0_5 | B0_05_100_0_5 | 左右上下连接板 |
|---|---|---|---|
| 入库文件 | `unity/Assets/StreamingAssets/traj_C0.csv` | `traj_B0.csv` | `traj_lianjieban.csv`（与默认 `traj.csv` 同 SHA-256 `b13def71…`） |
| 帧数（不含表头） | 25534 | 10305 | 136051 |
| 时长（末帧 `time_ms`/1000） | 11010.5 s | 3760.3 s | 51356.8 s |
| 正解误差（文档 §6） | 2.4e−9 mm（求解残差；入库 CSV 回代约 1.3e−3 mm） | 3.4e−9 mm（文件级 1.2e−3 mm，来自 CSV 4 位小数） | 未单独复算 |
| 最小 \|A5\| | 11.380° | 8.783° | 6.948° |
| 最大关节角速度 | 0.213 °/s（文档记 0.2） | 1.940 °/s（文档一致） | 1.907 °/s |

- 统计口径：本次用 numpy 读 CSV 全量重算；时长为末帧 `time_ms/1000`；最大关节角速度为相邻行 `|ΔA|/Δt×1000`（`time_ms` 按毫秒，跳过 `Δt≤0`）。
- 多零件覆盖：入库 `traj*.csv` 共 9 个文件，其中 `traj.csv` 与 `traj_lianjieban.csv` 同哈希（同一零件）；**8 个不同零件共 662,464 帧**，单轴总跨度最大 11.374°（连接板 A5），即 ≤11.4°（与审阅意见复核稿一致）。
- 契约：`time_ms,A1..A6,x,y,z,extrude,e_total,layer`；`extrude` 为 0/1 出料标志（由几何与速度规则推断），`e_total` 为预留列（C0 全量实测恒 0）。现行默认播放文件 `traj.csv` 是连接板，不是 C0；C0 的 25534 帧在 `traj_C0.csv`。

## 复现

- 生成（KRL → CSV）：`python tools\print-pipeline\ik\src2csv.py --src <源程序.src> --out <目标.csv>`；或界面 `tools\print-pipeline\run.ps1`（默认参数见 `process\01-打印工艺\打印链默认参数.md` 与 `tools\print-pipeline\README.md`）。NX 窗口导出用 `--nx-out`，分段续解用 `--range/--seed-in/--seed-out/--append`。
- 校验图为同目录 5 张 PNG；轨迹对比与误差口径见 `docs/05-逆运动学与打印管线/机器人轨迹逆解流水线.md`（含 2026-12-29 校订注记）与 `docs/05-逆运动学与打印管线/extrude列与断段可视化.md`。
