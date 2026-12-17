# gamesense-for-tkf-5.0-48982

塔科夫 SPT 48982 的菜单 mod（BepInEx 6 + IL2CPP），UI 复刻 Neverlose Reloaded 风格。

作者 **79c1nt** ｜ 联系方式 QQ 群：1137658367

![游戏内实机](screenshots/ingame.jpg)

![菜单界面](screenshots/menu.png)

> [!CAUTION]
> **测试版只发编译好的 dll，永远不开源，也不收费。**
> 想要测试版到 QQ 群 **1137658367** 找作者要，免费给。细节见下面的「正式版 / 测试版」。

> 单人离线环境（SPT）自用 mod，**不支持正版联机塔科夫**。

**状态：已可在游戏内运行。** 当前正式版 `0.4.6`（已合并测试版除战斗外的最新功能：ESP / 物资透视、
骨骼与头圈对齐、重构并汉化的动态地图（撤离点 / 任务标点 / 楼层 / 自定义可拖动小地图 / 背包界面自动隐藏）、
感知高亮与撤离点显示（支持按住/切换触发、图标大小调节）、连锁开抽屉、顶栏导出日志等）。
**正式版不包含战斗 / 自瞄相关功能**（无后坐、快速换弹、无限体力、连续装填、自瞄 / 静默 / 扳机 / 夜视等均只在测试版）。

---

## 署名出现在哪儿

| 位置 | 内容 |
| --- | --- |
| dll 文件属性 → 详细信息 | 公司 `79c1nt`、版权 `Copyright © 2026 79c1nt`、文件版本 `0.4.6.0` |
| 插件启动日志 | `[Gamesense] v0.4.6 by 79c1nt  配置目录：...` |
| 菜单 → 设置 → 关于 | 底部版权行 `Gamesense © 2026 79c1nt` |

署名写在 `Gamesense.csproj` 的 `<Authors>` / `<Company>` / `<Copyright>`，
由 SDK 自动生成 AssemblyInfo（`GenerateAssemblyInfo` 已打开）。
`Plugin.Author` 常量给日志用，`GsSettings` 里那行是界面上唯一的一处。

---

## 现在能做什么

| 想做的事 | 去哪儿 |
| --- | --- |
| 进游戏看菜单 | 正式版放 `BepInEx\plugins\Gamesense\`，测试版放 `Gamesense-beta\`，按 **F12** 呼出（备用 Insert） |
| 不进游戏看外观 | 双击 `06_UI_Preview_Web\index.html`（改过之后 Ctrl+F5 硬刷新） |
| 在 Unity 里跑真实渲染 | Unity Hub 打开 `06_Preview_Unity`（6000.5.7f1），Play |
| 切正式版 / 测试版 | `_switch.ps1 main` / `_switch.ps1 beta` |
| 改完源码查编译错 | 工程目录 `dotnet build Gamesense.csproj`，看 `: error ` 计数 |
| 查 Unity 侧能不能编 | `pwsh -File D:\Gamesense\_check_u6.ps1`，末行 `ERROR 0` |
| 查结构有没有破 | `pwsh -File D:\Gamesense\_offlinecheck\audit.ps1`（应输出 `AUDIT OK`） |
| 查某个按钮在塔科夫能不能做 | `01_References\github\功能可行性核查.xlsx`（四个 sheet） |
| 查各目录职责 | `目录说明.txt` |
| 开工前必读的硬性规则 | `_RULES.md` |

## 目录

```
00_Docs              项目文档（方案 / 规范 / 实测记录）
01_References        只读参考库：反编译 mod、社区模板、NL 原素材（不入库）
02_Source            源码；_work\Gamesense 是唯一可写目录
03_Build             按版本归档的 dll（不入库，发布走 Release）
04_Test              部署与测试记录
05_Release           发布打包
06_UI_Preview_Web    网页版预览：单文件 index.html + 提取出的 ui_schema.json
06_Preview_Unity     Unity 版预览工程（uGUI + TMP）
_offlinecheck        离线编译校验 + 结构审计
_backup              按时间戳的历史备份（不入库）
```

编号规则：`00–05` 是主流程（文档 → 参考 → 源码 → 编译 → 测试 → 发布），
`06` 系列是两个**并列**的预览环境（网页版 / 引擎版），`_` 开头是非交付物。

> 两个 `06_` 前缀相同是历史遗留。Unity 工程改名会连带 `check.ps1`、
> `GsOfflineCheck.csproj`、`ProjectSettings.asset` 里十几处硬编码路径，所以保持原样。

## 正式版 / 测试版

> [!CAUTION]
> **⚠️ 测试版不发源码，也不收费**
>
> - **只发编译好的 dll。** 测试版永远不会有开源版本，任何人都拿不到它的源码。
> - **免费。** 分正式版和测试版**不是为了收费**，只是新功能先在自己机器上跑通再放出来，
>   免得半成品直接推到正式版里出事。
> - **怎么拿。** 到 QQ 群 **1137658367** 找作者（**79c1nt**）要，说明来意就行，不收费、不加条件。
> - **开源的是正式版这一份。** 仓库里能看到的代码就是正式版，测试版不在这个仓库里。

新功能在 `D:\gamesense-beta` 里写，验证通过后再搬回 `D:\Gamesense`。

|  | 正式版 | 测试版 |
| --- | --- | --- |
| 目录 | `D:\Gamesense` | `D:\gamesense-beta` |
| 版本号 | `0.4.6` | `1.0.1-beta` |
| BepInEx 显示名 | `Gamesense` | `Gamesense (Beta)` |
| 配置根 | `%APPDATA%\Gamesense` | `%APPDATA%\Gamesense-beta` |
| 源码 | **公开**（就是本仓库） | **不公开**，只发 dll |
| 获取方式 | 本仓库自行编译 / 群里要成品 | 群里找作者要，免费 |

```powershell
_switch.ps1 beta                                   # 测试版上线（自动清目录、补归档）
_switch.ps1 main                                   # 换回正式版
_sync.ps1 diff                                     # 列差异 + 核对两边身份
_sync.ps1 b2m -Only '02_Source\_work\Gamesense\UI\App\GsXxx.cs' -Apply
                                                   # 只把验收通过的那个文件搬进正式版
_sync.ps1 b2m -Version 0.4.7 -Apply                # 测试版整体验收通过，升正式版
_stamp.ps1 -Target beta -Version 1.0.2beta         # 只改版本标识（会自动补连字符）
```

两个版本**共用同一个 BepInEx GUID**，所以同一时间只能装一个 —— `_switch.ps1`
会先把 `plugins\Gamesense\` 和 `plugins\Gamesense-beta\` 都清掉，再按目标版本
放进对应目录；手工只覆盖 dll 会留下旧 pdb，两个目录同时在则会被判成重复插件不加载。

### 身份怎么保证不串

版本号、BepInEx 显示名、`%APPDATA%` 下的 cfg 根目录、csproj 的 `<Version>`
—— 这四处一旦被对方的值覆盖，正式版就会去读测试版的配置，或者日志里两个版本分不清。
所以：

- `_stamp.ps1` 改完会**读回来逐个核对**这四处。正则没匹配上时 `Replace` 是静默失败的，
  不核对就会把身份留成对方的值。任一处不对就还原原文件并报错。
- `_sync.ps1` 覆盖前先把目标目录的 `Plugin.cs` / `csproj` 留底，重打身份失败就还原，
  不留半身份的东西给人编译。
- `_sync.ps1 diff` 每次都会打出两边的身份，任何一项相同就报警。
- `Plugin.cs` 启动时**无条件**打一行 `[Gamesense] v0.4.6  配置目录：...`，
  装错 dll 时这是日志里唯一能一眼看出来的地方。

想只更新验收过的功能，别用整目录覆盖 —— 用 `-Only` 点名文件，
beta 里没做完的功能就留在 beta。整目录覆盖（不带 `-Only`）等于把 beta 当前的全部状态搬过去。

## 数据驱动链路

```
02_Source\_work\Gamesense\Resources\ui_schema.json   （唯一数据源：95,775 字节，
        4 页 / 5 tab / 3 子页签 / 10 卡 / 30 行）
        ↓  同步到
06_Preview_Unity\Assets\Gamesense\Resources\ui_schema.json   （Unity 预览用）
02_Source\_work\Gamesense\Resources\default.cfg / safe.cfg   （首部 schema=0006ee2e 指纹）
        ↓  嵌入 dll
窗口画出来
```

正式版的 `ui_schema.json` 已去掉 combat 页（战斗 / 自瞄不进正式版），
结构指纹为 `0006ee2e`。`06_UI_Preview_Web\index.html` 是早期全量网页稿，仅作外观参考。
**C# 只管"控件怎么画"，不管"有哪些控件"；改界面结构必须同步重算指纹并重生成两份 cfg。**

## 从源码编译

仓库里不放任何游戏二进制（interop 程序集 63 MB，且随游戏版本变），所以 clone 下来
需要自备三样东西，缺一样编不过：

1. **.NET 10 SDK**
2. **SPT 5.0（build 48982）游戏本体** —— 编译引用的是 `BepInEx\interop\` 下的程序集
3. **BepInEx 6.0.0-be.59** 已装进游戏

```powershell
# 游戏不在 D:\tkf\... 时用 -p:GameRoot 指过去，不用改 csproj
dotnet build 02_Source\_work\Gamesense\Gamesense.csproj -p:GameRoot="C:\你的\塔科夫目录"

# 产物：02_Source\_work\Gamesense\bin\Debug\net10.0\Gamesense.dll
# 复制到：<游戏>\BepInEx\plugins\Gamesense\
```

Unity 预览工程需要 Unity 6000.5.7f1，并且要自备三个字体
（`segoeui.ttf` / `Deng.ttf` / `seguisym.ttf`），从 `C:\Windows\Fonts` 拷到
`06_Preview_Unity\Assets\Gamesense\Resources\Fonts\` —— 字体有版权，没进仓库。

## 配置与存档

`%APPDATA%\Gamesense\cfg\*.cfg`，纯文本、一行一个键：

```
# Gamesense config v1
schema=0006ee2e          ← 结构指纹，schema 一变就对不上，防错位
lang=zh
scale=167                ← 按分辨率算出来的默认缩放（1600p → 167%）
accent=#4D7DFF
0.0.0.0.0=0              ← page.block.col.card.row 五级坐标 = 值
2.1.0.2.3=1
```

- 首次启动自动从 dll 里释放一份出厂默认，`scale` 按本机分辨率算好再写
- 交互后 0.5 秒静默自动落盘；连续改动超过 8 秒也会强制存一次
- 写盘走 `xx.cfg.tmp` + 原子替换，断电不会留半截文件
- 指纹对不上就整份拒绝加载并回退到 `default.cfg`，不会静默错位

## 当前进度

**插件本体**：44 个 .cs / 14,501 行，`net10.0`，引用游戏目录的 interop

- `UI/Core`（13）主题、补间、贴图、字体、JSON、schema、i18n、布局工具箱、Dev/Vars/指针模块
- `UI/Widgets`（6）开关、滑条、下拉、滚动、杂项、图标悬停
- `UI/Build`（5）行 / 卡 / 页工厂、侧栏顶栏、准星预览台
- `UI/App`（19）窗口、启动、浮层、设置、配置页、存档读写、自动保存、热键、
  ESP、地图、世界实体快照、游戏动作、启动动画…
- `Resources`：`ui_schema.json`、`esp_model.raw`、`default.cfg`、`safe.cfg` 全部嵌入 dll

地图底图资源（`maps\`，约 180 MB）不进仓库：正式版放到
`<游戏>\BepInEx\plugins\Gamesense\maps\`，或 `%APPDATA%\Gamesense\maps\`。

**网页预览稿**（早期全量 HTML，外观参考）：10 个侧栏页 / 16 子页签 / 56 卡 / 302 行；
I18N 中英各 597 词条、159 条下拉翻译、309 条功能简介；
开关 / 滑条 / 单选 / 多选 / 齿轮面板 / 色板 / 悬停简介 / 轴行弹窗 /
热键绑定 / 准星实时预览 / 交互式 ESP 预览 / 三栏物品浏览全可交互。

**Unity 预览**：41 个 .cs / 11,890 行，编译 clean，8 项结构审计全绿。
只用来验外观，入口方式与插件不同（走 `Resources.Load`，插件走嵌入资源）。

## 已知限制

- 物品浏览窗里是 37 条手写占位数据；真实实现要走 SPT 本地 `items.json`（6060 条）
- 游戏内坏字体 `[DON'T USE! SimSun-Chinese SDF]` 图集不可读，中文补字会 native crash；
  已绕开，改用自带的动态字体链
- `Object.GetInstanceID()` 在 Unity 6 是错误级弃用（`CS0619`），不要用它做补间 key

## 声明

仅供单人离线环境（SPT）自用，不提供任何联机用途。
参考素材均来自第三方仓库，仅作只读学习对照。
