# 用 git 建 PLM：给负责人自己动手的通俗说明（v0.2）

> 读者：罗雨田本人（你说这部分你来做）
> 目标：**本周内**有一个能演示、能长期用、评委看得懂的"设计数据库"
> 风格：先说人话，再给命令；每条命令都可以直接抄。

---

## 0. 先建立一个心智模型（一句话）

> **git 不是网盘，是"时间机器 + 责任登记簿 + 并行工作台"。**

- **时间机器**：任何一次改动都能回到从前，任何两个版本都能对比。
- **责任登记簿**：每一次改动都记着"谁、什么时候、改了什么、为什么"。
- **并行工作台**：多个人可以同时在各自的"平行世界"里干活，最后合并。

PLM（产品生命周期管理）要的恰好就是这三件事：**版本、责任、协作**。所以用 git 做 PLM 不是"凑合"，是"用对的工具做对的事"——只不过它默认没有"漂亮的表格界面"，这部分我们自己补（见第 8 节）。

---

## 1. 你要做的三件事（按周）

| 时间 | 做什么 | 产出 |
|---|---|---|
| **本周（W1）** | 建仓库 + 定目录 + 首批提交（CAD/文档/Unity 工程） | 一个能 `git log` 出三条以上记录的仓库 |
| **W2–W3** | 补零件清单（追溯的核心）+ 每次打印/每次改模型都提交 | 零件清单 + 修订历史 |
| **W4–W5** | 生成 SQL 索引看板 + 出四张演示图 | 报告里的 PLM 章节 |

---

## 2. git 的五个词，够用了

| 词 | 人话 | 类比 |
|---|---|---|
| **仓库（repo）** | 一个被 git 管理的文件夹 | 一个带自动存档的档案柜 |
| **提交（commit）** | 一次"存档"，带一句说明 | 游戏存档 + 存档备注 |
| **分支（branch）** | 一条平行的试验线 | 存档的不同世界线 |
| **合并（merge）** | 把试验线并回主线 | 把两条世界线拼起来 |
| **标签（tag）** | 给某个存档起个名字 | "第一阶段定稿"这种里程碑 |

**关键理解**：git 存的是**快照**，不是"差异"。每次提交，它给整个仓库拍一张照（但内部会用压缩去重，所以不会真的翻倍占空间）。

---

## 3. 为什么必须装 Git LFS（不装会炸）

问题：`.prt`、`.step`、`.uasset`、`.xlsx` 这些是**二进制**文件。
- git 的对比（diff）只对文本有意义。二进制文件改一个字节，git 看到的是"整个文件变了"。
- 于是每次提交，**整份文件都被完整存一遍**。一个 50 MB 的装配体改 20 次 = 1 GB。
- 三个月后仓库几十 GB，clone 一次要半小时，所有人都会骂你。

**LFS（Large File Storage）** 的做法：大文件本体存在别处，仓库里只存一个**几十字节的指针**（写着"真文件在哪、校验值是什么"）。

装法：
```bash
git lfs install
```
然后在仓库根目录放一个 `.gitattributes`（内容我放在 `plm-starter\.gitattributes`，直接拷）：
```
*.prt   filter=lfs diff=lfs merge=lfs -text
*.asm   filter=lfs diff=lfs merge=lfs -text
*.step  filter=lfs diff=lfs merge=lfs -text
*.stp   filter=lfs diff=lfs merge=lfs -text
*.fbx   filter=lfs diff=lfs merge=lfs -text
*.png   filter=lfs diff=lfs merge=lfs -text
*.mp4   filter=lfs diff=lfs merge=lfs -text
*.xlsx  filter=lfs diff=lfs merge=lfs -text
*.docx  filter=lfs diff=lfs merge=lfs -text
*.pdf   filter=lfs diff=lfs merge=lfs -text
```
验证是否生效（**这一步一定要做**，不然你以为装好了其实没装）：
```bash
git lfs track          # 应该列出上面这些规则
git check-attr filter -- 某个零件.prt   # 应该输出 filter: lfs
```

> 免费额度（2026-11 官方）：GitHub Free = **10 GiB 存储 + 10 GiB/月流量**；单文件上限 Free 2 GB；普通 git 文件 >100 MiB 直接拒收。
> 你们这套东西（CAD 几十个件 + Unity 工程 + 视频）大概率落在 2–5 GB，**够用，但要早点管**（别把视频母版塞仓库）。

---

## 4. 目录结构：照这个建，别自己想

```
repo/
├── cad/              原始三维模型（.prt/.asm/.step），按零件号命名
├── mbd/              MBD 标注版（可以是从 cad 另存的 rev 版本）
├── nx-mcd/           NX 机电一体化工程（郑俊灏）
├── unity/            Unity 工程（必须设 Force Text + 排除 Library）
├── plc/              PLC 程序 + 导出文本 + IO 表
├── process/          切片软件工程、工艺参数表（CSV）
├── experiments/      打印实验记录（每次一件：参数+照片+尺寸）
├── plm/              ★ 零件清单（追溯的核心，见第 5 节）
├── docs/             图纸、说明书、会议记录
├── report/           研究报告（md 写，最后导 PDF）
├── tools/            索引脚本、校验脚本
├── .gitattributes
├── .gitignore
└── README.md         这个仓库是干什么的 + 谁能干什么
```

**为什么是单仓（monorepo）而不是每个模块一个仓**：你们的零件改版会同时牵动"模型 + 清单 + 报告"，分仓就得跨仓对齐，六个人的小队扛不住这个成本。

---

## 5. 零件清单：这才是"数据库"的灵魂

git 管的是"文件变了"，但评委想看的是"**这个零件的第 3 版是谁在什么时候为什么改的**"。这中间需要一层**结构化描述**——这就是零件清单。

每个零件一个 markdown 文件，放在 `plm/parts/` 下，文件名用零件号：

```markdown
---
part_no: AMX-EXE-0012
name: 加压螺杆
rev: C
owner: 郑俊灏
status: released        # draft / in-review / released / obsolete
material: 316L
process: 车削 + 铣螺旋槽
source_model: cad/AMX-EXE-0012_revC.prt
related_mbd: mbd/AMX-EXE-0012_revC_mbd.prt
related_sim: nx-mcd/assembly_v1.asm
process_params: process/screw_speed.csv
experiments: experiments/2026-11-25_run03/
notes: revC 把螺纹槽深从 1.0 改到 1.2，配合压力传感器量程
---

## 变更记录
- revA 2026-10-30 初始建模（卢昊天）
- revB 2026-11-10 补尺寸公差（卢昊天）
- revC 2026-11-25 槽深 1.0→1.2，配合浸润压力实验（郑俊灏）
```

**为什么这一层这么重要**：
1. 它是**给评委看的"数据库表"的原型**——一条 SQL 就能出"所有 released 的零件清单"。
2. 它让 `git log` 从"一堆文件变更"变成"可读的产品历史"。
3. **重命名零件时，必须同一次提交里改这个清单**（否则索引会断链——我让人实测过，不断链的前提就是这个）。

---

## 6. 每天怎么用：三条命令

```bash
git status                 # 我今天改了什么
git add -A                 # 把改动放进"待提交"
git commit -m "feat(cad): 加压螺杆槽深 1.0→1.2，配合压力传感器"
git push                   # 推到远端（每天收工前）
```

**提交信息规范**（简单四类就够，别搞复杂）：

| 前缀 | 用于 | 例子 |
|---|---|---|
| `feat` | 新增内容 | `feat(unity): 加入锥齿轮联动脚本` |
| `fix` | 修错 | `fix(plc): 修正温度寄存器偏移 +1` |
| `exp` | 实验数据 | `exp(2026-11-25): 螺杆转速 30/45/60 三组，附照片` |
| `docs` | 文档/报告 | `docs(report): 第 5 章改进设计初稿` |

**纪律**：**一次提交只说一件事**。别把"改了模型 + 改了报告 + 传了照片"混在一个提交里——将来回溯时你会找不到。

---

## 7. 分支与里程碑：越简单越好

六个人的小队**不要**用 git flow（develop/release/hotfix 那套），会把人压死。

```
main                    ← 永远是可交付的状态（随时能演示）
 └── feat/xxx           ← 做完就合回 main 并删掉，寿命 ≤3 天
```

里程碑用 tag：
```bash
git tag -a phase1-mbd-done -m "MBD 三件齐（含 GD&T）"
git tag -a phase1-report-v1.0 -m "第一阶段报告定稿"
```

---

## 8. "构建数据库"这四个字怎么兑现

大赛原文只有一句："构建数据库，用以'存放'设计数据等，使设计数据贯穿于产品生命周期（PLM）"。

**光有 git 会被评委问"你的数据库在哪"**。所以补一层**只读索引**：

- 用脚本把 `git log` + `plm/parts/*.md` 的 front-matter 抽出来，生成一个 **SQLite 文件**（`plm/plm_index.sqlite`）。
- 里面就是正经的表：`parts`（零件）、`revisions`（修订）、`artifacts`（产物）、`experiments`（实验）。
- 现场可以打开它，一句 SQL 出清单：
  ```sql
  SELECT part_no, name, rev, owner, status FROM parts WHERE status='released' ORDER BY part_no;
  ```

**给评委的三句话**（可以直接背）：
1. "我们把设计数据的**单一内容源**放在版本库里——每个零件、每版工艺参数、每次实验都有可验证、可追溯的提交记录、作者和时间，任意历史状态一键还原。"
2. "在此之上，脚本自动生成 SQL 只读索引与看板：零件清单、修订版、责任人、状态、最近变更都能查，这就是一个真正的数据库。"
3. "git 负责'谁在什么时候为什么改了什么'，SQL 负责查询与展示，两者分工，不是二选一。"

> 现成工具：`分析数据\e4-plm-git\templates\plm_index.mjs`（零依赖 Node，跑一条命令生成 SQLite）+ `schema.sql`（建表语句）。

---

## 9. 给评委看的四张图（报告第 4 章就放这四张）

1. **里程碑图**：`git log --graph --oneline --decorate --all` 的截图（能看出分支与 tag）。
2. **一次零件改版的全链路**：某个零件从 revB→revC 的提交 → 模型 diff 说明 → 清单更新 → 相关实验。
3. **索引看板**：SQLite 查询结果（零件清单表）。
4. **追溯矩阵**：需求→零件→MBD→仿真→工艺参数→实验→报告，一张表，每格填文件路径。

---

## 10. 三个一定会踩的坑（提前说）

### 坑 1：Unity 工程直接塞进去，仓库 3 天变 30 GB
Unity 的 `Library/` 是缓存，可以几 GB，且每次打开都变。
**必须**：
- `.gitignore` 排除：`Library/ Temp/ Obj/ Logs/ Build/ Builds/ UserSettings/ MemoryCaptures/`
- `Edit → Project Settings → Editor`：**Asset Serialization = Force Text**、**Version Control Mode = Visible Meta Files**
- `.meta` 文件必须提交（Unity 靠它认资源）

### 坑 2：两个人同时改同一个 `.prt`
二进制**不能合并**。git 会报冲突但无法自动解决。
**纪律**：CAD 文件**同一时间只有一个人改**；要并行就拆零件；改之前 `git pull`，改完立刻 push。

### 坑 3：把视频/大压缩包提交了
一个 300 MB 的视频进 git 历史，**之后永远删不掉**（只能改写历史，很危险）。
**纪律**：视频母版放网盘/移动硬盘，仓库里只放**最终成片**（几百 MB 以内）或干脆只放链接。

---

## 11. 30 分钟上手序列（今晚就能做完）

我准备了 `plm-starter\` 文件夹（在 `输出\` 下），里面是现成的 `.gitattributes`、`.gitignore`、清单模板、`bootstrap.ps1`。

```powershell
# 1) 装（已装可跳过）
winget install --id Git.Git -e
git lfs install

# 2) 建仓（在你想要的位置，比如 D:\项目\AMX-DT）
mkdir D:\项目\AMX-DT; cd D:\项目\AMX-DT
git init
git lfs install --local
copy 输出\plm-starter\.gitattributes .
copy 输出\plm-starter\.gitignore .
mkdir cad,mbd,nx-mcd,unity,plc,process,experiments,plm\parts,docs,report,tools

# 3) 首批提交
git add -A
git commit -m "chore: 初始化 PLM 仓库骨架"

# 4) 接远端（GitHub/Gitee 私有仓，或学院自建 Gitea）
git remote add origin <你的仓库地址>
git push -u origin main

# 5) 自检
git lfs track                 # 应列出规则
git log --oneline             # 至少一条
```

**今晚的验收标准**：`git log --oneline` 能出 3 条以上；`git lfs track` 有输出；Unity 工程已排除 `Library`。

---

## 12. 三年视角（你自己说"要从长远考量"）

我会用四个问题检验这套东西能不能活过毕业：

1. **换人还能读懂吗？** → 靠 `README.md`（每个目录干什么）+ 零件清单的 front-matter + 提交信息规范。做法：每个目录放一个 20 行的 `README.md`。
2. **数据能导出吗？** → 能：repo 是纯文件，索引是 SQLite/CSV，不依赖任何云。
3. **会不会被某个服务锁死？** → 不会：git 是去中心化的，哪天换了平台，`git remote set-url` 就搬走。
4. **恢复演练做过吗？** → 每学期做一次：把裸仓克隆到另一台机器，跑一次索引脚本，看能不能出清单。

**最后一句**：这套东西的价值不在"交作业"，在"下一届接手的人不用从零问'这个模型是第几版'"。你们前代就是吃了这个亏。

---

## 附：我需要你确认的两件事

1. 远端仓库放哪？（GitHub 私有 / Gitee / 学院自建 Gitea）——我建议 **Gitee 私有仓**（国内速度），或学院有 GitLab 最好。
2. 谁来当"合并人"（merge 权限）？建议就你一个，避免冲突处理变成多人混乱。
