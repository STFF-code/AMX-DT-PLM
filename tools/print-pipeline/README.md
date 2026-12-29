# print-pipeline —— STL 零件 → 摆位界面 → KRL 源程序 → 关节角 CSV

```
STL 三角网格
   │
   ├─① ui/          浏览器里摆位 + 选支撑/填充  ──▶  临时 config.json（切片结束即删）
   │                 工艺参数配置（可复用）      ──▶  profiles.json
   │
   ├─② slice/       切片 + 刀路（infill 填充 / supports 支撑） ──▶  .src
   │
   ├─③ ik/          逐帧逆运动学 ──▶  csv\traj_<名>.csv（Unity） / nx_traj\nx_traj.csv（NX，固定名）
   │
   └─④ unity/       TrajectoryPlayer + PrintTrailLightup 播放（空走不出料）
       ⑤ nx/          NX MCD Runtime Behavior 用轨迹（t_s,q1..q6；秒；度）
```

## 一键脚本 `run.ps1`

```powershell
cd D:\Users\stffs\file\AMX-DT-PLM\tools\print-pipeline
.\run.ps1                                  # 拖入 STL → 浏览器摆位 → 选 1/2（选 2 后再选 1/2/3）
.\run.ps1 D:\part.stl -Mode 2              # 同上；还会问：1=仅 unity_csv 2=仅 nx_csv 3=全部
.\run.ps1 D:\part.stl -Mode 2 -OutKind 3    # 同上，直接出 .src + unity_csv + nx_csv
.\run.ps1 D:\part.stl -Mode 2 -OutKind 2 -NxStartSec 0 -NxEndSec 60   # 仅 nx_csv，截 0–60 s
.\run.ps1 D:\part.stl -Mode 1 -NoUI -RotX 180 -Offset 26,95,0   # 不开界面，只出 .src
```

双击 `run.bat` 等价（带 `chcp 65001`，中文不乱码）。

六步：找 Python → 读模型 → **网页摆位** → 选模式（选 2 后再选轨迹输出：1 仅 unity_csv / 2 仅 nx_csv / 3 全部）→ 切片 → （选 2 时）逆解。结束停在"按任意键"。

### 网页摆位界面（`ui/`）

`run.ps1` 会起一个只监听 `127.0.0.1` 的小服务（随机端口），把地址写进 `%TEMP%\pose_ui_*.url`，然后自动打开浏览器。

页面里能做的事：

| 区域 | 内容 |
| --- | --- |
| 参数配置 | 下拉选择已保存配置 → **应用**（只应用工艺参数，不移动零件）/ **删除**；输入名字 → **保存**当前工艺参数，名字留空自动命名为 `配置1`、`配置2`… |
| 摆位 | X/Y/Z 平移、绕 X/Y/Z 旋转（滑块+数字）；按钮：底面贴台面 / 居中 / 自动摆放 / 重置 |
| 支撑 | 启用开关、算法（tree / pillar）、悬垂角、落点间距、离件间隙 |
| 填充 | 类型（line / zigzag / grid / concentric / honeycomb）、间距、方向、逐层转角、密度、周长环 |
| 切片 | 层高、带宽、点距 |
| 模型 | 原始/预览三角面、原始尺寸、当前包围盒、工作区，以及 X/Y/Z 占工作区比例条 |
| 视野 | 左键拖=转视角，滚轮=缩放，Shift+拖=平移视角；工作区网格 + 60 mm 立柱；右上角可「适配视图 / 重置视角」 |
| 状态 | 实时显示变换后包围盒；超出工作区时状态变红、台面变红并弹出提示（可一键自动摆放） |

点「保存并切片」→ 页面把参数 POST 给本地服务 → 写到本次运行的临时配置 `%TEMP%\print-pipeline-<guid>\<零件名>.config.json` → 服务退出 → `run.ps1` 接着切片；**切片一结束（或取消 / 超时 / 异常）临时目录即被删除**，不再按零件留存配置。
点「取消」或超时（`-UiTimeoutSec` 默认 1800 s）→ 不保存，退回命令行摆位。

#### 工艺参数配置（`profiles.json`）

「参数配置」卡片里保存的是一份**可跨零件复用的工艺参数**，与零件摆位无关：

- 存放位置：`tools\print-pipeline\profiles.json`（首次在界面点「保存」时生成；可用 `config_server.py --profiles <路径>` 改到别处）。
- 包含字段：`layer_height`、`bead`、`hatch`、`step`、`fill{type, spacing_mm, angle_deg, per_layer_deg, density, margin_mm}`、`support{enabled, algorithm, overhang_deg, spacing_mm, foot_margin_mm}`、`contour`。
- **不包含** `offset` / `rot` / `stl`；在界面应用配置只改工艺参数，**不会移动零件**。摆位仍只属于当次切片，随临时配置一起丢弃。
- 名字留空时由服务端自动取第一个未占用的 `配置N`（`配置1`、`配置2`…）；同名保存会覆盖（界面先确认）。
- 对外接口：`GET /profiles`、`POST /profiles/save {name, params}`、`POST /profiles/delete {name}`；`POST /save` 仍负责本次切片的临时配置。
- 文件结构为 `{"profiles": {"<名字>": {…参数…}}}`，与 `plm\print_profiles.yml` 的参数字段形状一致，便于以后导出/导入。

> 界面是**纯本地单页**（无 CDN、无外部依赖），模型预览按面积抽稀到 4000 面。

### 参数

| 参数 | 默认 | 说明 |
| --- | --- | --- |
| `-Stl` | —— | STL 绝对路径；不填会提示（可拖文件进窗口） |
| `-Mode` | 交互 | `1` = 只出 `.src`；`2` = 再出轨迹，随后选轨迹输出（见 `-OutKind`） |
| `-OutKind` | 交互 | 仅 `-Mode 2`：`1` = 仅 unity_csv；`2` = 仅 nx_csv；`3` = 全部生成。不给会问 |
| `-NoUI` | 关 | 不开网页界面，改用下面这些命令行参数摆位 |
| `-RotX/-RotY/-RotZ` | `0` | 切片前旋转（度），先转后移 |
| `-Offset` | 自动 | 平移 `x,y,z`（基底系 mm）；不给则自动居中摆放 |
| `-Fill` | `line` | 填充策略（`-NoUI` 时用） |
| `-Support` / `-SupportAlgo` | 关 / `tree` | 是否生成支撑、用哪种 |
| `-LayerHeight` / `-Hatch` / `-Bead` / `-Step` | 0.2 / 1.2 / 1.5 / 0.76 | 层高、填充间距、带宽、LIN 点距 |
| `-Psi` | `120` | 逆解的喷嘴滚转角 |
| `-Install` | 关 | 出完 CSV 顺手复制到 `unity/Assets/StreamingAssets/traj_<名>.csv` |
| `-NxStartSec` / `-NxEndSec` | -1 / -1 | NX 轨迹只写 [起,止] 秒窗口（-1 = 全程）；NX 文件 `t_s` 相对窗口起点归零 |
| `-UiTimeoutSec` | `1800` | 界面等待超时 |
| `-NoPause` | 关 | 结束不等按键（被别的脚本调用时用） |

**用界面时**：界面的配置会覆盖命令行的「层高/带宽/间距/填充/支撑/摆位」，其它参数（点距、速度、psi…）仍按命令行。

### 产物

```
output/
├── src/<零件名>.src               KRL 源程序
├── csv/traj_<零件名>.csv          关节角轨迹（含 extrude 列；Unity 用）
└── nx_traj/nx_traj.csv            NX MCD 轨迹（固定名；每次生成覆盖旧文件）
```

> **不再有 `output\config\`**：界面里为一次切片选的参数只写进 `%TEMP%\print-pipeline-<guid>\`（含界面地址文件），切片一结束 / 取消 / 异常就删除。要跨零件复用的工艺参数请用界面的「参数配置」，它另存在 `tools\print-pipeline\profiles.json`，不随零件变化。

> **NX 轨迹固定为 `output\nx_traj\nx_traj.csv`**：NX 只做可行性验证、不改 NX 脚本，而 NX 脚本里的 `CsvPath` 固定指这个文件，所以**所有零件都同名、前后覆盖**——每次生成 NX 轨迹都会替换上一次的内容。运行时会用黄字提醒。

### NX 轨迹（`output/nx_traj/nx_traj.csv`，固定名、覆盖）

- 表头：`t_s,q1,q2,q3,q4,q5,q6`；`t_s` 秒（相对窗口起点归零）、`q1..q6` 度。
- **直接来自本管线 IK 的 Q 列**（零位=装配保存姿态、各轴方向已核对 ⇒ 不需要再对 Unity 数据做二次转换/符号零位变换）。
- 采样时刻沿用原 `t_ms`（非均匀）；NX 脚本按 t 线性插值。
- 截窗口：`.\run.ps1 part.stl -Mode 2 -OutKind 2 -NxStartSec 0 -NxEndSec 60`，或手工 `python ik\src2csv.py --src x.src --nx-out output\nx_traj\nx_traj.csv --nx-start 0 --nx-end 60`。
- 典型用途：NX MCD `Runtime Behavior` 读这个文件驱动 `POS_J1..POS_J6`；Unity 仍用 `csv\traj_*.csv`，两份产物同源。

## 插件：填充策略 `infill.py`

| type | 说明 | 适用 |
| --- | --- | --- |
| `line` | 单向平行线 | **浆料默认**：不在件内 180° 反复碾压 |
| `zigzag` | 之字形 | 与旧版 `raster_fill` **逐点等价**，兼容老产物 |
| `grid` | 网格（两向） | 强度要求高；材料约 2× |
| `concentric` | 同心轮廓 | 薄壁/环形件，表面质量好 |
| `honeycomb` | 蜂窝 | 省料；细分支会留给周长环 |

`zigzag` 已验证与旧实现**逐点偏差 0.000e+00**，所以默认不改变既有输出。
实测：`zigzag` 与旧实现 `raster_fill` 在 3 个数据集 × 15 组角度/边距参数（45 组）上逐点偏差 `0.000e+00`；孔内误覆盖 0、误覆盖面积 `0.000 mm²`；三个测试层的填充覆盖率为 94.5%~100%（bio 件 `honeycomb` 因细分支交由周长环，单独填充 84.6%、加周长环 98.8%）。

## 插件：树状支撑 `supports.py`

- `tree`：悬垂点云 → 向下生长 → **邻近枝合流** → 落基板/落零件即止（CuraEngine TreeSupport / PrusaSlicer Organic 同族，源头 Dumas 2014 *steady scaffolding*）
- `pillar`：竖直柱（对照）
- 逐层检查与零件间隙，违规恒为 0；支撑会像普通填充一样被打出来

实测对比（layer 0.2）：

| 试件 | tree | pillar |
| --- | --- | --- |
| 合成蘑菇（宽冠+细柱，真需要合流） | 2396.6 mm / 2206 笔画 | 5467.8 mm / 6720 笔画（**+128%**） |
| bio 侧卧（竖直格栅） | 1450.4 mm / 1315 笔画 | 583.9 mm / 599 笔画（**更省**） |

→ **没有一种算法永远更优**，所以界面上把两种都开放，由用户按件选。

## 手工调用（想细调时）

```powershell
$py = 'C:\Users\stffs\.dsh\dsh-runtimes\primary-runtime\dependencies\python\python.exe'

# 切片（可选填充策略与支撑）
& $py slice\stl2src.py --stl part.stl --out out\part.src `
      --rot-x 180 --offset 26,95,0 --layer-height 0.2 `
      --fill line --hatch 1.2 --bead 1.5 --support --support-algo tree

# 用一份配置 JSON 切片（配置优先级最高；键：offset/rot/layer_height/bead/hatch/step/fill/support/contour）
# 界面「保存并切片」产生的单次配置只在运行期间存在，需要复现请自己在界面另存为「参数配置」或保留一份 JSON
& $py slice\stl2src.py --stl part.stl --out out\part.src --config D:\path\to\my.config.json

# 逆解
& $py ik\src2csv.py --src out\part.src --out out\traj_part.csv --psi 120

# 只出 NX 轨迹（固定名；可截窗口）
& $py ik\src2csv.py --src out\part.src --nx-out output\nx_traj\nx_traj.csv --nx-start 0 --nx-end 60

# 朝向顾问 / 截面渲染 / 补 extrude 列
& $py slice\stl_advise.py part.stl --layer 0.2 --hatch 1.2 --detail
& $py slice\render_slices.py part.stl 割面.png --rot-x 180
& $py ik\add_extrude.py --src out\part.src --csv 旧.csv
```

## 关键约定（别改错了）

1. **坐标**：STL 的 mm 直接当基底系（`$BASE[1]`）mm。基底系 → 模型系减 `t0 = (−385.1972, −125.582425, −50)`。
2. **朝向**：喷嘴始终竖直向下（A,B,C = −177.220, 0.210, −179.940）；滚转 `psi=120°`。
3. **运动链**：来自 Unity 场景真值，不是 DH 近似；模型改了用 `--check-scene` 复核。
4. **`useWristCompensation` 必须为 0**。
5. 支撑折线并进同层 `fills`，所以走路径/出料规则与普通填充一致。

## 文件

| 文件 | 作用 |
| --- | --- |
| `run.ps1` / `run.bat` | 一键脚本（UTF-8 BOM，别存成 ANSI） |
| `ui/config_server.py` | 本地小服务：静态页 + 收配置（只监听 127.0.0.1） |
| `ui/index.html` | 摆位界面（单页、无外部依赖、软件渲染） |
| `slice/stl2src.py` | 切片 + 刀路 + 出 KRL；`--info` 出机器可读尺寸 |
| `slice/infill.py` | 五种填充策略 |
| `slice/supports.py` | 树状/竖柱支撑 |
| `slice/stl_advise.py` | 朝向顾问 |
| `slice/render_slices.py` | 截面渲染 |
| `ik/src2csv.py` | 逆运动学 + CSV（含 extrude） |
| `ik/add_extrude.py` | 给历史 CSV 补 extrude 列 |
| `output/` | 产物（`src\`、`csv\`、`nx_traj\nx_traj.csv`）；不含按零件的配置 |
| `profiles.json` | 界面「参数配置」保存的跨零件工艺参数（首次保存时生成；不含摆位） |
