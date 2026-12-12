# gamesense-for-tkf-5.0-48982

联系方式QQ群聊：1137658367

塔科夫 SPT 48982 的菜单 mod（BepInEx + IL2CPP），UI 复刻 Neverlose Reloaded 风格。

> 单人离线 mod，**不支持正版塔科夫**。
> **目前还不能实际运行**——两套预览界面都已完成，插件本体尚未回灌这套新 UI。

---

## 现在能看什么

| 想做的事 | 去哪儿 |
| --- | --- |
| 看菜单长什么样（不用进游戏） | 双击 `06_UI_Preview_Web\index.html`，浏览器直接开（改过之后 Ctrl+F5 硬刷新） |
| 在 Unity 里跑真实渲染 | Unity Hub 打开 `06_Preview_Unity`（6000.5.7f1），Play，按 **F12** 呼出（备用 Insert） |
| 改 Unity 侧代码后查编译错 | `pwsh -File D:\Gamesense\_offlinecheck\check.ps1` |
| 查结构有没有破 | `pwsh -File D:\Gamesense\_offlinecheck\audit.ps1`（8 项，应输出 `AUDIT OK`） |
| 查某个按钮在塔科夫能不能做 | `01_References\github\功能可行性核查.xlsx`（四个 sheet） |
| 查各目录职责 | `目录说明.txt` |
| 开工前必读的硬性规则 | `_RULES.md` |

## 目录

```
00_Docs              项目文档（方案 / 规范 / 实测记录）
01_References        只读参考库：反编译 mod、社区模板、NL 原素材
  github\            12 个 SPT mod 源码 + 功能可行性核查.xlsx + _参考索引.md
02_Source            源码；_work\Gamesense 是唯一可写目录
03_Build             编译产物，再复制进游戏 BepInEx\plugins\Gamesense\
04_Test              部署与测试记录
05_Release           发布打包（只从 02_Source\snapshots 出）
06_UI_Preview_Web    网页版预览：单文件 index.html + 提取出的 ui_schema.json
06_Preview_Unity     Unity 版预览工程（uGUI + TMP）
_offlinecheck        离线编译校验 + 结构审计
_backup              按时间戳的历史备份
```

编号规则：`00–05` 是主流程（文档 → 参考 → 源码 → 编译 → 测试 → 发布），
`06` 系列是两个**并列**的预览环境（网页版 / 引擎版，只为看效果，不参与游戏运行），
`_` 开头是非交付物。

> 两个 `06_` 前缀相同是历史遗留。Unity 工程改名会连带 `check.ps1`、`GsOfflineCheck.csproj`、
> `ProjectSettings.asset` 里十几处硬编码路径，收益只是编号好看，所以保持原样。

## 数据驱动链路

```
06_UI_Preview_Web\index.html   （491,411 字节 / 6,157 行，UI 真值）
        ↓  _export_schema.py
ui_schema.json                 （170,152 字节，9 页 / 10 tab / 16 子页签 / 56 卡 / 302 行）
        ↓  自动复制
06_Preview_Unity\Assets\Gamesense\Resources\ui_schema.json
        ↓  Unity 通用渲染器
窗口画出来
```

**HTML 改了只重跑提取器，不用改 C#。** C# 只管"控件怎么画"，不管"有哪些控件"。

## 当前进度

### 网页预览（UI 真值）

`06_UI_Preview_Web\index.html` —— 单文件、纯 CRLF 无 BOM、可离线打开。

- 830×580 主窗，**10 个侧栏页**（战斗 / 地图 / 商人 / 库存 / 透视 / 物资 / 世界 / 准星 / 杂项 / 配置）
- **16 个子页签**、**56 张卡**、**302 条功能行**
- I18N 中英各 **597 个词条**、`OPT_ZH` **159 条下拉选项翻译**、`TIPS` 中英各 **309 条功能简介**
- 已做交互：开关 / 滑条 / 单选 / 多选 / 齿轮面板 / 色板 / 悬停简介 / 轴行弹窗 /
  右键热键绑定（一功能多键、一键多功能）/ 快捷键全局大窗 / 准星实时预览 /
  右侧交互式 ESP 预览（24 项元素点了就真画）/ 三栏物品浏览窗

### Unity 预览

**32 个 .cs / 9,524 行**，离线编译 clean，8 项结构审计全绿。

- `Core\`（9）GsTheme GsEase GsTween GsSprites GsFonts GsJson GsSchema GsI18n GsUI
- `Widgets\`（5）GsSwitch GsSlider GsCombo GsMisc(含 GsTip) GsScroll
- `Build\`（5）GsRowFactory GsCardFactory GsPageFactory GsChrome(侧栏+顶栏) GsXhStage(准星预览台)
- `App\`（13）GsWindow GsBootstrap GsPops GsSettings GsConfigs GsConfigIO
  GsCtxMenu GsKeybinds GsHotkeys GsItemBrowser GsEspPreview GsNotify GsActions

已接的能力：开关/滑条/下拉/多选全交互、齿轮面板 15 个（66 项）、轴行弹窗 2 个、
功能简介 309 条（悬停 0.45s 才弹、淡入淡出）、交互式 ESP 预览侧窗（300×500）、
三栏物品浏览窗（880×548，37 条演示物品）、右键热键绑定 + 快捷键大窗、
**顶栏保存真落盘**（`.cfg` 读写，开机自动载入）、中英切换整窗重建。

### 插件本体

`02_Source\_work` 仍是最早一版 UI，等预览定稿后整体同步。

## 2026-12-12 这一轮做了什么

**Unity 侧重建成数据驱动**（原来 15 个脚本 4,400 行全硬编码）

从 `index.html` 抽 `ui_schema.json`，Unity 只做通用渲染。以后改 HTML 不用动 C#。

**补完的功能缺口**

- 顶栏「保存」原来是 `Debug.Log` 空壳，现在真写盘 + 右上角通知卡片，配置页两个保存按钮同源
- 功能简介 242 → **309 条**（补了 67 条漏写的），中英各一份，提取器原来把 en/zh 混在一起抓、中文会串到英文模式
- 交互式 ESP 预览侧窗从零实现（网页版有、Unity 一直没有）
- 齿轮面板漏解析三处：`sw`/`on`（颜色行右侧的开关）、`v2`（第二色点）、`multi`（多选整行不画）

**全中文适配审计**

`I18N` 597 对完全对齐、470 个 `data-i18n` 引用零缺失；修掉 `OPT_ZH` 缺 `Left`/`Right`/`Auto`、
轴弹窗标题兜底英文、多选空态与兜底预览没走翻译、`GsChrome` 侧栏分组标题没查表
（游戏 / 视觉 / 杂项 / 配置现在都会跟随语言）。

**呼出键与游戏内适配**

主键改成 **F12**（备用 Insert）。补上全工程原先完全没有的鼠标处理：开窗解锁光标、
关窗还原，并在帧末持续压住——EFT 的 `CursorController` 每帧都会把光标锁回准星，
只在开窗时设一次会被它盖掉。

**整理**

- 33 张自动截图 + 截图脚本 + 作废的 309 行清单 → 移进 `_backup\web_screens_2026-12-12\`
- 按用户要求，不再用无头截图做自检，改成代码审查 + 编译 + 结构审计

## 待办（按优先级）

1. **接插件本体**：把 `06_Preview_Unity\Assets\Gamesense` 整体搬进 `02_Source\_work`，
   换掉最早那版 UI。届时还要处理两件预览工程做不了的事：
   - **Esc 冲突**：EFT 自己也监听 Esc，按 Esc 关菜单时游戏会同时弹暂停菜单，需要在插件层先拦 EFT 输入
   - **输入穿透**：菜单开着时鼠标点击会传给角色（开枪/走动），需要屏蔽玩家输入接收
2. **23 条存疑项待拍板**（给予三件套、商人声望、配件树四件套、连投 / 暂停 / 战争迷雾等）
3. **14 条要改名改形的没动**（静态物体 → 场景杂物清理、天空盒 → 天空亮度、在线人数 → 战局单位计数…）
4. **物品浏览换成真实数据**：37 条占位 → 本地 `items.json` 6060 条，分类从 8 个扩成真实层级（152 个父节点）
5. **存档路径正式化**：现在写 `Application.persistentDataPath\Gamesense\`，
   接进插件后应改到 `BepInEx\config\Gamesense\`

## 说明

- 物品数据不需要自建库：本地 `SPT_Data\database\templates\items.json` 有 6060 条，
  官方中文在 `locales\global\ch.json`，覆盖率 98.9%。预览稿里的 37 条是手写占位。
- 功能可行性已全量核查：309 条逐条对照 48982 反编译 mod（521 个真实配置项）、
  sailro 60 个 Feature、其余 10 个参考 mod。结论 **271 能做 / 14 要改名改形 / 23 存疑 / 0 做不了**。
- Asus 墙体、Asus 模型已删除——塔科夫里没有任何对应物，来源是早期照搬 CS2 菜单抄串了行。

## 声明

仅供单人离线环境（SPT）自用，不提供任何联机用途。参考素材均来自第三方仓库，仅作只读学习对照。
