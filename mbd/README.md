# mbd · MBD 标注成品

> MBD = Model-Based Definition：将尺寸公差、GD&T、粗糙度、材料等直接标在 3D 模型里（SolidWorks MBD）

| 文件 | 对应零件（主数据） | 说明 |
|---|---|---|
| `EXE-001_滚轮.SLDPRT` | `plm/parts/EXE-001.yml`（`models.sw_mbd`） | 运动件；见 `docs/01-MBD标注/滚轮mbd.md` |
| `EXE-002_双螺旋加压送料螺杆改造.SLDPRT` | `plm/parts/EXE-002.yml` | 见 `docs/01-MBD标注/双螺旋加压送料螺杆改造mbd.md` |
| `EXE-003_锥齿轮.SLDPRT` | `plm/parts/EXE-003.yml` | 见 `docs/01-MBD标注/锥齿轮mbd.md` |

- 三件的 `type` 均为 `mbdpart`；`models.sw` 为可编辑设计件（`cad/sw-parts/…`），`models.sw_mbd` 指向本目录成品，`models.nx` 为 NX 对照件。
- 基线指纹：`plm/baselines/BL-v1.1.yaml` 里每件的 `sw_mbd_sha256`。
