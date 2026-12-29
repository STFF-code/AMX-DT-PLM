# experiments · 实验与验证产出

> 按方向分类（`01`–`05`），一次实验一个目录（`<主题>_YYYYMMDD/`），**原始数据原样入库**，分析结果另放 `analysis/`。
> 整理：2026-12-28（从各会话 `输出/` 与实测记录汇入；每目录的 `来源` 见下表）。

## 目录

| 目录 | 内容 | 来源会话 |
|---|---|---|
| `01-MBD标注/滚轮_20261217/` | 滚轮 MBD 整改前后截图 9 张（DimXpert 红叉、技术要求遮挡、重开验证…） | `{通用}-20261217-滚轮MBD检查重建` |
| `01-MBD标注/锥齿轮_20261219/` | 锥齿轮 MBD 标注预览 1 张 | `ptc-20261219-锥齿轮MBD标注` |
| `01-MBD标注/MBD标注审核_20261227/` | 三件 MBD 审核取证图 25 张 + `审核发现清单.csv` | `PTC模式-20261227-MBD标注检查` |
| `02-PLC与HMI/PLC通信实测_20261204/` | Modbus 探测记录 md + 3 份 `watch_plc*.csv`（D301/D302/M10/M12 时间线，含“M10/M12 站稳 36 s”那次） | 06-PLC 教学实测记录（本会话 `输出/教学/06-PLC驱动Unity/实测记录/`） |
| `02-PLC与HMI/HMI在线模拟_20261228/` | SmartManager 在线模拟运行截图 2 张（TCP） | `hmi/截图/`（同文件另在 `hmi/`） |
| `03-NX-MCD/碰撞体修复_20261228/` | `验收_新增碰撞体清单.csv`、`验收_重载只读检查.txt`、`创建执行端碰撞体_NXOpen.py` | `PTC模式-20261228-碰撞体选中排查` |
| `03-NX-MCD/仿真诊断日志_20261226/` | NX Runtime Behavior 的 `diag.txt / diag_step.txt / diag_stop.txt / diag_plc.txt`（Level 1 跑通、24383 步 / 243.83 s 那次） | `C:\Users\stffs\nx_hil\`（NX 运行时写的诊断） |
| `04-Unity/线条锯齿_20261127/` | 复现图 3 张（fig1_holes / fig2_winding / fig3_repro）+ `FiberTubeMesh-winding-fix.patch` | `标准模式-20261127-Unity线条锯齿诊断` |
| `05-逆解与打印管线/` | 切片/轨迹校验图 5 张：`割面_原样.png`、`割面_翻面.png`、`校验图_连接板.png`、`校验图_B0.png`、`校验图_C0.png`；索引见 `experiments/05-逆解与打印管线/README.md` | `标准模式-20261201-机械臂逆运动学轨迹CSV` |

## 命名规范（新实验照此）

```
experiments/<方向>/<主题>_YYYYMMDD/
├── params.json        # 用了哪组工艺参数（引用 process/ 下的参数表）
├── run.log            # PLC/Unity/NX 记录或手工记录（原始数据入库）
├── photos/            # 打印件照片 / 截图
├── measurements.csv   # 尺寸/质量/缺陷
└── notes.md           # 结论 + 下一步（回写到 plm/data_lineage.md 与 plm/changes/）
```

- **原始数据要原样入库**（CSV/日志不改），分析结果另放 `analysis/` 子目录。
- 实验结论若改变设计：走 `plm.ps1 change`（模型 + YAML 同批，CHG 记录里引用实验目录）。
- 尚未有实测的（温度窗口、打印件实测、质量检测）：待补。