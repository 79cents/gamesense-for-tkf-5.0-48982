<#
.SYNOPSIS
  提交并推送到 GitHub，自动套用本机系统代理。
.DESCRIPTION
  git 不读 Windows 的系统代理设置，直连 github.com:443 在国内大概率被重置
  （报 "Connection was reset" 或 "Failed to connect after 21s"）。
  本脚本从注册表读系统代理，用临时环境变量传给 git —— 不改 git 全局配置，
  退出这个进程就失效。
.EXAMPLE
  .\_push.ps1 -Message "修 xxx"
  .\_push.ps1                    # 只推，不提交
#>
param(
    [string]$Message,
    [switch]$SkipCommit
)

$ErrorActionPreference = 'Stop'
Set-Location 'D:\Gamesense'

# 系统代理（Clash / v2ray 一般都写在这里）
$ie = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction SilentlyContinue
if ($ie -and $ie.ProxyEnable -eq 1 -and $ie.ProxyServer) {
    $proxy = if ($ie.ProxyServer -match '://') { $ie.ProxyServer } else { "http://$($ie.ProxyServer)" }
    $env:HTTPS_PROXY = $proxy
    $env:HTTP_PROXY = $proxy
    Write-Output "  代理 $proxy"
} else {
    Write-Output "  系统没开代理，走直连"
}

if (-not $SkipCommit) {
    if (-not $Message) { throw '要么给 -Message，要么加 -SkipCommit 只推不提交' }
    git add -A
    git diff --cached --quiet
    if ($LASTEXITCODE -ne 0) {
        $Message | git commit -F -
    } else {
        Write-Output '  没有待提交的改动'
    }
}

# 远端可能被别人（或网页端）推过，先合并再推
git fetch origin main
$ahead = [int](git rev-list --count origin/main..main)
$behind = [int](git rev-list --count main..origin/main)
Write-Output "  本地领先 $ahead 个提交，落后 $behind 个"

if ($behind -gt 0) {
    Write-Output '  远端有新提交，先合并（冲突时保留本地版本）'
    git merge -X ours origin/main --no-edit
    if ($LASTEXITCODE -ne 0) { throw '合并失败，需要手工处理冲突' }
}

git push origin main
if ($LASTEXITCODE -ne 0) { throw '推送失败' }
Write-Output '  已推送'
git log --oneline -1