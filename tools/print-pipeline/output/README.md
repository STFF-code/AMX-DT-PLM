# output

run.ps1 的默认产物目录，按类型分开放：

- `src\<零件名>.src` —— KRL 源程序
- `csv\traj_<零件名>.csv` —— 关节角轨迹（Unity 的 TrajectoryPlayer 可播，含 extrude 列）
- `nx_traj\nx_traj.csv` —— NX MCD 轨迹（`t_s,q1..q6`；**固定文件名**，每次生成都会覆盖旧文件；NX 脚本的 `CsvPath` 固定指向它）
- `config\<零件名>.config.json` —— 网页摆位界面里保存的参数（可复现）

各子目录都可以随时清空，没有脚本依赖里面的历史产物（`config` 里的旧配置在下次网页界面保存时按零件名覆盖）。
