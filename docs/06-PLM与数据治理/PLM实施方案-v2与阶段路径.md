# PLM 实施方案 v2 与阶段路径（2026-12-24 讨论后定稿草案）

> 依据：学员 2026-12-24 反馈（同意 4 改 + 3 补；答案见 §1）+ 仓库实测。
> 交付方式：P0 → 学员照做 → P1 → …（每阶段一个可验收包）。

## 1. 学员决定（已确认）

| 问题 | 答复 | 落地方案 |
|---|---|---|
| 最终 MBD 三件（`D:\Users\stffs\新建文件夹\`：滚轮 12/19、双螺旋加压送料螺杆改造 12/20、锥齿轮 12/20，无 mbd 后缀） | 保留旧版作历史（初版→终版展示、测试用）；名字服从秩序 | 新件入 `mbd/` 规范名：`EXE-001_滚轮.SLDPRT`、`EXE-002_双螺旋加压送料螺杆改造.SLDPRT`、`EXE-003_锥齿轮.SLDPRT`；旧 `*mbd.SLDPRT` 移 `old/mbd-v1/` |
| `old/old-nx-parts`（29 个，郑给的第一版 STEP 导入） | 留作记录 | 改名 `old/nx-parts-v1-step/`，不进 `cad/` |
| `cad/nx-parts` 71 个 | 全入（有隐性问题及时说） | 全部入 LFS；**不改名**（总装可能引用）；隐性问题见 §5 |
| YAML 英文键 | 可以，全迁（md → yml） | 旧 `plm/parts/*.md` 移 `old/plm-md-v1/`；新 `plm/parts/*.yml` |
| MCD 导出 | 走 NX Open journal；他自己做 | 探针脚本 `阶段整理\nx_mcd_probe.py`；产出 `nx-mcd/exports/mcd_probe.txt` + `signals.csv` |
| PLC 程序 | `D:\Users\stffs\打印喷头程序加专打测试件指令.gxw`（942,592 B，12/23）；可 OCR 校对成 txt | `plc/print-head.gxw`（LFS）+ `plc/program_notes.md`（OCR 校对稿，阅读辅助，非权威）+ `signals/signal_map.csv` |
| 分享链接 | 页面抓不到（SPA 空壳） | 未评价；以本轮讨论和已有结论为准 |
| HMI 触屏 | 未到货 | 预留 `plc/hmi/`（README 占位）+ `signal_map.csv` 留 `hmi` 列 |

## 2. 重建 git 的建议（学员倾向重建）

**建议：重建，但按"三层保险 + 分阶段提交"做**：

1. **备份**：整目录复制到 `D:\Users\stffs\file\备份与留根\PLM-旧库-20261224\`（含 `.git` 与 `.git\lfs\objects`；`git bundle` 不含 LFS 实体，不能只用 bundle）；旧 GitHub 仓库也留着当远端档案。
2. **新仓库**：新建空目录（建议 `D:\Users\stffs\file\AMX-DT-PLM`）`git init` + `git lfs install --local`；新 GitHub 私有仓（建议 `AMX-DT-PLM`）。
3. **分阶段提交**（让历史就是"数据库的发展史"）：
   c1 骨架+规则+README → c2 SW 零件 65 → c3 NX 零件 71 → c4 MBD 成品 3（+old 归档） → c5 Unity 工程 → c6 tools（plm/print-pipeline/dev/nx）+ process → c7 PLC（gxw + notes + signal_map）→ c8 docs/experiments/report → c9 PLM 主数据（yml + schema + scripts + generated）→ tag `rel/v1.0`。
4. **验收**：`git log --oneline` 能看到 c1…c9；`git lfs ls-files` 覆盖全部模型/FBX/视频；`git status` 干净；`git push` 后远端一致。

## 3. 目标目录蓝图（重建后的仓库）

```
AMX-DT-PLM/
├─ README.md                 # 总入口：项目一句话 / 目录地图 / 30 分钟上手 / 当前基线 tag
├─ plm/
│  ├─ parts/*.yml            # 每件一份（零件/装配体/总装），id 即文件名
│  ├─ print_profiles.yml     # 打印参数档（共性参数只写一次：如 "3D打印-标准"）
│  ├─ changes/CHG-*.md       # 变更记录（一次变更一份）
│  ├─ baselines/BL-*.yaml    # 基线清单（tag 时生成：全部 id + rev + 模型 sha256）
│  ├─ generated/             # 派生：partmaster.csv / bom.csv / kanban.html（不入库）
│  ├─ data_lineage.md        # 参数血缘（贯穿证据）
│  ├─ requirements.csv       # 需求→零件
│  └─ README.md              # PLM 使用说明（怎么改、怎么写记录）
├─ cad/sw-parts/ (65)  cad/nx-parts/ (71，含总装 0复合材料打印机械臂.prt)
├─ mbd/                      # 最终 MBD 成品 3 件
├─ nx-mcd/exports/           # MCD 导出（mcd_probe.txt / mcd_objects.csv / signals.csv）
├─ plc/                      # print-head.gxw(LFS) / program_notes.md / hmi/(预留)
├─ signals/signal_map.csv    # ★ 三方信号总表：MCD 信号 ↔ Unity 变量 ↔ PLC 软元件/Modbus 地址
├─ process/                  # 切片/工艺参数快照
├─ unity/                    # Unity 工程（Library 已忽略）
├─ tools/                    # plm/ print-pipeline/ dev/ nx/(journal)
├─ experiments/  docs/  report/
└─ old/                      # 归档：nx-parts-v1-step/、mbd-v1/、plm-md-v1/
```

## 4. 相对上一版（v1 讨论）的增补

| 增补 | 原因 |
|---|---|
| **`signals/signal_map.csv` 三方信号总表** | 第二项任务要求"实现数字孪生体端与物理端的信号映射"；把 MCD 信号、Unity 变量、PLC 软元件/Modbus 地址/换算放一张表，一改全对 |
| **`plm/print_profiles.yml`** | 学员说打印参数"大同小异、有共性"——共性参数抽成 profile，YAML 里只写 `print_profile: 3D打印-标准`，避免 60 份重复 |
| **NX 装配树导出 → 与 YAML children 对账** | 堵"CAD 实例数 vs BOM qty"不一致；由 MCD journal 顺带导出 `assembly_instances.csv` |
| **YAML 不全手填** | 脚本自动生成 60+ 骨架（id/name/rev/status/owner/models/assembly/qty 占位），人只补 `material/process/print_profile/tags/notes`；关键件（EXE-001~003、装配体）细填 |
| **基线清单 BL-*.yaml** | tag 已冻结 commit，但人生读一份清单更快：每颗零件 id + rev + 模型路径 + sha256 |
| **`old/` 归档区** | 旧版模型/旧 md 清单/旧 NX 第一版，既留历史又不污染主干 |

## 5. 实测发现（`cad/nx-parts` 隐性问题，先告知）

1. 71 个里 65 个是 `*_sldprt.prt` / `*_sldasm.prt`（SW 转 NX），**`0复合材料打印机械臂.prt` 是唯一总装**（MCD 对象在它里面）。
2. 有**同名多实例**：`L型连接件_1.._5`、`8mm隔热黄铜_1/_2`、`2.5cm风扇_1`、`螺杆电机42×50_1` 等——可能是同件多实例也可能是不同版，需在 YAML 里定"实例 vs 独立件"规则。
3. 两个轴承名：`angular contact ball bearings gb_sldprt.prt` 与 `标准件-GB╱T 292-2007_锁口内圈型角接触球轴承_B70000C_B706 C__sldprt.prt` → 疑似同一件两种命名，需合并或记别名。
4. **不要改 `cad/nx-parts` 文件名**（总装引用）；`old/old-nx-parts` 是另一套命名（`-N_idNNN_stp`），别混入。
5. `cad/nx-parts` 71 个 19.3 MB、`cad/sw-parts` 65 个 74.9 MB → 全 LFS；LFS 柜子现在 203.3 MB。

## 6. 阶段路径（先出 P0）

### P0 · 定案 + 备份 + 原始资料准备（不重建、不动历史）

1. **备份旧库**（整目录复制，含 `.git` 与 LFS 实体）到 `D:\Users\stffs\file\备份与留根\PLM-旧库-20261224\`；确认大小 ≈ 仓库全量。
2. **原始文件归位**（在旧库工作区先摆好，P1 重建时直接按蓝图拷贝）：
   - 三个最终 MBD → `mbd/EXE-001_滚轮.SLDPRT`、`mbd/EXE-002_双螺旋加压送料螺杆改造.SLDPRT`、`mbd/EXE-003_锥齿轮.SLDPRT`；旧 `*mbd.SLDPRT` → `old/mbd-v1/`；`docs/*mbd.md` 三句 → 先留着，P1 并入 YAML notes。
   - PLC 工程：复制 `D:\Users\stffs\打印喷头程序加专打测试件指令.gxw` → `plc/print-head.gxw`；`plc/hmi/README.md` 占位。
   - `old/old-nx-parts` → `old/nx-parts-v1-step/`（重命名，git mv 或直接资源管理器）。
   - `old/plm-md-v1/`：把 `plm/parts/*.md`（含 `_TEMPLATE.md`）移入（P2 迁 YAML 后完成）。
3. **NX MCD 探针**：打开总装 → 跑 `阶段整理\nx_mcd_probe.py` → 发我 `nx-mcd/exports/mcd_probe.txt`（+ 若生成 signals.csv 一并）。
4. **确认三件事**：新仓库名（建议 `AMX-DT-PLM`）+ 新 GitHub 私有仓名；tag 命名 `rel/v1.0`；`old/` 归档是否保留（建议保留）。

**P0 验收**：备份目录存在且含 `.git\lfs\objects`；三个 MBD 到位并改名；`plc/print-head.gxw` 到位；`mcd_probe.txt` 有内容（≥10 行）；三件事得到答复。

### P1 · 重建仓库 + 分阶段首提
新建目录、init、按 c1…c9 提交、push 新远端、打 `rel/v1.0`。

### P2 · YAML 主数据
schema 定稿；脚本自动生成 60+ 骨架；EXE-001~003 + 3 装配体 + 总装细填；`print_profiles.yml`；`old/` 归档；`plm_index --check` 通过。

### P3 · 索引与视图
`plm_index.mjs` v3（读 YAML）→ SQLite + `generated/partmaster.csv` + `bom.csv` + `kanban.html`。

### P4 · 变更流程
`plm.ps1`（status/bom/show/check/change start|check|edit|finish|abort）+ 基线清单 + 一次真实小改动 pilot + change record。

### P5 · 跨领域资产
MCD 正式导出（mcd_objects.csv / signals.csv / assembly_instances.csv）、`signals/signal_map.csv`、PLC notes、`plm/assets.yml`（Unity/PLC/print-pipeline/HMI 登记）、requirements.csv、data_lineage 补列。

### P6 · 收尾
根 README 重写（交接文档）、`rel/v1.0` 重新打、四张演示图数据、演示脚本。
