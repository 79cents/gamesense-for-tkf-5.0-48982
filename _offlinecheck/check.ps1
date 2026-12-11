# 离线编译校验：不启动 Unity，只用 Roslyn + Unity 程序集检查 D:\Gamesense\06_Preview_Unity 下的脚本
# 用法： pwsh -File D:\Gamesense\_offlinecheck\check.ps1
$ErrorActionPreference = 'Stop'
$root = 'D:\Gamesense\_offlinecheck'
New-Item -ItemType Directory -Force -Path $root | Out-Null

$managed = 'D:\u\6000.5.7f1\Editor\Data\Managed'
$modDir = "$managed\UnityEngine"
$scriptAsm = 'D:\Gamesense\06_Preview_Unity\Library\ScriptAssemblies'

$refs = @()
$refs += (Get-ChildItem -LiteralPath $modDir -Filter 'UnityEngine.*.dll' | Select-Object -ExpandProperty FullName)
$refs += "$modDir\Unity.Scripting.dll"
$refs += "$managed\UnityEditor.dll"
$refs += "$scriptAsm\UnityEngine.UI.dll"
$refs += "$scriptAsm\Unity.TextMeshPro.dll"

$refItems = ($refs | Where-Object { Test-Path $_ } | ForEach-Object {
        '    <Reference Include="' + [IO.Path]::GetFileNameWithoutExtension($_) + '"><HintPath>' + $_ + '</HintPath><Private>false</Private></Reference>'
    }) -join "`r`n"

$csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <AssemblyName>GsOfflineCheck</AssemblyName>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <LangVersion>9.0</LangVersion>
    <Nullable>disable</Nullable>
    <DefineConstants>`$(DefineConstants);UNITY_EDITOR;UNITY_2021_1_OR_NEWER;UNITY_6000_0_OR_NEWER</DefineConstants>
    <NoWarn>CS0649;CS0414;CS0169;CS0219;CS0108;CS0114;CS1998;CS0067</NoWarn>
    <ProduceReferenceAssembly>false</ProduceReferenceAssembly>
    <GenerateDocumentationFile>false</GenerateDocumentationFile>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="D:\Gamesense\06_Preview_Unity\Assets\Gamesense\**\*.cs" />
    <Compile Include="D:\Gamesense\06_Preview_Unity\Assets\Editor\**\*.cs" />
  </ItemGroup>
  <ItemGroup>
$refItems
  </ItemGroup>
</Project>
"@
Set-Content -LiteralPath "$root\GsOfflineCheck.csproj" -Value $csproj -Encoding utf8

$out = & dotnet build "$root\GsOfflineCheck.csproj" -v q --nologo 2>&1
$errs = $out | Select-String -Pattern ': error ' | ForEach-Object { $_.Line }
if ($errs) {
    "===== ERRORS ($($errs.Count)) ====="
    $errs | Sort-Object -Unique
} else {
    "OK: compiled clean"
    $out | Select-String -Pattern 'warning' | Select-Object -First 10 | ForEach-Object { $_.Line }
}
