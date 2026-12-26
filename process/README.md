# process · 工艺参数表

> 放"工艺参数"本身：打印参数档、材料参数、温度/转速窗口等（CSV / md）。**参数在哪产生就在哪写**，别和 `plm/parts/*.yml` 重复。

## 现状（2026-12-27）

- 本目录尚未建表（只有 README）。
- 已有、可直接引用的参数来源：
  - **切片/打印参数（实测默认值）**：`tools/print-pipeline/output/config/<零件>.config.json` —— `layer_height 0.2`、`bead 1.5`、`hatch 1.2`、`step 0.76`、`fill{type:line, spacing_mm:1.2, …}`、`support{enabled:false, …}`。由 print-pipeline 负责（`print_profiles.yml` 已从 `plm/` 移交过去）。
  - **PLC 温度/PID 参数**：`plc/program_ladder.txt` 步 31/134 —— 路1 目标 D4=3200、路2 D154=3100；采样 D10/D160=500 ms；比例 D13/D163=2500%；积分 D14/D164=500；微分 D16/D166=50；输出上下限 100/0；输出周期 D60/D210=1（量纲待核）。
  - **参数血缘表**（哪个参数被谁引用、有没有验证）：`plm/data_lineage.md`。
- 建议建的第一张表：`process/温度窗口.csv`（材料牌号 / 目标温度 / 实测温度 / 结果 / 来源实验），对应 `data_lineage.md` 第 1 行。
