# Gamesense 项目文件规则

## 目录职责
- `01_References`：只读参考。禁止修改、删除，禁止往里写新代码。
- `02_Source\_work`：唯一写代码的地方。
- `02_Source\snapshots`：已验证可用的快照。只允许新建文件夹 + 完整复制，禁止修改已有快照。
- `03_Build`：编译输出，可随时清空。
- `04_Test`：部署与测试记录。
- `05_Release`：只从 snapshots 里最终的 final 版本打包。
- `06_UI_Preview_Web`：网页预览原型（单文件 index.html），定稿后落进 `Ui\*.cs`。
- `06_Preview_Unity`：Unity 预览工程，只改 `Assets\Gamesense` 下的脚本。与前一条是并列的两个预览环境，前缀相同不是笔误，不要改名（会牵连十几处硬编码路径）。
- `_offlinecheck` / `_logs` / `_backup`：校验工装、过程日志、历史备份，非交付物。

## 硬性规则
1. 源码只准放 `02_Source\_work`。不准在桌面、下载、游戏根目录建 `.cs` / `.csproj`。
2. 编译产物只准进 `03_Build`，再由 `03_Build` 复制进游戏 `BepInEx\plugins\Gamesense\`。
   禁止直接编译到游戏目录，禁止在游戏 plugins 里改代码。
3. 游戏目录里除 `BepInEx\plugins\Gamesense\` 和 `SPT_Runtime\user\mods\Gamesense\` 之外，
   不新增、不删除、不修改任何文件。
4. 不准删除 `01_References` 里任何文件，也不准删 `_backup` 里的历史快照。
5. 新建任何文件前，先说明放在哪个子目录。
6. 每测通一个里程碑，必须新建 `snapshots` 快照，不准覆盖已有快照。
7. UI 的"真值"是 `06_UI_Preview_Web\index.html`：改 Unity 侧外观前先对一遍它的 CSS，
   两边不一致时以 html 为准（功能归属、条目增删按用户意见定）。
8. `02_Source\_work\Gamesense` 下的 `bin` / `obj` 是编译中间产物，可随时清空
   （csproj 全部指向 $(GameRoot)，删掉不影响编译）。2026-12-12 清过一次，回收 134 MB。
   **但平时不要主动清**：zhang 的磁盘空间够用，缓存不做定期清理，
   等整个项目完工时再统一敲定保留哪些。不要因为"看着大"就去删。
   不要往里放任何手写文件。
9. **验收不用自动截图、不用远程操作**：不跑无头 Edge 截图，不调 computer / browser 控制，
   不主动启动 Unity，也不把产物经聊天卡片或附件推送。验收只靠三样——代码审查、
   `check.ps1` 编译、`audit.ps1` 结构审计，成效由 zhang 自己打开看。
   （原 `_offlinecheck\shot.py`、`06_UI_Preview_Web\_screens\`、`_rows.tsv` 已于
   2026-12-12 归档到 `_backup\web_screens_2026-12-12\`，不要再用。）
10. **Unity 侧 UI 必须走数据驱动，不许再硬编码功能行**。
    链路：`06_UI_Preview_Web\index.html` →（`_export_schema.py`）→ `ui_schema.json`
    → `06_Preview_Unity\Assets\Gamesense\Resources\ui_schema.json` → 通用渲染器画出来。
    加/删/改任何功能行、卡片、页签、下拉选项、齿轮配置，**改 HTML 后重跑提取器**，
    不要去 `Build\GsRowFactory.cs` / `GsCardFactory.cs` 里加分支。
    C# 只管"控件怎么画"，不管"有哪些控件"。
11. 外观数值（颜色、尺寸、字号、动画时长）只准写在 `Core\GsTheme.cs`。
    别在 Factory 里散落魔数；要偏离 HTML 的 CSS 必须在注释里写清理由。

## 干活顺序
- 每次开工先读这份文件，再看 `00_Docs\02_项目大纲.md` 确认当前阶段。
- 改完 Unity 脚本先跑 `pwsh -File D:\Gamesense\_offlinecheck\check.ps1`，
  看到 `OK: compiled clean` 再让用户开引擎验收（不要在外部改完就让他 Play）。

## 正式版 / 测试版双目录（2026-12-12 起）

|  | 正式版 | 测试版 |
|---|---|---|
| 目录 | `D:\Gamesense` | `D:\gamesense-beta` |
| 版本号 | `0.4.6` | `1.0.1-beta` |
| cfg 根 | `%APPDATA%\Gamesense` | `%APPDATA%\Gamesense-beta` |
| BepInEx 显示名 | `Gamesense` | `Gamesense (Beta)` |

> 正式版**不含战斗 / 自瞄类功能**（无后坐、快速换弹、无限体力、自瞄 / 静默 / 扳机 / 夜视空桩等）。
> 测试版里完善了战斗相关功能，除非用户明确要求，否则不要写进正式版。

12. 两个目录是**独立工作副本，不共享 git 历史**（beta 有意不纳入版本库）。
    新功能只在 beta 里写，验收通过后 `_sync.ps1 b2m -Version <新号> -Apply` 搬回正式版。
    正式版目录除发布动作外不手改代码。
13. 两个 dll **GUID 相同**，不能同时装。换版本一律走 `_switch.ps1 main|beta`：
    它把 `plugins\Gamesense\` 和 `plugins\Gamesense-beta\` **都清掉**，再放进目标那个
    （正式版进 `Gamesense\`，测试版进 `Gamesense-beta\`）。手工只覆盖 dll 会留旧 pdb，
    两个目录同时在也会被 BepInEx 判成重复插件、整个不加载。
14. 版本标识只由 `_stamp.ps1` 改（`Version`、csproj 的 `<Version>`、显示名、cfg 根，共四处）。
    手改必漏，漏 cfg 根会让测试版把配置写进正式版目录。
15. 正式版的 cfg 目录不许给 beta 用：schema 一改 `schema=` 指纹就变，
    共用目录会让正式版把 beta 存的配置整份判为不兼容、直接拒绝加载。
16. 语义化版本不接受 `1.0.1beta` 这种无连字符后缀，csproj 里必须写 `1.0.1-beta`
    （`_stamp.ps1` 会自动补连字符）。

17. 往正式版搬东西，只要不是「整个 beta 都验收完了」，就用 `-Only` 点名文件，
    别整目录覆盖 —— 整目录搬运等于把 beta 里所有半成品一起搬进正式版。
18. 身份四处（Version / csproj / 显示名 / cfg 根）改完必须核对，不能只看替换没报错：
    正则没匹配上时 `Replace` 是静默失败的。`_stamp.ps1` 已内置核对与失败还原，
    绕过它手改就必须自己读回来验。
19. `03_Build` 里同名版本目录代表「这一版的最后一个构建」，`_switch.ps1` 会无条件覆盖。
    想留某个具体构建，就升版本号，别靠改目录名。

20. 测试版**只发 dll，不发源码**。别把 `D:\gamesense-beta` 变成 git 仓库，
    也别往公开仓库里拷 beta 的独有代码。分版本不是为收费 —— 群里谁要都免费给，
    但源码只公开正式版这一份。

21. **正式版版本号只在真正打包发布新版本压缩包时才改**。平时合并代码、改功能、
    推 GitHub 都保持原版本号，避免正式版版本号跑得比测试版还快（用户 2026-12-16 要求）。
22. **发布新版本压缩包时**，把 `maps\` 地图底图资源（约 48 个文件 / 179.5 MB，
    含各地图 `.raw`、分层图与 `layers.txt`）一并打进包，做成解压即用、无需手动
    摆放的傻瓜式安装包。没到发布打包时不提前打包。
23. **音效等外部资源不要嵌进 dll**：比如命中音效，文件放到插件同目录（`sounds\`），
    由 dll 按自身所在目录读取（和 `maps\` 同思路），方便调用也方便玩家自己挪动/替换；
    发布压缩包时一并内置（用户 2026-12-17 要求）。

24. **服务端是独立工程 `02_Source\_work\Gamesense.Server`**，与客户端 dll 分开编译、分开部署
    （装到 `SPT_Runtime\user\mods\Gamesense\`，单文件即用）。它是通用容器：新功能加在
    `GamesenseRouter` 的 `/gamesense/*` 路由里，每个路由都必须过 `GuardAsync`，
    出错返回 `{ok:false,message}`，别让 SPT 服务端 500 裸奔。
    客户端拿不到服务端时只能给可读提示，不许崩、不许挡住其它功能。

25. **改 `ui_schema.json` 的结构就必须重算 cfg**：加/删/换行会改结构指纹（FNV-1a，
    页→block→列→卡→行 喂数量与控件类型），`default.cfg` / `safe.cfg` 首部的 `schema=`
    对不上会被整份拒绝加载。重算走
    `python _offlinecheck\gen_cfg.py 02_Source\_work\Gamesense\Resources\ui_schema.json --write 02_Source\_work\Gamesense\Resources\default.cfg`，
    再用 `--check` 确认，然后复制一份给 `safe.cfg`。只改文案不动结构时指纹不变，不用重算。

26. **自测脚本别写得像下载器，别丢 `%TEMP%`**：2026-12-17 那次
    `%TEMP%\gs_test.ps1` 被火绒判成 `HEUR:TrojanDownloader/PS.NetLoader.ae` 直接删除
    （脚本本身只是起 SPT.Server 然后往 `127.0.0.1:6969` POST 测试请求，纯粹误报）。
    触发点是几个特征挤在一个文件里：`Invoke-WebRequest` 外联 + 自己做的字节编码/乱序循环
    （看着像解码器）+ `Start-Process -WindowStyle Hidden` + 手写 `Cookie` 头。
    从此：接口自测脚本一律写在 `_offlinecheck\` 里（可审计、带注释），不写 `%TEMP%`；
    请求体编码这种“像加壳”的代码单独抽成一个有注释的函数文件，别和网络+起进程混在一起；
    脚本跑完自己收尾（`Stop-Process` 掉拉起的 SPT.Server，删掉日志），不留后台进程。
    真被误杀时会表现为“文件突然不存在 / 不是可识别的 cmdlet”，先查杀软日志再怀疑代码。