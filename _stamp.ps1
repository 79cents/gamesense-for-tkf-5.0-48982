<#
.SYNOPSIS
  给某个目录的源码打上版本标识，并核对是否真的打上了。
.DESCRIPTION
  只改四处：Plugin.Version、BepInEx 显示名、cfg 根目录、csproj 的 <Version>。
  改完会读回来逐个核对 —— 正则没匹配上时 Replace 是静默失败的，不核对就会把身份留成对方的值。
  任何一处不对就还原原文件并报错。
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

if (-not (Test-Path -LiteralPath $plugin)) { throw "找不到 $plugin" }
if (-not (Test-Path -LiteralPath $proj)) { throw "找不到 $proj" }

# 改之前留底
$bakPlugin = [IO.File]::ReadAllText($plugin)
$bakProj = [IO.File]::ReadAllText($proj)

try {
    $t = $bakPlugin
    $t = $t -replace 'public const string Version = "[^"]*";', "public const string Version = `"$Version`";"
    $t = $t -replace '\[BepInPlugin\(Guid, "[^"]*", Version\)\]', "[BepInPlugin(Guid, `"$disp`", Version)]"
    $t = $t -replace 'Path\.Combine\(appData, "[^"]*"\)', "Path.Combine(appData, `"$cfgName`")"
    [IO.File]::WriteAllText($plugin, $t, $enc)

    $p = $bakProj -replace '<Version>[^<]*</Version>', "<Version>$Version</Version>"
    [IO.File]::WriteAllText($proj, $p, $enc)

    # 读回来核对四处
    $chkPlugin = [IO.File]::ReadAllText($plugin)
    $chkProj = [IO.File]::ReadAllText($proj)
    $bad = @()
    if ($chkPlugin -notmatch ('public const string Version = "' + [regex]::Escape($Version) + '";')) { $bad += 'Plugin.Version' }
    if ($chkPlugin -notmatch ('\[BepInPlugin\(Guid, "' + [regex]::Escape($disp) + '", Version\)\]')) { $bad += 'BepInPlugin 显示名' }
    if ($chkPlugin -notmatch ('Path\.Combine\(appData, "' + [regex]::Escape($cfgName) + '"\)')) { $bad += 'cfg 根目录' }
    if ($chkProj -notmatch ('<Version>' + [regex]::Escape($Version) + '</Version>')) { $bad += 'csproj 版本' }
    if ($bad.Count -gt 0) { throw ('这四处没改对：' + ($bad -join '、')) }

    Write-Output "  [$Target] v$Version  显示名 $disp  cfg 根 $cfgName  —— 四处已核对"
}
catch {
    [IO.File]::WriteAllText($plugin, $bakPlugin, $enc)
    [IO.File]::WriteAllText($proj, $bakProj, $enc)
    throw ("打版本标识失败（原文件已还原）：" + $_.Exception.Message)
}
