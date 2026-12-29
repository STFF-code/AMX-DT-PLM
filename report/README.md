# report · 提交材料

> 研究报告（Markdown 撰写 → 最后导 PDF）、视频脚本、答辩材料。**一稿一文件**，别覆盖旧稿。

## 建议命名

| 文件 | 内容 | 对应任务 |
|---|---|---|
| `R1-研究报告.md` | 第一项任务研究报告（MBD / MCD / PLM / 信号 / 迭代） | 第一项：报告 + 2 分钟视频 |
| `R1-视频脚本-2min.md` | 2 分钟视频分镜与旁白 | 第一项 |
| `R2-*.md` | 第二项任务（传感器/OPC·Modbus/信号映射/原始数据/改进）材料 | 第二项：报告 + 图纸 + 3 分钟视频 + 数据分析 |

## 现状（2026-12-29）

- **第一项任务研究报告 `R1` 草稿已于 2026-12-29 形成，待用户细改定稿后归档到本目录**（本目录暂存索引；归档后请在此登记文件名、日期与指纹）。
  - 外部当前版本（2026-12-29 晚，v0.3）：`会话\自进化模式-20261119-机创数字孪生咨询\输出\研究报告与报名表\第一项任务研究报告-原位浸渍加压共混复合材料成形装备-v0.3.docx`（464172 B；SHA-256 `6b8be02c965ad9538cd933d9ff63efde4eb83b495faa796b1ffd0395dcc75780`）；同目录 PDF（47 页；SHA-256 `71348affad0a9618d336a0ec7f034a2e225c9444540c6d54b66af98920ec1e6d`）、合稿 `研究报告正文-合稿-v0.3.md`、`tut复审意见采纳与修订回执-v0.3.md`。v0.2（`7e58f872…e2edc`）与 v0.1（`ea177c78…da012`）留档。
  - 报告所依据的仓库口径：v0.2 以 `7a1d8d7` 为基线；v0.3 另按六位 tut 实测与 Unity 场景复核（仓库第三次文档校正见 git log）；均不改变 `rel/v1.4`/`BL-v1.4` 冻结快照。
- 视频脚本、第二项任务材料尚未开始（本目录暂无其它文件）。

## 可直接引用的仓库证据（写报告时按需取用，别抄表）

- 主数据与 BOM：`plm/generated/kanban.html`、`plm/generated/partmaster.csv`、`plm/generated/bom_flat.csv`；命令 `plm.ps1 bom`（改过 YAML 后先跑 `node tools\plm\plm_index.mjs` 重新生成）
- 关键件 MBD：`mbd/`（EXE-001/002/003，`docs/01-MBD标注/`）；**注意**《MBD标注审核报告》针对送审副本、哈希与当前入库成品不同——引用结论前先看 `mbd/README.md` 的哈希对照与 `docs/01-MBD标注/README.md` 的文档状态索引
- MCD：`nx-mcd/README.md`、`nx-mcd/exports/manifest.json`（**17 刚体 / 13 铰链 / 4 固定 / 3 速度控制 / 6 位置控制 / 4 齿轮 / 9 碰撞体 / 13 信号 / 10 条映射**；2026-12-28 导出）；运行时脚本 `nx-mcd/NxTrajectoryBehavior.cs`
- 信号映射：`signals/signal_map.csv`（**59 条** SG-01~SG-59，带 `verified`）、`signals/README.md`（含 Unity 回写口径）
- PLC：`plc/print-head.gxw`（2026-12-28 22:24 版）、`plc/PLC_code.txt`（**130 条指令 / 459 步**，步 0~458）、`plc/README.md`（程序结构/新旧差异/待核）
  - 旧 `program_ladder.txt` / `program_notes.md`（388 步）已移除，需要时在 git 历史（`rel/v1.3` 及之前）取回
- 工艺参数：`process/01-打印工艺/打印链默认参数.md`、`process/02-PLC温控与脉冲/PLC工艺参数.md`（现行**自定义 PI + PWM + 看门狗**参数）、`process/03-热模型/`
- PLM 过程留痕：`plm/changes/CHG-*.md`（4 条：20261227-01/02/03、20261228-01）；`plm/baselines/BL-v1.4.yaml` + tag **`rel/v1.4` → `31586b5`**（`assets_fingerprint.count=54`；已发布 tag `rel/v1.0`~`rel/v1.4`）
- 参数血缘：`plm/data_lineage.md`；需求追踪：`plm/requirements.csv`（`v_requirement_trace` 视图）
- 打印链：`tools/README.md`、`tools/print-pipeline/README.md`、`docs/05-逆运动学与打印管线/*`
- 文档总索引：`docs/README.md`（按方向 7 类 + `docs/HMI/`）
