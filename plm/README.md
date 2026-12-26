# plm —— 产品主数据（PLM 的"数据库"层）

> 一句话：**一件（或一个装配体）一份 YAML**；YAML 是机器可读的源，`generated/` 里的表和图都由脚本派生，不手写。
> 2026-12-26 起按学员校对后的口径：去掉 `print_profile`（打印参数归 print-pipeline 管）；新增 `number`（数量）；`type` 增加 `mbdpart`。

## 目录

| 路径 | 内容 |
|---|---|
| `parts/<ID>.yml` | 零件/装配体主数据（文件名 = `id`） |
| `parts/_review.csv` | 人工校对表（唯一手写入口；`rebuild`/`apply` 读它；**不入库**） |
| `changes/CHG-*.md` | 变更记录（一次变更一份；P4 起由 `plm.ps1 change finish` 生成） |
| `baselines/BL-*.yaml` | 基线清单（打 tag 时生成：全部 id + rev + 模型 sha256） |
| `generated/` | 派生：partmaster.csv / bom.csv / kanban.html（不入库） |
| `data_lineage.md` | 参数血缘（贯穿证据） |
| `requirements.csv` | 需求 → 零件 |
| `print_profiles.yml` | **暂留、不引用**：打印参数移交 print-pipeline 负责（PLM 不校验它） |

## 字段（v2）

| 字段 | 说明 |
|---|---|
| `id` | 零件号 `PREFIX-NNN`；前缀：`ASM` 装配体 / `EXE` 执行端件 / `FSU` 送料供料单元件 / `LIN` 库卡机械臂段件 / `REU` 跨装配复用件；**发号后不改** |
| `name` | 名称（与 CAD 文件主干名一致；改名须同步改 CAD，否则 rebuild 会报"缺模型"） |
| `type` | `part` / `mbdpart`（有关键 MBD 标注成品）/ `assembly` |
| `category` | `总装配体` / `子装配体LIN` / `子装配体FSU` / `子装配体EXE` / `打印件` / `CNC件` / `标准件` / `外购件`（其他值只告警） |
| `rev` | 版次 `A01` 起；发布递增 |
| `status` | `draft` / `in_review` / `released` / `obsolete` |
| `owner` | 责任人（现为"团队"） |
| `number` | 数量（整机单台用量，正整数） |
| `material` `process` `mass_g` | 材料 / 工艺 / 质量（可空） |
| `models.sw` | SW 设计件（cad/sw-parts/…） |
| `models.sw_mbd` | SW MBD 标注成品（mbd/…） |
| `models.nx` | NX 对照件（cad/nx-parts/…） |
| `models.nx_instances` | 同件在 NX 里的多实例文件（如 L型连接件_1.._5） |
| `children` | **只对装配体**：`{ 子件id: 数量 }`，BOM 的源（**必填**，P2 待填） |
| `tags` | 标签（可空） |
| `requires` | 依赖的其他件 id（可空） |
| `refs.experiments/reports/docs` | 关联实验/报告/文档路径（可空） |
| `notes` | 一句话说明 / 待办 |
| `updated` | 最后人工确认日期 |

## 工具（tools/plm/yamlkit.mjs v2）

```powershell
# ① 以 _review.csv（自动识别 UTF-8 / GBK）+ cad 现状 重新生成全部 YAML
node tools\plm\yamlkit.mjs rebuild            # 演练：看将生成/删除哪些、有无缺模型/未认领的 NX
node tools\plm\yamlkit.mjs rebuild --write    # 写盘（删掉表里没有的旧 YAML）
node tools\plm\yamlkit.mjs check              # 校验：errors 必须 0；warnings 看一遍

# ② 日常小改：改 _review.csv → apply（不动 models/children）
node tools\plm\yamlkit.mjs review             # 从 YAML 导出 _review.csv（UTF-8 BOM）
node tools\plm\yamlkit.mjs apply
node tools\plm\yamlkit.mjs check
```

- `_review.csv` 编码：UTF-8 或 GBK 都能读（Excel 另存成 GBK 也行；不会出现上次那样的乱码/幽灵行）。
- `rebuild` 会按 `name` 去当前 `cad/sw-parts` 找模型、按 `NX_ALIAS`（改名对照）找 NX 件；找不到会列出来。
- `children` 目前只能在 YAML 里直接填（或按约定给表格由脚本写入）。

## 铁律

1. **改模型必须同批改清单**（模型 → YAML `models.*` / `rev` / `notes`）。
2. 一个事实只有一处手写：`children` 决定 BOM；`partmaster.csv`、`bom.csv` 都是派生物。
3. 发布 = tag `rel/vX.Y` + `baselines/BL-*.yaml`；`status: released` 只是声明。
