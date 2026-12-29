# mbd · MBD 标注成品

> MBD = Model-Based Definition：将尺寸公差、GD&T、粗糙度、材料等直接标在 3D 模型里（SolidWorks MBD）

| 文件 | 对应零件（主数据） | 说明 |
|---|---|---|
| `EXE-001_滚轮.SLDPRT` | `plm/parts/EXE-001.yml`（`models.sw_mbd`） | 运动件；见 `docs/01-MBD标注/滚轮mbd.md` |
| `EXE-002_双螺旋加压送料螺杆改造.SLDPRT` | `plm/parts/EXE-002.yml` | 见 `docs/01-MBD标注/双螺旋加压送料螺杆改造mbd.md` |
| `EXE-003_锥齿轮.SLDPRT` | `plm/parts/EXE-003.yml` | 见 `docs/01-MBD标注/锥齿轮mbd.md` |

- 三件的 `type` 均为 `mbdpart`；`models.sw` 为可编辑设计件（`cad/sw-parts/…`），`models.sw_mbd` 指向本目录成品，`models.nx` 为 NX 对照件。
- 基线指纹：`plm/baselines/BL-v1.4.yaml` 里每件的 `sw_mbd_sha256`（同 `BL-v1.3.yaml`）。

## 关于 2026-12-27《MBD 标注审核报告》与哈希对照（重要）

`docs/01-MBD标注/MBD标注审核报告.md`（2026-12-27）审核的是**送审副本**；其哈希与**当前入库成品**不同（历史报告原文未改）：

| 零件 | 受审副本（= 当前 `cad/sw-parts/` 设计件，BL 的 `sw_sha256`） | 当前入库 `mbd/` 成品（BL 的 `sw_mbd_sha256`） |
|---|---|---|
| EXE-001 滚轮 | `21a587e7cd7e1cf87a2de04da1ae2eb2ed9373991e796840b21b06178a5972dc` · 850968 B | `d09d03c9fa00d7169d683e7e9915afdb2991ecf9713eb5a2122e2dc044f12294` · 864116 B |
| EXE-002 双螺旋加压送料螺杆改造 | `c88369f9d2a486bcd10114c6ac0d05b5fcabbf71d49c222c1337178ab9117b71` · 1567296 B | `997a3a1c8ff6b74504eb6d184cfffefcdad7294ab9da94e0bc1a66ac9af7c0be` · 1530602 B |
| EXE-003 锥齿轮 | `3784421e701e5213c9aecdb1c247b0c08b51301d13e05edb3720d49cfd73a514` · 574250 B | `c0032ac2095be2d953f5c3c51620ac0ad468b9a30fb5b5a6fc7515ef86866246` · 572842 B |

- 该审核报告针对的是**送审副本**（上表左列哈希）；**当前入库件**（右列哈希，与 `BL-v1.3`/`BL-v1.4` 一致）与其不同。
- 因此：**审核报告的结论仅适用于受审副本，不能直接挂到当前入库成品上**（不能据此说当前成品"不通过/退回整改"，也不能说已通过）。
- **当前成品的复核 / 签核状态：待确认** —— 以最新评审记录为准；在确认之前，引用 MBD 结论请同时注明"审核对象=送审副本"。
- 两列哈希不同的原因（导出/另存/标注后版本）尚无书面记录，**不猜测**；如需闭环，请补一份"当前成品复核记录"并在此登记。
