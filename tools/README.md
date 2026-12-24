# tools

脚本与工具。按用途分目录，互不混放。

| 目录 | 用途 | 入口 |
| --- | --- | --- |
| `print-pipeline/` | **打印链**：STL → 网页摆位 → KRL `.src` → 关节角 `traj_*.csv` | `print-pipeline\run.ps1` |
| `plm/` | PLM 只读索引（SQLite）与查询 | `node plm\plm_index.mjs` / `node plm\plm_query.mjs` |
| `dev/` | 开发辅助 | `python dev\check_cs.py <目录>`（C# 结构自检） |

## 最常用：一条命令从 STL 出 CSV

```powershell
.\print-pipeline\run.ps1                  # 拖入 STL → 浏览器里摆位/选支撑与填充 → 选 1 或 2
.\print-pipeline\run.ps1 D:\part.stl -Mode 2
.\print-pipeline\run.ps1 D:\part.stl -Mode 1 -NoUI -RotX 180   # 不开界面
```

产物：

```
print-pipeline\output\
├── src\<零件名>.src             KRL 源程序
├── csv\traj_<零件名>.csv        关节角轨迹（含 extrude 列）
└── <零件名>.config.json         界面里选的参数
```

## 三个能力

- **摆位界面**（`print-pipeline\ui\`）：本地网页，转/移零件、实时看是否超出工作区、选支撑算法与填充策略
- **填充策略**（`slice\infill.py`）：line / zigzag / grid / concentric / honeycomb
- **树状支撑**（`slice\supports.py`）：tree（合流）/ pillar（对照），逐层离件间隙检查

## 文档

- [`print-pipeline/README.md`](print-pipeline/README.md) —— 这条链怎么用、参数怎么定
- [`../docs/stl转src相关文档/模型切片到轨迹.md`](../docs/stl转src相关文档/模型切片到轨迹.md) —— 切片/摆放/朝向/填充的决策方法
- [`../docs/stl转src相关文档/机器人轨迹逆解流水线.md`](../docs/stl转src相关文档/机器人轨迹逆解流水线.md) —— 逆运动学段
- [`../docs/stl转src相关文档/extrude列与断段可视化.md`](../docs/stl转src相关文档/extrude列与断段可视化.md) —— extrude 列与 Unity 断段
- [`../docs/stl转src相关文档/支撑算法_报告.md`](../docs/stl转src相关文档/支撑算法_报告.md) —— 树支撑选型调研
- [`../docs/stl转src相关文档/填充策略_报告.md`](../docs/stl转src相关文档/填充策略_报告.md) —— 填充策略调研

## 环境要求

- **Python 3 + numpy**。`run.ps1` 会依次尝试 `python`、`py -3`、DSH 自带运行时，取第一个能 `import numpy` 的。
  都没有就：`python -m pip install numpy`。
- `run.ps1` 需 UTF-8 BOM 保存（已处理），别用记事本另存成 ANSI。
- 摆位界面只监听 `127.0.0.1`，不需要联网；用 Edge/Chrome/Firefox 均可。
