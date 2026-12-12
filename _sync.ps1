<#
.SYNOPSIS
  在正式版和测试版之间同步源码。
.DESCRIPTION
  两个目录是独立工作副本，没有共享历史 —— 所以同步必然是单向覆盖。
  默认只列差异，加 -Apply 才真复制；复制完自动重打版本标识，免得把对方的版本号带过去。
.EXAMPLE
  .\_sync.ps1 diff                # 看两边差在哪
  .\_sync.ps1 b2m -Version 0.4.7 -Apply   # 测试版验收通过，升正式版
  .\_sync.ps1 m2b -Apply          # 把正式版的修复带回测试版
#>
param(
    [Parameter(Mandatory)][ValidateSet('diff', 'm2b', 'b2m')][string]$Mode,
    [string]$Version,
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'

$main = 'D:\Gamesense'
$beta = 'D:\gamesense-beta'
$skipDir = @('bin', 'obj', '.git', '_backup', '01_References', 'Library', 'Temp', 'Logs', 'UserSettings', 'Builds', '_logs')
$skipFile = @('*.user', '*.cache', '_install.log')

# 这四个文件里有版本标识，同步完必须重打，否则两边的版本号会互相污染
$stampFiles = @('02_Source\_work\Gamesense\Plugin.cs', '02_Source\_work\Gamesense\Gamesense.csproj')

function Get-Manifest([string]$root) {
    $table = @{}
    Get-ChildItem $root -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        $rel = $_.FullName.Substring($root.Length + 1)
        $parts = $rel.Split('\')
        if ($parts | Where-Object { $skipDir -contains $_ }) { return }
        $name = $_.Name
        if ($skipFile | Where-Object { $name -like $_ }) { return }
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

if (-not $Apply) {
    Write-Output ""
    Write-Output "  这是预演。加 -Apply 才会真的覆盖。"
    Write-Output "  方向：$src  ->  $dst"
    Write-Output ""
    Write-Output "  注意：目标目录里独有的文件不会被删除，源目录缺的也不会补。"
    exit 0
}

# robocopy /MIR 会删目标独有文件，这里要的是「覆盖」不是「镜像」，所以用 /E
$roboArgs = @($src, $dst, '/E', '/XD') + $skipDir + @('/XF') + $skipFile + @('/NFL', '/NDL', '/NP', '/R:2', '/W:1')
robocopy @roboArgs *> $null
if ($LASTEXITCODE -ge 8) { throw "robocopy 失败，退出码 $LASTEXITCODE" }

Write-Output "  已同步：$src  ->  $dst"

# 重打版本标识
if ($toBeta -and -not $Version) { $Version = '1.0.1-beta' }
if ($Version) {
    & (Join-Path $PSScriptRoot '_stamp.ps1') -Target $(if ($toBeta) { 'beta' } else { 'main' }) -Version $Version
} else {
    & (Join-Path $PSScriptRoot '_stamp.ps1') -Target $(if ($toBeta) { 'beta' } else { 'main' })
}