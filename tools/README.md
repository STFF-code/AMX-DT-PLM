# tools · 脚本与工具

按用途分目录，互不混放。

| 目录 | 用途 | 入口 |
|---|---|---|
| `plm/` | **PLM 工具链**：YAML 主数据校验/重建 · 索引/看板 · 变更流程 · SQL 查询 | **`tools\plm\plm.bat`（双击菜单）**、`tools\plm\plm.ps1`、`node tools\plm\plm_index.mjs` |
| `print-pipeline/` | **打印链**：STL → 网页摆位 → KRL `.src` → 关节角 `traj_*.csv` | `print-pipeline\run.ps1` |
| `nx/` | NX Journal：重新导出 MCD 对象与信号表 | `tools\nx\nx_mcd_export.py`（在 NX 里播放） |
| `dev/` | 开发辅助/体检：`repo_health.mjs`（全仓体检）、`check_cs.py`（C# 结构自检） | `node tools\dev\repo_health.mjs` |

## PLM（`plm/`）

| 文件 | 干什么 |
|---|---|
| `yamlkit.mjs` | `rebuild [--write]` / `check` / `review` / `apply` —— 以 `plm\parts\_review.csv` + CAD 现状重建/校对 63 份主数据 YAML（自动识别 UTF-8/GBK 的 CSV） |
| `plm_index.mjs` | v5：读 `plm\parts\*.yml` + `plm\assets.yml` + `plm\requirements.csv` → 生成 `plm\generated\`：`partmaster.csv`、`bom.csv`、`bom_flat.csv`、`plm_index.sqlite`、`kanban.html`；`--check` 只校验 |
| `plm_query.mjs` | `node tools\plm\plm_query.mjs --db plm\generated\plm_index.sqlite "SQL"` 打印一张表 |
| `plm.ps1` | 变更流程：`status · check · bom [id] · show <id> · change start/status/finish/abort · baseline -Tag rel/vX.Y`（baseline 写 63 件 + `assets_fingerprint` 全资产指纹） |
| `plm.bat` | **双击即用菜单**（cmd）：1 刷新看板 · 2 体检 · 3 状态 · 4 校验 · 5 BOM · 6 show · 7 开始变更 · 8 变更状态 · 9 完成变更 · 10 放弃 · 11 打基线 · 0 退出；带参数直接透传：`plm.bat status`、`plm.bat bom ASM-003` |

```powershell
node tools\plm\plm_index.mjs               # 生成 plm\generated\（看板 + 3 CSV + SQLite）
Start-Process plm\generated\kanban.html
.\tools\plm\plm.bat                          # 双击菜单；或带参数：plm.bat bom / plm.bat status / plm.bat check
pwsh -File tools\plm\plm.ps1 bom           # 整机 BOM 树（76 件）
pwsh -File tools\plm\plm.ps1 check         # yamlkit check + plm_index --check
node tools\dev\repo_health.mjs             # 全仓体检
```

文档：`plm/README.md`（字段/枚举/工具/变更流程/铁律）。

## NX（`nx/`）

`nx_mcd_export.py`：NX 打开 `cad\nx-parts\0复合材料打印机械臂.prt` → 机电概念设计 → 工具 → Journal → 播放 → Python → 选它；输出到 `nx-mcd\exports\{mcd_objects.txt,mcd_objects.csv,signals.csv}`（路径相对脚本位置自动推导，不再写死）。说明：`nx-mcd/README.md`。

## 开发辅助（`dev/`）

- `repo_health.mjs`：零依赖全仓体检——①结构（必需目录/文件）②主数据（调用 `yamlkit check`、`plm_index --check`）③文档卫生（UTF-8、乱码、过期引用：旧仓库绝对路径、旧版占位变量名）④杂项（*.bak/*.tmp/Thumbs.db…）。`node tools\dev\repo_health.mjs`，有 FAIL 退出码 1。
- `check_cs.py`：`python tools\dev\check_cs.py <目录>` —— Unity C# 结构自检（花括号/类/方法签名粗检）。

## 打印链（`print-pipeline/`）

### 最常用：一条命令从 STL 出 CSV

```powershell
.\print-pipeline\run.ps1                  # 拖入 STL → 浏览器里摆位/选支撑与填充 → 选 1 或 2
.\print-pipeline\run.ps1 D:\part.stl -Mode 2
.\print-pipeline\run.ps1 D:\part.stl -Mode 1 -NoUI -RotX 180   # 不开界面
```

产物（`print-pipeline\output\`，其中 `src/`、`csv/`、`nx_traj/` 已 gitignore，不入库）：

```
output\
├── src\<零件名>.src             KRL 源程序
├── csv\traj_<零件名>.csv        关节角轨迹（含 extrude 列）
└── <零件名>.config.json         界面里选的参数（layer_height/bead/hatch/step/fill/support…）
```

### 三个能力

- **摆位界面**（`print-pipeline\ui\`）：本地网页，转/移零件、实时看是否超出工作区、选支撑算法与填充策略
- **填充策略**（`slice\infill.py`）：line / zigzag / grid / concentric / honeycomb
- **树状支撑**（`slice\supports.py`）：tree（合流）/ pillar（对照），逐层离件间隙检查

### 文档

- [`print-pipeline/README.md`](print-pipeline/README.md) —— 这条链怎么用、参数怎么定
- [`../docs/05-逆运动学与打印管线/模型切片到轨迹.md`](../docs/05-逆运动学与打印管线/模型切片到轨迹.md) —— 切片/摆放/朝向/填充的决策方法
- [`../docs/05-逆运动学与打印管线/机器人轨迹逆解流水线.md`](../docs/05-逆运动学与打印管线/机器人轨迹逆解流水线.md) —— 逆运动学段
- [`../docs/05-逆运动学与打印管线/extrude列与断段可视化.md`](../docs/05-逆运动学与打印管线/extrude列与断段可视化.md) —— extrude 列与 Unity 断段
- [`../docs/05-逆运动学与打印管线/支撑算法_报告.md`](../docs/05-逆运动学与打印管线/支撑算法_报告.md) —— 树支撑选型调研
- [`../docs/05-逆运动学与打印管线/填充策略_报告.md`](../docs/05-逆运动学与打印管线/填充策略_报告.md) —— 填充策略
