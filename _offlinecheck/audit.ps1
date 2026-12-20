# audit.ps1 — Gamesense UI 静态自检
# 目的：在 Play 之前把「点了空白」「运行时空引用」这类问题抓出来，
# 而不是等用户截图。编译只保证语法，保证不了运行时结构。
$ErrorActionPreference = 'Stop'
$root  = 'D:\Gamesense\06_Preview_Unity\Assets\Gamesense'
$json  = Join-Path $root 'Resources\ui_schema.json'
$bad   = 0

function Section($t) { Write-Output ""; Write-Output "=== $t ===" }

# ---------------------------------------------------------------- 1. tab ↔ page 一致性
Section '1. 侧栏 tab 与 schema 页是否一一对应'
$j = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
$pageIds = @($j.pages | ForEach-Object { $_.id })
$tabIds  = @($j.tabs | ForEach-Object { $_.page })
Write-Output ("   tabs : {0}" -f ($tabIds -join ', '))
Write-Output ("   pages: {0}" -f ($pageIds -join ', '))
# 这些页是硬编码在 C# 里单独建的，不在 schema 中
$codeOnly = @('configs', 'scripts')
foreach ($t in $tabIds) {
    if ($pageIds -notcontains $t -and $codeOnly -notcontains $t) {
        Write-Output "   [ERROR] tab '$t' 没有对应页，也没有 C# 兜底实现 -> 点开必然空白"
        $bad++
    }
}
foreach ($t in ($tabIds | Where-Object { $codeOnly -contains $_ })) {
    $winCandidates = @(
        (Join-Path $root 'App\GsWindow.cs'),
        'D:\Gamesense\02_Source\_work\Gamesense\UI\App\GsWindow.cs'
    )
    $impl = $false
    foreach ($wc in $winCandidates) {
        if ((Test-Path -LiteralPath $wc) -and
            (Select-String -LiteralPath $wc -Pattern ('id\s*[!=]=\s*"' + $t + '"') -Quiet)) {
            $impl = $true
            break
        }
    }
    if (-not $impl) {
        Write-Output "   [ERROR] '$t' 被列为 codeOnly，但 GsWindow 里没有对应分支 -> 空白"
        $bad++
    } else {
        Write-Output "   [ OK ] '$t' 由 C# 单独实现，已接入 SwitchPage"
    }
}

# ---------------------------------------------------------------- 2. obsolete / 已废 API
Section '2. Unity 6.5 已废 API'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $hits = Select-String -LiteralPath $_.FullName -Pattern 'GetInstanceID\(\)'
    foreach ($h in $hits) {
        Write-Output ("   [ERROR] {0}:{1} 用了 GetInstanceID()，必须换 GsUI.NextUid()" -f $_.Name, $h.LineNumber)
        $bad++
    }
}

# ---------------------------------------------------------------- 3. AddComponent 后立即访问属性的自引用陷阱
Section '3. AddComponent<T> 的 OnEnable 自引用风险'
# TMP_InputField / ScrollRect 这类组件在 OnEnable 里会读自己的字段，
# 如果 AddComponent 之后才赋值，且对象是 active 的，当场空引用。
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $lines = Get-Content -LiteralPath $_.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match 'AddComponent<TMP_InputField>\(\)') {
            # 往前 6 行找有没有 SetActive(false)
            $guard = $false
            for ($k = [Math]::Max(0, $i - 6); $k -lt $i; $k++) {
                if ($lines[$k] -match 'SetActive\(false\)') { $guard = $true }
            }
            if (-not $guard) {
                Write-Output ("   [WARN] {0}:{1} AddComponent<TMP_InputField> 前没有 SetActive(false)，OnEnable 可能空引用" -f $_.Name, ($i + 1))
                $bad++
            }
            # textViewport 必须和 textComponent 不是同一个 RectTransform
            $seg = ($lines[$i..([Math]::Min($lines.Count - 1, $i + 20))] -join "`n")
            $mv = [regex]::Match($seg, 'textViewport\s*=\s*(\w+)\s*;')
            $mt = [regex]::Match($seg, 'textComponent\s*=\s*(\w+)\s*;')
            if ($mv.Success -and $mt.Success -and $mv.Groups[1].Value -eq $mt.Groups[1].Value) {
                Write-Output ("   [ERROR] {0}:{1} textViewport 与 textComponent 同为 {2}，TMP 会自引用崩" -f $_.Name, ($i + 1), $mv.Groups[1].Value)
                $bad++
            }
        }
    }
}

# ---------------------------------------------------------------- 4. GsUI.Fill 的 b 参数误用启发式
Section '4. Fill(...) 第 6 参（距底边）是否被当成 y+高度'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $hits = Select-String -LiteralPath $_.FullName -Pattern 'GsUI\.Fill\([^)]*,\s*([A-Za-z_]\w*)\s*\+\s*[^,)]+\)\s*;'
    foreach ($h in $hits) {
        # 只报「变量 + 数字」这种典型误用（意图是 y+height，但 Fill 要的是距底边）
        if ($h.Line -match 'GsUI\.Fill\([^)]*,\s*[A-Za-z_]\w*\s*\+\s*\d') {
            Write-Output ("   [WARN] {0}:{1} 疑似把 Fill 的 b 当成 y+height：{2}" -f $_.Name, $h.LineNumber, $h.Line.Trim())
            $bad++
        }
    }
}

# ---------------------------------------------------------------- 5. AddComponent<Image> 覆盖文字
Section '5. 透明热区 Image 是否压住文字'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $lines = Get-Content -LiteralPath $_.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match 'AddComponent<Image>\(\)') {
            $win = ($lines[$i..([Math]::Min($lines.Count - 1, $i + 4))] -join "`n")
            if ($win -notmatch '\.color\s*=') {
                Write-Output ("   [WARN] {0}:{1} AddComponent<Image> 后 4 行内没设 color，默认白色不透明会盖住下层" -f $_.Name, ($i + 1))
                $bad++
            }
        }
    }
}

# ---------------------------------------------------------------- 6. 界面层级是否冲突
Section '6. Canvas sortingOrder'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    Select-String -LiteralPath $_.FullName -Pattern 'MakeCanvas\("[^"]+",\s*(\d+)' | ForEach-Object {
        $m = [regex]::Match($_.Line, 'MakeCanvas\("([^"]+)",\s*(\d+)')
        Write-Output ("   {0,-22} {1}" -f $m.Groups[1].Value, $m.Groups[2].Value)
    }
}

# ---------------------------------------------------------------- 7. 把 Image 当父容器 / 漏设尺寸
Section '7. Image 尺寸与控件嵌套'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $name = $_.Name
    $lines = Get-Content -LiteralPath $_.FullName
    # 收集“这个变量是 Img 返回的 Image”
    $imgVars = @{}
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $m = [regex]::Match($lines[$i], '^\s*(?:var\s+)?(\w+)\s*=\s*GsUI\.Img\(\s*[^,]+,\s*"[^"]*",\s*[A-Za-z_]')
        if ($m.Success) { $imgVars[$m.Groups[1].Value] = $i + 1 }
        $m2 = [regex]::Match($lines[$i], '^\s*var\s+(\w+)\s*=\s*(\w+)\.rectTransform\s*;')
        if ($m2.Success -and $imgVars.ContainsKey($m2.Groups[2].Value)) { $imgVars[$m2.Groups[1].Value] = $i + 1 }
    }
    if ($imgVars.Count -eq 0) { return }
    for ($i = 0; $i -lt $lines.Count; $i++) {
        foreach ($k in $imgVars.Keys) {
            if ($lines[$i] -match "(?:Place|Fill|Panel)\(\s*$([regex]::Escape($k))\s*,") {
                Write-Output ("   [WARN] {0}:{1} 把 Image「{2}」(定义于 {3} 行) 当成父容器用，它自己会留在 100x100 居中" -f $name, ($i + 1), $k, $imgVars[$k])
                $bad++
            }
        }
    }
}

# ---------------------------------------------------------------- 8. 裸挂 GsPointer 但没开 raycastTarget
Section '8. 可点击热区是否接射线'
Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs | ForEach-Object {
    $name = $_.Name
    $lines = Get-Content -LiteralPath $_.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $m = [regex]::Match($lines[$i], '(\w+)\.gameObject\.AddComponent<GsPointer>\(\)')
        if (-not $m.Success) { continue }
        $v = $m.Groups[1].Value
        $def = -1; $fromImg = $false
        for ($j = $i - 1; $j -ge [Math]::Max(0, $i - 30); $j--) {
            if ($lines[$j] -match "^\s*(var\s+)?$([regex]::Escape($v))\s*=") {
                $def = $j
                if ($lines[$j] -match 'GsUI\.Img\(') { $fromImg = $true }
                break
            }
        }
        if (-not $fromImg) { continue }
        $hasRay = $false
        for ($k = $def; $k -le $i; $k++) {
            if ($lines[$k] -match "$([regex]::Escape($v))\.raycastTarget\s*=\s*true") { $hasRay = $true; break }
        }
        if (-not $hasRay) {
            Write-Output ("   [WARN] {0}:{1} 「{2}」挂了 GsPointer 但 Img 默认不接射线，点击收不到" -f $name, ($i + 1), $v)
            $bad++
        }
    }
}

# ---------------------------------------------------------------- 汇总
Section '结果'
if ($bad -eq 0) { Write-Output '   AUDIT OK：没有发现结构性问题' }
else { Write-Output ("   共 {0} 处需要处理" -f $bad) }
