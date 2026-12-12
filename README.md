# gamesense-for-tkf-5.0-48982

塔科夫 SPT 48982 的菜单 mod（BepInEx + IL2CPP），UI 复刻 Neverlose Reloaded 风格。

> 单人离线 mod，**不支持正版塔科夫**。
> **目前还不能实际运行**——预览界面已完成，插件本体尚未回灌新 UI。

---

## 现在能看什么

| 想做的事 | 去哪儿 |
| --- | --- |
| 看菜单长什么样（不用进游戏） | 双击 `06_UI_Preview_Web\index.html`，浏览器直接开（改过之后 Ctrl+F5 硬刷新） |
| 对照当前定稿 | `06_UI_Preview_Web\_screens\` 32 张截图 + 索引 |
| 查某个按钮在塔科夫能不能做 | `01_References\github\功能可行性核查.xlsx`（四个 sheet） |
| 在 Unity 里跑真实渲染 | Unity Hub 打开 `06_Preview_Unity`（6000.5.7f1），Play |
| 改 Unity 侧代码后查编译错 | `pwsh -File D:\Gamesense\_offlinecheck\check.ps1` |
| 自己截一张预览图 | `D:\Gamesense\_offlinecheck\shot.py` 里 import `shot()` 直接调 |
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
06_UI_Preview_Web    网页版预览：单文件 index.html
06_Preview_Unity     Unity 版预览工程（uGUI + TMP）
_offlinecheck        离线编译校验 + 无头截图工装
_backup              按时间戳的历史备份
```

编号规则：`00–05` 是主流程（文档 → 参考 → 源码 → 编译 → 测试 → 发布），
`06` 系列是两个**并列**的预览环境（网页版 / 引擎版，只为看效果，不参与游戏运行），
`_` 开头是非交付物。

> 两个 `06_` 前缀相同是历史遗留。Unity 工程改名会连带 `check.ps1`、`GsOfflineCheck.csproj`、
> `ProjectSettings.asset` 里十几处硬编码路径，收益只是编号好看，所以保持原样。

## 当前进度

### 网页预览（主战场，最完整）

`06_UI_Preview_Web\index.html` —— 单文件、纯 CRLF、可离线打开，**484 KB**。

- 830×580 主窗，**10 个侧栏页**（战斗 / 地图 / 商人 / 库存 / 透视绘制 / 物资 / 世界 / 准星 / 杂项 / 配置文件）
- **16 个子页签**、**56 张卡**、**309 条功能行**
- I18N 中英各 **598 个词条**，下拉选项另有 92 条翻译
- 已做交互：开关 / 滑条 / 单选 / 多选 / 齿轮面板 / 色板 / 悬停提示 / 轴行弹窗 /
  右键热键绑定（一功能多键、一键多功能）/ 快捷键全局大窗 / 准星实时预览 /
  右侧交互式 ESP 预览（元素点了就真画）/ 三栏物品浏览窗

### 本轮已定的结论

- **功能可行性全量核查完成**：309 条逐条对照 48982 反编译 mod（521 个真实配置项）、
  sailro 60 个 Feature、其余 10 个参考 mod。结果 **271 能做 / 14 要改名改形 / 23 存疑 / 0 做不了**。
- **Asus 墙体、Asus 模型已删除**：塔科夫里没有任何对应物，来源是早期照搬 CS2 菜单抄串了行。
- **物品数据不需要自建库**：本地 `SPT_Data\database\templates\items.json` 有 **6060 条**，
  官方中文在 `locales\global\ch.json`，覆盖率 **98.9%**（未命的 67 条都是抽象模板）。
  运行时走 `ItemFactory.Instance.ItemTemplates`，零维护、和版本严格一致。
- **预览稿里的物品列表是 37 条手写占位**，不是真实数据量。

### Unity 预览

第三波全量对照 `index.html` 补齐动画与适配，离线编译 clean，正在等引擎内验收。
这一轮的 HTML 改动（快捷键窗口、子页签、准星预览、ESP 绘制层、分类重整）**尚未同步过去**。

### 插件本体

`02_Source\_work` 仍是最早一版 UI，等预览定稿后再整体同步。

## 待办（按优先级）

1. 存档数据卡里混进了 8 行声音方位指示的配置（3 个 key 重复），位置错了，要归到地图 › 声音指示
2. 23 条存疑项待 zhang 拍板（给予三件套、商人声望、配件树四件套、连投 / 暂停 / 战争迷雾等）
3. 14 条要改名改形的还没动（静态物体 → 场景杂物清理、天空盒 → 天空亮度、在线人数 → 战局单位计数…）
4. 物品浏览要从 37 条占位换成 6060 条真实数据，分类从 8 个扩成真实层级（152 个父节点）

## 声明

仅供单人离线环境（SPT）自用，不提供任何联机用途。参考素材均来自第三方仓库，仅作只读学习对照。
