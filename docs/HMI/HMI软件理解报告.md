# AMX SmartManager Pro / HMI 软件理解报告

> 子智能体：lead（PTC模式）｜落盘时间：2026-12-28 04:25（Asia/Shanghai）｜用途：为后续“用户给出一段代码，判断能否在该 HMI 软件上实现”建立客观事实底稿。

## 0. 结论先行

1. 这台电脑上装的是 **AMX SmartManager Pro（SmartManager）**，是一款 Qt 写的组态/人机界面工程软件；配置文件 `D:\AMXSmartManagerPro\ProConfigure\proInfoConfig.ini` 记录版本 **PCVer=1.3.68，PCBulid=1213**（原样字段，构建号含义未独立确认）。它同时带有 `simulator.exe`、`SmartConverter.exe`、宏编辑器、配方/事件/资料取样、MQTT 等能力。
2. 在软件的新建工程机型树里，**AMX-MT070IE(800x480)** 是受支持的机种，位于 `AMX-MT 系列`；已用 computer use 实际启动软件并选中它，右侧硬件信息与类型库一致。
3. 软件内置的设备驱动列表中有 **Mitsubishi FX3U/FX3G**（串口）、**Mitsubishi FX3U (Ethernet)**、**Mitsubishi FX232/485BD**、以及一系列 **MODBUS RTU/TCP** 与 **MODBUS Server**。所以 HMI 与 AMX-FX3U 系列 PLC 通信有成熟通路，不需要先写底层协议。
4. **HMI 侧可编程的主要载体是“宏指令（Macro）”**：类 C 语法、强类型变量、一维数组、if/switch/for/while、子函数、数学/位/字符串/校验函数、以及同步/异步读写 PLC 的 GetData/SetData。它适合做界面逻辑、数据换算、配方、记录、通信调度；**不适合当硬实时控制器**（HMI 对 PLC 的读写受串口/网络通信周期影响，官方明确提醒宏执行速度会受 PLC 通讯速度影响，死循环可能造成 HMI 当机）。
5. **文档版本需分层看待**：用户给的 425 页 PDF 是较老的说明书（内文示例多标“本软件 1.1.26”，封面写 2021-07-01 发布、持续更新），其中不少对象/函数标了“暂未启用/暂不支持”；而本机安装目录里的 `Help.chm / Help_Eng.chm / MacroHelp.chm` 是更新版帮助，列出更多已文档化能力。最终“某功能在这台 PC 的 1.3.68 上、在 MT070IE 目标上是否真可用”，必须以**当前软件的属性面板 + 编译通过 + 模拟运行**为准；本报告对三类证据分别标注。

## 1. 本次取证范围与限制

- **已实证（GUI）**：通过 computer use 启动 `D:\Users\stffs\AMX SmartManager Pro.lnk`（目标 `D:\AMXSmartManagerPro\AMX SmartManager Pro.exe`）；启动页有“打开新的文件 / 打开旧的文件 / 打开范例文件”；新建页机型树含 AMX-MT070IE(800x480)，点选后右侧显示型号与接口；确定后进入未保存工程 `easyhmi1.hmi`，并弹出“系统参数设置”，设备表首行为 `Local HMI / 本机 / AMX-MT070IE(800x480)`。
- **未落盘、未改动用户资产**：没有保存该探针工程，没有改动 `D:\AMXSmartManagerPro` 下的文件，也没有打开或修改任何已有用户工程。探针进程目前仍停在未保存状态（详见会话 README 收尾注记）。
- **未完成（GUI）**：逐个打开元件工具箱/宏编辑器/编译/模拟。原因是点开“新增设备”的“设备属性”大列表后，窗口自动化读取挂起（CUA provider 超时），随后为防干扰用户已停止 GUI 操作。因此“MT070IE 对每个高级对象/每条宏函数的开启情况”未逐个界面点验，下文以软件自带文件与帮助文档为证据并标注不确定性。
- **已实证（安装文件静态取证）**：版本 INI、`CSV\TypeInfoFile.db`（SQLite）、`CSV\MacroCodeInfo.db`（SQLite，165 条宏函数/关键字元数据）、主程序字符串（驱动名称表）、`MacroHelp.chm` 与 `Help_Eng.chm` 解包后的当前帮助文本、`exampleProHmi\*.hmi` 仅查看了文件头。
- **已实证（文档）**：`AMSAMOTION-HMI.pdf` 425 页全文抽取（291,681 字符、458 条书签）；用户后补的 `AMX-FX3U-M---PLC_Ver1.2.pdf` 110 页与 `三菱3U 32PLC系列.pdf` 44 页。
- **未验证（物理层）**：本机未连接 HMI/PLC，未做下载、在线模拟、实际串口/网口联调；所有接线、默认参数、协议端口来自手册，不是现场实测。

## 2. 软件定位与工程流程

| 环节 | 事实 | 证据 |
| --- | --- | --- |
| 新建工程 | 选机型（可使用范本）→ 系统参数设置 → 新增设备 → 设置地址 → 画界面/放元件/写宏 | 手册第二章；GUI 实证 |
| 保存/编译 | 编辑保存为 `.hmi`；编译生成 `.exhmi` 后才能下载到 HMI；编译失败的宏不可下载 | 手册 2.3；MacroHelp introduce |
| 模拟 | 离线模拟不接任何装置；在线模拟时 PC 直接连接 PLC | 手册 2.4；当前帮助 project_menu |
| 下载/上传 | 以太网（指定 IP 或 HMI 名称）、USB、U 盘/SD 卡（建立下载数据再在 HMI 上选 Download）；可从 HMI 上传工程 | 手册 2.5–2.6；当前帮助 project_menu |
| 附带工具 | `simulator.exe` 独立模拟器、`SmartConverter.exe` 将资料取样/事件记录转 Excel；CHM 还提到 AdministratorTools、DatabaseEditor、AddressViewer 等工具（根目录仅见部分可执行文件，未逐个启动） | 安装目录；手册第二十三章；帮助 installed.html |
| `.hmi` 文件头 | 魔数 `rth02`（ASCII `72 84 68 30 32`），随后可见 `proInfo.txt`、`Cell.db`、`recipe.db` 等条目名，像打包容器；**未破解、不建议直接改二进制**，走官方 GUI/宏编辑器 | `exampleProHmi\macro.hmi` 等文件头 |

当前版本与手册的差异提示：`MacroCodeInfo.db`、`Help_Eng.chm`、主程序驱动列表均反映 1.3.68；手册中的“暂未启用”不能直接当作 1.3.68 的现状，反过来新帮助里列出的条目也不能保证 MT070IE 固件全部承载。

## 3. 目标硬件画像

### 3.1 触摸屏 AMX-MT070IE

- 软件机型树与 `TypeInfoFile.db` 的 `typeInfo` 均确认：**AMX-MT070IE(800x480)**，系列 AMX-MT；类型库固件族 `MTxxxxxxNE`，芯片平台 T113，配套固件版本记录 1.3.68；安装目录 `HMISoft\MTxxxxxxNE` 为对应固件文件（12,032,048 字节）。
- 类型库给出的接口：**触控：电阻式（Touch：Resistance）；COM1：RS-232；COM2：RS-485, RS-422；COM3：RS-232, RS-485；Ethernet：LAN；Wifi：NA；USB HOST：Yes**。GUI 选中该机型后右侧显示同样的 COM/以太网信息（面板预览图初始仍显示范本型号 MR1021NE 是界面绘制延迟/范本，实际选中的 Text 为 AMX-MT070IE）。
- 同系列在软件里还有 MT043C/043IE(480x272)、MT070C(800x480，无 LAN)、MT102C/102IE(1024x600)；**MT070IE 是带 LAN 的 7 寸 800×480 型号**，后续做界面要按 800×480 布局。

### 3.2 PLC AMX-FX3U-M32MT-E（来自用户补的两份 PDF）

⚠ 文档覆盖范围：`AMX-FX3U-M---PLC_Ver1.2.pdf`（2024-10，标题《AMX-FX3U-M 系列可编程控制器使用手册》）正文只列 **AMX-FX3U-M26MR/M26MT/M26MR-E/M26MT-E**（26 点系列）；后补的《三菱3U 32PLC系列.pdf》（元数据标题《FX3U-M32M系列产品手册_ver1.0_250528》）列的是 **FX3U-M32MR-E / FX3U-M32MT-E** 等 32 点系列。用户型号里的 `AMX-` 前缀 + `M32` 组合没有在任何一份手册中逐字出现；按“32 点、MT 晶体管、-E 带网口”推断对应后者的 FX3U-M32MT-E 规格，正式联调前应以实物铭牌/软件读出型号复核。

按 M32M 系列 v1.0 手册，FX3U-M32MT-E 规格：

| 项目 | 规格 |
| --- | --- |
| 数字量 | 16 路输入 + 16 路输出；MT 为 NPN 晶体管输出（光耦隔离）；输出含高速脉冲 Y0~Y3 共 4 路 100K（手册 2.1 写“脉冲频率 4 路100K、输出类型 NPN”；型号表也有 4 路高速输出标记） |
| 模拟量 | 2 路输入（0~10V/0~20mA，DIP 切电压/电流）+ 2 路输出（0~10V/0~20mA），12 位；AD1/AD2 对应 D8030/D8031，DA1/DA2 对应 D8080/D8081，数值 0~4000 |
| 高速计数 | 单相 6 路 X0~X5（X0~X3 100K，X4~X5 20K），AB 相 2 路 |
| 编程/兼容 | 兼容三菱 FX3U 大部分指令，可用 GX Works2/GX Developer；用户程序容量 0~16K 步；支持 RUN/STOP、时钟万年历 |
| 通信口 | **RS422（编程口）×1、RS485 ×1、以太网 RJ45 ×1、4G 选配（M32MT-E 为 0）** |
| 通信协议 | FX3U PLC 协议、MODBUS RTU、MODBUS TCP（以及网口 MC 协议） |
| 电源/安装 | DC24V 端子；NPN 输出公共端最大 2A、单点 0.5A（晶体管）；约 153×80×62 mm |

通信关键事实（出自 M32M v1.0 手册第 5 章；旧 AMX 版手册对 RS422/RS485 的说法一致）：

- **RS422 编程口**：也可与支持 FX3U 协议的触摸屏/上位机通信；默认通信参数 **9600、7、EVEN、1（波特率自适应）**。
- **RS485**：可作为 FX3U PLC 协议口，也可配置为 MODBUS RTU 主站或从站。用 MODBUS RTU 从站（PLC 当从站，HMI 当主站）时，由 PLC 程序用 M8411 驱动写 **D8200=K2**，D8420 设通信格式（例 0x0181=9600,8,N,1,RTU）、D8434 设站号 1~247，**断电重启后生效**；主站用 D8200=K1、D8400 等、ADPRW 指令。旧 AMX-FX3U-M 手册明确“出厂默认 RS485 是 FX3U PLC 协议口（D8200=0），9600,7,EVEN,1”。
- **以太网**：默认 IP **192.168.1.18**，掩码固定 255.255.255.0，网关默认同网段 .1；可通过 D8470/D8471（M8411 驱动写）更改并断电重启。**MODBUS TCP 固定 502 端口（4 路），PLC 只作服务端**；MC（FX3U）协议服务端口 **5551、6551**（GX Works2 已占 5551 时其他屏/上位机走 6551）。支持功能码 01/02/03/04/05/06/0F/10，可访问 M/Y/X/D。
- **MODBUS 地址映射（重要）**：位元件 M0~M1535→十进制0~1535，M1536~M7679→1536~7679，M8000~M8511→7680~8191，Y0~Y377→8192~8447，X0~X377→8448~8703（X 仅 02 读）；字元件 D0~D7999→0~7999，D8000~D8511→8000~8511；写保护：D8000~D8511 中仅 D8080/D8081、D8274~D8329 等允许写。**不要跨区域访问，且遵守最大点数**。
- 浮点/32 位、寄存器保持范围、特殊软元件的完整表格在手册第四、五章，后续代码若点名具体 D/M/X/Y 地址再逐项核对。

## 4. HMI 与 PLC 的可行通信路线（给后续“代码落地”用）

> 驱动名来自主程序字符串而不是猜测：列表片段含 `Mitsubishi FX0S/FX0N/FX1S/FX1N/FX2`、`Mitsubishi FX2N`、`Mitsubishi FX3U/FX3G`、`Mitsubishi FX5U`、`Mitsubishi FX232/485BD`、`Mitsubishi FX3U (Ethernet)`、`Mitsubishi FX5U - Binary Mode (Ethernet)`、`MODBUS RTU (Adjustable)`、`MODBUS RTU (Hex Addressing)`、`MODBUS RTU (Zero-based Addressing)`、`MODBUS RTU,RTU over TCP`、`MODBUS TCP/IP` 等。

| 路线 | 物理 | HMI 软件侧要选的驱动 | PLC 侧要做的 | 适用 |
| --- | --- | --- | --- | --- |
| A 串口原生 FX3U（优先简单） | HMI 的 RS485 或 RS422 COM 口 ↔ PLC 的 RS485/RS422 端子（注意 A+/B-、隔离与共地） | 新增设备 → 设备类型 `Mitsubishi FX3U/FX3G` → 串口/对应 COM；参数与 PLC 口一致 | RS422 默认 9600,7,E,1；RS485 旧手册默认 FX3U 协议 9600,7,E,1（无需 MODBUS 配置） | HMI 直接读写 X/Y/M/S/D/T/C 等软元件；现场最常用 |
| B 串口 MODBUS RTU | 同上 RS485 | 设备类型 `MODBUS RTU`（含可调/十六进制/零基址变体）或 `Schneider MODBUS RTU` 等；指定站号 | 写 PLC 程序置 D8200=K2、D8420、D8434 并断电重启 | 想用标准 Modbus 地址/第三方主站；注意上述映射与写保护 |
| C 以太网原生/MC | HMI LAN ↔ PLC ETH | `Mitsubishi FX3U (Ethernet)`，IP 默认 192.168.1.18，端口优先试 6551（MC/FX3U，GX Works2 用 5551） | 核对 PLC IP；必要时用 D8470/D8471 改 IP 并重启 | 网线方便、速率高；需同网段 |
| D 以太网 MODBUS TCP | 同上 | `MODBUS TCP/IP` 指向 PLC IP:502 | PLC 默认已是 TCP Server:502 | 通用性最好但地址按 D/M/Y/X 映射并受写保护 |
| E HMI 作为从站/服务器 | PC/其它主站 → HMI 的串口或以太网 | 在 HMI 工程设备列表新增 `MODBUS Server`（选串口或以太网端口） | 外部主站主动读 HMI | 外部程序读写 HMI 的 LB/LW/RW；手册第十八章：0x/1x(1~12800)→LB(0~12799)，3x/4x/5x(1~9998)→LW(0~9998)，10000~65535→RW(0~55535)，站号在线寄存器 LW-9541~9544 等 |
| F 其他 | — | 主程序还列出 `Free Protocol`、Free Protocol Server(Ethernet)、OPC UA、MQTT | — | Free Protocol/INPORT/OUTPORT 旧手册标“暂未启用”；MQTT 当前帮助有较完整说明；均需以当前版本实际编译/授权为准 |

**推荐评估顺序**：若后续代码要“让 HMI 控制 PLC / 读传感器再展示”，优先用路线 A（原生 FX3U 软元件映射）或 C；只有在需要标准协议对接第三方时才用 MODBUS。具体走哪个 COM、是否 RS485/RS422、站号、波特率、PLC 的 D8200 当前值必须联机或问清楚，不能靠默认值赌。

## 5. HMI 组态能力（界面层）

当前 `Help_Eng.chm` 的 Object 菜单列出的对象组（摘自当前帮助 corpus，不等于 MT070IE 全数可用）：

- **绘图**：直线/任意线/折线/圆弧/椭圆圆/扇形/矩形/多边形/刻度/文字注释/图片/形状/表格。
- **指示灯**：位状态指示灯 Bit Lamp、多状态指示灯 Word Lamp（按位或字的值切换图片/文字）。
- **按钮/输入**：位状态设置 Set Bit、多状态设置 Set Word、位状态切换开关 Toggle Switch、多状态切换开关 Multi-State Switch、功能键（控制窗口/键盘/触发宏/截屏/打印等）、复合式按钮（可组合置位/写字/切窗/执行宏）、滑动开关/滑块 Slider、项目选单 Option List。
- **数值/字符**：数值元件 Numeric（输入/显示、多格式）、字符元件 ASCII（ASCII/UNICODE 字符串，占连续寄存器，可输入/显示）。
- **图形显示**：圆饼图、动态刻度、数据群组显示、XY 曲线图、棒图 Bar Graph、表针/Meter、动态绘图、移动图形、动画、流动块 Flow Block。
- **窗口/数据流**：基本窗口、快选窗口、公共窗口、系统信息窗口、间接窗口、直接窗口、资料传输 Data Transfer（窗口/全局）、触发式资料传输、PLC 控制元件、排程 Scheduler、计时器 Timer（5 模式）、时间显示。
- **记录/配方**：趋势图 Trend、历史数据显示、资料取样 Data Sampling、事件（报警）登录/显示/报警条、配方数据库/配方检视/配方传输、操作记录/检视、备份 Backup。
- **其它**：一维/二维条形码显示、系统信息、VNC Viewer、媒体播放器、PDF 查看器、Picture View、PLC Web Browser、Video In、OPC UA、MQTT 等。**⚠ 这些高级项里，旧 PDF 大量标“暂未启用”（如数据群组显示、圆盘曲线、移动网络、邮件、打印服务器、扩展存储、媒体播放器、影像输入、图片检视、PDF 查看器、文件浏览器、导入导出、条形码扫描仪、字符串表、数据库、VNC、联系人等）；当前帮助虽列出，不代表 MT070IE 一定支持**。典型确定可用的核心是灯/开关/按钮/数值/字符/窗口/曲线/报警/配方/基本脚本。

分层设计思想：基本窗口是页面；直接/间接窗口由位/字地址触发弹出子窗；公共窗口常驻；快选窗口做菜单；系统窗口5号为通信断开提示。元件通过 PLC 名称+设备类型+地址直接绑定数据，不需要为每个显示写宏。

## 6. 宏指令（Macro）——后续“代码能否实现”的核心

### 6.1 程序结构与类型（旧 PDF §17.3–17.5 + 当前 MacroHelp statement/sub）

- 每条宏必须有且只有一个入口 `void main(void) { ... }`；可定义带返回值的子函数（`int Add(int32 x,int32 y){...return result;}`）或无返回值 `void` 子函数，**子函数必须在使用前定义**，可写全局变量与局部变量。
- 变量声明必须在语句之前；命名以英文字母开头、≤32 字符、不能占用系统寄存器名/保留字。
- 手册列出 9 种数据类型：`bool`、`int8`、`int16`、`int32`、`float`、`uint8`、`uint16`、`uint32`（另有 `string` 字符串型用于静态字符串/字面量）。**编辑器函数数据库还列 `int64`、`uint64`、`double` 声明**，是否目标固件可用需编译验证。
- 数组：**仅一维**，下标从 0 开始，`array<int16> a(10);` 或初始化列表 `array<float> D={1.2,3.14,5};`，长度 **1~4096**；**一个宏最多 4096 个变量**。无文档化的结构体/联合/指针/类/多维数组/动态分配。
- 常量：十进制、`0x` 开头十六进制、双引号字符串、`true/false`；注释 `//`；每句分号结尾。
- 运算符：`+ - * / % ++ -- == != > < >= <= && || ! & | ^ ~ << >> =`；手册列出的优先级：括号 > 算术 > 移位/位运算 > 比较 > 逻辑 > 赋值。
- 语句：`if / else if / else`、`switch … case … default … break`、`for(init;cond;inc)`、`while(cond)`、`break`、`continue`、`return`；支持函数调用。
- **规模上限**：一个工程文件最多 **255 条宏指令**（MacroHelp note.html）。

### 6.2 内建函数（重点：不是普通 C 库的函数签名）

`CSV\MacroCodeInfo.db` 共 165 条记录（含运算符/关键字），有 11 类变量声明、91 个当前 CHM 文档化的内建函数名（含部分旧版标暂未启用的）。排版后的中文详情见 `分析数据\macro_functions_zh.md`；当前帮助抽取见 `分析数据\chm_macro\math.txt`。常用类别：

| 类别 | 函数（例） | 关键点 |
| --- | --- | --- |
| PLC 读写 | `GetData(read_data,start,device_name,device_type,address_offset,data_count)`、`SetData(...)`；`GetDataEx`/`SetDataEx` 不等待响应；`GetError(err)` | `device_name` 是系统参数设备列表里的名字（如自取的 PLC 名）；`device_type` 如 `D`、`M`、`LW`、`4x` 等可带 `_BIN/_BCD`；`address_offset` 可用 `"站号#地址"`；连续多字读写用一维数组；32 位/浮点自动转换取决于变量类型 |
| 延时/宏调度 | `DELAY(ms)`；`ASYNC_TRIG_MACRO(macro_id)` 异步触发另一条宏（当前宏不等待）；旧文档/数据库有 `SYNC_TRIG_MACRO` 但编辑库 VALID=0 | 宏各自独立执行；编号小的宏在同地址争用优先；宏执行中再被触发不会重入 |
| 数学 | `SQRT(source,result)`、`CUBERT`、`POW(source1,source2,result)`、`SIN/COS/TAN/COT/SEC/CSC/ASIN/ACOS/LOG/LOG10`、`RAND(result)`；另有 `ATAN` | **形如 `F(source,result)`，结果放第二个输出参数，不是返回值**；手册示例 SIN(30)=0.5、COS(60)=0.5，说明三角函数按**角度制**而非弧度；RAND 等旧手册标 VALID=0/未启用需确认 |
| 位/字节操作 | `GETBIT(source,result,bit_pos)`、`SETBITON`、`SETBITOFF`、`INVBIT`、`HIBYTE/LOBYTE`、`HIWORD/LOWORD`、`SWAPB/SWAPW`、`FILL(array,start,preset,count)` | 均结果写回变量；适合位打包、大小端处理 |
| 数据转换 | `BCD2BIN/BIN2BCD`、`ASCII2DEC/ASCII2FLOAT/ASCII2HEX`、`DEC2ASCII/FLOAT2ASCII/HEX2ASCII`、`StringDecAsc2Bin` 等字符串↔数 | 旧 PDF 把部分标“暂未启用”，当前帮助有更完整条目；编辑器数据库很多 VALID=0；**需编译验证** |
| 校验 | `CRC(source,start,result,data_count)`（16位 CRC）、`ADDSUM`、`XORSUM` | 对一维数组做校验和；用于自定协议/数据帧 |
| 字符串 | `StringGet/StringGetEx/StringSet/StringSetEx`（按字节/字读写字符数组）、`StringLength`、`StringCat`、`StringMid`、`StringFind/StringReverseFind/StringIncluding/StringExcluding/StringInsert/StringCopy/StringCompare`、大小写/Trim/反转、各类转数字串 | 当前 CHM 文档化很全；旧 PDF 多标“暂不支持/未启用”，编辑器数据库多 VALID=0；**若代码依赖字符串处理，必须先在 1.3.68 编译器试一条** |
| 配方 | `RecipeGetData/RecipeSetData/RecipeGetInfo/RecipeFindIndex`（DB 还有 RecipeQuery 等新名） | 与配方数据库、行号/索引联动 |
| 其它 | `Beep()`、`LoadSingleTagVar/SaveSingleTagVar/LoadTagVar/SaveTagVar`（地址标签库批量读写）；DB 所列文件/缓冲区/统计/Free Protocol 函数多 VALID=0 | 文件 I/O、自由口收发、动态缓冲、统计函数在当前编辑器元数据中不可选，不能当稳定可用能力 |

> 关于 `VALID`：`MacroCodeInfo.db` 的 VALID 字段有 90 个1、75个0；0 包括 RAND、多数传统字符串函数、ADDSUM/BCC/XORSUM、统计函数、文件/缓冲区、OpenSubWnd/SetWindow、SYNC_TRIG_MACRO、TRACE、Free Protocol 的 GetCTS/SetRTS 等；但也包括 FILL、GETBIT、ASCII2DEC、BCD2BIN、SETBITON 等手册明确给例子的函数，所以 **VALID 不等于编译支持**，只能说明当前宏编辑器的函数提示库/启用状态。最稳的核心子集是：变量/数组/控制流/子函数、GetData/SetData(Ex)/GetError、DELAY、ASYNC_TRIG_MACRO、CRC、SIN等数学库、位运算运算符及手册示例。其它逐条编译确认。

### 6.3 宏何时执行、怎么和界面/PLC 联动（MacroHelp trigger/editor/note）

- 在宏编辑器每条可设：**启用执行条件**（当指定位 ON/OFF 时取消）、**周期执行**（间隔 0~86400 秒）、**HMI 启动时执行一次**、密码保护（≤10 ASCII 字符，反编译保护）。
- 也可由对象触发：「PLC 控制」元件的“执行宏指令”动作（指定位条件满足时重复执行；若要仅一次需在宏里复位触发位）、位状态设定/位状态切换开关勾选“使用宏指令”（按下执行一次）、功能键勾选“触发宏指令”（执行一次）、复合按钮等。
- 周期宏适合固定采样/轮询；事件宏适合按钮/状态变化。宏内 `DELAY(ms)` 会挂起当前宏，不要在主循环制造长时间阻塞或死循环。HMI 与 PLC 通信慢会拖慢宏；使用过多宏会拖慢 PLC 通讯。

### 6.4 宏的存储与数据侧能力

- **本地寄存器（当前帮助 register_info.html）**：用户位 LB 0~8999、系统位 LB 9000~12895；用户字 LW 0~8999、系统字 LW 9000~12000；掉电保持字 RW 0~524287、RW_A 0~65535；字位寻址 `LW_Bit`/`RW_Bit` 等；Index Register 索引寄存器（旧手册第十章）可用于间接寻址，系统寄存器列表在旧手册第二十一章逐项列出（时间、触摸位置、通讯状态/错误码、宏状态等）。这些是 HMI 本机数据，不占 PLC 地址，可在 HMI 内做配方/缓冲/标志。
- **数据记录/报警/配方**：资料取样、事件登录、操作记录、配方数据库都能在软件中配置并由控件/MQTT/Converter 使用；旧手册还描述了配方数据保护/掉电保持。
- **掉电保持**：本地 RW/RW_A；PLC 侧按其掉电保持地址表（另文）。

## 7. 网络/物联网与外部集成（作为代码落地的替代通道）

当前 `Help_Eng.chm` 有完整 **MQTT** 文档：支持 MQTT v3.1/v3.1.1；HMI 可作客户端发布/订阅，也可选本机（Local）作服务器；发布/订阅主题各最多 **255** 条；支持 QoS0/1/2、周期发送1~3600秒、数值变化/位触发/事件触发、内容 Raw 或 JSON、保留消息、时间戳校验、动态主题与动态内容寄存器；服务器连接参数/状态/控制均有地址映射（连接状态、错误码、缓冲最多10000条等）。旧 PDF §27 也列 MQTT（当时 TLS/SSL 标暂未启用），所以这是真实产品能力，但是否需特定型号/固件版本未在 MT070IE 上实测。另有 **OPC UA Server** 在当前帮助 IIoT 菜单出现（旧 PDF 标暂未启用），需验证。

工程设备上限：每个项目最多 64 个设备（含本地 HMI/远程 HMI/PLC），远程 HMI 最多 32 个。HMI 自身可作 MODBUS Server 被 PC/其它主站读写（见 §4 E）。这意味着如果用户代码是 PC 端 Python/C#/Node 或云服务，可选不把代码塞进宏，而是让 HMI 暴露数据（Modbus Server/MQTT），代码在外部运行；如果代码是 PLC 逻辑，则应用三菱 FX3U 兼容的 GX Works2/Developer 下到 PLC，HMI 只做界面。

## 8. 针对“稍后代码”的可行性评估清单

收到代码后我会按以下顺序判定并给结论（这一节也是给用户的预期管理）：

1. **先分类代码目标**：纯计算/字符串处理/协议解析 → 宏可承受到什么程度；界面交互/数据展示 → HMI 对象+少量宏；硬实时控制、脉冲定位、高速计数、闭环 → 应下 PLC，不应靠 HMI 宏；PC/云端/数据库/网络服务 → 外部程序通过 Modbus Server/MQTT 与 HMI 交互，或 HMI 只做展示终端。
2. **语义差异**：宏不是标准 C/Python，没有标准库；数学函数多用输出参数；三角函数角度制；数组仅一维、无动态分配、无结构体/指针；变量上限 4096/宏、255宏/工程；整数溢出/除法行为/浮点精度需按类型注意。
3. **可确定实现**：逻辑只用到核心子集（标量/数组、if/switch/for/while、子函数、算术/比较/位运算、GetData/SetData、DELAY/异步触发、CRC/数学）→ 大概率能改写为宏并编译；我会给出逐段改写方案。
4. **需验证/可能受限**：RAND、复杂字符串函数、ASCII/浮点转字符串、ADDSUM/XORSUM/BCC、统计函数、文件/缓冲区、Free Protocol、同步触发、int64/double、64位运算、递归/深调用栈、复杂宏定时精度。先在当前软件建最小样条编译/离线模拟；失败则换等价实现（如用整数运算/查表/预处理/PLC侧指令）。
5. **不建议硬塞**：需要毫秒级确定性、运动控制插补/脉冲输出、高频采样、复杂数据结构、大量浮点密集运算、GUI任意绘图/动态创建对象、网络套接字/文件系统任意读写、长时间阻塞循环。可把算法放 PLC（FX3U 指令/定位指令/高速计数）或外部程序，HMI 仅做人机界面和通讯桥。
6. **与 PLC 地址相关**：代码若读写具体软元件，需核对 FX3U-M32MT-E 的特殊寄存器（模拟量 D8030/D8031/D8080/D8081、通讯 D8200/D8400/D8420/D8434、以太网 D8470/D8471 等）及掉电保持范围；HMI 侧走 MODBUS 时还要遵守上面的地址映射/写保护。
7. **交付形态**：若要真做工程，我可以在本工作区用软件界面建/改 `.hmi`、写宏、离线模拟、编译检查；最终下载到实物 HMI 需用户连接设备/授权操作。

## 9. 本会话产物索引（相对工作区根 `D:\Users\stffs\测试危险物品\DSH`）

- `会话\PTC模式-20261228-HMI软件理解\README.md`：背景、输入、产物、收尾状态。
- `会话\PTC模式-20261228-HMI软件理解\原始数据\输入来源清单.md`：外部输入路径/哈希/页数。
- `会话\PTC模式-20261228-HMI软件理解\分析数据\manual_text.txt`、`manual_toc.json`：425 页 HMI 手册全文/目录；`pdf_extract.py` 抽取脚本。
- `…\分析数据\plc_amx_fx3u_text.txt` / `plc_amx_fx3u_toc.json`：AMX-FX3U-M v1.2（110页）；`plc_sanling_3u32_text.txt` / `_toc.json`：FX3U-M32M v1.0（44页）；`pdf_extract_plc.py`。
- `…\分析数据\MacroCodeInfo.db` 原始证据源在安装目录（只读查询）；派生 `macro_functions_zh.md`（165条中文详情）、`dump_macro_db.py`、`macro_valid_list.py`。
- `…\分析数据\chm_macro\`：安装目录 `MacroHelp.chm` 解包（introduce/editor/statement/function/math/sub/trigger/note），`math.txt` 为当前 91 个内建函数纯文本。
- `…\分析数据\chm_help_en\` 与 `help_en_all.txt`：安装目录 `Help_Eng.chm` 当前英文帮助 227 个 HTML 页纯文本（供后续按关键词检索）。
- `…\分析数据\scan_exe_plc_names.py`、`dump_driver_strings.py`：主程序驱动名称表取证脚本及输出（见对话记录）。
- `…\分析数据\wheels\`、`pylib\`、`tmp\`：为解析 PDF 临时下载的 PyMuPDF/pypdf 与临时目录（约180MB，属分析依赖，未污染工作区根）。
- `会话\PTC模式-20261228-HMI软件理解\HMI软件理解报告.md`：本报告；`附录-Macro内建函数速查.md`：函数库派生表副本。

## 10. 收尾注记

- 未保存/未提交任何工程修改；安装目录与用户提供的三份 PDF 未改动；临时文件全部位于本会话 `分析数据\`。
- 本次未对源代码/脚本/产物写入任何密钥、令牌或账号口令；配置文件里出现的默认编译口令等敏感值未在报告传播。
- 待用户提供代码后，按 §8 输出「可实现/需改写的部分/需在软件内编译验证的点/建议放 PLC 或外部实现的部分」并给出下一步实测计划。
