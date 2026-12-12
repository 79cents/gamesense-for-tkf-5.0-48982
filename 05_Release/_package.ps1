<#
.SYNOPSIS
  从 05_Release 打正式版发布包。
.DESCRIPTION
  只做一件事：把 05_Release 里的三份说明书 + 当前编译出的 dll，
  按玩家那边该看到的结构压成一个 zip，丢到打包目录。

  版本号从 Plugin.cs 读，说明书里的 vX.Y.Z 会被自动换成当前版本，
  所以升级版本不用手改说明书。

  不打包 pdb —— 调试符号里有源码路径和行号，发给玩家没意义。
.EXAMPLE
  .\05_Release\_package.ps1
  .\05_Release\_package.ps1 -OutDir 'D:\别的目录'
#>
param(
    [string]$OutDir = 'D:\打包\gs正式版',
    [string]$Version
)

$ErrorActionPreference = 'Stop'

$root = 'D:\Gamesense'
$src  = Join-Path $root '02_Source\_work\Gamesense'
$rel  = Join-Path $root '05_Release'

if (-not $Version) {
    $hit = Select-String -Path (Join-Path $src 'Plugin.cs') -Pattern 'public const string Version = "([^"]+)"'
    if (-not $hit) { throw '读不到 Plugin.Version' }
    $Version = $hit.Matches[0].Groups[1].Value
}

$dll = Join-Path $src 'bin\Debug\net10.0\Gamesense.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "还没编译：$dll" }

$stage = Join-Path $env:TEMP ('gs_pack_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$pkg   = Join-Path $stage "Gamesense-v$Version-正式版"
$plug  = Join-Path $pkg '2-把里面的东西拖进游戏文件夹\BepInEx\plugins\Gamesense'
New-Item -ItemType Directory -Path $plug -Force | Out-Null

$bom = New-Object System.Text.UTF8Encoding($true)
$docs = @('1-先看这个 安装说明.txt', '3-装完怎么用.txt', '4-出问题看这里.txt')
foreach ($n in $docs) {
    $p = Join-Path $rel $n
    if (-not (Test-Path -LiteralPath $p)) { throw "缺说明书：$p" }
    $t = [IO.File]::ReadAllText($p)
    # 说明书里写死的版本号换成当前版本；不动 %APPDATA% 之类的内容
    $t = $t -replace 'v\d+\.\d+\.\d+(-[A-Za-z0-9.]+)?', "v$Version"
    [IO.File]::WriteAllText((Join-Path $pkg $n), $t, $bom)
}

Copy-Item -LiteralPath $dll -Destination $plug

if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }
$zip = Join-Path $OutDir "Gamesense-v$Version-正式版.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path $pkg -DestinationPath $zip -CompressionLevel Optimal

$size = [Math]::Round((Get-Item $zip).Length / 1024, 1)
Remove-Item $stage -Recurse -Force

Write-Output ""
Write-Output "  打包完成"
Write-Output ("    版本  v" + $Version)
Write-Output ("    dll   " + (Get-Item $dll).Length + " B   " + (Get-FileHash $dll -Algorithm SHA256).Hash.Substring(0, 16))
Write-Output ("    产物  " + $zip + "   " + $size + " KB")
Write-Output ""
