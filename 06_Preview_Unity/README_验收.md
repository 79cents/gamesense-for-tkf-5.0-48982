# 06_Preview_Unity · 打开与验收（zhang 专用）

> 目录名沿用旧编号：网页预览现在是 `06_UI_Preview_Web`，本工程仍是 `06_Preview_Unity`，
> 两者同属"06 预览组"。下面各节正文里提到的 `05_UI_Preview` 都指现在的 `06_UI_Preview_Web`，
> `Backup\` 指现在的 `_backup\`。

## 怎么打开

1. Unity Hub 用 **6000.5.7f1** 打开本目录（不要升到 6.6，工程锁这个版本）。
2. 直接点 **Play**。不需要打开任何场景 —— 整套 UI 由 `Assets/Gamesense/Core/PreviewBootstrap.cs` 在运行时生成。
3. Game 视图分辨率随便设：窗口固定 830×580（和 HTML 同尺寸），视口比它小时会整体等比缩小，不会被裁边。
4. 退出 Play 就全清掉，工程里不留脏数据。

## 这一轮（排版 + 拖动）

**排版**
- **主页面改成两列网格**（这是最大的偏差）：HTML 的 `.page-panel.active` 是 `grid-template-columns:1fr 1fr`，卡片按 左→右 落位、每行对齐到较高那张的底边。ESP 页现在是 `MAIN | BOX` / `SKELETON | INFO` / `CHAMS |`，战斗页是 `AIMBOT·LEGIT | COMBAT·LIGHT`，物资页单列左起。卡片宽 302、间距 12，世界页仍是 301 + 14。
- 滑条按 CSS 修：`.slider-row` 里 label 和滑条各占一半（flex:1），值框固定 46、圆点 11px、间距 12；世界页那套仍是滑条 104 + 值框 42 + 间距 7。
- 下拉框底色从 `#08090E` 改成 `.combo` 真正的 `#0A0F19` 加 1px `rgba(255,255,255,.06)` 边框；世界页下拉高 28。
- 战斗页子页签重做：选中是 `rgba(accent,.14)` 蓝底 + 圆角 6 + 下方 2px accent 短横线，字号 13 加粗，间距 2。
- 「锁定提示」默认不显示（HTML 里 `.lock-note` 只在暴力页开启时才出现），所以 COMBAT · LIGHT 现在是 4 行。

**i18n**
- 补 `Misc → 杂项`、`Light → 演技`，`Rage` 从「狂暴」改成 HTML 里的「暴力」。

**拖动**
- 抓手：侧栏品牌区 + 顶栏空白处（和 HTML 绑 `.brand` / `.topbar` 一致），拖出边界会被夹回画布内。
- 按钮、滑条、开关上按下不会被当成拖窗口（按钮挂了空拖拽拦截）。
- 拖动时右侧 ESP 侧窗、设置窗按固定间距跟着走；松手后位置记住，切页面不会跳回中心。

**侧窗**
- 去掉了上一版我自己加的蓝色 ESP 方框示意 —— HTML 的 `.esp-stage` 里就是一张干净立绘，没有框。侧窗顶边距从 30 调到 40。

## 这一轮（截图错位之后）修的三处

1. **整体缩放没生效** —— 之前 `GsCanvasFit` 拿不到 `CanvasScaler`（加组件顺序导致 `Awake` 里 `GetComponent` 返回 null，组件直接不工作），所以窗口按 1:1 画在 686×486 的 Game 视图里，左右都被裁掉。现在改成**直接写 `Canvas.scaleFactor`**，不再依赖 CanvasScaler，并带空引用兜底；缩放基准取「窗口 830 + 侧窗 300 + 间距 18 = 1148」，所以侧窗出现时整组也能完整落在视口内，切换页面不会跳缩放。
2. **滑条渲染成一坨大色块** —— 旧实现用 anchor 拉伸算填充宽度，实际跑出来 rect 变形（截图里「渲染距离」的蓝色大块、「填充方框」行的深色块都是它）。改成**轨道 / 填充 / 圆点全部绝对坐标**，宽度 `frac × sliderW` 直接写死，不再受拉伸影响。
3. **背景与侧窗观感** —— 页面底色改成和浏览器预览页一样的 `#5A6E78`，窗口阴影用三层半透明近似 CSS 的 `0 24px 60px rgba(0,0,0,.55)`；侧窗里的人形改成「四条 1.5px 细边 + 顶部血条」的 ESP 框，不再用半透明蓝色实心块盖住立绘。

## 这一版包含的改动（和你 HTML 里验收过的一致）

**外壳**
- 窗口 830×580、圆角 7、侧栏 190、tab 170×31、顶栏 50、卡片 head 20、行高 34（世界页 31）
- 页面深色底 + 窗口投影，会盖住 Game 视图的天空盒，观感和浏览器里一致

**ESP 侧窗（交互式预览）**
- 只在「透视绘制」页出现，其它页完全不显示；出现时主菜单整体左移半个侧窗宽，保持“菜单 + 侧窗”整组居中
- 打开设置窗时侧窗收起、位置让给设置窗，关掉设置窗自动回来
- bar 上 ⚙ 是 5 项开关面板、`?` 是操作提示、底部「管理元素」展开 主要 / 标记 / 物品

**世界页（两列四卡）**
- 主功能：Field of view / Override zoom ⚙ / Force thirdperson ⚙ / Visual recoil / **移除效果（勾选多选，默认全不勾显示「关」）**
- 环境：Night mode · Static props · Post processing（颜色点）/ Fog override ⚙ / Skybox override（色点+下拉）/ **Lighting：Disabled · Day · Noon · Night · Custom，选 Custom 后行内展开 0–24 时间滑条，实时显示 HH:00**
- 世界 ESP：Bomb ⚙ / Weapons ⚙ / Grenades ⚙ / Crosshair
- 其他：Hit marker ⚙ / Hit sound ⚙ / Bullet impact ⚙ / Grenade prediction ⚙ / Grenade proximity（色点）/ Asus walls / Asus models

**齿轮面板归属（按你纠正过的）**
- 命中标记：爆头/身体/击杀音效 + 3D 标记 + 伤害标记 —— **没有音量**
- 命中音效：颜色 + 命中颜色（双色点）+ **音量 76%**
- 子弹落点：落点颜色 / 尺寸 / 淡出 / 仅本地 —— **没有 3D/伤害标记**
- 手雷预测：破片手雷（F-1、RGD-5、M67、RGN、RGO、VOG-17、VOG-25、V40）/ 烟雾（M18、RDG-2B）/ 闪光（M7290、Zarya）+ **破片标记**颜色
- 面板里的开关与勾选会记住，关掉再打开不会回到默认值

**设置窗（右上角 ⚙，搜索图标右边）**
- 关于信息 + Auto Save / Language（中英切换后窗口不关闭）/ Menu Scale（100 · 110 · 125）/ Anim Speed 滑条 / 主题三色
- 下拉、多选、色板的浮层永远在最上层，且不会被窗口或面板盖住

## 字体

`Assets/Gamesense/Resources/Fonts/`
- `segoeui.ttf` —— 拉丁主字体（近似 HTML 的 Inter）
- `Deng.ttf` —— 中文 fallback（等线）
- `seguisym.ttf` —— 几何符号 fallback（⚙ ◈ ▣ ◍ ✦ ⊕）

运行时用这三份生成 TMP 动态字体资产并挂成 fallback 链，不需要手工做字体资产。

## 验收时如果不对

把 **Console 第一行红字** 发我就行，我按行号改。重点看这三种：

- 中文变方块 → `Deng.ttf` 没导入成 Font
- 图标变方块 → `seguisym.ttf` 没导入成 Font
- 报 `ArgumentException` / `NullReferenceException` → 直接贴堆栈第一行

## 自动截图脚本

`Assets/Editor/AutoPlayShot.cs` 已改好：截完图只退出 Play 模式、写一个 `shot.done`，**不再 `EditorApplication.Exit(0)`**，
所以不会再触发“Recovering Scene Backups”（以前那弹窗就是 Play 中强行退出、场景留脏造成的）。现在它跑完会停住，编辑器由人正常关窗口就行。
需要我截图验证时再喊我，我不会自己开引擎。

## 这一轮（阴影 / 开关 / 拖动 / 侧窗 / 滑条）

反馈的五条 + 顺手适配的，全部改在这批文件里：

1. **窗口阴影** —— 阴影原来是画在 canvas 上的独立元素，窗口一拖就留在原地，看着像“亮暗两块大圆角矩形错位”。
   现在四层投影改成窗口的子级（`PreviewBootstrap.Build` 里的 `Shadow1..4`），窗口拖到哪影子跟到哪，参数按 CSS `0 24px 60px rgba(0,0,0,.55)` 近似。
2. **Console 的 `MissingReferenceException: CanvasGroup has been destroyed`** —— `GsAnim` 的每条补间协程里都补了存活检查
   （`PanelInCo / PopInCo / PulseCo / WindowInCo / KnobCo / SlideUpCo`），对象被 Destroy 后协程直接 `yield break`。
3. **开关形状塌成方块** —— 根因是 30×17 的胶囊用 9-slice 圆角画，边框值比目标高度还大，象限被压缩。
   现在 `UiFactory.RoundExact / GetPill` 按真实像素尺寸生成整图（`Image.Type.Simple`），开关、滑条圆点、色点、头像、设置窗三色点全走这条路。
   同时对照 HTML 修正了开关配色：**开 = 轨道 `#0B1223` + 旋钮 accent；关 = 轨道 `#060A12` + 旋钮 `#82858F`**，1px inset 描边，圆角 10。
4. **管理元素面板** —— 重写成 HTML `.esp-manage` 的形态：贴侧窗底部整宽升起、底色 `#0B0E15`、顶部 1px 白 7% 分隔、向上投影、
   标题「管理元素」+ ✕、三组（主要 / 标记 / 物品，共 20 个标签）按词宽自动换行，点标签在 90% / 28% 之间切。
   默认不显示，点底部「管理元素」才出来。
5. **公式化齿轮小面板没背景** —— 底色改成 `#0B0E15` + 1px 白 8% 边框 + 圆角 6 + 投影，不再和页面同色。
   侧窗齿轮下拉也一并按 HTML 修了（280 宽、行高 38、字号 12.5），`?` 帮助改成真正的浮卡（238 宽），三个浮层互斥。
6. **地图页 / 准星 / 杂项 / 商人页的卡片还是全宽** —— 改成 302 宽左列（和 CSS grid 的两列落位一致）。
7. **主题色切换后按钮不变色** —— 三色点回调里会整窗重建；同时修了重建把设置窗顶掉的问题：重建前后记录/恢复设置窗的开关状态和拖动位置。
8. **设置窗不能拖** —— 加了 `GsSettingsDrag`，抓标题条空白处可单独拖设置窗（不影响主菜单），拖过之后固定在你放的位置，并夹在画布内。
9. **滑条拖动生硬** —— 圆点和填充改成阻尼跟随（指数逼近，`~30/s`）：拖动跟手但不硬跳，点轨道是一小段顺滑滑行；值框数字仍然即时。
10. **侧窗立绘偏小** —— 按 HTML `.esp-stage img{width:236px}` 改成 236 宽（高按原图比例 ≈361），底部对齐 + 距底 12；
    舞台背景换成程序生成的径向渐变（`radial-gradient(125% 72% at 50% 40%, #0E121A → #080A0F → #05070B)`），
    脚下补了一层柔和投影近似 `drop-shadow(0 20px 28px rgba(0,0,0,.6))`，并去掉 Unity 侧多出来的“Scav · 24m”那行字（HTML 没有）。

拆开看：改到的文件是 `PreviewBootstrap.cs`、`Overlays.cs`、`GsControls.cs`、`GsAnim.cs`、`GsGearPanel.cs`、`GsI18n.cs`、`PreviewTheme.cs`、`UiFactory.cs`、`GsWindowDrag.cs`、`MainContent.cs`、`Assets/Editor/AutoPlayShot.cs`。
离线编译 `OK: compiled clean`，没开引擎。你 Play 之后重点看这四处：拖窗口时影子跟不跟、开关是不是胶囊、侧窗底部管理元素面板、以及设置窗能不能拖。

## 再修三处（滑条对位 / 设置下拉 / 动画速度档位）

- **滑条和鼠标对不上**：根因是 `GsSliderDrag.Map()` 里写成了 `(p.x + w*0.5) / w`，但滑条轨道的 pivot 是左上角，
  local 坐标原点本来就在左边缘——等于把比例整体推了半格再 `Clamp01`，拖到一半就顶到底。
  现在按 `rect.xMin` 归一化。顺带把拖动改成按住期间 1:1 直跟（`_hold` 标志），阻尼只留给“点轨道跳转”那一小段滑行。
- **设置窗的下拉是假下拉**：Language / Menu Scale 原来点一下循环切值，现在改成真下拉
  （`GsControls.Combo`，152 宽、带 ▾，点开出 English/中文、100%/110%/125% 选项，和 HTML `bindSetCombo` 同款）。
- **动画速度只有 0/1/2 三档**：两个原因叠一起——范围是 0.3–2.0，值框又是 `Mathf.RoundToInt` 取整。
  现在按 HTML 改成 **0.5–2.0、0.1 一档、值框一位小数（1.0）**；省略参数仍按整数显示，不影响其它滑条。
## 这一轮（第三波：全量核查 `index.html` 后一次性补齐）

这轮不再一件一件改，而是把 `05_UI_Preview/index.html` 的 CSS 真值逐段读了一遍（`:root` 到 `.notif`），
把 C# 侧缺的动画、没适配的色值尺寸、以及会顶出框的文字一起改完。改了这些：

**动画（HTML 有 transition / keyframes，之前 C# 没有的）**
1. **页切换入场** `pageIn`：切任意 tab、切 Light↔Rage 子页，都有 0.30s 淡入 + 上移 10px + `scale .994→1`（`GsAnim.PageIn`）。首帧不播。
2. **侧栏 tab 背景过渡 0.28s**：常态透明 → hover 白 2% → 选中 `#0B1223` 55%，三态带缓动（新增 `GsStateHover`）。
3. **所有 hover 改成真过渡 0.14–0.16s**：`GsHover` 重写成补间版，能同时过渡底色和文字色；顶栏 Save / 齿轮、侧窗 ⚙ / ?、齿轮下拉行、色点、配色点、配置行全部接上。
4. **色点放大**：hover `scale 1.15`（`GsHoverScale`），世界页色点 hover 出一圈白环。
5. **浮层改“从上落下”**：侧窗齿轮下拉、`?` 帮助卡按 `.esp-pop` 的 `translateY(-7px) + scale .985` 落下（`GsAnim.DropIn`）。
6. **子页签 Light/Rage** 换成三态过渡版（常态透明/灰字，hover 白字，选中 accent 14% 底 + 白字 + 2px 下划线）。

**配色 / 尺寸适配（之前是旧值）**
7. **侧栏 tab 配色错了**：HTML 里图标**恒为 accent**（未选中 85% 不透明、选中 100%）、文字**恒为白**。
   之前 C# 把未选中的图标和文字都涂成灰色，整列看着发灰 —— 这是“按钮颜色没适配”的主因，已改。
8. **顶栏 Save 按钮**补 1px 边框（`.nl-btn` 有 border），hover 时字色 `text-disabled → 白`。
9. **齿轮按钮** `radius 6`、字号 15、hover 出 `field` 底色（原来是 4 圆角 + 只变字色）。
10. **设置窗整块按 CSS 重排**：底色 `#090B12`（原来是主背景 `#060A12`）+ 1px `白 13%` 边框 + `radius 6`；
    标题条 40 → **32**，`✕` 改 20×20 `radius 4` + hover 白 5% 底；Logo 26px/ls2 → **23px / 800 / ls 4.5**；
    信息行 11px → **12.5px 行高 24**，值加粗；版权行 10px → **11.5px**。
11. **设置行 44 → 38 高**，下拉框统一 **152×26**（`.s-val`），`▾` 11px。
12. **动画速度滑条**按 `.sw-slider-box`：滑条 **112 宽**、右侧值改成 **26 宽 12px 的纯文字**（HTML 这里没有输入框外观）。
13. **样式色点 16 → 13px**，选中态补白环（`.sw-dot.on` 的双层 box-shadow）。
14. **行内齿轮 16 → 18px**、图标 13px（`.gear`），hover 白 8% 底 + 字变白。
15. **世界页下拉** 28 高 / 12.5 号字（`.wr .combo`），普通页保持 24 / 13。
16. **下拉选项**配色：选中 = accent 10% 底 + accent 字，hover = accent 14% 底 + 白字（原来是对白色 4%/6%）。
17. **滑条右侧值框**补 1px 边框，hover 边框转 accent 45%（`.slider-val:hover`）。
18. **空页提示**改居中 13px 灰字、80 高（`.page-panel .empty`）。
19. **侧栏图标** Combat 用 `✛`、Configs 用 `📁`（原来写成 `+` 和 `◈`）。
20. **窗口投影** 4 层 → 5 层、每层 0.11（更像 CSS `0 24px 60px rgba(0,0,0,.55)`）。

**文字顶出框（这轮重点排查的）**
21. **世界页每行标签**宽度改按“到右侧控件左缘”精确算，并加 `nowrap + 省略号`（`.wr .label` 就是 `text-overflow:ellipsis`）。
    之前标签拿的是整行宽度，长中文会直接压到滑条/开关/下拉上。
22. **普通页所有行标签**（开关行/下拉行/滑条行/子菜单行/物资过滤）也统一加省略号保护；
    **下拉预览文字**（`.combo .preview`）同样省略号，长选项不再溢出下拉框。

**新功能 / 结构补齐**
23. **配置页整页重写**（之前只有一行占位）：`— 我的物品` 标题 + 3 条配置卡（名称 14.5/600 + `1.0` accent 标签 + `最近修改` 时间 + `···` 三点菜单 + `加载` 主按钮 + `保存` 描边按钮）+ 底部居中 `市场 / 最近删除`。
24. **配置页专属顶栏** `#cfgTop`（`保存` ghost / `最后修改` 下拉 150×30 / `创建` primary）：只在配置文件页顶栏出现，其它页仍显示单个 Save。
25. **页面右侧 5px 细滚动条**（`.scroll-area` 的 `accent 38%` 圆头条），内容不超出时自动隐藏。
26. **开关行文字联动改事件驱动**：`GsSwitchBox.Visual` 回调，行标签不再靠每帧 `Update` 轮询（一页几十行时的无谓开销）。

改到的文件：`PreviewBootstrap.cs`、`MainContent.cs`、`Overlays.cs`、`GsControls.cs`、`GsCombo.cs`、`GsUI.cs`、`GsAnim.cs`、`UiFactory.cs`、`PreviewTheme.cs`。
`pwsh -NoProfile -File D:\Gamesense\_offlinecheck\check.ps1` → `OK: compiled clean`（只剩 TMP `enableWordWrapping` 过时警告，无害）。**引擎没启动，等你手动开。**

## 这一轮（滑条实时渲染 + 命中标记/命中音效归组）

**1. 滑条拖动时画面不实时（根因找到了）**
`GsSliderBox.Update()` 第一行是 `if (_hold || ...) return;` —— 拖动期间 `_hold` 是 `true`，于是整个 `Update` 直接跳过，
而唯一一次 `ApplyAt` 发生在按下那一瞬间（`hold` 回调里）。结果就是：**拖动时值框数字在变，但圆点和填充条停在按下的位置不动，松手才跳过去。**
这轮改了三处让它当帧就跟手：
- `SetValue()` 里 `_hold` 时直接 `_fracNow = _fracTarget; ApplyAt()`（同一帧就画到新位置）；
- `Update()` 不再整体 return，`_hold` 分支每帧对齐一次；
- `GsSliderDrag` 新增每帧 `Update`，按住期间直接读 `Input.mousePosition` 重算比例，不再只依赖 `OnDrag` 的事件频率
  （事件回调有时跟不上鼠标，看着就是一卡一卡的）。同时加了 `OnDisable` / 松开按键时的 `_hold` 复位，避免偶发卡在"按住"状态后再也没有缓动。

**2. 命中标记 / 命中音效 两个齿轮面板的内容对调了**（HTML 与 Unity 两侧一起改）
- **命中标记（hitmark）** 现在是标记类四项：`3D 标记`、`伤害标记`（色点 + 开关）、`颜色`、`命中颜色`（色点，命中颜色是双色点）。
- **命中音效（hitsnd）** 现在是音效类四项：`爆头`、`身体命中`、`击杀音效`（材质下拉 Wood/Glass/Metal/Disabled）+ `音量`（0–100%，默认 76%）。
- 改的位置：`index.html` 的 `GEAR_SPECS.hitmark / .hitsnd`（第 2128 行起），`GsGearPanel.cs` 的 `Spec("hitmark") / Spec("hitsnd")`。

**3. 顺手两处**
- 侧栏「配置文件」图标从 `📁` 改回 `◈`：Segoe UI Symbol 里没有 emoji 字形，Unity 侧会渲染成一个空心方块（你在截图里看到的那个蓝方块）。
- 世界页「移除效果」那类多选行的预览文字走 `Ellipsis`，长文案（`闪光, 烟雾渲染, 后处理`）不再顶出下拉框。

改到的文件：`GsControls.cs`、`GsGearPanel.cs`、`PreviewBootstrap.cs`、`05_UI_Preview/index.html`。
`OK: compiled clean`。引擎没启动。

> 提醒：`.cs` 是在 Unity 外部改的，**切回编辑器后先等它自动编译完（右下角进度条转完）再点 Play**，否则跑的还是旧程序集——上一张截图里「战斗」图标还是 `+`、配置图标还是方块，就是没重编译的表现。

## 补：暴力 / 演技 互斥锁定（HTML 有、Unity 漏了）

**症状**：在暴力页把「启用自瞄」打开，切回演技页，VS Code 里整页会置灰并弹出锁定提示，Unity 里该点还能点、改还能改。

**原因**：`index.html` 第 1323–1332 行有一段 `syncCombatLock()`——
暴力子页里只要有任意一个 `.switch.on`，就给演技子页加 `.locked`、给演技子页签加 `.muted`。
C# 这边 BuildCombat 只写了注释「lock-note 只在暴力页开启时才出现」，**实际代码一行都没实现**。

**现在补齐（照 CSS 282–290 行逐条对）**：
- `.subpage.locked .lock-note{...}` → 演技页顶部加整宽提示条：accent 8% 底 + accent 35% 边框 + 圆角 6 + padding 8/10，
  文字 12.5px accent（中英都有文案），平时 `SetActive(false)` 不占位，出现时把两列内容整体下推 44px；
- `.subpage.locked .row, .slider-row{opacity:.35;pointer-events:none}` → 给演技页内容挂 `CanvasGroup`：`alpha .35` + `blocksRaycasts/interactable = false`；
- `.subpage.locked .card-head{color:accent;opacity:.8}` → 两张卡片的标题转 `AccentA(0.8)`，解锁后回 `white .5`；
- `.subtab.muted{opacity:.55}` → 演技子页签 `CanvasGroup.alpha = .55`。

触发是事件驱动：订阅暴力页那 15 个开关的 `Visual` 回调（`GsSwitchBox.Toggle/SetOn` 里已在触发），
**没有每帧轮询**。文件：`UI/MainContent.cs`（`ToggleRow` 改为返回 `GsSwitchBox`、`SubTabBox.SetMuted`、新增 `GsCombatLock`、`BuildCombat` 重排）。
`OK: compiled clean`。
