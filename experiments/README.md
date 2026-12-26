# experiments · 实验与验证产出

> 一次实验一个目录：`YYYYMMDD_runNN/`，内含 参数（json/csv）/ 照片 / 尺寸测量 / 异常记录。目前只有 stl转src 的校验图。

## 现有产出

| 目录 | 内容 |
|---|---|
| `stl转src实验产出/` | 切片/轨迹校验图 5 张：`割面_原样.png`、`割面_翻面.png`、`校验图_连接板.png`、`校验图_B0.png`、`校验图_C0.png`（来自打印链 stl转src 实验） |

## 命名规范（新实验照此）

```
experiments/
└── 20261227_run01/
    ├── params.json        # 用了哪组工艺参数（可引用 tools/print-pipeline/output/config/*.json）
    ├── run.log            # PLC/Unity 记录或手工记录（原始数据入库）
    ├── photos/            # 打印件照片
    ├── measurements.csv   # 尺寸/质量/缺陷
    └── notes.md           # 结论 + 下一步（回写到 plm/data_lineage.md 第 ⑦ 列 与 plm/changes/）
```

- **原始数据要原样入库**（CSV/日志不改），分析结果另放 `analysis/` 子目录。
- 实验结论若改变设计：走 `plm.ps1 change`（模型 + YAML 同批，CHG 记录里引用实验目录）。
