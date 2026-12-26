# output

run.ps1 的默认产物目录，按类型分开放：

- `src\<零件名>.src` —— KRL 源程序
- `csv\traj_<零件名>.csv` —— 关节角轨迹（Unity 的 TrajectoryPlayer 可播，含 extrude 列）
- `nx_traj\nx_traj.csv` —— NX MCD 轨迹（`t_s,q1..q6`；**固定文件名**，每次生成都会覆盖旧文件；NX 脚本的 `CsvPath` 固定指向它）

各子目录都可以随时清空，没有脚本依赖里面的历史产物。

> 网页界面里为单次切片选的参数**不再落到 output 下**：它们只在本次运行期间写到 `%TEMP%\print-pipeline-<guid>\`，切片结束（或取消 / 超时 / 异常）即被删除。要跨零件复用的工艺参数在界面的「参数配置」里单独保存，位于 `tools\print-pipeline\profiles.json`。
