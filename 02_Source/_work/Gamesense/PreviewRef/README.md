# Preview Reference Snapshot / 预览台参考快照

> Snapshot date / 快照日期：2026-12-10
> Source / 来源：`D:\Gamesense\06_Preview_Unity\Assets\Gamesense`

本目录是 Unity 6000.5.7f1 空预览工程里的 uGUI/TMP 菜单参考实现快照，
用于后期把菜单回灌进 BepInEx 插件时对照。**不参与本插件编译**（已在 `Gamesense.csproj` 用 `<Compile Remove>` 排除）。

This folder holds the uGUI/TMP menu reference implementation from the Unity preview
project. It is a read-only reference for the later port into the BepInEx plugin and
is excluded from plugin compilation.

## Layout / 目录分支

- `Core/` — `PreviewBootstrap`（画布/帧驱动/tab/齿轮）、`PreviewTheme`（配色几何）、
  `UiFactory`（控件工厂 + 动态中文字体）、`GsI18n`（中英翻译表）、`GsSettings`（设置状态）
- `UI/` — `MainContent`（主网格）、`ConfigPanel`（cfg 列表）、`Overlays`（设置面板）
- `Components/` — `GsAnim`（OutQuint 补间）、`GsCombo`（下拉弹出层）、`GsSettings`、`GsUI`（Toast/Hover）

## 今晚定稿的设计点 / Design decisions locked tonight

1. 动画：开关/面板一律 OutQuint（`1-(1-t)^5`，NL `cubic-bezier(0.22,1,0.36,1)` 近似），
   时长受 `AnimSpeed`（0.5x/1x/1.5x/2x）缩放；面板/下拉淡入 0.96→1 缩放。
2. 设置面板：删除 Safe Mode；新增 Anim Speed；Synchronization 改为 Auto Save——
   仅开关拨动、滑条拖动静默保存（不弹通知），tab/下拉/改语言/INS 开合不触发。
3. 语言独立持久化：选一次写本地，切 cfg / 重启不变，仅手动改才变；不随自动保存覆盖。
4. 下拉弹出层按屏幕归一化锚定触发项左下，不再飞出窗口；选项与预览走 i18n。
5. 中文字体：TMP 资产切 Dynamic 由 msyh 实时光栅化，避免静态 atlas 缺字。

## 回灌注意 / Porting notes

- 命名空间为 `Gamesense.Preview`，移植到插件时改为 `Gamesense.Ui` 并去掉预览占位。
- 持久化在预览用 PlayerPrefs 占位；插件侧语言写独立文件、功能状态写 cfg。
- 预览的 `GsAnim` 协程运行器，插件可直接复用现有 `Ui/TweenRunner.cs`（同源 OutQuint）。
