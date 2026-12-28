## GetCTS  [Free Protocol] 读 CTS 信号
PARA: [[0,1,"变量1"],[[0,1,"变量2"]]]
USAGE: GetCTS(com_port, result);
DESC: 读 CTS 信号，此函数可检测 CTS 电位值。
com_port：串行端口编号，此参数可以是变量或者常数。
result：信号结果，当 CTS 在高电位时，result 将写入 1，否则写入 0，此参数必须为变量。

## INPORT  [Free Protocol] 接收自由协议报文
PARA: [[3,2,"变量1"],[5,1,"读取"],[2,1,"数据数"],[0,1,"变量2"]]
USAGE: INPORT(read_data, start, device_name, read_count, return_value);
DESC: 接收自由协议报文。
read_data：用于存储接收报文数据的目标数组变量。
start:报文数据写入数组的起始索引位置
device_name：自由口的设备名称（如"Free Protocol"）。
read_count：需接收的报文数据个数，可以为变量或者常量。
return_value：结果返回值，读取成功为1，否则为0。

## INPORT2  [Free Protocol] 接收自由协议报文（可以设等待时间）
PARA: [[3,1,"变量1"],[5,1,"读取"],[0,1,"变量2"],[0,1,"变量3"]]
USAGE: INPORT2(response, start, device_name, receive_len, wait_time);
DESC: 接收自由协议报文，可以设置最大接收等待超时时间。
接收自由协议报文。
read_data：用于存储接收报文数据的目标数组变量。
start:报文数据写入数组的起始索引位置
device_name：自由口的设备名称（如"Free Protocol"）。
receive_len：需接收的报文长度，可以为变量或者常量。
wait_time：最大接收等待超时时间（单位为ms），当数据读取完毕后，若在指定的等待时间内未再收到任何数据，此函数便结束执行并回传结果。


## OUTPORT  [Free Protocol] 发送自由协议报文
PARA: [[3,1,"变量1"],[5,1,"读取"],[2,1,"数据数"]]
USAGE: OUTPORT(source, start, device_name, data_count);
DESC: 发送自由协议报文。
source：存储待发送报文数据的源数组变量。
start:待发送报文数据数组的起始索引位置。
device_name：自由口的设备名称（如"Free Protocol"）。
data_count：需发送的报文数据个数，可以为变量或者常量。

## PURGE  [Free Protocol] 清除自由协议缓存的数据
PARA: [[5,1,"变量1"]]
USAGE: PURGE(device_name);
DESC: 清除自由协议缓存的数据。
device_name：自由口的设备名称（如"Free Protocol"）。

## SetRTS  [Free Protocol] 写 RTS 信号
PARA: [[0,1,"变量1"],[[0,1,"变量2"]]]
USAGE: SetRTS(com_port, source);
DESC: 写 RTS 信号，此函数可以设置 RTS 电位值。
com_port：串行端口编号，此参数可以是变量或者常数。
source：电位值，source大于 0 时写入高电位，source等于 0 时写入低电位。


## GetData  [PLC] 读变量
PARA: [[3,2,"变量1"],[4,2,"读取"],[2,1,"数据长度"]]
USAGE: GetData(read_data, start, device_name, device_type, address_offset, data_count);
or
GetData(read_data, start, device_name, device_type, address_offset, 1);
DESC: 读取指定寄存器的值。
read_data：待读取寄存器的数据源，支持单个变量或数组变量。
start:数据源读取起始位置，如果read_data是数组变量，start则是数组的起始位置，如果read_data不是数组变量，start则默认为0。
device_name：目标寄存器的设备名称。
device_type：目标寄存器的地址类型。
address_offset：目标寄存器的起始地址（如果该寄存器地址需要区分设备站号，则采用"站号#地址"的填写方式，例如5站号地址115则为"5#115" ，无需区分站号时，直接填写地址"115"）。
data_count：需读取寄存器的个数，数值为对应数据类型的变量个数（例如：数据类型为浮点数时，data_count=2表示写入2个浮点数，而非单个浮点数占用2个寄存器长度）。


## GetDataEx  [PLC] 直接读变量
PARA: [[3,2,"变量1"],[4,2,"读取"],[2,1,"数据长度"]]
USAGE: GetDataEx(read_data, start, device_name, device_type, address_offset, data_count);
or
GetDataEx(read_data, start, device_name, device_type, address_offset, 1);
DESC: 直接读取指定寄存器的值。
当读取指定寄存器的值为 PLC 的数据，不等待 PLC 响应，径自往下执行。
read_data、start、device_name、 device_type、 address_offset和data_count 的说明请参阅 GetData。

## GetError  [PLC] 获取错误码
PARA: [[0,1,"变量1"]]
USAGE: GetError(err);
DESC: 取得错误码

## SetData  [PLC] 写变量
PARA: [[3,2,"变量1"],[4,2,"写入"],[2,1,"数据长度"]]
USAGE: SetData(send_data, start, device_name, device_type, address_offset, data_count);
or
SetData(send_data, start, device_name, device_type, address_offset, 1);
DESC: 写入指定寄存器的值。
send_data：待写入寄存器的数据源，支持单个变量、数组变量或常数。
start:数据源写入起始位置，如果send_data是数组变量，start则是数组的起始位置，如果send_data不是数组变量，start则默认为0。
device_name：目标寄存器所属设备名称。
device_type：目标寄存器的地址类型。
address_offset：目标寄存器的起始地址（如果该寄存器地址需要区分设备站号，则采用"站号#地址"的填写方式，例如5站号地址115则为"5#115" ，无需区分站号时，直接填写地址"115"）。
data_count：需写入寄存器的个数，数值为对应数据类型的变量个数（例如：数据类型为浮点数时，data_count=2表示写入2个浮点数，而非单个浮点数占用2个寄存器长度）。

## SetDataEx  [PLC] 直接写变量
PARA: [[3,2,"变量1"],[4,2,"写入"],[2,1,"数据长度"]]
USAGE: SetDataEx(send_data, start, device_name, device_type, address_offset, data_count);
or
SetDataEx(send_data, start, device_name, device_type, address_offset, 1);
DESC: 直接写入指定寄存器的值。
当写入指定寄存器的值为 PLC 的数据，不等待 PLC 回应，径自往下执行。
send_data、start、device_name、device_type、address_offset和data_count 的说明请参阅 SetData

## Beep  [其他] 触发蜂鸣器函数
USAGE: Beep();
DESC: 发出系统警示音。
  此函数可发出约 800 赫兹，30 毫秒的系统警示音。

## Buzzer  [其他] 

## GetCnvTagArrayIndex  [其他] 获取转换标签数组索引函数

## TRACE  [其他] 调试跟踪函数
USAGE: TRACE(format, argument);
DESC: 一个执行中的宏指令可以使用此函数，监视变量内容的变化，并打印字符串以协助除错。使用者需开启 EasyDiagnoser 观看此函数的输出结果。
  当 TRACE 函数抓取一个 % 开头的特殊字符，将同时从 argument 抓取一个参数作格式化后输出。
  Format 代表打印格式，支持 % 开头的特殊字符。特殊字符格式如下，其中方括号内的字段为可选，粗体字字段为必需:
  %[flags] [width] [.precision] type
  每个字段的意义如下所述:
  [flags] (可选): - +
  [width] (可选): 十进制正整数，指定应预留的字符宽度，不足部份补空格符。
  [precision] (可选): 十进制正整数，指定精确度以及输出字符数。
  type:
  C 或 c: 以字符方式输出。
  d: 以 signed 十进制整数输出。
  i: 以 signed 十进制整数输出。
  o: 以 unsigned 八进位整数输出。
  u: 以 unsigned 十进制整数输出。
  X 或 x: 以 unsigned 十六进制整数输出。
  E 或 e: 以科学表示法输出。格式为 [ – ] d.dddd e [sign]ddd，其中字段 d 是十进制数，字段 dddd 是一至多个十进制数，字段 ddd 必须是三个十进制数，sign 是 + 或 -。
  f: 以单倍精确度浮点数输出。格式为 [ – ] dddd.dddd，其中字段 dddd 是一至多个十进制数。
  format 字符串最长支持 256 个字符，多出的字符将被忽略。
  argument 部份为可选，但一个特殊字符应搭配一个变量。

## bool  [变量声明] 布尔变量声明
USAGE: bool;
DESC: 布尔变量声明。

## int8  [变量声明] 8位有符号声明
USAGE: int8;
DESC: 8位有符号声明。

## uint8  [变量声明] 16位无符号声明
USAGE: uint8;
DESC: 16位无符号声明。

## int16  [变量声明] 16位有符号声明
USAGE: int16;
DESC: 16位有符号声明。

## uint16  [变量声明] 16位无符号声明
USAGE: uint16;
DESC: 16位无符号声明。

## int32  [变量声明] 32位有符号声明
USAGE: int32;
DESC: 32位有符号声明。

## uint32  [变量声明] 32位无符号声明
USAGE: uint32;
DESC: 32位无符号声明。

## int64  [变量声明] 64位有符号声明
USAGE: int64;
DESC: 64位有符号声明。

## uint64  [变量声明] 64位无符号声明
USAGE: uint64;
DESC: 64位无符号声明。

## float  [变量声明] 单精度浮点数声明
USAGE: float;
DESC: 单精度浮点数声明。

## double  [变量声明] 双精度浮点数声明
USAGE: double;
DESC: 双精度浮点数声明。

## LoadSingleTagVar  [地址标签读写] 读单个地址标签函数
PARA: [[6,0,"变量1"],[1,0,"字符串常量"]]
USAGE: LoadSingleTagVar(read_data,"label_name");
DESC: 读取单个地址标签的值。
read_data：待读取寄存器的数据源，仅支持单个变量。
label_name：目标的地址标签名。

## SaveSingleTagVar  [地址标签读写] 写单个地址标签函数
PARA: [[6,0,"变量1"],[1,0,"字符串常量"]]
USAGE: SaveSingleTagVar(write_data,"label_name");
DESC: 写入单个地址标签的值。
write_data：待写入寄存器的数据源，仅支持单个变量。
label_name：目标的地址标签名称。

## LoadTagVar  [地址标签读写] 读全部地址标签函数
USAGE: LoadTagVar( );
DESC: 读取宏中所有用到地址标签的值。


## SaveTagVar  [地址标签读写] 写全部地址标签函数
USAGE: SaveTagVar( );
DESC: 写入宏中所有用到地址标签的值。

## String2Unicode  [字符串处理] 

## StringCat  [字符串处理] 
USAGE: success = StringCat(source,start, destination,start);
or
success = StringCat("source", destination,start);
DESC: 利用此函数将来源字符串衔接于目标字符串之后。此函数执行成功后，目标字符串将等于两字符串衔接后的结果。
来源字符串 source 可以是静态字符串 (如 "source") 或者字符串变量 (如 source)。
destination[start] 必须为字符串变量。
执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当两字符串衔接后的长度超过目标数组的长度时，目标字符串将保留衔接以前的内容，不做任何改变，并回传 false。

## StringCompare  [字符串处理] 
USAGE: ret = StringCompare(str1,start, str2,start);
ret = StringCompare("string1", str2,start);
ret = StringCompare(str1,start, "string2");
ret = StringCompare("string1", "string2");
DESC: 比较两字符串的内容是否相等。此函数将大小写视为不同。
两个传入的字符串皆可以是静态字符串 (如 "source") 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传一 bool 型态的值至 ret 字段。若两字符串相等，ret 为 true，否则为 false。

## StringCompareNoCase  [字符串处理] 
USAGE: ret = StringCompareNoCase(str1,start, str2,start);
ret = StringCompareNoCase("string1", str2,start);
ret = StringCompareNoCase(str1,start, "string2");
ret = StringCompareNoCase("string1", "string2");
DESC: 比较两字符串的内容是否相等。此函数将大小写视为相同。
两个传入的字符串皆可以是静态字符串 (如 "source") 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传一 bool 型态的值至 ret 字段。若两字符串相等，ret 为 true，否则为 false。

## StringCopy  [字符串处理] 
USAGE: success = StringCopy("source", destination,start);
or
success = StringCopy(source,start, destination,start);
DESC: 利用此函数进行字符串的复制。此函数可以将传入的静态字符串 (以双引号””括起来的字符串)，或是存放在字符数组中的字符串复制到目的 buffer。
来源字符串 source 可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
destination[start] 必须为一维字符数组变量。
复制完毕后将回传一 bool 型态的值至 success 字段。当复制成功，success 等于 true，否则等于 false。success 字段为可选。
当来源字符串的长度大于目的 buffer 的大小时，将不做任何处理，并回传 false 至 success 字段。

## StringExcluding  [字符串处理] 
USAGE: success = StringExcluding(source,start, set,start, destination,start);
success = StringExcluding("source", set,start, destination,start);
success = StringExcluding(source,start, "set", destination,start);
success = StringExcluding("source", "set", destination,start);
DESC: 提取 source 字符串中某个以索引值 0 的字符 (第一个字符) 开头的子字符串，而且此子字符串的每个字符必不存在于 set 字符串中。此函数将会从 source 字符串的第一个字符开始寻找，直到找到存在于 set 字符串中的字符为止。
source 字符串与 set 字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当提取出来的字符串长度大于目标数组的大小，将会回传 false

## StringFind  [字符串处理] 
USAGE: position = StringFind(source,start, target,start);
position = StringFind("source", target,start);
position = StringFind(source,start, "target");
position = StringFind("source", "target");
DESC: 寻找某一字符串 (target) 在另一个字符串 (source) 里第一次出现的位置。
两个传入的字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传 target 字符串在 source 字符串里出现的位置。source 字符串由 0 开始递增为字符编索引值。若 source 字符串存在一个子字符串，其所包含的字符与排列顺序跟 target 字符串完全相等，则函数将回传此子字符串开头的索引值，若没有找到，则回传 -1。

## StringFindOneOf  [字符串处理] 
USAGE: position = StringFindOneOf(source,start, target,start);
position = StringFindOneOf("source", target,start);
position = StringFindOneOf(source,start, "target");
position = StringFindOneOf("source", "target");
DESC: 寻找 target 字符串中任一个字符在 source 字符串中第一次出现的位置。
两个传入的字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传 target 字符串中任一个字符在 source 字符串里第一次出现的位置，即 source 字符串中为该字符编的索引值 (由 0 开始)，若没有找到，则回传 -1。

## StringGet  [字符串处理] 读字符串函数
PARA: [[0,1,"变量1"],[6,1,"变量2"],[4,2,"读取"],[2,1,"数据长度"]]
USAGE: StringGet(read_string, string_type, device_name, device_type, address_offset, string_len);
DESC: 读取指定寄存器的字符串
read_data：待读取指定寄存器的字符串变量。
string_type：字符串类型，12指ascii，14指Unicode，15指Unicode(高低字节互换)，16指GB code，17指GB code(高低字节互换)，18指ascii(高低字节互换)，22指UTF-8，23指UTF-8(高低字节互换)，24指Latin-1，25指Latin-1(高低字节互换)。
device_name：目标寄存器的设备名称。
device_type：目标寄存器的地址类型。
address_offset：目标寄存器的起始地址（如果该寄存器地址需要区分设备站号，则采用"站号#地址"的填写方式，例如5站号地址115则为"5#115" ，无需区分站号时，直接填写地址"115"）。
string_len：待读取字符串长度。

## StringGetEx  [字符串处理] 直接读字符串函数
PARA: [[0,1,"变量1"],[6,1,"变量2"],[4,2,"读取"],[2,1,"数据长度"]]
USAGE: StringGetEx(read_string, string_type, device_name, device_type, address_offset, string_len);
DESC: 获取 PLC 的数据，不等待 PLC 响应，径自往下执行。
参数详细说明请参阅 StringGet。

## StringIncluding  [字符串处理] 
USAGE: success = StringIncluding(source,start, set,start, destination,start);
success = StringIncluding("source", set,start, destination,start);
success = StringIncluding(source,start, "set", destination,start);
success = StringIncluding("source", "set", destination,start);
DESC: 提取 source 字符串中某个以索引值 0 的字符 (第一个字符) 开头的子字符串，而且此子字符串的每个字符都能在 set 字符串中找到相同的字符。此函数将会从 source 字符串的第一个字符开始寻找，直到找到不存在于 set 字符串中的字符为止。
source 字符串与 set 字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当提取出来的字符串长度大于目标数组的大小，将会回传 false。

## StringInsert  [字符串处理] 
USAGE: success = StringInsert(pos, insert,start, destination,start);
success = StringInsert(pos, "insert", destination,start);
success = StringInsert(pos, insert,start, length, destination,start);
DESC: 将 insert 字符串插入到目标字符串中的特定位置，插入位置由 pos 指定。
insert 字符串可以是静态字符串 (如 “insert”) 或者一维字符数组变量 (如 insert[start])。
使用者亦可以在 length 字段指定 insert 字符串的长度。
执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当插入完成后的字符串长度大于目标数组的大小，将会回传 false。

## StringLength  [字符串处理] 
USAGE: length = StringLength(source,start);
or
length = StringLength("source");
DESC: 取得字符串的长度。
来源字符串 source 可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
函数回传值代表来源字符串的长度。

## StringMid  [字符串处理] 
USAGE: success = StringMid(source,start, count, destination,start);
or
success = StringMid("string", start, count, destination,start);
DESC: 利用此函数可将一个字符串中的某一段子字符串提取出来。
来源字符串 source 可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。当来源字符串为字符数组变量时，由数组下标决定子字符串起始位置。当来源字符串为静态字符串时，由第二个参数 start 决定子字符串起始位置。
count 决定要提取的子字符串长度。
destination[start] 必须为一维字符数组变量，用来存放提取出来的子字符串。
执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。success 字段为可选。
若提取出来的子字符串长度大于目标数组的大小，函数将会回传 false。

## StringReverseFind  [字符串处理] 
USAGE: position = StringReverseFind(source,start, target,start);
position = StringReverseFind("source", target,start);
position = StringReverseFind(source,start, "target");
position = StringReverseFind("source", "target");
DESC: 寻找某一字符串 (target) 在另一个字符串 (source) 里最后一次出现的位置。
两个传入的字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
执行完毕后将回传 target 字符串在 source 字符串里最后一次出现的位置。source 字符串由 0 开始递增为字符编索引值。若 source 字符串存在一个子字符串，其所包含的字符与排列顺序跟 target 字符串完全相等，则函数将回传此子字符串开头的索引值，若没有找到，则回传 -1。若 source 字符串中存在多个与 target 字符串相等的子字符串，则回传最后一个出现的子字符串的位置。

## StringSet  [字符串处理] 写字符串函数
PARA: [[0,1,"变量1"],[6,1,"变量2"],[4,2,"写入"],[2,1,"数据长度"]]
USAGE: StringSet(send_string, string_type, device_name, device_type, address_offset, string_len);
DESC: 写入指定寄存器的字符串
send_data：待写入指定寄存器的字符串变量。
string_type：字符串类型，12指ascii，14指Unicode，15指Unicode(高低字节互换)，16指GB code，17指GB code(高低字节互换)，18指ascii(高低字节互换)，22指UTF-8，23指UTF-8(高低字节互换)，24指Latin-1，25指Latin-1(高低字节互换)。
device_name：目标寄存器的设备名称。
device_type：目标寄存器的地址类型。
address_offset：目标寄存器的起始地址（如果该寄存器地址需要区分设备站号，则采用"站号#地址"的填写方式，例如5站号地址115则为"5#115" ，无需区分站号时，直接填写地址"115"）。
string_len：待读取字符串长度。


## StringSetEx  [字符串处理] 直接写字符串函数
PARA: [[0,1,"变量1"],[6,1,"变量2"],[4,2,"写入"],[2,1,"数据长度"]]
USAGE: StringSetEx(send_string, string_type, device_name, device_type, address_offset, string_len);
DESC: 获取 PLC 的数据，不等待 PLC 响应，径自往下执行。
参数详细说明请参阅 StringSet。

## StringToLower  [字符串处理] 
USAGE: success = StringToLower(source,start, destination,start);
success = StringToLower("source", destination,start);
DESC: 将 source 字符串的字符全部转换成小写，并写入 destination 字符串。
  source 字符串可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
  执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当 source 字符串长度大于目标数组的大小，将会回传 false。

## StringToReverse  [字符串处理] 
USAGE: success = StringToReverse(source,start, destination,start);
success = StringToReverse("source", destination,start);
DESC: 将 source 字符串反转，并写入 destination 字符串。
  source 字符串可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
  执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当 source 字符串长度大于目标数组的大小，将会回传 false。

## StringToUpper  [字符串处理] 
USAGE: success = StringToUpper(source,start, destination,start);
success = StringToUpper("source", destination,start);
DESC: 将 source 字符串的字符全部转换成大写，并写入 destination 字符串。
  source 字符串可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
  执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当 source 字符串长度大于目标数组的大小，将会回传 false。

## StringTrimLeft  [字符串处理] 
USAGE: success = StringTrimLeft(source,start, set,start, destination,start);
success = StringTrimLeft("source", set,start, destination,start);
success = StringTrimLeft(source,start, "set", destination,start);
success = StringTrimLeft("source", "set", destination,start);
DESC: 从 source 字符串的第一个字符开始往后寻找，若找到与 set 字符串相同的字符便裁剪掉该字符，直到遇到不存在于 set 字符串中的字符为止。
  source 字符串与 set 字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
  执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当裁剪完后的字符串长度大于目标数组的大小，将会回传 false。

## StringTrimRight  [字符串处理] 
USAGE: success = StringTrimRight(source,start, set,start, destination,start);
success = StringTrimRight("source", set,start, destination,start);
success = StringTrimRight(source,start, "set", destination,start);
success = StringTrimRight("source", "set", destination,start);
DESC: 从 source 字符串的最后一个字符开始往前寻找，若找到与 set 字符串相同的字符便裁剪掉该字符，直到遇到不存在于 set 字符串中的字符为止。
  source 字符串与 set 字符串皆可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
  执行完毕后将回传一 bool 型态的值至 success 字段。当执行成功，success 等于 true，否则等于 false。当裁剪完后的字符串长度大于目标数组的大小，将会回传 false。

## Unicode2Utf8  [字符串处理] 

## UnicodeCat  [字符串处理] 

## UnicodeCompare  [字符串处理] 

## UnicodeCopy  [字符串处理] 

## UnicodeExcluding  [字符串处理] 

## Utf82Unicode  [字符串处理] 

## ASYNC_TRIG_MACRO  [宏控制] 异步触发其他宏指令
PARA: [[0,1,"变量1"]]
USAGE: ASYNC_TRIG_MACRO(macro_id);
DESC: 异步触发其他宏指令，当前执行的宏指令调用此函数后，先完成自身当前所有命令，再执行异步触发的宏。
macro_id ：指定被触发的宏指令，macro_id 可以是常数或者变量。

## DELAY  [宏控制] 暂停指令
PARA: [[1,1,"常量"]]
USAGE: DELAY(time);
DESC: 让宏指令暂停执行，时间的单位为毫秒。

## SYNC_TRIG_MACRO  [宏控制] 同步触发其他宏指令
PARA: [[1,1,"常量"]]
USAGE: SYNC_TRIG_MACRO(macro_id);
DESC: 同步触发其他宏指令，当前执行的宏指令调用次函数后，先完成其他宏指令，再完成自身当前所有命令。
macro_id ：指定被触发的宏指令，macro_id 可以是常数或者变量。

## ACOS  [数学运算] 反余弦函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: ACOS(source, result);
DESC: 反三角函数中反余弦计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## ASIN  [数学运算] 反正弦函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: ASIN(source, result);
DESC: 反三角函数中反正弦计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## COS  [数学运算] 余弦函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: COS(source, result);
DESC: 三角函数的余弦计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## COT  [数学运算] 余切函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: COT(source, result);
DESC: 三角函数的余切计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## CSC  [数学运算] 余割函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: CSC(source, result);
DESC: 反三角函数中反余割计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## CUBERT  [数学运算] 计算三次方根
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: CUBERT(source, result);
DESC: 开三次方根。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。数据来源必须为一个正数。

## LOG  [数学运算] 自然对数函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: LOG(source, result);
DESC: 从取得 source 的自然对数，存入 result 变数。数据来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## LOG10  [数学运算] 10对数函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: LOG10(source, result);
DESC: 从取得 source 的以 10 为基底的对数，存入 result 变数。数据来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## POW  [数学运算] 幂函数
PARA: [[0,1,"变量1"],[0,1,"变量2"],[0,1,"结果"]]
USAGE: POW(source1, source2, result);
DESC: 计算 source1 的某次方 (source2)。数据来源 source1 和 source2 可以是常数或者变量，但是存放结果的 result 必须为变量。数据来源必须为一个正数。

## RAND  [数学运算] 随机函数
USAGE: RAND(result);
DESC: 产生一个随机数。存放结果的 result 必须为变量。

## SEC  [数学运算] 反正割函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: SEC(source, result);
DESC: 反三角函数中反正割计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## SIN  [数学运算] 正弦函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: SIN(source, result);
DESC: 三角函数的正弦计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## SQRT  [数学运算] 开平方根
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: SQRT(source, result);
DESC: 开平方根。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。数据来源必须为一个正数

## TAN  [数学运算] 正切函数
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: TAN(source, result);
DESC: 三角函数的正切计算。资料来源 source 可以是常数或者变量，但是存放结果的 result 必须为变量。

## FILL  [数据操作] 填充一维数组指定区间元素值
PARA: [[3,2,"变量1"],[1,2,"常量"],[2,1,"数据长度"]]
USAGE: FILL(source, start, preset, count);
DESC: 填充一维数组指定区间元素值，将指定值按顺序写入一维数组的指定位置，覆盖数组中该位置起的连续元素值。
source：目标一维数组，必须为变量。
start：指定值写入数组的起始索引，必须为变量。
preset：填充的指定值,可以是常数或者变量。
count：写入数组的元素个数，可以是常数或者变量。

## GETBIT  [数据操作] 获取位函数
PARA: [[0,1,"变量1"],[1,0,"结果"],[0,1,"bit序号"]]
USAGE: GETBIT(source, result, bit_pos);
DESC: 获取位函数，获取数据或者变量指定位的状态，并将结果放在指定变量中。
source：待读取位状态的数据源，可以是常数或者变量。
result：存储位状态的目标变量，必须为变量。
bit_pos：待读取的位位置。

## HIBYTE  [数据操作] 获取16位数据的高字节
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: HIBYTE(source, result);
DESC: 获取16位数据的高字节
source：待获取的16位数据源，可以是常数或者变量。
result：存储提取出的高字节数据的目标变量，必须为变量。

## HIWORD  [数据操作] 获取32位数据的高位字
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: HIWORD(source, result);
DESC: 获取32位数据的高位字
source：待获取的32位数据源，可以是常数或者变量。
result：存储提取出的高位字数据的目标变量，必须为变量。

## INVBIT  [数据操作] 位取反函数
PARA: [[0,1,"变量1"],[0,1,"结果"],[1,1,"bit序号"]]
USAGE: INVBIT(source, result, bit_pos);
DESC: 位取反函数
source：待读取位状态的数据源，可以是常数或者变量。
result：存储位状态取反的目标变量，必须为变量。
bit_pos：待读取的位位置。

## LOBYTE  [数据操作] 获取16位数据的低字节
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: LOBYTE(source, result);
DESC: 获取16位数据的低字节
source：待获取的16位数据源，可以是常数或者变量。
result：存储提取出的低字节数据的目标变量，必须为变量。

## LOWORD  [数据操作] 获取32位数据的低位字
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: LOWORD(source, result);
DESC: 获取32位数据的高位字
source：待获取的32位数据源，可以是常数或者变量。
result：存储提取出的低位字数据的目标变量，必须为变量。

## SETBITOFF  [数据操作] 位设置OFF函数
PARA: [[0,1,"变量1"],[0,1,"结果"],[1,1,"bit序号"]]
USAGE: SETBITOFF(source, result, bit_pos);
DESC: 位设置OFF函数
source：待读取位状态的数据源，可以是常数或者变量。
result：存储位状态设OFF的目标变量，必须为变量。
bit_pos：待读取的位位置。

## SETBITON  [数据操作] 位设置ON函数
PARA: [[0,1,"变量1"],[0,1,"结果"],[1,1,"bit序号"]]
USAGE: SETBITON(source, result, bit_pos);
DESC: 位设置ON函数
source：待读取位状态的数据源，可以是常数或者变量。
result：存储位状态设ON的目标变量，必须为变量。
bit_pos：待读取的位位置。

## SWAPB  [数据操作] 将16位高低字节颠倒
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: SWAPB(source, result);
DESC: 将16位高低字节颠倒
source：待获取的16位数据源，可以是常数或者变量。
result：存储字节颠倒后数据的目标变量，必须为变量。

## SWAPW  [数据操作] 将32位高低字颠倒
PARA: [[0,1,"变量1"],[0,1,"结果"]]
USAGE: SWAPW(source, result);
DESC: 将32位高低字颠倒
source：待获取的32位数据源，可以是常数或者变量。
result：存储字颠倒后数据的目标变量，必须为变量。

## ASCII2DEC  [数据转换] 字符型转为十进制
USAGE: ASCII2DEC(source, result, start, len);
DESC: 字符型转为十进制
source：待转换的字符型 ASCII 数据源，可以是常数或者变量。
result：存储转换后十进制数值的目标变量，必须为变量。
start：ASCII 数据的起始截取位置，必须为常数。
len：待转换的 ASCII 数据长度，可以是常数或者变量。

## ASCII2FLOAT  [数据转换] 字符型转为浮点数
USAGE: ASCII2FLOAT(source, result, start, len);
DESC: 字符型转为浮点数
source：待转换的字符型 ASCII 数据源，可以是常数或者变量。
result：存储转换后浮点数的目标变量，必须为变量。
start：ASCII 数据的起始截取位置，必须为常数。
len：待转换的 ASCII 数据长度，可以是常数或者变量。

## ASCII2HEX  [数据转换] 字符型转为十六进制
USAGE: ASCII2HEX(source, result, start, len);
DESC: 字符型转为十六进制
source：待转换的字符型 ASCII 数据源，可以是常数或者变量。
result：存储转换后十六进制的目标变量，必须为变量。
start：ASCII 数据的起始截取位置，必须为常数。
len：待转换的 ASCII 数据长度，可以是常数或者变量。

## BCD2BIN  [数据转换] BCD转为BIN
USAGE: BCD2BIN(source, result);
DESC: BCD转为BIN
source：待转换的 BCD 数据源，可以是常数或者变量。
result：存储转换后 BIN 的目标变量，必须为变量。

## BIN2BCD  [数据转换] BIN转为BCD
USAGE: BIN2BCD(source, result);
DESC: BIN转为BCD
source：待转换的 BIN 数据源，可以是常数或者变量。
result：存储转换后 BCD 的目标变量，必须为变量。

## DEC2ASCII  [数据转换] 十进制转为字符型
USAGE: DEC2ASCII(source, result, start, len);
DESC: 十进制转为字符型，将十进制数值转换为字符型ASCII数据，并按指定规则存储至一维数组中。
source：待转换的十进制数据源，可以是常数或者变量。
result：存储转换后ASCII数据的一维数组，必须为变量。
start：ASCII数据写入数组的起始索引，必须为常数。
len：转换后ASCII字符串的长度，最终存储长度 = len × 数组数据类型的字节数。

## FLOAT2ASCII  [数据转换] 浮点数转为字符型
USAGE: FLOAT2ASCII(source, result, start, len);
DESC: 浮点数转为字符型，将浮点数数值转换为字符型ASCII数据，并按指定规则存储至一维数组中。
source：待转换的浮点数数据源，可以是常数或者变量。
result：存储转换后ASCII数据的一维数组，必须为变量。
start：ASCII数据写入数组的起始索引，必须为常数。
len：转换后ASCII字符串的长度，最终存储长度 = len × 数组数据类型的字节数。

## HEX2ASCII  [数据转换] 十六进制转为字符型
USAGE: HEX2ASCII(source, result, start, len);
DESC: 十六进制数转为字符型，将浮点数数值转换为字符型ASCII数据，并按指定规则存储至一维数组中。
source：待转换的浮点数数据源，可以是常数或者变量。
result：存储转换后ASCII数据的一维数组，必须为变量。
start：ASCII数据写入数组的起始索引，必须为常数。
len：转换后ASCII字符串的长度，最终存储长度 = len × 数组数据类型的字节数。

## StringBin2DecAsc  [数据转换] 整数转为十进制字符串
USAGE: success = StringBin2DecAsc(source, destination);
DESC: 整数转为十进制字符串，将浮点数数值转换为字符型ASCII数据，并按指定规则存储至一维数组中。
success = StringBin2DecAsc(source, destination);
source：待转换的数据源，可以是常数或者变量。
destination：存储转换后十进制字符串的一维字符数组，必须为变量。
success：转换结果反馈值，布尔变量，当转换成功，success 等于 true，否则等于 false。

## StringBin2HexAsc  [数据转换] 整数转为十六进制字符串
USAGE: success = StringBin2HexAsc(source, destination);
DESC: 整数转为十六进制字符串，将浮点数数值转换为字符型ASCII数据，并按指定规则存储至一维数组中。
success = StringBin2HexAsc(source, destination);
source：待转换的数据源，可以是常数或者变量。
destination：存储转换后十六进制字符串的一维字符数组，必须为变量。
success：转换结果反馈值，布尔变量，当转换成功，success 等于 true，否则等于 false。

## StringDecAsc2Bin  [数据转换] 十进制数转为整数
USAGE: success = StringDecAsc2Bin(source, destination);
or
success = StringDecAsc2Bin("source", destination);
DESC: 此函数将十进制字符串转换成整数。
来源字符串 source 可以是静态字符串 (如 “source”) 或者一维字符数组变量 (如 source[start])。
destination 必须为一变量，用来存放转换后的整数值。
执行完毕后将回传一 bool 型态的值至 success 字段。当转换成功，success 等于 true，否则等于 false。success 字段为可选。
来源字符串必需为十进制字符串，若其包含 '0' ~ '9' 以外的字符，函数将会回传 false。

## StringDecAsc2Float  [数据转换] 十进制数转为浮点数
USAGE: success = StringDecAsc2Float(source, destination);
or
success = StringDecAsc2Float("source", destination);
DESC: 此函数将十进制字符串转换成浮点数。
来源字符串 source 可以是静态字符串 (如 “source”) 或者字符串变量
destination 必须为一变量，用来存放转换后的浮点数值。
执行完毕后将回传一 bool 型态的值至 success 字段。当转换成功，success 等于 true，否则等于 false。success 字段为可选。
来源字符串必需为十进制字符串，若其包含 '0' ~ '9' 或 '.' 以外的字符，函数将会回传 false。

## StringFloat2DecAsc  [数据转换] 浮点数转为字符串
USAGE: success = StringFloat2DecAsc(source, destination);
DESC: source 可以是常数或者变量。
destination 必须为字符串变量，用来存放转换后的十进制字符串。
执行完毕后将回传一 bool 型态的值至 success 字段。当转换成功，success 等于 true，否则等于 false。success 字段为可选。
若转换后的十进制字符串长度大于目标数组的大小，函数将会回传 false。

## StringHexAsc2Bin  [数据转换] 十六进制字符串转为整数
USAGE: success = StringHexAsc2Bin(source, destination);
or
success = StringHexAsc2Bin("source", destination);
DESC: 此函数将十六进制字符串转换成整数。
来源字符串 source 可以是静态字符串 (如 “source”) 或者字符串变量 (如 source[start])。
destination 必须为一变量，用来存放转换后的整数值。
执行完毕后将回传一 bool 型态的值至 success 字段。当转换成功，success 等于 true，否则等于 false。success 字段为可选。
来源字符串必需为十六进制字符串，若其包含 '0' ~ '9' 或 'a' ~ 'f' 或 'A' ~ 'F' 以外的字符，函数将会回传 false。

## FileAppend  [文件操作函数] 文件追加函数
USAGE: FileAppend("target_file_path","source_file_path");
DESC: 文件追加函数。
target_file_path：目标文件路径
source_file_path：追加文件路径
eg:FileAppend("/mnt/exUDISK/text/a.txt","/mnt/exUDISK/text/b.txt");//将U盘text文件b.txt中的内容追加到文件a.txt的后面

## FileCopy  [文件操作函数] 文件复制函数
USAGE: FileCopy("target_file_path","source_file_path");
DESC: 文件复制函数。
target_file_path：目标文件路径。
source_file_path：复制文件路径。
eg:FileCopy("/mnt/exUDISK/text/c.txt","/mnt/exUDISK/text/d.txt");//将U盘text文件c.txt中的复制到文件d.txt的后面。

## FileDelete  [文件操作函数] 文件删除函数
USAGE: FileDelete("target_file_path");
DESC: 文件删除函数。
target_file_path：待删除文件路径。
eg:FileDelete("/mnt/exUDISK/text/e.txt");//将U盘text文件e.txt删除。

## FileMove  [文件操作函数] 文件移动函数
USAGE: FileMove("source_file_path","target_file_path");
DESC: 文件移动函数。
source_file_path：源文件路径。
target_file_path：目标文件路径。
FileMove("/mnt/exUDISK/text/a.txt","/mnt/exUDISK/test1/a.txt");//将U盘text文件夹的a.txt移动到U盘test1文件夹下。

## FileFindFirst  [文件操作函数] 查找文件路径函数
USAGE: handle=FileFindFirst(file_name,file_path,file_size,result);
DESC: 查找指定文件第一个存放路径函数。
handle：句柄，为查找下一个文件路径提供依据。
file_name：文件名。
file_path：文件路径。
file_size：文件大小。
result：结果。


## FileFindNext  [文件操作函数] 接着查找文件路径函数
USAGE: FileFindNext(handle,result,file_size,file_path);
DESC: 根据FindHandle提供的句柄，继续查找下一个存放路径函数。
handle：句柄，上一个查找文件返回值。
result：结果。
file_size：文件大小。
file_path：文件路径。


## ADDSUM  [校验] 求和函数
USAGE: ADDSUM(source,start, result, data_count);
DESC: 将 source[start] 到 source[start+data-count-1] 的所有一维数组的数据累加起来，以获得 checksum (校验和)，并将结果存放在 result 变数中。
  result 必须为变量，data_count 是进行累加的资料个数，可以是常数或者变量。

## BCC  [校验] BCC校验函数

## CRC  [校验] CRC校验函数
USAGE: CRC(source,start, result, data_count);
DESC: crc校验。
source：待校验的一维数组，变量。
start：数值的起始位置，常量或变量。
result：校验的结果值，变量。
data_count：需校验的个数，常量或变量。

## XORSUM  [校验] 异或求和函数
USAGE: XORSUM(source,start, result, data_count);
DESC: 将 source[start] 到 source[start+data-count-1] 的所有一维数组的数据进行异或运算，以获得 checksum (校验和)，并将结果存放在 result 变数中。
  result 必须为变量，data_count 是进行异或计算的数据个数，可以是常数或者变量。

## OpenSubWnd  [窗口操作函数] 打开弹窗函数
USAGE: OpenSubWnd('SubWnd_Name',X,Y,W,H,T);
DESC: 打开弹窗函数。
X：弹窗的起始X位置
Y：弹窗的起始Y位置
W：弹窗宽度
H：弹窗高度
T：弹窗属性
第0位，为0隐藏窗口控制条，为1显示窗口控制条
第1位，为0弹窗起始位置为窗口属性设置值，为1则取自X,Y值
第2位，为0弹窗宽度为窗口属性设置值，为1则取自W,H值

## SetWindow  [窗口操作函数] 打开窗口函数
USAGE: SetWindow('Window_Name',1);
DESC: 打开窗口函数。
Window_Name：预打开窗口名称
1：常量。

## CloseSubWnd  [窗口操作函数] 关闭指定弹窗函数
USAGE: CloseSubWnd('SubWnd_Name');
DESC: 关闭指定弹窗函数。
SubWnd_Name：预关闭的弹窗名称。

## CloseAllSubWnd  [窗口操作函数] 关闭所弹窗函数
USAGE: CloseAllSubWnd( );
DESC: 关闭所有弹窗函数。

## AVERAGE  [统计] 算数平均值函数

## HARMEAN  [统计] 调和平均值函数

## MAX  [统计] 最大值函数

## MEDIAN  [统计] 中位数函数

## MIN  [统计] 最小值函数

## STDEVP  [统计] 总体标注差函数

## STDEVS  [统计] 样本标准差函数

## BufferCreate  [缓冲区函数] 创建缓冲区函数
USAGE: BufferCreate(Buffer_ID, Data_Count);
DESC: 创建缓冲区函数。
Buffer_ID：待创建的缓冲区号，范围0-255。
Data_Count：待创建的缓冲区数据个数，范围0-51199。

## BufferGetAt  [缓冲区函数] 获取缓冲区数据函数
USAGE: value = BufferGetAt(Buffer_ID,Data_Offset);
DESC: 获取指定缓冲区指定位置的数据
value：读取到的数值。
Buffer_ID：待读取数据的缓冲区号。
Data_Offset：待读取数据的位置。

## BufferSetAt  [缓冲区函数] 设置缓冲区数据函数
USAGE: BufferSetAt(Buffer_ID,Data_Offset,value);
DESC: 设置指定缓冲区指定位置的数据。
Buffer_ID：待写入数据的缓冲区号。
Data_Offset：待写入数据的位置。
value：待写入的数据。

## BufferStoreToFile  [缓冲区函数] 写缓冲区至文件函数
USAGE: BufferStoreToFile(Buffer_ID,"file_path");
DESC: 将指定缓冲区的数据写入指定的文件中。
Buffer_ID：待写入的缓冲区。
file_path：待写入的文件路径，例如"/mnt/exUDISK/text/data.buf"，将文件写入U盘根目录下的data文件里。

## BufferLoadFromFile  [缓冲区函数] 读文件至缓冲区函数
USAGE: BufferLoadToFile(Buffer_ID,"file_path");
DESC: 从文件中读取数据到指定缓冲区，如果缓冲区尚不存在，系统自动创建。
Buffer_ID：待读取的缓冲区。
file_path：待读取的文件路径，例如"/mnt/exUDISK/text/data.buf"，将文件写入U盘根目录下的data文件里。

## SetDevice  [设备操作函数] 设备通讯函数
PARA: [[6,0,"字符串常量"],[6,0,"变量1"],[1,0,"字符串常量"]]
USAGE: SetDevice("Device_Name",Device_Operate,"Device_Station_No");
DESC: 设备通讯函数。
Device_Name：待操作的设备名称。
Device_Operate：设备操作，1通讯，2屏蔽通讯。
Device_Station_No：设备站号，例如操作5站号设备则写“5#”。

## FindDataSamplingDate  [资料取样/事件记录] 查询资料取样文件日期函数
USAGE: return_value = FindDataSamplingDate(data_log_number, index, year, month, day);
or
FindDataSamplingDate(data_log_number, index, year, month, day);
DESC: 利用此函数查询数据取样文件的日期。根据所输入的资料取样编号 (data_log_number) 与数据取样档案索引 (index) 可查询该数据取样的日期，依照年、月、日的顺序写入 year、month、day 的字段中。
当成功搜寻到欲查询的数据取样文件时，将回传 1 至 return_value，否则将回传 0。
data_log_number 与 index 可以是常数或者变量，但 year、month、day 与 return_value 必须为变量，return_value 为可选。

## FindDataSamplingIndex  [资料取样/事件记录] 查询资料取样文件索引函数
USAGE: return_value = FindDataSamplingIndex(data_log_number, year, month, day, index);
or
FindDataSamplingIndex(data_log_number, year, month, day, index);
DESC: 利用此函数查询数据取样文件的档案索引值。根据所输入的资料取样编号 (data_log_number) 与日期可查询该数据取样文件的档案索引，并将其写入 index。year、month、day 三个字段依序代表年、月、日，其输入格式为 YYYY (年)、MM (月)、DD (日)。
  当成功搜寻到欲查询的数据取样文件时，将回传 1 至 return_value，否则将回传 0。
  data_log_number 与 year、month、day 可以是常数或者变量，但 index 与 return_value 必须为变量，return_value 为可选。

## FindEventLogDate  [资料取样/事件记录] 查询事件登录文件日期函数
USAGE: return_value = FindEventLogDate(index, year, month, day);
or
FindEventLogDate(index, year, month, day);
DESC: 利用此函数查询事件登录文件的日期。根据所输入的事件登录档案索引 (index)可查询该事件登录的日期，依照年、月、日的顺序写入 year、month、day 的字段中。
  当成功搜寻到欲查询的事件登录档时，将回传 1 至 return_value，否则将回传 0。
  index 可以是常数或者变量，但 year、month、day 与 return_value 必须为变量，return_value 为可选。

## FindEventLogIndex  [资料取样/事件记录] 查询事件登录文件索引函数
USAGE: return_value = FindEventLogIndex(year, month, day, index);
or
FindEventLogIndex(year, month, day, index);
DESC: 利用此函数查询事件登录文件的档案索引值。根据所输入的日期可查询该事件登录文件的档案索引，并将其写入 index。year、month、day 三个字段依序代表年、月、日，其输入格式为 YYYY (年)、MM (月)、DD (日)。
  当成功搜寻到欲查询的事件登录档时，将回传 1 至 return_value，否则将回传 0。
  year、month、day 可以是常数或者变量，但 index 与 return_value 必须为变量，return_value 为可选。

## +  [运算符] 加
USAGE: +
DESC: 加法运算符

## -  [运算符] 减
USAGE: -
DESC: 减法运算符

## *  [运算符] 乘
USAGE: *
DESC: 乘法运算符

## /  [运算符] 除
USAGE: /
DESC: 除法运算符

## %  [运算符] 取模
USAGE: %
DESC: 取模运算符，整除后的余数

## ++  [运算符] 自增
USAGE: ++
DESC: 自增运算符，整数值增加 1

## --  [运算符] 自减
USAGE: --
DESC: 自减运算符，整数值减少 1

## ==  [运算符] 等于
USAGE: ==
DESC: 等于运算符，检查两个操作数的值是否相等

## !=  [运算符] 不等于
USAGE: !=
DESC: 不等于运算符，检查两个操作数的值是否不相等

## >  [运算符] 大于
USAGE: >
DESC: 大于运算符，检查左操作数的值是否大于右操作数的值

## <  [运算符] 小于
USAGE: <
DESC: 小于运算符，检查左操作数的值是否小于右操作数的值

## >=  [运算符] 大于等于
USAGE: >=
DESC: 大于等于运算符，检查左操作数的值是否大于或等于右操作数的值

## <=  [运算符] 小于等于
USAGE: <=
DESC: 小于等于运算符，检查左操作数的值是否小于或等于右操作数的值

## &&  [运算符] 逻辑与
USAGE: &&
DESC: 逻辑与运算符

## ||  [运算符] 逻辑或
USAGE: ||
DESC: 逻辑或运算符

## !  [运算符] 逻辑非
USAGE: !
DESC: 逻辑非运算符

## &  [运算符] 按位与
USAGE: &
DESC: 按位与运算符，对两个操作数的每一位执行逻辑与操作，如果两个相应的位都为 1，则结果为 1，否则为 0

## |  [运算符] 按位或
USAGE: |
DESC: 按位或运算符，对两个操作数的每一位执行逻辑或操作，如果两个相应的位都为 0，则结果为 0，否则为 1

## ^  [运算符] 异或
USAGE: ^
DESC: 异或运算符，对两个操作数的每一位执行逻辑异或操作，如果两个相应的位值相同，则结果为 0，否则为 1

## ~  [运算符] 取反
USAGE: ~
DESC: 取反运算符，对操作数的每一位执行逻辑取反操作，即将每一位的 0 变为 1，1 变为 0
示例：

## <<  [运算符] 左移
USAGE: <<
DESC: 左移运算符，将操作数的所有位向左移动指定的位数。左移 n 位相当于乘以 2 的 n 次方
示例：

## >>  [运算符] 右移
USAGE: >>
DESC: 右移运算符，将操作数的所有位向右移动指定的位数。右移n位相当于除以 2 的 n 次方

## =  [运算符] 赋值
USAGE: =
DESC: 赋值运算符，把右边操作数的值赋给左边操作数

## if ( ){ ;}  [逻辑语句] if语句
USAGE: if ( )
{
    
}

DESC: 当条件为真时，才执行对应的代码

## if ( ){ ;}else{ ;}  [逻辑语句] if-esle语句
USAGE: if ( )
{
    
}
else
{
    
}
DESC: 条件为真执行 if 块，为假执行 else 块

## if ( ){ ;}else if ( ){ ;}else{ ;}  [逻辑语句] if-esle-else语句
USAGE: if ( )
{
    
}
else if ( )
{
    
}
else
{
    
}
DESC: 处理多个互斥的条件，按顺序判断，满足第一个条件后就停止判断

## switch ( ){ case 1: break; case 2: break; default: break; }  [逻辑语句] switch语句
USAGE: switch ( )
{
    case 1:
    break;
    case 2:
    break;
    default:
    break;
}

DESC: 根据变量的固定值做分支判断

## for ( ; ; ){ ;}  [逻辑语句] for语句
USAGE: for ( ; ; )
{
    
}
DESC: 遍历可迭代对象，执行固定次数的循环

## while ( ){ ;}  [逻辑语句] while语句
USAGE: while ( )
{
    
}
DESC: 只要条件为真，就一直执行循环

## RecipeGetData  [配方数据函数] 读配方函数
PARA: [[0,0,"变量1"],[7,0,"变量2"],[6,0,"变量3"]]
USAGE: result = RecipeGetData(destination, recipe_address, record_ID);
DESC: 取得配方中的资料，所取得的数据存放在 destination，必须为变量。recipe_address
由配方名称与项目名称所组成：“recipe_name.item_name”。
record_ID 指定欲取得配方中的第几笔数据，也就是数据列编号。

## RecipeGetInfo  [配方数据函数] 获取配方信息函数
PARA: [[8,0,"变量1"],[0,0,"变量2"],[0,0,"变量3"]]
USAGE: result = RecipeGetInfo("TableA",total_row,current_row);
DESC: 透过配方中表名称，得到配方数量和当前选择行

## RecipeSetData  [配方数据函数] 写配方函数
PARA: [[6,0,"变量1"],[7,0,"变量2"],[6,0,"变量3"]]
USAGE: result = RecipeSetData(destination, recipe_address, record_ID);
DESC: 设置配方中的资料，所设置的数据存放在 destination，必须为变量。recipe_address
由配方名称与项目名称所组成“recipe_name.item_name”。
record_ID 指定欲取得配方中的第几笔数据，也就是数据列编号。

## RecipeGetStringData  [配方数据函数] 读配方字符串函数
PARA: [[3,0,"变量1"],[7,0,"变量2"],[6,0,"变量3"]]
USAGE: result = RecipeGetStringData(destination,start,recipe_address,record_ID);

DESC: 获取配方中的字符资料，所设置的数据存放在 destination，必须为数组变量。recipe_address
由配方数据库名称与项目名称所组成“recipe_name.item_name”。
record_ID 指定欲取得配方中的第几笔数据，也就是数据列编号。

## RecipeFindIndex  [配方数据函数] 配方查询函数
PARA: [[3,0,"变量1"],[0,0,"变量2"],[0,0,"变量3"],[8,0,"变量4"]]
USAGE: result = RecipeFindIndex(destination,start,length,index,recipe_address);

DESC: 查询配方中指定名称的下标，指定名称的数据存放在 destination，必须为数组变量。recipe_address
由配方数据库名称与配方名称所组成“recipe_name.RecipeName”。
index 指返回的下标，也就是数据列编号，-1表示未找到。
