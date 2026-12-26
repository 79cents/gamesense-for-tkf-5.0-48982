<#
.SYNOPSIS
  从 05_Release 打正式版发布包。
.DESCRIPTION
  做三件事，产出一个「解压即用」的 zip：
    1. 说明书写进包根（里面的 vX.Y.Z 会换成当前版本，升级不用手改）
    2. 客户端 dll + 运行时资源（图标 / 物品清单 / 音效 / 地图底图）放进
       BepInEx\plugins\Gamesense\
    3. 服务端 dll 放进 SPT_Runtime\user\mods\Gamesense\

  运行时资源在 _assets\（不入库，约 195 MB）：图标 60 个、物品清单、音效 2 个、
  地图底图 70 个（含各楼层 .raw、layers.txt、questpoints.txt）。规则 22/23 要求打进来，
  别让玩家自己找 maps 目录放。

  版本号从 Plugin.cs 读。不打包 pdb —— 调试符号里有源码路径和行号，发给玩家没意义。
.EXAMPLE
  .\05_Release\_package.ps1
  .\05_Release\_package.ps1 -OutDir 'D:\别的目录'
#>
param(
    [string]$OutDir = 'D:\打包\gs正式版',
    [string]$Version,
    [string]$AssetDir = 'D:\Gamesense\_assets',
    [string]$ServerDll = 'D:\Gamesense\02_Source\_work\Gamesense.Server\bin\Release\net10.0\Gamesense.Server.dll'
)

$ErrorActionPreference = 'Stop'

$root = 'D:\Gamesense'
$src = Join-Path $root '02_Source\_work\Gamesense'
$rel = Join-Path $root '05_Release'

if (-not $Version) {
    $hit = Select-String -Path (Join-Path $src 'Plugin.cs') -Pattern 'public const string Version = "([^"]+)"'
    if (-not $hit) { throw '读不到 Plugin.Version' }
    $Version = $hit.Matches[0].Groups[1].Value
}

$dll = Join-Path $src 'bin\Debug\net10.0\Gamesense.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "还没编译客户端：$dll" }
if (-not (Test-Path -LiteralPath $ServerDll)) { throw "还没编译服务端：$ServerDll（dotnet build -c Release）" }
foreach ($n in 'images', 'sounds', 'maps', 'shaders', 'Items.json') {
    if (-not (Test-Path -LiteralPath (Join-Path $AssetDir $n))) { throw "缺运行时资源：$(Join-Path $AssetDir $n)" }
}
$binDir = Split-Path -Parent $dll
foreach ($n in 'Jint.dll', 'Acornima.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $binDir $n))) { throw "缺 JS 加载器依赖：$(Join-Path $binDir $n)" }
}

$stage = Join-Path $env:TEMP ('gs_pack_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$pkg = Join-Path $stage "Gamesense-v$Version-正式版"
$drag = Join-Path $pkg '2-把里面的东西拖进游戏文件夹'
$plug = Join-Path $drag 'BepInEx\plugins\Gamesense'
$mods = Join-Path $drag 'SPT_Runtime\user\mods\Gamesense'
New-Item -ItemType Directory -Path $plug -Force | Out-Null
New-Item -ItemType Directory -Path $mods -Force | Out-Null

# ---------- 说明书 ----------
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

# ---------- 客户端 + 运行时依赖 + 资源 ----------
Copy-Item -LiteralPath $dll -Destination $plug
foreach ($n in 'Jint.dll', 'Acornima.dll') {
    Copy-Item -LiteralPath (Join-Path $binDir $n) -Destination $plug -Force
}
foreach ($n in 'images', 'sounds', 'maps', 'shaders') {
    Copy-Item -LiteralPath (Join-Path $AssetDir $n) -Destination $plug -Recurse -Force
}
Copy-Item -LiteralPath (Join-Path $AssetDir 'Items.json') -Destination $plug -Force

# ---------- 服务端 ----------
Copy-Item -LiteralPath $ServerDll -Destination $mods

# ---------- 压缩 ----------
if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }
$zip = Join-Path $OutDir "Gamesense-v$Version-正式版.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($pkg, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)

$files = Get-ChildItem $drag -Recurse -File
$size = [Math]::Round((Get-Item $zip).Length / 1MB, 1)
Remove-Item $stage -Recurse -Force

Write-Output ""
Write-Output "  打包完成"
Write-Output ("    版本    v" + $Version)
Write-Output ("    客户端  " + (Get-Item $dll).Length + " B   " + (Get-FileHash $dll -Algorithm SHA256).Hash.Substring(0, 16))
Write-Output ("    服务端  " + (Get-Item $ServerDll).Length + " B   " + (Get-FileHash $ServerDll -Algorithm SHA256).Hash.Substring(0, 16))
Write-Output ("    资源    " + $files.Count + " 个文件 / " + [Math]::Round((($files | Measure-Object Length -Sum).Sum / 1MB), 1) + " MB（含 dll）")
Write-Output ("    产物    " + $zip + "   " + $size + " MB")
Write-Output ""