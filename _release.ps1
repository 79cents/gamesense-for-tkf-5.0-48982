<#
.SYNOPSIS
  给 GitHub 发一版 release，并把 zip 传上去。
.DESCRIPTION
  一条命令干完：打包 → 建 release → 上传附件。

  版本号从 Plugin.cs 读；发布说明从 05_Release\release-notes-<版本>.md 读，
  没有就用内置的通用说明。

  两个坑已经绕过去了，别自己另写一套：
    1. 附件名必须纯 ASCII。GitHub 的 ?name= 参数收中文会被截掉，
       Gamesense-v0.4.6-正式版.zip 传上去变成 Gamesense-v0.4.6-.zip。
    2. 上传必须走 uploads.github.com，用 api.github.com 的同一个路径会 404。
.EXAMPLE
  .\_release.ps1                              # 按当前版本发正式版
  .\_release.ps1 -Draft                       # 先建草稿，自己在网页上检查完再点发布
  .\_release.ps1 -Prerelease                  # 标成预发布
#>
param(
    [string]$Version,
    [string]$NotesFile,
    [string]$Tag,
    [switch]$Draft,
    [switch]$Prerelease
)

$ErrorActionPreference = 'Stop'

$root = 'D:\Gamesense'
$src  = Join-Path $root '02_Source\_work\Gamesense'
$rel  = Join-Path $root '05_Release'
$owner = '79cents'
$repo  = 'gamesense-for-tkf-5.0-48982'

if (-not $Version) {
    $hit = Select-String -Path (Join-Path $src 'Plugin.cs') -Pattern 'public const string Version = "([^"]+)"'
    if (-not $hit) { throw '读不到 Plugin.Version' }
    $Version = $hit.Matches[0].Groups[1].Value
}
if (-not $Tag) { $Tag = "v$Version" }

# ---------- 1. 打包 ----------
Write-Output "  打包 v$Version ..."
& (Join-Path $rel '_package.ps1') -Version $Version | Out-Null
$zip = Join-Path 'D:\打包\gs正式版' "Gamesense-v$Version-正式版.zip"
if (-not (Test-Path -LiteralPath $zip)) { throw "打包没出东西：$zip" }

# 附件名用 ASCII，中文明会被 GitHub 截掉
$assetName = "Gamesense-v$Version.zip"

# ---------- 2. 发布说明 ----------
if (-not $NotesFile) {
    $cand = Join-Path $rel "release-notes-$Version.md"
    if (Test-Path -LiteralPath $cand) { $NotesFile = $cand }
}
if ($NotesFile -and (Test-Path -LiteralPath $NotesFile)) {
    $body = [IO.File]::ReadAllText($NotesFile)
} else {
    $body = @"
单机版《逃离塔科夫》（SPT 5.0 / 48982）的菜单 mod。BepInEx 6 + IL2CPP。

> **仅用于单机离线环境，不支持联机。**

## 怎么装

下载下面的 ``$assetName``，解压后：

1. 找到游戏文件夹 —— 里面有 ``EscapeFromTarkov.exe`` 的那个
2. 把压缩包里 ``2-把里面的东西拖进游戏文件夹`` 下的 ``BepInEx`` 文件夹整个拖进游戏文件夹，弹窗问「是否合并文件夹」点**是**
3. 进游戏按 **F12**；没反应按 **Insert**

不用装别的东西，不用改配置。

## 运行要求

| 项目 | 要求 |
| --- | --- |
| 游戏 | SPT 5.0，内部编号 **48982** |
| BepInEx | 游戏目录里要有 ``BepInEx`` 文件夹 —— SPT 整合包自带，不用自己装 |
| 系统 | Windows 64 位 |

## 测试版

测试版**只发 dll，不开源，也不收费**，需要的到 QQ 群 **1137658367** 找作者要。

作者 **79c1nt**
"@
}

# ---------- 3. 取凭据 + 代理 ----------
$credLines = "protocol=https`nhost=github.com`n`n" | & git credential fill 2>$null
$token = $null
foreach ($l in $credLines) { if ($l -match '^password=(.+)$') { $token = $Matches[1] } }
if (-not $token) { throw '取不到 GitHub 凭据（git credential fill 空）' }

$proxy = $null
$reg = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction SilentlyContinue
if ($reg -and $reg.ProxyEnable -eq 1 -and $reg.ProxyServer) {
    $s = $reg.ProxyServer
    if ($s -match '=') { $s = ($s -split ';' | Where-Object { $_ -match '^https=' }) -replace '^https=', '' }
    if ($s) { $proxy = 'http://' + $s }
}

$h = @{
    Authorization = "Bearer $token"; Accept = "application/vnd.github+json"
    "X-GitHub-Api-Version" = "2022-11-28"; "User-Agent" = "gamesense-release-script"
}
$apiBase = "https://api.github.com/repos/$owner/$repo"

function Invoke-Gh([string]$Uri, [string]$Method = 'Get', $Body = $null, [string]$ContentType = 'application/json; charset=utf-8') {
    $p = @{ Uri = $Uri; Method = $Method; Headers = $h; TimeoutSec = 300 }
    if ($proxy) { $p.Proxy = $proxy }
    if ($null -ne $Body) {
        if ($Body -is [byte[]]) { $p.Body = $Body; $p.ContentType = $ContentType }
        else { $p.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5)); $p.ContentType = $ContentType }
    }
    return Invoke-RestMethod @p
}

# ---------- 4. 建或更新 release ----------
$existing = $null
try { $existing = Invoke-Gh "$apiBase/releases/tags/$Tag" } catch { $existing = $null }

$payload = @{
    tag_name         = $Tag
    target_commitish = 'main'
    name             = "Gamesense v$Version 正式版"
    body             = $body
    draft            = [bool]$Draft
    prerelease       = [bool]$Prerelease
}

if ($existing) {
    Write-Output "  release $Tag 已存在，更新正文"
    $r = Invoke-Gh "$apiBase/releases/$($existing.id)" 'Patch' $payload
} else {
    Write-Output "  新建 release $Tag"
    $r = Invoke-Gh "$apiBase/releases" 'Post' $payload
}

# ---------- 5. 传附件（同名先删） ----------
foreach ($a in $r.assets) {
    if ($a.name -eq $assetName) {
        Invoke-Gh "$apiBase/releases/assets/$($a.id)" 'Delete' | Out-Null
        Write-Output "  删掉同名旧附件"
    }
}

$bytes = [IO.File]::ReadAllBytes($zip)
$up = "https://uploads.github.com/repos/$owner/$repo/releases/$($r.id)/assets?name=$assetName"
$pUp = @{ Uri = $up; Method = 'Post'; Headers = $h; Body = $bytes; ContentType = 'application/zip'; TimeoutSec = 300 }
if ($proxy) { $pUp.Proxy = $proxy }
$asset = Invoke-RestMethod @pUp

Write-Output ""
Write-Output "  发布完成"
Write-Output ("    tag      " + $Tag)
Write-Output ("    附件     " + $asset.name + "   " + [Math]::Round($asset.size / 1024, 1) + " KB")
Write-Output ("    草稿     " + $r.draft + "   预发布 " + $r.prerelease)
Write-Output ("    页面     " + $r.html_url)
Write-Output ("    直链     " + $asset.browser_download_url)
Write-Output ""
