<#
.SYNOPSIS
  给某个目录的源码打上版本标识。
.DESCRIPTION
  只改三处：Plugin.Version、csproj 的 <Version>、BepInEx 显示名和 cfg 根目录。
  同步脚本会自动调它，一般不用手动跑。
.EXAMPLE
  .\_stamp.ps1 -Target beta -Version 1.0.2-beta
#>
param(
    [Parameter(Mandatory)][ValidateSet('main', 'beta')][string]$Target,
    [string]$Version
)

$ErrorActionPreference = 'Stop'

if ($Target -eq 'beta') {
    $root = 'D:\gamesense-beta'
    if (-not $Version) { $Version = '1.0.1-beta' }
    $disp = 'Gamesense (Beta)'
    $cfgName = 'Gamesense-beta'
} else {
    $root = 'D:\Gamesense'
    if (-not $Version) { $Version = '0.4.6' }
    $disp = 'Gamesense'
    $cfgName = 'Gamesense'
}

# 语义化版本不接受 1.0.1beta 这种无连字符后缀
if ($Version -match '^\d+\.\d+\.\d+[A-Za-z]') {
    $Version = $Version -replace '^(\d+\.\d+\.\d+)', '$1-'
    Write-Output "  版本号已规范化：$Version"
}

$plugin = Join-Path $root '02_Source\_work\Gamesense\Plugin.cs'
$proj = Join-Path $root '02_Source\_work\Gamesense\Gamesense.csproj'
$enc = New-Object System.Text.UTF8Encoding($false)

$t = [IO.File]::ReadAllText($plugin)
$t = $t -replace 'public const string Version = "[^"]*";', "public const string Version = `"$Version`";"
$t = $t -replace '\[BepInPlugin\(Guid, "[^"]*", Version\)\]', "[BepInPlugin(Guid, `"$disp`", Version)]"
$t = $t -replace 'Path\.Combine\(appData, "[^"]*"\)', "Path.Combine(appData, `"$cfgName`")"
[IO.File]::WriteAllText($plugin, $t, $enc)

$p = [IO.File]::ReadAllText($proj)
$p = $p -replace '<Version>[^<]*</Version>', "<Version>$Version</Version>"
[IO.File]::WriteAllText($proj, $p, $enc)

Write-Output "  [$Target] v$Version   显示名 $disp   cfg 根 $cfgName"