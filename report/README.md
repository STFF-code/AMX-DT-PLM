# report · 提交材料

> 研究报告（Markdown 撰写 → 最后导 PDF）、视频脚本、答辩材料。**一稿一文件**，别覆盖旧稿。

## 建议命名

| 文件 | 内容 | 对应任务 |
|---|---|---|
| `R1-研究报告.md` | 第一项任务研究报告（MBD / MCD / PLM / 信号 / 迭代） | 第一项：报告 + 2 分钟视频 |
| `R1-视频脚本-2min.md` | 2 分钟视频分镜与旁白 | 第一项 |
| `R2-*.md` | 第二项任务（传感器/OPC·Modbus/信号映射/原始数据/改进）材料 | 第二项：报告 + 图纸 + 3 分钟视频 + 数据分析 |

## 现状（2026-12-27）

- 尚未开始撰写（本目录只有本 README）。
- **可直接引用的仓库证据**（写报告时按需取用，别抄表）：
  - 主数据与 BOM：`plm/generated/kanban.html`、`plm/generated/partmaster.csv`、`plm/generated/bom_flat.csv`；命令 `plm.ps1 bom`
  - 关键件 MBD：`mbd/`（EXE-001/002/003，`docs/01-MBD标注/*mbd.md`）
  - MCD：`nx-mcd/README.md`、`nx-mcd/exports/*`（16 刚体/12 铰链/4 固定/2 速度/6 位置/4 齿轮/6 信号）
  - 信号映射：`signals/signal_map.csv`（58 条，带 verified）
  - PLC：`plc/program_notes.md`、`plc/program_ladder.txt`（388 步）
  - PLM 过程留痕：`plm/changes/CHG-*.md`、`plm/baselines/BL-v1.1.yaml`、tag `rel/v1.0`/`rel/v1.1`
  - 参数血缘：`plm/data_lineage.md`；需求追踪：`plm/requirements.csv`（`v_requirement_trace`）
  - 打印链：`tools/README.md`、`docs/05-逆运动学与打印管线/*`
