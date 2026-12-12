<#
.SYNOPSIS
  在正式版和测试版之间同步源码。
.DESCRIPTION
  两个目录是独立工作副本，没有共享历史 —— 所以同步必然是单向覆盖。
  默认只列差异，加 -Apply 才真复制。
  复制完自动重打版本标识并核对四处 —— 免得把对方的版本号 / cfg 根带过去。
  真要「只搬验收通过的功能」，用 -Only 指定文件，别整目录覆盖。
.EXAMPLE
  .\_sync.ps1 diff                                    # 看两边差在哪，顺带核对身份标识
  .\_sync.ps1 b2m -Version 0.4.7 -Apply               # 测试版整体验收通过，升正式版
  .\_sync.ps1 b2m -Only '02_Source\_work\Gamesense\UI\App\GsCfgFolder.cs' -Apply
                                                        # 只把某个验收通过的功能搬过去
  .\_sync.ps1 m2b -Apply                              # 把正式版的修复带回测试版
#>
param(
    [Parameter(Mandatory)][ValidateSet('diff', 'm2b', 'b2m')][string]$Mode,
    [string]$Version,
    [string[]]$Only,
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'

$main = 'D:\Gamesense'
$beta = 'D:\gamesense-beta'
$skipDir = @('bin', 'obj', '.git', '_backup', '01_References', 'Library', 'Temp', 'Logs', 'UserSettings', 'Builds', '_logs')
$skipFile = @('*.user', '*.cache', '_install.log', '_sync.log')
$enc = New-Object System.Text.UTF8Encoding($false)

# 身份文件：里面有版本号 / 显示名 / cfg 根，复制完必须重打，否则两边的身份会互相污染
$idFiles = @(
    '02_Source\_work\Gamesense\Plugin.cs'
    '02_Source\_work\Gamesense\Gamesense.csproj'
)

function Get-Identity([string]$root) {
    $pp = Join-Path $root '02_Source\_work\Gamesense\Plugin.cs'
    $pj = Join-Path $root '02_Source\_work\Gamesense\Gamesense.csproj'
    $r = [ordered]@{ Ver = '?'; Disp = '?'; Cfg = '?'; Proj = '?' }
    if (Test-Path -LiteralPath $pp) {
        $c = [IO.File]::ReadAllText($pp)
        if ($c -match 'public const string Version = "([^"]*)"') { $r.Ver = $Matches[1] }
        if ($c -match '\[BepInPlugin\(Guid, "([^"]*)"') { $r.Disp = $Matches[1] }
        if ($c -match 'Path\.Combine\(appData, "([^"]*)"\)') { $r.Cfg = $Matches[1] }
    }
    if (Test-Path -LiteralPath $pj) {
        $p = [IO.File]::ReadAllText($pj)
        if ($p -match '<Version>([^<]*)</Version>') { $r.Proj = $Matches[1] }
    }
    return $r
}

function Get-Manifest([string]$root) {
    $table = @{}
    Get-ChildItem $root -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        $rel = $_.FullName.Substring($root.Length + 1)
        $parts = $rel.Split('\')
        if ($parts | Where-Object { $skipDir -contains $_ }) { return }
        $name = $_.Name
        if ($skipFile | Where-Object { $n = $name; $skipFile | Where-Object { $n -like $_ } }) { return }
        $table[$rel] = $_.Length
    }
    return $table
}

if ($Mode -eq 'diff') {
    $a = Get-Manifest $main
    $b = Get-Manifest $beta
    Write-Output ""
    Write-Output "  正式版 $($a.Count) 个文件   测试版 $($b.Count) 个文件"
    Write-Output ""

    # 身份核对：两边必须各是各的，任何一个跑偏都会导致 cfg 读错目录或版本号混掉
    $ia = Get-Identity $main
    $ib = Get-Identity $beta
    Write-Output "  身份标识"
    Write-Output ("    正式版  v{0,-12} 显示名 {1,-18} cfg 根 {2,-15} csproj {3}" -f $ia.Ver, $ia.Disp, $ia.Cfg, $ia.Proj)
    Write-Output ("    测试版  v{0,-12} 显示名 {1,-18} cfg 根 {2,-15} csproj {3}" -f $ib.Ver, $ib.Disp, $ib.Cfg, $ib.Proj)
    $warn = @()
    if ($ia.Ver -eq $ib.Ver) { $warn += '两边版本号相同，可能有一边没重打' }
    if ($ia.Cfg -eq $ib.Cfg) { $warn += '两边 cfg 根相同，配置会串' }
    if ($ia.Disp -eq $ib.Disp) { $warn += '两边显示名相同，日志里分不清' }
    if ($warn.Count -gt 0) { $warn | ForEach-Object { Write-Output ("    !! " + $_) } }
    else { Write-Output "    两边身份隔离正常" }
    Write-Output ""

    $onlyA = $a.Keys | Where-Object { -not $b.ContainsKey($_) } | Sort-Object
    $onlyB = $b.Keys | Where-Object { -not $a.ContainsKey($_) } | Sort-Object
    $diff = $a.Keys | Where-Object { $b.ContainsKey($_) -and $b[$_] -ne $a[$_] } | Sort-Object
    Write-Output "  只在正式版 ($($onlyA.Count)):"
    $onlyA | Select-Object -First 15 | ForEach-Object { "    " + $_ }
    if ($onlyA.Count -gt 15) { Write-Output ("    …还有 " + ($onlyA.Count - 15) + " 个") }
    Write-Output ""
    Write-Output "  只在测试版 ($($onlyB.Count)):"
    $onlyB | Select-Object -First 15 | ForEach-Object { "    " + $_ }
    if ($onlyB.Count -gt 15) { Write-Output ("    …还有 " + ($onlyB.Count - 15) + " 个") }
    Write-Output ""
    Write-Output "  两边都有但大小不同 ($($diff.Count)):"
    $diff | Select-Object -First 25 | ForEach-Object { "    " + $_ }
    if ($diff.Count -gt 25) { Write-Output ("    …还有 " + ($diff.Count - 25) + " 个") }
    Write-Output ""
    exit 0
}

$src = if ($Mode -eq 'm2b') { $main } else { $beta }
$dst = if ($Mode -eq 'm2b') { $beta } else { $main }
$toBeta = ($Mode -eq 'm2b')
$targetName = if ($toBeta) { 'beta' } else { 'main' }

if (-not $Apply) {
    Write-Output ""
    Write-Output "  这是预演。加 -Apply 才会真的覆盖。"
    Write-Output "  方向：$src  ->  $dst"
    if ($Only) { Write-Output ("  范围：只搬 " + $Only.Count + " 个指定文件") }
    else { Write-Output "  范围：整目录覆盖（beta 里没验收完的功能也会一起过去）" }
    Write-Output ""
    exit 0
}

# 复制前把目标目录的身份文件留底 —— 万一重打身份失败，这两份能还原，不至于把 dll 的来源搞混
$idBackup = @{}
foreach ($rel in $idFiles) {
    $f = Join-Path $dst $rel
    if (Test-Path -LiteralPath $f) { $idBackup[$rel] = [IO.File]::ReadAllText($f) }
}

if ($Only) {
    # 白名单模式：逐个文件复制，目标目录里其余东西一个不碰
    $copied = 0
    foreach ($rel in $Only) {
        $s = Join-Path $src $rel
        $d = Join-Path $dst $rel
        if (-not (Test-Path -LiteralPath $s)) { throw "源目录里没有：$rel" }
        $parent = Split-Path -LiteralPath $d -Parent
        if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        Copy-Item -LiteralPath $s -Destination $d -Force
        Write-Output ("    " + $rel)
        $copied++
    }
    Write-Output "  已同步 $copied 个指定文件：$src -> $dst"
}
else {
    # robocopy /MIR 会删目标独有文件，这里要的是「覆盖」不是「镜像」，所以用 /E
    $roboArgs = @($src, $dst, '/E', '/XD') + $skipDir + @('/XF') + $skipFile + @('/NFL', '/NDL', '/NP', '/R:2', '/W:1')
    robocopy @roboArgs *> $null
    if ($LASTEXITCODE -ge 8) { throw "robocopy 失败，退出码 $LASTEXITCODE" }
    Write-Output "  已同步整目录：$src -> $dst"
}

# 重打身份。失败就把目标目录的身份文件还原，别留个半身份的东西给人编译
if ($toBeta -and -not $Version) { $Version = '1.0.1-beta' }
try {
    if ($Version) {
        & (Join-Path $PSScriptRoot '_stamp.ps1') -Target $targetName -Version $Version
    } else {
        & (Join-Path $PSScriptRoot '_stamp.ps1') -Target $targetName
    }
}
catch {
    foreach ($rel in $idBackup.Keys) {
        [IO.File]::WriteAllText((Join-Path $dst $rel), $idBackup[$rel], $enc)
    }
    Write-Output "  !! 打身份失败，目标目录的 Plugin.cs / csproj 已还原"
    throw
}

$after = Get-Identity $dst
Write-Output ("  $dst 现在是  v" + $after.Ver + "  显示名 " + $after.Disp + "  cfg 根 " + $after.Cfg)
