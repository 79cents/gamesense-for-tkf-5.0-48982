# 07 清理 mod + 建项目目录（可直接发给豆包的指令）

两条指令：**指令 A** 清理已装 mod，**指令 B** 在 D 盘建项目目录。
每条都是"复制整段 → 粘给豆包"就能用；豆包要是没有执行命令的能力，段末附了手动版。

---

## 开始之前：三件必须先知道的事

**① 不要直接删，先"搬走"。**
`BepInEx\plugins` 和 `SPT_Runtime\user\mods` 里的东西，删掉就没了。但**搬到一个禁用文件夹里，对游戏的效果和删除完全一样**（游戏只读那两个固定目录），而万一游戏起不来，搬回来就恢复了。确认没问题之后，再一条命令真删。

**② 有两个东西不能删。**
`BepInEx\plugins\sptushonka` 和 `BepInEx\plugins\ConfigManagerFix` 是这套整合包（tushonka）自己的一部分，删了可能开不了游戏。`BepInEx\patchers\sptushonka-prepatch.dll` 更是启动链的预补丁，绝对不动。指令里已经把这三个排除掉了。

**③ 删 mod 有极小概率影响存档。**
你有两个存档：
- `6b16bb577f1eca2a24eff63d.json`
- `6b17cf1f9726b23724769987.json`

`KirisameShop` 这类 mod 往存档里塞过自定义物品。删掉 mod 之后，存档里那些物品会变成"未知物品"，个别人可能出现背包报错。**所以一定要先备份 profiles**（指令 A 的第 1 步就是干这个）。

---

## 指令 A：清理已装 mod

把下面整段（从"你是我的电脑操作助手"到结尾）复制给豆包。

```text
你是我的 Windows 11 电脑操作助手。请在这台电脑上按顺序执行以下操作。
要求：每一步执行完都告诉我实际输出；遇到报错就停下来告诉我，不要自己猜着改。
不要删除任何文件，只做"复制"和"移动"。

【第 1 步：备份】
用 PowerShell 执行：

$spt = 'D:\tkf\TKF-5.0.0-48982-26-12-CESHI'
$bk  = 'D:\tkf\_backup\mods-before-cleanup'
New-Item -ItemType Directory -Force -Path "$bk\BepInEx-plugins","$bk\SPT-user","$bk\patchers" | Out-Null
Copy-Item "$spt\BepInEx\plugins\*"        "$bk\BepInEx-plugins\" -Recurse -Force
Copy-Item "$spt\BepInEx\patchers\*"       "$bk\patchers\"       -Recurse -Force
Copy-Item "$spt\SPT_Runtime\user\mods\*"  "$bk\SPT-user\mods\"  -Recurse -Force
Copy-Item "$spt\SPT_Runtime\user\profiles\*" "$bk\SPT-user\profiles\" -Recurse -Force

然后执行验证：
Get-ChildItem 'D:\tkf\_backup\mods-before-cleanup' -Recurse -File | Measure-Object -Property Length -Sum |
  Select-Object Count, @{n='MB';e={[math]::Round($_.Sum/1MB,1)}}
把 Count 和 MB 两个数字报给我（应该在 240 个文件、370 MB 左右）。

【第 2 步：把 mod 搬到禁用目录（不是删除）】
执行：

$spt = 'D:\tkf\TKF-5.0.0-48982-26-12-CESHI'
$off = 'D:\tkf\_disabled-mods'
New-Item -ItemType Directory -Force -Path "$off\plugins","$off\server-mods" | Out-Null
$keep = @('sptushonka','ConfigManagerFix')
Get-ChildItem "$spt\BepInEx\plugins" -Directory |
  Where-Object { $keep -notcontains $_.Name } |
  ForEach-Object { Move-Item $_.FullName (Join-Path "$off\plugins" $_.Name) -Force }
Get-ChildItem "$spt\SPT_Runtime\user\mods" -Directory |
  ForEach-Object { Move-Item $_.FullName (Join-Path "$off\server-mods" $_.Name) -Force }

然后执行验证：
Get-ChildItem "$spt\BepInEx\plugins" -Directory | Select-Object -ExpandProperty Name
Get-ChildItem "$spt\SPT_Runtime\user\mods" -Directory | Select-Object -ExpandProperty Name
把两个列表报给我。第一个应该只剩 sptushonka 和 ConfigManagerFix，第二个应该是空的。

【第 3 步：不要启动游戏】
停在这里，把结果告诉我，等我确认后再继续。

如果这台电脑不允许你执行 PowerShell，就改成"一步一步指导我手动操作"，告诉我在资源管理器里点哪里。
```

**做完第 3 步，你要做的验证**（这一步必须你亲自来，因为要开游戏）：

1. 双击 `D:\tkf\TKF-5.0.0-48982-26-12-CESHI\塔科夫启动器.exe`
2. 等服务端窗口出现，客户端进到主菜单
3. 进游戏看一眼：仓库能不能打开、存档里的物品有没有变成"未知"

出现以下任一情况，就把 `D:\tkf\_disabled-mods\plugins\*` 和 `server-mods\*` 全部搬回原位，然后告诉我报错内容：
- 服务端窗口一开就闪退
- 客户端卡在加载
- 进游戏后仓库报错 / 物品全部消失

一切正常的话，`D:\tkf\_disabled-mods` 就可以真删了：

```powershell
Remove-Item 'D:\tkf\_disabled-mods' -Recurse -Force
```

（删之前建议先留着，反正只占 20 MB。）

---

## 指令 B：在 D 盘建项目目录

先建目录，再往里放东西。这段也是整段复制给豆包。

```text
你是我的 Windows 11 电脑操作助手。请在这台电脑上创建一套项目文件夹，并逐步验证。

【第 1 步：建目录】
用 PowerShell 执行：

$root = 'D:\Gamesense'
$dirs = @(
  '00_Docs',
  '01_References',
  '02_Source\_work',
  '02_Source\snapshots',
  '03_Build',
  '04_Test',
  '05_Release'
)
foreach ($d in $dirs) { New-Item -ItemType Directory -Force -Path (Join-Path $root $d) | Out-Null }

【第 2 步：验证】
执行并逐行报给我：
Get-ChildItem 'D:\Gamesense' -Directory | Select-Object -ExpandProperty Name
Get-ChildItem 'D:\Gamesense\02_Source' -Directory | Select-Object -ExpandProperty Name

预期：第一条输出 6 个名字（00_Docs / 01_References / 02_Source / 03_Build / 04_Test / 05_Release），
第二条输出 2 个名字（_work / snapshots）。

【第 3 步：新建规则文件】
把下面这段文字原样写入 D:\Gamesense\_RULES.md（UTF-8 编码）：

# Gamesense 项目文件规则

## 目录职责
- 01_References：只读参考。禁止修改、禁止删除、禁止往里写新代码。
- 02_Source\_work：唯一写代码的地方。
- 02_Source\snapshots：已验证可用的快照。只允许新建文件夹+完整复制，禁止修改已有快照。
- 03_Build：编译输出，可随时清空。
- 04_Test：部署与测试记录。
- 05_Release：只从 snapshots 里最终的 final 版本打包。

## 硬性规则
1. 源码只准放 02_Source\_work。不准在桌面、下载、游戏根目录建 .cs / .csproj。
2. 编译产物只准进 03_Build，再由 03_Build 复制进游戏 BepInEx\plugins\Gamesense\。
   禁止直接编译到游戏目录，禁止在游戏 plugins 里改代码。
3. 游戏目录里除 BepInEx\plugins\Gamesense\ 和 SPT_Runtime\user\mods\Gamesense\ 之外，
   不新增、不删除、不修改任何文件。
4. 不准删除 01_References 里任何文件。
5. 新建任何文件前，先说明放在哪个子目录。
6. 每测通一个里程碑，必须新建 snapshots 快照，不准覆盖已有快照。

## 开工前
每次开始干活，先读这份文件，再读 02_项目大纲.md 确认当前阶段。

【第 4 步：验证】
执行并报给我：
Get-Item 'D:\Gamesense\_RULES.md' | Select-Object FullName, Length
Get-Content 'D:\Gamesense\_RULES.md' -TotalCount 3

如果无法执行命令，就一步一步告诉我该在资源管理器里怎么点。
```

---

## 手动版（豆包不能执行命令时用）

**建目录**：打开 `D:\`，右键 → 新建文件夹 → 依次建：

```
Gamesense
├── 00_Docs
├── 01_References
├── 02_Source
│   ├── _work
│   └── snapshots
├── 03_Build
├── 04_Test
└── 05_Release
```

**清理 mod**（手动版安全做法）：
1. 打开 `D:\tkf\TKF-5.0.0-48982-26-12-CESHI\BepInEx\plugins`，全选 → 复制 → 粘到 `D:\tkf\_backup\plugins-备份`
2. 在同一目录里，**除了** `sptushonka` 和 `ConfigManagerFix`，其余文件夹全部剪切到 `D:\tkf\_disabled-mods\`
3. `SPT_Runtime\user\mods` 里的文件夹同样剪切到 `D:\tkf\_disabled-mods\server-mods\`
4. 剪之前先把 `SPT_Runtime\user\profiles` 整个复制一份留底

---

## 接下来装什么工具（链接都验过，能打开）

只装两个，第三个可选。**不需要 Visual Studio。**

| # | 工具 | 干什么用 | 下载 | 大小 |
|---|---|---|---|---|
| 1 | **.NET 10 SDK** | 编译我们的 mod（必需） | [直接在微软官网下载](https://dotnet.microsoft.com/download/dotnet/10.0) · [直链 exe](https://aka.ms/dotnet/10.0/dotnet-sdk-win-x64.exe) | ~200 MB |
| 2 | **ILSpy** | 反编译 dll、看游戏和 mod 的内部实现（必需） | [winget](https://github.com/icsharpcode/ILSpy/releases) 装：`winget install --id icsharpcode.ILSpy -e`；或从 [GitHub Releases](https://github.com/icsharpcode/ILSpy/releases) 下 zip | ~10 MB |
| 3 | VS Code（可选） | 你自己看代码、改配置 | [code.visualstudio.com](https://code.visualstudio.com/download) | ~100 MB |

装 SDK 时的注意点：
- 安装包一路"下一步"就行，不用勾任何额外组件；
- 装完之后**必须重开一个终端窗口**，`dotnet --list-sdks` 才认得出它；
- 你机器上已经有 .NET 10 的运行时，SDK 10 会复用它，不会冲突。

装 ILSpy 的注意点：
- 它有两个东西：**ILSpy 图形界面**（看代码）和 **ilspycmd 命令行**（批量反编译）。
- 图形界面用 winget 那条命令装；命令行等 SDK 装好后执行 `dotnet tool install -g ilspycmd`。
- 两个都要，看的时候用图形界面，批量导出用命令行。

---

## 顺序

1. 指令 A（清理 mod）→ 你开游戏验证一次
2. 指令 B（建目录）
3. 装 .NET SDK → 装 ILSpy
4. 告诉我装完了，我接着做阶段 0.1（反编译参考 mod）

⚠️ 清理 mod 和反编译是冲突的：**参考 mod 一旦搬走，就反编译不到了**。所以要么先反编译再清理，要么靠 `D:\tkf\_backup\mods-before-cleanup` 里的备份来反编译（备份里的 dll 一样能反编译，不影响）。

**建议：先跑指令 A 的"备份"部分，然后再清理。** 备份里的 dll 足够当教材用。
