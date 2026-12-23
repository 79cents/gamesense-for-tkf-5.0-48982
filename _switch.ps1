<#
.SYNOPSIS
  在正式版和测试版之间切换游戏里装的插件。
.DESCRIPTION
  两个版本共用同一个 BepInEx GUID，所以不能同时存在 —— 本脚本先清空插件目录再放，
  避免 BepInEx 报「重复插件」后整个不加载。
.EXAMPLE
  .\_switch.ps1 beta     # 换测试版
  .\_switch.ps1 main     # 换回正式版
#>
param(
    [Parameter(Mandatory)][ValidateSet('main', 'beta')][string]$Target,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$game = 'D:\tkf\SPT-5.0.0-48982'

# 正式版和测试版装在不同子目录，在资源管理器里一眼能看出当前装的是哪个。
# 但两者共用同一个 BepInEx GUID，同时存在会被判「重复插件」导致整个不加载，
# 所以切换时必须把两个目录都清掉，只留目标那一个。
$map = @{
    main = @{ Root = 'D:\Gamesense';      Cfg = 'Gamesense';      Label = '正式版'; Dir = 'Gamesense' }
    beta = @{ Root = 'D:\gamesense-beta'; Cfg = 'Gamesense-beta'; Label = '测试版'; Dir = 'Gamesense-beta' }
}
$pick = $map[$Target]
$plug = Join-Path $game ("BepInEx\plugins\" + $pick.Dir)
$bin  = Join-Path $pick.Root '02_Source\_work\Gamesense\bin\Debug\net10.0'
$dll  = Join-Path $bin 'Gamesense.dll'
$pdb  = Join-Path $bin 'Gamesense.pdb'

if (-not (Test-Path $dll)) { throw "还没编译：$dll 不存在。先 cd 到工程目录跑 dotnet build。" }

if (Get-Process EscapeFromTarkov -ErrorAction SilentlyContinue) {
    if (-not $Force) { throw '游戏正在运行，dll 被占用。先退游戏，或加 -Force 强来（大概率失败）。' }
}

# 读版本号从源码取，不去加载 dll —— 同一个会话里 LoadFrom 两个同名程序集会直接抛
# "Assembly with same name is already loaded"，切一次就废了
$srcPlugin = Join-Path $pick.Root '02_Source\_work\Gamesense\Plugin.cs'
$hit = Select-String -Path $srcPlugin -Pattern 'public const string Version = "([^"]+)"'
if (-not $hit) { throw "从 $srcPlugin 里读不到 Version" }
$ver = $hit.Matches[0].Groups[1].Value

# GUID 相同 -> 两个目录都清，只留目标那一个，否则 BepInEx 会认成重复插件
foreach ($d in @('Gamesense', 'Gamesense-beta')) {
    $stale = Join-Path $game "BepInEx\plugins\$d"
    if (Test-Path $stale) { Remove-Item $stale -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $plug | Out-Null
Copy-Item $dll $plug
if (Test-Path $pdb) { Copy-Item $pdb $plug }

# 运行时资源：图标 / 物品清单 / 音效 / 地图底图 / 着色器 bundle。
# 上面把两个插件目录整个删掉了 —— 资源也在里面，不补回来地图就是空白、图标全丢。
# 资源与版本无关（两个版本用同一份），统一从 D:\Gamesense\_assets 取；
# 那份目录不入库，由 _mapbuild 生成，发布时由 _package.ps1 打进压缩包。
$assets = 'D:\Gamesense\_assets'
$assetNote = '缺少 _assets，资源没补（地图会空白）'
if (Test-Path $assets) {
    $copied = 0
    foreach ($n in 'images', 'sounds', 'maps', 'shaders') {
        $s = Join-Path $assets $n
        if (Test-Path $s) {
            Copy-Item $s -Destination $plug -Recurse -Force
            $copied += (Get-ChildItem $s -Recurse -File).Count
        }
    }
    $items = Join-Path $assets 'Items.json'
    if (Test-Path $items) { Copy-Item $items $plug -Force; $copied++ }
    $assetNote = "已补资源 $copied 个文件"
} else {
    Write-Warning "  $assets 不存在：装完地图会空白、感知图标缺失"
}
# JS 加载器依赖：与 dll 同目录才不会被 BepInEx 当成别的插件，缺了脚本页会加载失败
foreach ($n in 'Jint.dll', 'Acornima.dll') {
    $dep = Join-Path $bin $n
    if (Test-Path $dep) { Copy-Item $dep $plug -Force } else { Write-Warning "  缺少 JS 加载器依赖：$dep" }
}

# 归档：同版本号已有目录就不再建 —— 历史目录带叙事后缀（0.4.6-autosave），
# 光看 $ver 判断会另建一个 0.4.6 造成两份
$arcRoot = Join-Path $pick.Root '03_Build\Gamesense'
$found = Get-ChildItem $arcRoot -Directory -ErrorAction SilentlyContinue |
         Where-Object { $_.Name -eq $ver -or $_.Name -like "$ver-*" } |
         Select-Object -First 1
if ($found) {
    $arc = $found.FullName
} else {
    $arc = Join-Path $arcRoot $ver
    New-Item -ItemType Directory -Force -Path $arc | Out-Null
    Write-Output "  (已补归档 $arc)"
}

# 同名版本的归档始终同步成最新构建。
# 以前只在新建目录时复制，结果改完源码重编译、部署了，归档里躺的还是第一次的旧 dll ——
# 回退时拿到的东西和版本号对不上。版本号才是回退单位，同一版本号只留最后一个构建。
Copy-Item $dll $arc -Force
if (Test-Path $pdb) { Copy-Item $pdb $arc -Force }

$cfg = Join-Path $env:APPDATA "$($pick.Cfg)\cfg"
$dst = Join-Path $plug 'Gamesense.dll'
$hash = (Get-FileHash $dst).Hash

Write-Output ""
Write-Output "  [$($pick.Label)] v$ver 已上线"
Write-Output ("    dll   " + (Get-Item $dst).Length + " B   " + $hash.Substring(0, 16))
Write-Output ("    资源  " + $assetNote)
Write-Output "    cfg   $cfg"
Write-Output "    归档  $arc"
Write-Output ""

$log = Join-Path $pick.Root '_install.log'
((Get-Date -Format 'HH:mm:ss') + "  v" + $ver + " 切换部署  " + (Get-Item $dst).Length + " B  哈希=" + $hash.Substring(0,16)) |
    Add-Content $log -Encoding UTF8