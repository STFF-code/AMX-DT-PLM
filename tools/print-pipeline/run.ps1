#Requires -Version 5.1
<#
.SYNOPSIS
    STL 零件 → KRL .src → 关节角 CSV 一键生成（带网页摆位界面）

.DESCRIPTION
    给一个 STL 的绝对路径：
      1) 读模型尺寸
      2) 打开本地网页界面：转/移零件、选支撑算法、选填充策略
      3) 保存后自动切片（.src），再按需做逆运动学生成 CSV

    产物按 STL 的名字放进  tools\print-pipeline\output\
        src\<名字>.src
        csv\traj_<名字>.csv
        nx_traj\nx_traj.csv    （固定名，每次覆盖；NX 可行性验证用）

    网页界面里保存的参数只是本次运行的临时文件（%TEMP%\print-pipeline-<guid>\），
    切片结束后立即删除，不再按零件留存。可复用的工艺参数配置由界面的「参数配置」
    另存在 tools\print-pipeline\profiles.json（不含零件摆位）。

    不想开界面就加 -NoUI，用命令行参数摆位。

.PARAMETER Stl
    STL 绝对路径。不填会提示输入；可以直接把文件从资源管理器拖进窗口。

.PARAMETER Mode
    1 = 只生成 .src；2 = 再生成 CSV（随后再选：1=仅 unity_csv，2=仅 nx_csv，3=全部）。不填会问。

.PARAMETER OutKind
    仅 -Mode 2 时有效：1 = 仅生成 unity_csv；2 = 仅生成 nx_csv；3 = 全部生成。不给则交互询问。
    nx_csv 固定写 output\nx_traj\nx_traj.csv（全部零件同名、每次覆盖；NX 脚本 CsvPath 固定指向它）。

.PARAMETER NoUI
    不打开网页界面，用 -RotX/-Offset 等命令行参数摆位。

.EXAMPLE
    .\run.ps1 D:\part.stl
    .\run.ps1 D:\part.stl -Mode 2
    .\run.ps1 D:\part.stl -Mode 1 -NoUI -RotX 180 -Offset 26,95,0
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)][string]$Stl,
    [ValidateSet('1', '2')][string]$Mode,
    [ValidateSet('1', '2', '3')][string]$OutKind,
    [double]$LayerHeight = 0.2,
    [double]$Hatch = 1.2,
    [double]$Bead = 1.5,
    [double]$Step = 0.76,
    [double]$RotX = 0,
    [double]$RotY = 0,
    [double]$RotZ = 0,
    [string]$Offset = '',
    [double]$Psi = 120,
    [double]$NxStartSec = -1,
    [double]$NxEndSec = -1,
    [string]$Fill = 'line',
    [switch]$Support,
    [ValidateSet('tree', 'pillar')][string]$SupportAlgo = 'tree',
    [switch]$NoUI,
    [switch]$NoAutoPlace,
    [switch]$Install,
    [int]$UiTimeoutSec = 1800,
    [switch]$NoPause
)

$ErrorActionPreference = 'Stop'

# 让 Python 子进程与 PowerShell 都用 UTF-8 交谈，避免中文乱码
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
try { [Console]::InputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$env:PYTHONIOENCODING = 'utf-8'

$here = $PSScriptRoot
$slice = Join-Path $here 'slice\stl2src.py'
$ik = Join-Path $here 'ik\src2csv.py'
$uiServer = Join-Path $here 'ui\config_server.py'
$outDir = Join-Path $here 'output'
$runTemp = $null

$work = @{ x0 = 5; x1 = 92; y0 = 48; y1 = 142; z0 = -1; z1 = 130 }
$placeAt = @{ x = 50; y = 95 }

function Write-Step($msg) { Write-Host "`n$msg" -ForegroundColor Cyan }
function Write-Ok($msg) { Write-Host "  $msg" -ForegroundColor Green }
function Write-Warn2($msg) { Write-Host "  $msg" -ForegroundColor Yellow }

function Find-Python {
    $cands = @()
    $cands += @{ exe = 'python'; pre = @() }
    $cands += @{ exe = 'py'; pre = @('-3') }
    $dsh = Join-Path $env:USERPROFILE '.dsh\dsh-runtimes\primary-runtime\dependencies\python\python.exe'
    $cands += @{ exe = $dsh; pre = @() }
    foreach ($c in $cands) {
        $exe = $null
        $cmd = Get-Command $c.exe -ErrorAction SilentlyContinue
        if ($cmd) { $exe = $cmd.Source }
        elseif (Test-Path -LiteralPath $c.exe) { $exe = $c.exe }
        if (-not $exe) { continue }
        try {
            & $exe @($c.pre + @('-c', 'import numpy')) *> $null
            if ($LASTEXITCODE -eq 0) { return @{ exe = $exe; pre = $c.pre } }
        } catch { }
    }
    return $null
}

try {
    Write-Host ('=' * 64) -ForegroundColor DarkGray
    Write-Host '  STL → KRL .src → 关节角 CSV' -ForegroundColor White
    Write-Host ('=' * 64) -ForegroundColor DarkGray

    # ---------- 0. 解释器 ----------
    Write-Step '[0/6] 寻找 Python 环境'
    $py = Find-Python
    if ($null -eq $py) {
        throw "找不到带 numpy 的 Python。请先运行：  python -m pip install numpy "
    }
    Write-Ok ("解释器：" + $py.exe + ' ' + ($py.pre -join ' '))

    # ---------- 1. STL ----------
    Write-Step '[1/6] STL 文件'
    if ([string]::IsNullOrWhiteSpace($Stl)) {
        $Stl = Read-Host '  拖入 STL 或输入 绝对路径'
    }
    $Stl = $Stl.Trim().Trim('"').Trim("'")
    if (-not (Test-Path -LiteralPath $Stl)) { throw "找不到文件：$Stl" }
    $Stl = (Resolve-Path -LiteralPath $Stl).Path
    $name = [System.IO.Path]::GetFileNameWithoutExtension($Stl)
    Write-Ok "零件：$name"

    # ---------- 2. 读模型 ----------
    Write-Step '[2/6] 阅读量化 STL 模型'
    $json = & $py.exe @($py.pre + @($slice, '--stl', $Stl, '--info',
        '--rot-x', $RotX, '--rot-y', $RotY, '--rot-z', $RotZ)) 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $json) { throw '读 STL 失败（文件损坏或不是 STL？）' }
    $info = $json | ConvertFrom-Json
    $bb = $info.bbox
    $sz = $info.size
    Write-Ok ("三角面 {0}｜体积 {1:N1} mm³（≈{2:N1} g @1.0）" -f $info.tris, $info.volume, ($info.volume / 1000))
    Write-Ok ("尺寸 X {0:N2} × Y {1:N2} × Z {2:N2} mm" -f $sz[0], $sz[1], $sz[2])
    Write-Host ("  包围盒 X {0:N2}~{1:N2}  Y {2:N2}~{3:N2}  Z {4:N2}~{5:N2}" -f $bb[0][0], $bb[1][0], $bb[0][1], $bb[1][1], $bb[0][2], $bb[1][2]) -ForegroundColor DarkGray

    if ($sz[0] -gt ($work.x1 - $work.x0) -or $sz[1] -gt ($work.y1 - $work.y0)) {
        Write-Warn2 ("注意：零件比工作区大（工作区约 {0}×{1} mm），可能切出来放不进去" -f ($work.x1 - $work.x0), ($work.y1 - $work.y0))
    }

    if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
    # 产物按类型分开放（沿用 output\README.md 里约定的 src\ 与 csv\）
    $srcDir = Join-Path $outDir 'src'
    $csvDir = Join-Path $outDir 'csv'
    $nxDir = Join-Path $outDir 'nx_traj'
    foreach ($d in @($srcDir, $csvDir, $nxDir)) {
        if (-not (Test-Path -LiteralPath $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
    }
    $srcOut = Join-Path $srcDir ($name + '.src')
    $csvOut = Join-Path $csvDir ('traj_' + $name + '.csv')
    $nxOut = Join-Path $nxDir 'nx_traj.csv'
    $cfgOut = $null
    $useCfg = $null
    $useOffset = $Offset

    # ---------- 3. 摆位与策略 ----------
    Write-Step '[3/6] 摆位与策略'
    if (-not $NoUI -and (Test-Path -LiteralPath $uiServer)) {
        Write-Ok '打开网页界面…'
        # 每次运行的界面配置/地址文件只放在系统临时目录，切片结束即删，不再按零件留存
        $runTemp = Join-Path ([System.IO.Path]::GetTempPath()) ('print-pipeline-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force -Path $runTemp | Out-Null
        $cfgOut = Join-Path $runTemp ($name + '.config.json')
        $urlFile = Join-Path $runTemp 'ui.url'
        Remove-Item -LiteralPath $cfgOut -Force -ErrorAction SilentlyContinue
        $srvArgs = @($uiServer, '--stl', $Stl, '--out', $cfgOut, '--urlfile', $urlFile,
                     '--timeout', $UiTimeoutSec)
        # PS 5.1 的 Start-Process 直接拼接参数，路径含空格时必须自己加引号
        $srvArgLine = ((@($py.pre) + $srvArgs) | ForEach-Object {
                $a = [string]$_
                if ($a -match '[\s"]') { '"' + ($a -replace '"', '\"') + '"' } else { $a }
            }) -join ' '
        $srv = Start-Process -FilePath $py.exe -ArgumentList $srvArgLine -PassThru -WindowStyle Hidden
        $url = $null
        for ($i = 0; $i -lt 100; $i++) {
            if (Test-Path -LiteralPath $urlFile) { $url = (Get-Content -LiteralPath $urlFile -Raw).Trim(); break }
            if ($srv.HasExited) { break }
            Start-Sleep -Milliseconds 200
        }
        if ($url) {
            Write-Ok ("地址：" + $url)
            try { Start-Process $url } catch { Write-Warn2 '没能自动打开浏览器，请手动访问上面的地址' }
            Write-Host '  请在本地网页里摆放零件，完成相关设置 ' -ForegroundColor DarkGray
            $null = $srv.WaitForExit($UiTimeoutSec * 1000)
        }
        else {
            Write-Warn2 '界面服务未唤起，退回命令行摆位'
        }
        if ($srv -and -not $srv.HasExited) { try { $srv.Kill() } catch { } }
        if (Test-Path -LiteralPath $cfgOut) {
            $useCfg = $cfgOut
            $cj = Get-Content -LiteralPath $cfgOut -Raw -Encoding UTF8 | ConvertFrom-Json
            Write-Ok ("已接收界面参数：offset={0}  rot={1}  填充={2}({3} mm)  支撑={4}" -f
                (($cj.offset) -join ','), (($cj.rot) -join ','), $cj.fill.type, $cj.fill.spacing_mm,
                ($(if ($cj.support.enabled) { $cj.support.algorithm } else { '关' })))
            Write-Host ("  临时配置仅用于本次切片，结束后自动删除；界面参数会覆盖命令行的层高/带宽/间距/填充/支撑") -ForegroundColor DarkGray
        }
        else {
            Write-Warn2 '没有保存配置（取消或超时），退回命令行摆位'
        }
    }

    if (-not $useCfg) {
        if ([string]::IsNullOrWhiteSpace($useOffset)) {
            $outside = ($bb[0][0] -lt $work.x0) -or ($bb[1][0] -gt $work.x1) -or
                       ($bb[0][1] -lt $work.y0) -or ($bb[1][1] -gt $work.y1) -or
                       ($bb[0][2] -lt $work.z0)
            if ($NoAutoPlace) {
                Write-Ok '按 -NoAutoPlace：保持 STL 原始坐标'
            }
            elseif ($outside) {
                $cx = ($bb[0][0] + $bb[1][0]) / 2
                $cy = ($bb[0][1] + $bb[1][1]) / 2
                $inv = [System.Globalization.CultureInfo]::InvariantCulture
                $useOffset = [string]::Format($inv, '{0:F3},{1:F3},{2:F3}',
                    ($placeAt.x - $cx), ($placeAt.y - $cy), (-1 * $bb[0][2]))
                Write-Warn2 "模型不在工作区内 → 自动摆放：中心挪到 ($($placeAt.x), $($placeAt.y))，底面贴 Z=0"
            }
            else {
                Write-Ok '已在工作区内，保持原始坐标'
            }
        }
        else {
            Write-Ok "按 -Offset 平移：$useOffset"
        }
        if ($useOffset) { Write-Host "  offset = $useOffset" -ForegroundColor DarkGray }
        if ($RotX -ne 0 -or $RotY -ne 0 -or $RotZ -ne 0) {
            Write-Host ("  旋转 = X {0}°, Y {1}°, Z {2}°（先转后移）" -f $RotX, $RotY, $RotZ) -ForegroundColor DarkGray
        }
    }

    # ---------- 4. 选模式 ----------
    Write-Step '[4/6] 生成'
    if ([string]::IsNullOrWhiteSpace($Mode)) {
        Write-Host '  1 = 生成 KRL 源程序（.src）'
        Write-Host '  2 = 生成 .src，并做逆运动学生成关节角 CSV'
        do { $Mode = (Read-Host '  请选择 1 或 2').Trim() } while ($Mode -notin @('1', '2'))
    }
    Write-Ok ("选择 = " + $Mode)
    if ($Mode -eq '2') {
        if ([string]::IsNullOrWhiteSpace($OutKind)) {
            Write-Host ''
            Write-Host '    1 = 仅生成 unity_csv（output\csv\traj_<名>.csv）'
            Write-Host '    2 = 仅生成 nx_csv（output\nx_traj\nx_traj.csv，固定名，会覆盖旧文件）'
            Write-Host '    3 = 全部生成'
            do { $OutKind = (Read-Host '  请选择 1、2 或 3').Trim() } while ($OutKind -notin @('1', '2', '3'))
        }
        if ($OutKind -eq '1') { Write-Ok '  轨迹输出 = 仅 unity_csv' }
        elseif ($OutKind -eq '2') { Write-Ok '  轨迹输出 = 仅 nx_csv（固定名 nx_traj.csv，覆盖旧文件）' }
        else { Write-Ok '  轨迹输出 = 全部生成' }
    }

    # ---------- 5. 切片 ----------
    Write-Step '[5/6] 切片'
    $a1 = @($slice, '--stl', $Stl, '--out', $srcOut)
    if ($useCfg) {
        $a1 += @('--config', $useCfg)
    }
    else {
        $a1 += @('--layer-height', $LayerHeight, '--hatch', $Hatch, '--bead', $Bead, '--step', $Step,
                 '--rot-x', $RotX, '--rot-y', $RotY, '--rot-z', $RotZ,
                 '--fill', $Fill, '--support-algo', $SupportAlgo)
        if ($Support) { $a1 += '--support' }
        if ($useOffset) { $a1 += @('--offset', $useOffset) }
    }
    Write-Host '  >>> 切片 …' -ForegroundColor DarkGray
    & $py.exe @($py.pre + $a1)
    if ($LASTEXITCODE -ne 0) { throw '切片失败' }
    if (-not (Test-Path -LiteralPath $srcOut)) { throw '没有生成 .src' }
    Write-Ok ("已生成：" + $srcOut)

    # 临时配置只在切片阶段需要；切片结束立即删除（逆解只用 .src）
    if ($runTemp -and (Test-Path -LiteralPath $runTemp)) {
        Remove-Item -LiteralPath $runTemp -Recurse -Force -ErrorAction SilentlyContinue
    }

    # ---------- 6. 逆解 ----------
    if ($Mode -eq '2') {
        Write-Step '[6/6] 逆运动学'
        $nLin = (Select-String -LiteralPath $srcOut -Pattern '^LIN ' -AllMatches | Measure-Object).Count
        $eta = [math]::Round($nLin * 0.005, 0)
        Write-Host ("  LIN 点 $nLin 个｜预计约 $eta 秒（5 ms/帧）") -ForegroundColor DarkGray
        if ($eta -gt 180) { Write-Warn2 '点数较多，可能要等几分钟' }
        $wantUnity = ($OutKind -ne '2')
        $wantNx = ($OutKind -eq '2' -or $OutKind -eq '3')
        $ikArgs = @($ik, '--src', $srcOut, '--psi', $Psi)
        if ($wantUnity) { $ikArgs += @('--out', $csvOut) }
        if ($wantNx) {
            $ikArgs += @('--nx-out', $nxOut)
            if ($NxStartSec -ge 0) { $ikArgs += @('--nx-start', $NxStartSec) }
            if ($NxEndSec -gt 0) { $ikArgs += @('--nx-end', $NxEndSec) }
        }
        & $py.exe @($py.pre + $ikArgs)
        if ($LASTEXITCODE -ne 0) { throw '逆解失败' }
        if ($wantUnity) {
            if (-not (Test-Path -LiteralPath $csvOut)) { throw '没有生成 CSV' }
            Write-Ok ("已生成：" + $csvOut)
            Write-Host ("  CSV 大小 {0:N2} MB" -f ((Get-Item -LiteralPath $csvOut).Length / 1MB)) -ForegroundColor DarkGray
        }
        if ($wantNx) {
            if (-not (Test-Path -LiteralPath $nxOut)) { throw '没有生成 NX 轨迹' }
            Write-Ok ("已生成 NX 轨迹：" + $nxOut)
            Write-Host ("  NX 轨迹大小 {0:N2} MB（t_s,q1..q6；秒；度；零位=装配姿态 0、方向已核对）" -f ((Get-Item -LiteralPath $nxOut).Length / 1MB)) -ForegroundColor DarkGray
        }

        if ($Install -and $wantUnity) {
            $sa = Join-Path $here '..\..\unity\Assets\StreamingAssets'
            if (Test-Path -LiteralPath $sa) {
                $dst = Join-Path $sa ('traj_' + $name + '.csv')
                Copy-Item -LiteralPath $csvOut -Destination $dst -Force
                Write-Ok ("已复制到 Unity：" + (Resolve-Path -LiteralPath $dst).Path)
                Write-Host ('  把 TrajectoryPlayer.fileName 改成 traj_' + $name + '.csv）以使用') -ForegroundColor DarkGray
            }
            else {
                Write-Warn2 "没找到 $sa，跳过复制到 Unity"
            }
        }
    }
    else {
        Write-Step '[6/6] 逆运动学（本次跳过）'
    }

    Write-Host ''
    Write-Host ('=' * 64) -ForegroundColor DarkGray
    Write-Host '  完成' -ForegroundColor Green
    Write-Host "  产物目录：$outDir" -ForegroundColor Gray
    if ($Mode -eq '2' -and $OutKind -ne '2' -and -not $Install) {
        Write-Host '  把 CSV 复制到 unity\Assets\StreamingAssets\ 并设 TrajectoryPlayer.fileName 以使用' -ForegroundColor Gray
    }
    Write-Host ('=' * 64) -ForegroundColor DarkGray
}
catch {
    Write-Host ''
    Write-Host ("[失败] " + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
finally {
    # 取消 / 超时 / 异常时也清理临时配置目录，保证不留下按零件的配置
    if ($runTemp -and (Test-Path -LiteralPath $runTemp)) {
        Remove-Item -LiteralPath $runTemp -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (-not $NoPause) {
        Write-Host ''
        Write-Host '按任意键结束…' -ForegroundColor DarkGray
        try { $null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown') }
        catch { $null = Read-Host }
    }
}
