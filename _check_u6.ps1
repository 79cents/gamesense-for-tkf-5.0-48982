# _check_u6.ps1 —— 不开 Unity 也能验证 06_Preview_Unity 的 C# 编译
#
# 为什么需要：Unity Hub 的 Safe Mode 提示只在你打开工程时才出现，那时已经晚了——
# 之前的日志（Editor.log）在编译失败那次往往是 0 字节，查不到原因。
# 这里直接借 Unity 自己生成的 Assembly-CSharp.rsp（源文件清单 + 全部 -r 引用 + -langversion），
# 用 Unity 自带的 Roslyn 在工程根跑一遍，等价于 Unity 的脚本编译。
#
# 用法：  & 'D:\Gamesense\_check_u6.ps1'
# 判据：  末行 "ERROR 0" 即通过
#
# 注意：
#  1. 必须先让 Unity 至少成功编译过一次，Library\Bee 下才会有 rsp；没有就提示。
#  2. Unity 升级或删 Library 后 rsp 会变，脚本每次自动挑最新的那份。
#  3. 只检查 Assets 下的 Assembly-CSharp，不含 Editor 程序集。

$ErrorActionPreference = 'Stop'

$proj = 'D:\Gamesense\06_Preview_Unity'
$unityRoot = 'D:\u\6000.5.7f1'

if (-not (Test-Path $proj)) { Write-Output "ERROR: 工程不存在 $proj"; exit 2 }

$rsp = Get-ChildItem "$proj\Library\Bee\artifacts" -Recurse -Filter 'Assembly-CSharp.rsp' -ErrorAction SilentlyContinue |
       Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $rsp) {
    Write-Output "ERROR: 找不到 Assembly-CSharp.rsp —— 先让 Unity 打开工程并成功编译一次"
    exit 2
}

$mono = "$unityRoot\Editor\Data\MonoBleedingEdge\bin\mono.exe"
$csc  = "$unityRoot\Editor\Data\MonoBleedingEdge\lib\mono\msbuild\Current\bin\Roslyn\csc.exe"
foreach ($p in @($mono, $csc)) {
    if (-not (Test-Path $p)) { Write-Output "ERROR: 缺 $p"; exit 2 }
}

$work = Join-Path $env:TEMP 'gs_u6chk'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$tmp = Join-Path $work 'check.rsp'
$out = Join-Path $work 'Assembly-CSharp.dll'
$ref = Join-Path $work 'Assembly-CSharp.ref.dll'
$log = Join-Path $work 'out.txt'

# -out / -refout 改到临时目录，别覆盖 Unity 自己正在管的产物
$txt = [IO.File]::ReadAllText($rsp.FullName)
$txt = [regex]::Replace($txt, '-out:"[^"]*"',    '-out:"' + $out + '"')
$txt = [regex]::Replace($txt, '-refout:"[^"]*"', '-refout:"' + $ref + '"')

# rsp 是 Unity 最后一次编译时的源文件快照，新加的 .cs 不在里面，
# 会报成「The name 'Xxx' does not exist in the current context」的假错误
# （加 GsSplash.cs 时就踩过：代码本身是对的，只是快照里没登记）。
# 这里把 Assets 下 rsp 里还没登记的 .cs 补进临时清单。
# 跳过路径里带 \Editor\ 的脚本，它们属于 Assembly-CSharp-Editor，不该混进这份。
$missing = New-Object System.Collections.Generic.List[string]
$txtNorm = $txt.Replace('\', '/').ToLowerInvariant()
Get-ChildItem (Join-Path $proj 'Assets') -Recurse -Filter '*.cs' -ErrorAction SilentlyContinue | ForEach-Object {
    $rel = $_.FullName.Substring($proj.Length + 1)
    if ($rel -match '\\Editor\\') { return }
    # rsp 里的路径分隔符在不同 Unity 版本下可能是 / 也可能是 \，
    # 统一成 / 再比，否则会把已经登记过的文件当缺失重复追加（报 CS2002）
    $relNorm = $rel.Replace('\', '/').ToLowerInvariant()
    if ($txtNorm.IndexOf($relNorm) -lt 0) { $missing.Add($rel) }
}
if ($missing.Count -gt 0) {
    $txt = $txt.TrimEnd() + "`r`n" + (($missing | ForEach-Object { '"' + $_ + '"' }) -join "`r`n") + "`r`n"
}

[IO.File]::WriteAllText($tmp, $txt, (New-Object System.Text.UTF8Encoding($false)))

# rsp 里的源文件路径是相对工程根的，CWD 必须切过去
Push-Location $proj
try { & $mono $csc "@$tmp" *> $log } finally { Pop-Location }

$code = $LASTEXITCODE
$t = [IO.File]::ReadAllText($log)
$errs = @([regex]::Matches($t, '[^\r\n]*error CS\d+[^\r\n]*') | ForEach-Object { $_.Value.Trim() } | Sort-Object -Unique)
$warns = @([regex]::Matches($t, '[^\r\n]*warning CS\d+[^\r\n]*') | ForEach-Object { $_.Value.Trim() } | Sort-Object -Unique)
# CS8032 是 Roslyn 版本与 Unity 自带的 analyzer 不匹配，Unity 本体编译不会出，滤掉
$warns = @($warns | Where-Object { $_ -notmatch 'CS8032' })

Write-Output ("rsp   " + $rsp.FullName)
if ($missing.Count -gt 0) { Write-Output ("补齐 " + $missing.Count + " 个 rsp 未登记的源文件：" + ($missing -join ', ')) }
Write-Output ("退出码 " + $code + "   error " + $errs.Count + " 条   warning " + $warns.Count + " 条")
foreach ($e in $errs) { Write-Output ("  ERR " + $e) }
foreach ($w in $warns) { Write-Output ("  WRN " + $w) }
if (Test-Path $out) { Write-Output ("产物 " + (Get-Item $out).Length + " B") }

Write-Output ("ERROR " + $errs.Count)
if ($errs.Count -gt 0) { exit 1 }
