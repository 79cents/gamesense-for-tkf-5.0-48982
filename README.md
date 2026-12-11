# gamesense-for-tkf-5.0-48982

塔科夫 SPT 48982 的菜单 mod（BepInEx + IL2CPP），UI 复刻 Neverlose Reloaded 风格。

> 这是一个单人离线 mod，**不支持正版塔科夫**。
> **本工程目前还不能实际运行**——预览界面已完成，插件本体尚未回灌新 UI。

---

## 现在能看什么

| 想做的事 | 去哪儿 |
| --- | --- |
| 看菜单长什么样（不用进游戏） | 双击 `06_UI_Preview_Web\index.html`，浏览器直接开 |
| 在 Unity 里跑真实渲染 | Unity Hub 打开 `06_Preview_Unity`（6000.5.7f1），Play |
| 改 Unity 侧代码后先查有没有编译错 | `pwsh -File D:\Gamesense\_offlinecheck\check.ps1` |
| 查"这一轮改了什么" | `06_Preview_Unity\README_验收.md`（新记录追加在最后） |
| 查各目录职责 | `目录说明.txt` |
| 开工前必读的硬性规则 | `_RULES.md` |

## 目录

```
00_Docs              项目文档（方案 / 规范 / 实测记录）
01_References        只读参考库：反编译 mod、社区模板、Neverlose 原素材（不入库）
02_Source            源码；_work\Gamesense 是唯一可写目录
03_Build             编译产物，再复制进游戏 BepInEx\plugins\Gamesense\
04_Test              部署与测试记录
05_Release           发布打包（只从 02_Source\snapshots 出）
06_UI_Preview_Web    网页版预览：单文件 index.html
06_Preview_Unity     Unity 版预览工程（uGUI + TMP）
_offlinecheck        离线编译校验工装（不启动 Unity）
_logs                过程日志，随时可删
_backup              按时间戳的历史备份
```

编号规则：`00–05` 是主流程（文档 → 参考 → 源码 → 编译 → 测试 → 发布），
`06` 系列是两个预览环境（只为看效果，不参与游戏运行），`_` 开头的是非交付物。

## 当前进度

- **网页预览**：已完成，多轮验收通过。830×580 主窗、9 个侧栏 tab、Combat 页 Light/Rage 双子页、
  完整交互件（开关 / 滑条 / 单选 / 多选 / 齿轮面板 / 色板）、中英切换、动画速度与菜单缩放。
- **Unity 预览**：第三波全量对照 `index.html` 的 CSS 真值补齐动画与适配，离线编译 clean；
  正在等引擎内验收（滑条实时跟手、命中标记与命中音效分组、演技锁定）。
- **插件本体**：`02_Source\_work` 仍是最早一版 UI，等预览定稿后再整体同步。

## 声明

仅供单人离线环境（SPT）自用，不提供任何联机用途。参考素材均来自第三方仓库，仅作只读学习对照。
