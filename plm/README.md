# plm —— 产品主数据（PLM 的"数据库"层）

> 一句话：**一件（或一个装配体）一份 YAML**；YAML 是机器可读的源，`generated/` 里的表和图都由脚本派生，不手写。
> 更新 2026-12-29：已发布 tag 补到 `rel/v1.4`（`31586b5`；`BL-v1.4.yaml` 含 `assets_fingerprint.count=54`）。
> 更新 2026-12-28：`assets.yml` 的 HMI 指向 `hmi/`（active）；移除 old/ 归档与 print_profiles 引用。以下为 2026-12-27（P5 后）说明：`print_profiles.yml` 已移交 print-pipeline 并从 `plm/` 删除（字段 `print_profile` 自 2026-12-26 起不在主数据里）；新增 `assets.yml`、`requirements.csv`；索引器升到 v5（`registry` / `requirements` 两表）。

## 目录

| 路径 | 内容 | 入库？ |
|---|---|---|
| `parts/<ID>.yml` | 零件/装配体主数据（文件名 = `id`，**63 份**） | ✅ |
| `parts/_review.csv` | 人工校对表（yamlkit review 导出；**不是主数据**） | ❌ 忽略 |
| `assets.yml` | 系统/软件资产登记（**11 项**：Unity、PLC、MCD导出、MBD、print-pipeline、plm工具、HMI(active, hmi/)、docs、report、experiments、process） | ✅ |
| `requirements.csv` | 需求 → 零件 → 证据（**10 条**，6 列：`req_id,requirement,source,part_no,evidence,status`；`part_no` 可为空=系统级） | ✅ |
| `data_lineage.md` | 核心参数血缘（7 个参数；v3 按梯形图核实温度/频率行） | ✅ |
| `changes/CHG-YYYYMMDD-NN.md` | 变更记录（`plm.ps1 change finish` 生成；`-aborted.md` = 放弃记录） | ✅ |
| `baselines/BL-vX.Y.yaml` | 基线清单（`plm.ps1 baseline` 生成：全部 id/name/type/rev/status/number + 模型 sha256；**P9 起另有 `assets_fingerprint` 全资产指纹**：PLC/HMI/MCD/Unity/print-pipeline/信号表/治理表/PLM 工具，逐文件 sha256） | ✅ |
| `generated/` | 派生：`partmaster.csv`、`bom.csv`、`bom_flat.csv`、`plm_index.sqlite`、`kanban.html` | ❌ 忽略，随时重生成 |

## 字段（parts v2）

| 字段 | 说明 |
|---|---|
| `id` | 零件号 `PREFIX-NNN`；前缀：`ASM` 装配体 / `EXE` 执行端件 / `FSU` 送料供料单元件 / `LIN` 库卡机械臂段件 / `REU` 跨装配复用件；**发号后不改** |
| `name` | 名称（与 CAD 文件主干名一致；改名须同步改 CAD，否则 yamlkit 报"缺模型"） |
| `type` | `part` / `mbdpart`（有关键 MBD 标注成品，EXE-001~003）/ `assembly` |
| `category` | `总装配体` / `子装配体LIN` / `子装配体FSU` / `子装配体EXE` / `打印件` / `CNC件` / `标准件` / `外购件` |
| `rev` | 版次 `A01` 起；人工递增 |
| `status` | `draft` / `in_review` / `released` / `obsolete` |
| `owner` | 责任人（现为"团队"） |
| `number` | 整机单台用量（正整数） |
| `material` `process` `mass_g` | 材料 / 工艺 / 质量（可空） |
| `models.sw` / `models.sw_mbd` / `models.nx` / `models.nx_instances` | SW 件 / MBD 成品 / NX 件 / NX 多实例（如 `L型连接件_1.._5`） |
| `children` | **只对装配体**：`{ 子件id: 数量 }`，BOM 的唯一来源 |
| `tags` `requires` `refs.{experiments,reports,docs}` | 可空 |
| `notes` | 一句话说明（34 条为空，仅 warning） |
| `updated` | 最后修改日期 |

## 工具（tools/plm/）

| 工具 | 版本 | 干什么 |
|---|---|---|
| `yamlkit.mjs` | v2 | `rebuild [--write]`（以 `_review.csv` + 当前 CAD 重建全部 YAML；自动识别 UTF-8/GBK）· `check`（必填/枚举/路径存在/children 引用）· `review`（导出校对表）· `apply`（写回） |
| `plm_index.mjs` | **v5** | 读 `parts/*.yml` + `assets.yml` + `requirements.csv` → 写 `generated/`：`partmaster.csv`、`bom.csv`、`bom_flat.csv`、`plm_index.sqlite`、`kanban.html`。`--check` 只校验；`--out <目录>` 换输出目录 |
| `plm_query.mjs` | — | 对 sqlite 执行一条 SQL 并打印表格（`--db <path> "SQL"`） |
| `plm.ps1` | P4→P9 | 变更流程：`status · check · bom [id] · show <id> · change start/status/finish/abort · baseline -Tag rel/vX.Y`；baseline 自 P9 起写 `assets_fingerprint`（全资产指纹） |
| `plm.bat` | P9 | 双击菜单入口（cmd）：选项 1~11（刷新看板/体检/状态/校验/BOM/show/change start·status·finish·abort/baseline）；带参数透传 plm.ps1 |

```powershell
# 日常
node tools\plm\plm_index.mjs                 # 重建 generated/（看板/CSV/SQLite）
node tools\plm\plm_index.mjs --check         # 校验（必须 ok:true / errors []）
node tools\plm\plm_query.mjs --db plm\generated\plm_index.sqlite "SELECT ..."
# 主数据校对（改 _review.csv 后）
node tools\plm\yamlkit.mjs rebuild [--write] # 或 review → 改 → apply → check
```

### plm_index.sqlite 里的表 / 视图（schema v5）

| 对象 | 说明 |
|---|---|
| `parts` | 63 件主数据（part_no/name/type/category/rev/status/owner/number/material/process/mass_g/notes/updated） |
| `assets` | 每件的模型文件（part_no/role=sw\|sw_mbd\|nx\|nx_instance/path/exists_in_repo/size_bytes） |
| `bom` | 直接装配边（parent, child, qty） |
| `bom_flat` | 从顶层展开（root,depth,parent,child,child_name,qty_per,total_qty） |
| `registry` | 系统/软件资产登记（来自 `assets.yml`；含 `path_exists`） |
| `requirements` | 需求（req_id, part_no, description, source, evidence, status） |
| `meta` | generated_at / git_head / schema_version / 计数 |
| 视图 | `v_part_overview`（每件：资产数、断链数、子件种数/总件数、被几处引用）· `v_bom_children`（带名称）· `v_mbd_keys` · `v_requirement_trace`（需求+零件名+状态） |

## 变更流程（plm.ps1，P4 起）

```powershell
pwsh -File tools\plm\plm.ps1 change start <name>      # 要求：在 main 且工作区干净 → 建并切入 change/<name>（只允许字母数字._-）
pwsh -File tools\plm\plm.ps1 change status            # 列改动；模型变了→列出必须同步的 YAML（[已改]/[待改]/无引用→需新建）
pwsh -File tools\plm\plm.ps1 change finish -Summary .. -Why .. -Impact .. -Verified .. [-Tag rel/vX.Y] [-Note ..]
#   = 跑 check（不通过则停）→ git add -A → 写 plm/changes/CHG-YYYYMMDD-NN.md → commit "change: <Summary>"
#     → 切回 main → git merge --no-ff → 删分支 →（若给 -Tag）生成 plm/baselines/BL-vX.Y.yaml → commit "release: 基线清单…" → tag
pwsh -File tools\plm\plm.ps1 change abort -Reason ..  # 切回 main（丢弃已跟踪改动）→ 写 CHG-…-aborted.md 并提交 → 删分支（未跟踪文件保留）
pwsh -File tools\plm\plm.ps1 baseline -Tag rel/vX.Y -Note ..   # 单独打基线（必须在 main、干净、tag 不存在、形如 rel/vN.N）；BL 含 63 件 + assets_fingerprint
# 不想敲命令：双击 tools\plm\plm.bat → 菜单选 7/8/9/10/11（或 1~6 只读项）
```

- `finish` 不带参数会逐项 `Read-Host` 询问；`Summary/Why/Impact` 必填。
- 提交后 **`git push` 要单独做**；`baseline` 会产生新提交（“release: 基线清单 …”），所以推完分支再推一次；**tag 不随 `git push` 走**：`git push origin rel/vX.Y`。
- **CHG 编号**：`CHG-YYYYMMDD-NN`（当天序号自增；abort 也占号，文件名带 `-aborted`）。
- 基线 `BL-vX.Y.yaml` 每行：`{ id, name, type, rev, status, number, sw_sha256?, sw_mbd_sha256?, nx_sha256? }`；自 P9 起另有 `assets_fingerprint:`（`count` + 逐文件 `path`/`sha256`：PLC / HMI / MCD / Unity / print-pipeline / 信号表 / 治理表 / PLM 工具）。
- 已发布：
  | tag | commit | 说明 |
  |---|---|---|
  | `rel/v1.0` | `ae6956c` | P2：63 份 YAML + BOM children 合计 76 + ASM-005 并入 ASM-001.models.nx |
  | `rel/v1.1` | `a730c2b` | P4 pilot：EXE-003 补 notes；`plm/changes/CHG-20261227-01.md` + `BL-v1.1.yaml` |
  | `rel/v1.2` | `cf4e17e` | P5+P6 收口：`CHG-20261227-02/03`；`BL-v1.2.yaml` |
  | `rel/v1.3` | `0b79be1` | P7 同步与整理：`CHG-20261228-01`；`BL-v1.3.yaml` |
  | `rel/v1.4` | `31586b5` | 阶段一收尾（P5–P9 同步）：`BL-v1.4.yaml`（generated_at 2026-12-29 00:34；commit 字段 `0788acc`；63 件 + `assets_fingerprint.count=54`） |
  （P5：`97be51d` → 合并 `ab5e210`；P9 元数据同步：`f19b7db` → `0788acc`（直提交，无独立 CHG）；`rel/v1.4` 基线提交 `31586b5`）

## 铁律

1. **改模型必须同批改清单**（`models.*` / `rev` / `notes`）。
2. **一个事实只有一处手写**：BOM 只认 `children`；零件事实只在 `parts/*.yml`；资产只在 `assets.yml`；信号只在 `signals/signal_map.csv`。其他表/CSV/SQLite/看板全是派生。
3. 发布 = tag `rel/vX.Y` + 基线清单；`status: released` 只是声明，**以 tag + BL 为准**。
4. 待核/待定必须如实写进 `verified` / `status` / notes，核对后才改"已核"。
