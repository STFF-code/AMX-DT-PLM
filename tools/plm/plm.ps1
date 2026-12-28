#!/usr/bin/env pwsh
<#
tools/plm/plm.ps1 —— PLM 变更流程（P4）
在仓库根目录运行： pwsh -File tools\plm\plm.ps1 <命令> [参数]

命令：
  status                                        看当前分支/同步/未提交改动/最近变更记录
  check                                         跑 yamlkit check + plm_index --check（都须通过）
  bom [零件号]                                  打印装配树（默认 ASM-001）
  show <零件号>                                 打印该零件 YAML 全文
  change start <name>                           从 main 建变更分支 change/<name>（main 且工作区干净才允许）
  change status                                 本次变更改了哪些文件；模型变了→提示必须同步的 YAML
  change finish [-Summary .. -Why .. -Impact .. -Verified ..] [-Tag rel/v1.x] [-Note ..]
                                                校验→写 CHG 记录→commit→回 main --no-ff 合并→(可选)基线清单+tag→删分支
  change abort [-Reason ..]                     放弃本次变更：回 main 写废弃记录并提交，删除变更分支
  baseline -Tag rel/v1.x [-Note ..]             在 main 上生成基线清单 BL-*.yaml → commit → 打 tag
#>
param(
  [Parameter(Position = 0)][string]$Cmd = 'status',
  [Parameter(Position = 1)][string]$A1 = '',
  [Parameter(Position = 2)][string]$A2 = '',
  [string]$Summary = '', [string]$Why = '', [string]$Impact = '', [string]$Verified = '',
  [string]$Tag = '', [string]$Note = '', [string]$Reason = ''
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $Root
$enc = New-Object System.Text.UTF8Encoding($false)
$MetaFile = Join-Path $Root '.git\plm_change.json'

function Say($m) { Write-Host $m }
function Ok($m) { Write-Host "[OK] $m" -ForegroundColor Green }
function Die($m) { Write-Host "[X] $m" -ForegroundColor Red; exit 1 }
function G { & git -c core.quotepath=false @args }
function CurBranch { ((& git rev-parse --abbrev-ref HEAD) | Out-String).Trim() }
function TreeClean { $n = @(& git -c core.quotepath=false status --porcelain | Where-Object { $_ }).Count; return ($n -eq 0) }
function ReadMeta { if (Test-Path $MetaFile) { return (Get-Content $MetaFile -Raw -Encoding utf8 | ConvertFrom-Json) } else { return $null } }
function WriteMeta($name, $branch) {
  @{ name = $name; branch = $branch; started = (Get-Date -Format 'yyyy-MM-dd HH:mm') } | ConvertTo-Json -Compress | Set-Content -Path $MetaFile -Encoding utf8
}
function NextChgId {
  $today = Get-Date -Format 'yyyyMMdd'
  $n = 1
  while ((Test-Path (Join-Path 'plm\changes' ("CHG-$today-{0:D2}.md" -f $n))) -or (Test-Path (Join-Path 'plm\changes' ("CHG-$today-{0:D2}-aborted.md" -f $n)))) { $n++ }
  return ("CHG-$today-{0:D2}" -f $n)
}
function ParseYamlFile($path) {
  $t = Get-Content $path -Raw -Encoding utf8
  $o = @{ children = @{}; sw = ''; sw_mbd = ''; nx = ''; id = ''; name = ''; rev = ''; type = ''; status = ''; number = 0 }
  if ($t -match '(?m)^id:\s*"([^"]+)"') { $o.id = $Matches[1] }
  if ($t -match '(?m)^name:\s*"([^"]*)"') { $o.name = $Matches[1] }
  if ($t -match '(?m)^rev:\s*"([^"]+)"') { $o.rev = $Matches[1] }
  if ($t -match '(?m)^type:\s*"([^"]*)"') { $o.type = $Matches[1] }
  if ($t -match '(?m)^status:\s*"([^"]*)"') { $o.status = $Matches[1] }
  if ($t -match '(?m)^number:\s*(\d+)') { $o.number = [int]$Matches[1] }
  if ($t -match '(?m)^  sw:\s*"([^"]*)"') { $o.sw = $Matches[1] }
  if ($t -match '(?m)^  sw_mbd:\s*"([^"]*)"') { $o.sw_mbd = $Matches[1] }
  if ($t -match '(?m)^  nx:\s*"([^"]*)"') { $o.nx = $Matches[1] }
  if ($t -match '(?m)^children:\s*(\{.*\})\s*$') { try { $j = $Matches[1] | ConvertFrom-Json -AsHashtable; $o.children = $j } catch {} }
  return $o
}
function LoadParts {
  $map = @{}
  foreach ($f in Get-ChildItem 'plm\parts' -Filter '*.yml' | Where-Object { -not $_.Name.StartsWith('_') }) { $p = ParseYamlFile $f.FullName; if ($p.id) { $map[$p.id] = $p } }
  return $map
}
function ShowTree($parts, $id, $mult, $prefix, $seen) {
  $p = $parts[$id]; if (-not $p) { return }
  foreach ($k in ($p.children.Keys | Sort-Object)) {
    $q = [int]$p.children[$k]; $c = $parts[$k]; $t = $mult * $q
    $nm = if ($c) { $c.name } else { '?' }
    Say ("$prefix$k  $nm  x$q" + $(if ($t -ne $q) { "  （全机 x$t）" } else { '' }))
    if ($c -and $c.children.Count -gt 0 -and -not $seen.Contains($k)) { ShowTree $parts $k $t ($prefix + '    ') ($seen + @($k)) }
  }
}

function Invoke-Baseline([string]$TagName, [string]$NoteText) {
  if ($TagName -notmatch '^rel/v\d+\.\d+') { Die "tag 必须形如 rel/v1.1：$TagName" }
  if ((CurBranch) -ne 'main') { Die 'baseline 必须在 main 上' }
  if (-not (TreeClean)) { Die '工作区不干净，先提交/还原' }
  if (& git tag -l $TagName) { Die "tag 已存在：$TagName" }
  $parts = LoadParts
  $prev = (& git tag -l 'rel/v*' --sort=-v:refname | Select-Object -First 1)
  $headShort = ((& git rev-parse --short HEAD) | Out-String).Trim()
  $slug = ($TagName -replace '^rel/', '')
  $file = "plm/baselines/BL-$slug.yaml"
  $L = @()
  $L += "# BL-$slug —— 基线清单（由 tools/plm/plm.ps1 baseline 生成）"
  $L += "tag: `"$TagName`""
  $L += "generated_at: `"$(Get-Date -Format 'yyyy-MM-dd HH:mm')`""
  $L += "commit: `"$headShort`""
  $L += "previous_tag: `"$prev`""
  $L += "note: `"$($NoteText -replace '"', "'")`""
  $L += "parts:"
  foreach ($id in ($parts.Keys | Sort-Object)) {
    $p = $parts[$id]
    $extra = @()
    foreach ($kv in @(@('sw_sha256', $p.sw), @('sw_mbd_sha256', $p.sw_mbd), @('nx_sha256', $p.nx))) {
      if ($kv[1] -and (Test-Path $kv[1])) { $h = (Get-FileHash -Algorithm SHA256 -Path $kv[1]).Hash.ToLower(); $extra += "`"$($kv[0])`": `"$h`"" }
    }
    $extraJson = if ($extra.Count) { ', ' + ($extra -join ', ') } else { '' }
    $L += "  - { id: `"$id`", name: `"$($p.name)`", type: `"$($p.type)`", rev: `"$($p.rev)`", status: `"$($p.status)`", number: $($p.number)$extraJson }"
  }
  # ---- 全资产指纹（P9 起，2026-12-29）：除 63 件零件模型外，把 PLC/HMI/MCD/Unity/print-pipeline/信号表/治理表 也冻结进基线 ----
  $assetFiles = New-Object 'System.Collections.Generic.List[string]'
  $explicitAssets = @(
    'plc/print-head.gxw', 'plc/PLC_code.txt',
    'cad/nx-parts/0复合材料打印机械臂.prt',
    'nx-mcd/NxTrajectoryBehavior.cs',
    'nx-mcd/exports/manifest.json', 'nx-mcd/exports/mcd_objects.csv', 'nx-mcd/exports/mcd_objects.txt', 'nx-mcd/exports/mcd_properties.json', 'nx-mcd/exports/signals.csv', 'nx-mcd/exports/runtime_behavior_source.cs.txt',
    'unity/Assets/twinModel-roboticArm.unity',
    'signals/signal_map.csv', 'signals/README.md',
    'plm/assets.yml', 'plm/requirements.csv', 'plm/data_lineage.md',
    'tools/print-pipeline/run.ps1', 'tools/print-pipeline/run.bat', 'tools/print-pipeline/README.md',
    'tools/plm/plm.ps1', 'tools/plm/plm.bat', 'tools/plm/yamlkit.mjs', 'tools/plm/plm_index.mjs', 'tools/plm/plm_query.mjs'
  )
  foreach ($a in $explicitAssets) { if (Test-Path -LiteralPath $a) { $assetFiles.Add($a) } }
  if (Test-Path -LiteralPath 'hmi/HMI工程') {
    foreach ($f in @(Get-ChildItem -LiteralPath 'hmi/HMI工程' -File | Where-Object { $_.Extension -in '.hmi', '.exhmi' } | Sort-Object Name)) { $assetFiles.Add('hmi/HMI工程/' + $f.Name) }
  }
  foreach ($dir in @('unity/Assets/Script', 'tools/print-pipeline/ik', 'tools/print-pipeline/slice', 'tools/print-pipeline/ui')) {
    if (Test-Path -LiteralPath $dir) {
      foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -File | Where-Object { $_.Extension -in '.cs', '.py', '.html' -and $_.FullName -notmatch '__pycache__' } | Sort-Object FullName)) {
        $assetFiles.Add($f.FullName.Substring($Root.Length + 1).Replace('\', '/'))
      }
    }
  }
  $assetList = @($assetFiles | Sort-Object -Unique)
  $L += "assets_fingerprint:"
  $L += "  note: `"P9 起：全资产指纹（除零件模型 sha256 外，另冻结 PLC/HMI/MCD/Unity/print-pipeline/信号表/治理表/PLM 工具）`""
  $L += "  count: $($assetList.Count)"
  foreach ($a in $assetList) {
    $h = (Get-FileHash -Algorithm SHA256 -LiteralPath $a).Hash.ToLower()
    $L += "  - { path: `"$a`", sha256: `"$h`" }"
  }
  Set-Content -Path $file -Value ($L -join "`n") -Encoding utf8 -NoNewline
  & git add $file | Out-Null
  & git commit -q -m "release: 基线清单 BL-$slug（$NoteText）"
  if ($LASTEXITCODE -ne 0) { Die 'baseline commit 失败' }
  & git tag -a $TagName -m $NoteText
  if ($LASTEXITCODE -ne 0) { Die '打 tag 失败' }
  Ok "基线已生成：$file；commit=$(((& git rev-parse --short HEAD) | Out-String).Trim())；tag=$TagName（$NoteText）"
}

switch ($Cmd) {
  'status' {
    Say ("分支: " + (G status -sb | Select-Object -First 1))
    $chg = @(Get-ChildItem 'plm\changes' -Filter 'CHG-*.md' -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 3)
    Say ("变更记录最近 " + $chg.Count + " 条:")
    foreach ($c in $chg) { $h = (Get-Content $c.FullName -TotalCount 1 -Encoding utf8); Say ("  " + $c.Name + "  " + $h) }
  }
  'check' {
    & node tools\plm\yamlkit.mjs check; if ($LASTEXITCODE -ne 0) { Die 'yamlkit check 失败' }
    & node tools\plm\plm_index.mjs --check | Out-Null; if ($LASTEXITCODE -ne 0) { Die 'plm_index --check 失败' }
    Ok 'check 全部通过'
  }
  'bom' {
    $parts = LoadParts; $id = if ($A1) { $A1 } else { 'ASM-001' }
    if (-not $parts.ContainsKey($id)) { Die "没有这个 id：$id" }
    $p = $parts[$id]; Say ("$id  $($p.name)  [rev $($p.rev)]")
    ShowTree $parts $id 1 '  ' @($id)
  }
  'show' {
    if (-not $A1) { Die '用法: plm.ps1 show <id>' }
    $f = "plm\parts\$A1.yml"; if (-not (Test-Path $f)) { Die "没有 $f" }
    Get-Content $f -Encoding utf8 | ForEach-Object { Say $_ }
  }
  'baseline' {
    if (-not $Tag) { Die '用法: plm.ps1 baseline -Tag rel/v1.1 -Note "..."' }
    Invoke-Baseline $Tag $Note
  }
  'change' {
    switch ($A1) {
      'start' {
        if (-not $A2) { Die '用法: plm.ps1 change start <name>' }
        if ((CurBranch) -ne 'main') { Die "当前不在 main（在 $(CurBranch)）" }
        if (-not (TreeClean)) { Die '工作区不干净：先提交/还原（git status 看）' }
        if ($A2 -notmatch '^[A-Za-z0-9._-]+$') { Die '变更名只用字母数字 . _ -（中文写在摘要里）' }
        $br = "change/$($A2)"
        & git show-ref --verify --quiet "refs/heads/$br"
        if ($LASTEXITCODE -eq 0) { Die "分支已存在：$br" }
        & git switch -c $br | Out-Host
        WriteMeta $A2 $br
        Ok "已进入变更分支 $br。改模型 + 改 YAML 后用：plm.ps1 change status / change finish"
      }
      'status' {
        $br = CurBranch; if (-not $br.StartsWith('change/')) { Die '当前不在 change/* 分支上' }
        $committed = @(G diff --name-only 'main...HEAD')
        $wt = @(G status --porcelain | Where-Object { $_ })
        $set = @{}; foreach ($f in $committed) { $set[$f] = 'committed' }
        foreach ($l in $wt) { if ($l.Length -gt 3) { $fn = $l.Substring(3).Trim('"'); $set[$fn] = $l.Substring(0, 2).Trim() } }
        Say "变更分支 $br —— 改动文件 $($set.Count) 个："
        foreach ($k in ($set.Keys | Sort-Object)) { Say ("  [" + $set[$k] + "] " + $k) }
        $modelChanged = @($set.Keys | Where-Object { $_ -match '^(cad/(sw|nx)-parts|mbd)/' })
        if ($modelChanged.Count) {
          Say "`n模型变了 → 必须同批更新这些 YAML："
          $need = @{}
          foreach ($m in $modelChanged) {
            $hits = @(Get-ChildItem 'plm\parts' -Filter '*.yml' | Select-String -SimpleMatch -Pattern $m | ForEach-Object { $_.Filename })
            if ($hits.Count -eq 0) { Say ("  ! $m  （没有任何 YAML 引用它：新增件？→ 需要新建 YAML）") }
            foreach ($h in $hits) { $need[$h] = $true }
          }
          foreach ($h in ($need.Keys | Sort-Object)) { $id = $h -replace '\.yml$', ''; $done = $set.ContainsKey("plm/parts/$h"); Say ("  " + $(if ($done) { '[已改]' } else { '[待改]' }) + " $id") }
        }
        if ($set.Count -eq 0) { Say '（暂无改动）' }
      }
      'finish' {
        $br = CurBranch; if (-not $br.StartsWith('change/')) { Die '当前不在 change/* 分支上' }
        $meta = ReadMeta
        if (-not $Summary) { $Summary = Read-Host '改了什么（一行摘要）' }
        if (-not $Why) { $Why = Read-Host '为什么改（理由）' }
        if (-not $Impact) { $Impact = Read-Host '影响判断（装配/BOM/打印参数/MCD/Unity/文档… 哪些受影响）' }
        if (-not $Verified) { $Verified = Read-Host '验证（怎么确认的，可留空回车）' }
        if (-not $Summary -or -not $Why -or -not $Impact) { Die 'Summary / Why / Impact 必填' }
        Say '─ 校验 ─'
        & node tools\plm\yamlkit.mjs check; if ($LASTEXITCODE -ne 0) { Die 'yamlkit check 未通过，先修 YAML' }
        & node tools\plm\plm_index.mjs --check | Out-Null; if ($LASTEXITCODE -ne 0) { Die 'plm_index --check 未通过' }
        & git add -A
        $staged = @(G diff --cached --name-status main)
        if ($staged.Count -eq 0) { Die '相对 main 没有可提交的改动' }
        $chgId = NextChgId
        $rows = @(); $revChanges = @()
        foreach ($line in $staged) {
          $p = $line -split "`t"; $st = $p[0]; $path = $p[-1]
          $rows += ("| " + $st + " | " + $path + " |")
          if ($path -match '^plm/parts/(.+)\.yml$') {
            $id = $Matches[1]
            $oldRaw = (& git show "main:$path" 2>$null) -join "`n"
            $newRaw = Get-Content $path -Raw -Encoding utf8
            $or = if ($oldRaw -match '(?m)^rev:\s*"([^"]+)"') { $Matches[1] } else { '-' }
            $nr = if ($newRaw -match '(?m)^rev:\s*"([^"]+)"') { $Matches[1] } else { '-' }
            if ($or -ne $nr) { $revChanges += "$id $or → $nr" }
          }
        }
        $rec = @()
        $rec += "# $chgId · $Summary"
        $rec += ""
        $rec += "- 日期：$(Get-Date -Format 'yyyy-MM-dd HH:mm')"
        $rec += "- 分支：$br"
        $rec += "- 变更人：团队"
        $rec += ""
        $rec += "## 改了什么"
        $rec += ""
        $rec += $Summary
        $rec += ""
        $rec += "变更文件（相对 main，共 $($staged.Count) 个）："
        $rec += ""
        $rec += "| 状态 | 文件 |"
        $rec += "|---|---|"
        $rec += $rows
        $rec += ""
        $rec += "## 为什么改"
        $rec += ""
        $rec += $Why
        $rec += ""
        $rec += "## 影响判断"
        $rec += ""
        $rec += $Impact
        $rec += ""
        $rec += "## 验证"
        $rec += ""
        $rec += $(if ($Verified) { $Verified } else { '（未填）' })
        $rec += ""
        $rec += "## rev 变更"
        $rec += ""
        $rec += $(if ($revChanges.Count) { ($revChanges -join '；') } else { '（无 rev 变更）' })
        $chgFile = "plm/changes/$chgId.md"
        [System.IO.File]::WriteAllText((Join-Path $Root $chgFile), ($rec -join "`n") + "`n", $enc)
        & git add $chgFile | Out-Null
        & git commit -q -m "change: $Summary" -m "Why: $Why`nImpact: $Impact`nVerified: $Verified`nRecord: $chgFile"
        if ($LASTEXITCODE -ne 0) { Die 'commit 失败' }
        $cHash = ((& git rev-parse --short HEAD) | Out-String).Trim()
        Ok "已提交变更：$cHash（$chgId）"
        & git switch main | Out-Host
        & git merge --no-ff $br -m "merge $br : $Summary" | Out-Host
        if ($LASTEXITCODE -ne 0) { Die "合并有冲突：在 main 上解冲突后 git add . && git commit，然后 plm.ps1 baseline -Tag <tag> -Note <..>；分支 $br 留着" }
        & git branch -d $br | Out-Host
        if (Test-Path $MetaFile) { Remove-Item $MetaFile -Force }
        $mHash = ((& git rev-parse --short HEAD) | Out-String).Trim()
        Ok "已合并到 main：$mHash；分支 $br 已删除"
        if ($Tag) {
          $nt = if ($Note) { $Note } else { $Summary }
          Invoke-Baseline $Tag $nt
        }
        Say "下一步：git push；若有 tag：git push --tags。记录：$chgFile"
      }
      'abort' {
        $br = CurBranch; if (-not $br.StartsWith('change/')) { Die '当前不在 change/* 分支上' }
        $meta = ReadMeta
        if (-not $Reason) { $Reason = Read-Host '放弃原因' }
        if (-not $Reason) { Die '请写原因' }
        & git switch -f main | Out-Host
        if ($LASTEXITCODE -ne 0) { Die '切回 main 失败（可能有未跟踪文件冲突），手动处理后 git branch -D ' + $br }
        $chgId = NextChgId
        $nm = if ($meta) { $meta.name } else { $br }
        $file = "plm/changes/$chgId-aborted.md"
        $rec = @("# $chgId（已废弃）· $br", "", "- 日期：$(Get-Date -Format 'yyyy-MM-dd HH:mm')", "- 变更名：$nm", "- 状态：abandoned（未合并，无 tag）", "", "## 放弃原因", "", $Reason, "")
        [System.IO.File]::WriteAllText((Join-Path $Root $file), ($rec -join "`n"), $enc)
        & git add $file | Out-Null
        & git commit -q -m "change(aborted): $Reason"
        & git branch -D $br | Out-Host
        if (Test-Path $MetaFile) { Remove-Item $MetaFile -Force }
        Ok "已放弃 $br；废弃记录：$file（已提交到 main）"
      }
      default { Die '用法: plm.ps1 change start|status|finish|abort ...' }
    }
  }
  'menu' {
    while ($true) {
      Write-Host ''
      Write-Host '============================================================' -ForegroundColor Cyan
      Write-Host '  AMX-DT-PLM 控制台   (tools\plm\plm.bat 双击进入本菜单)'
      Write-Host ("  仓库: $Root    分支: " + (CurBranch))
      Write-Host '============================================================' -ForegroundColor Cyan
      Say '   [只读]'
      Say '     1  刷新索引并打开看板        (plm_index + kanban.html)'
      Say '     2  全仓体检                  (repo_health)'
      Say '     3  状态（分支/最近变更）      (status)'
      Say '     4  校验（yamlkit + index）   (check)'
      Say '     5  打印整机 BOM 树           (bom)'
      Say '     6  查看某个零件              (show <id>)'
      Say '   [变更]'
      Say '     7  开始变更   change start <name>'
      Say '     8  变更状态   change status'
      Say '     9  完成变更   change finish'
      Say '    10  放弃变更   change abort'
      Say '    11  打基线     baseline -Tag rel/vX.Y'
      Say '     0  退出'
      $c = (Read-Host '请输入编号后回车').Trim()
      if ($c -eq '0') { return }
      switch ($c) {
        '1' { & node tools\plm\plm_index.mjs; if ($LASTEXITCODE -eq 0) { $yn = Read-Host '现在打开看板吗？(Y/n)'; if ($yn -ne 'n' -and $yn -ne 'N') { Start-Process (Join-Path $Root 'plm\generated\kanban.html') } } }
        '2' { & node tools\dev\repo_health.mjs }
        '3' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath status }
        '4' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath check }
        '5' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath bom }
        '6' { $id = (Read-Host '零件号（例如 EXE-001）').Trim(); if ($id) { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath show $id } }
        '7' { $nm = (Read-Host '变更名（字母数字 . _ -，例如 fix-notes）').Trim(); if ($nm) { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath change start $nm } }
        '8' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath change status }
        '9' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath change finish }
        '10' { & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath change abort }
        '11' { $tg = (Read-Host 'tag（形如 rel/v1.5）').Trim(); if ($tg) { $nt = (Read-Host '说明（一行）').Trim(); if (-not $nt) { $nt = 'baseline' }; & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath baseline -Tag $tg -Note $nt } }
        default { Say '无效输入' }
      }
      $null = Read-Host '按回车返回菜单'
    }
  }
  default { Say '用法: plm.ps1 status|check|bom [id]|show <id>|change start|status|finish|abort|baseline -Tag rel/v1.x' }
}
