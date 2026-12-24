# signals —— 数字孪生 ↔ 物理端 信号映射

`signal_map.csv`（P5 建）：一行一个信号，列：
`signal, mcd_signal, unity_var, plc_device, modbus_type, modbus_addr, data_type, unit, scale, dir, hmi, note`

- `modbus_addr`：0 基（实测：保持寄存器 N ⇄ D N；线圈 N ⇄ M N）
- `dir`：谁写谁读，如 Unity→PLC、PLC→Unity、HMI→PLC
- `hmi`：预留列（触屏到货后填）