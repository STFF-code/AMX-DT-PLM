# mbd · MBD 标注成品（关键件 3 件）

> MBD = Model-Based Definition：把尺寸公差 / GD&T / 粗糙度 / 材料等**直接标在 3D 模型里**（SolidWorks MBD，`.SLDPRT` 走 LFS）。

| 文件 | 对应零件（主数据） | 说明 |
|---|---|---|
| `EXE-001_滚轮.SLDPRT` | `plm/parts/EXE-001.yml`（`models.sw_mbd`） | 运动件；见 `docs/滚轮mbd.md`；旧版 `old/mbd-v1/滚轮mbd/` |
| `EXE-002_双螺旋加压送料螺杆改造.SLDPRT` | `plm/parts/EXE-002.yml` | 见 `docs/双螺旋加压送料螺杆改造mbd.md`；旧版 `old/mbd-v1/` |
| `EXE-003_锥齿轮.SLDPRT` | `plm/parts/EXE-003.yml` | 见 `docs/锥齿轮mbd.md`；旧版 `old/mbd-v1/` |

- 三件的 `type` 均为 `mbdpart`；`models.sw` 为可编辑设计件（`cad/sw-parts/…`），`models.sw_mbd` 指向本目录成品，`models.nx` 为 NX 对照件。
- 旧版（初版/过程版）与旧 md 清单位于 `old/mbd-v1/`、`old/plm-md-v1/`（只读留根，不参与发布）。
- 基线指纹：`plm/baselines/BL-v1.1.yaml` 里每件的 `sw_mbd_sha256`。
