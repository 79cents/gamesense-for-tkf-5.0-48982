# Unity 侧 UI 重写 · 验收说明

日期：2026-12-12
目标：让 `06_Preview_Unity` 里 Play 出来的界面，尽量 1:1 接近 `06_UI_Preview_Web/index.html` 的浏览器效果。

---

## 本轮（12-12 晚）：补缺口 + 全中文 + 呼出键 + 目录整理

推平重建那一轮（下面第二节起）把骨架立起来了，但验收时发现七处"看着有、其实没接"。这一轮全部补齐，
现在 **32 个脚本 / 9,524 行**，编译 clean、结构审计 8 项全绿。

### 1. 顶栏「保存」是空壳

点下去 Console 只打一行"预览稿未接实际存档"，右上角也没有通知卡片。网页版真值是 `persist()` 写盘 + `notify()`。

新增 `App/GsConfigIO.cs`（208 行）：

- 只存**有状态的控件**（开关 187 / 滑条 51 / 单选 34 / 多选 10 / 色点 1 = 283 项），齿轮项不存（网页也不存）
- key 用 `页.块.列.卡.行` 五级数字坐标，不用行文字 —— 切语言不会错位
- 落盘 `Application.persistentDataPath/Gamesense/default.cfg`，纯文本可记事本查看
  （实际路径 `C:\Users\<你>\AppData\LocalLow\DefaultCompany\06_Preview_Unity\Gamesense\default.cfg`）
- `GsBootstrap.Boot` 建窗前 `Load()`，开机套回上次状态
- 接了四处：顶栏 ▣ 保存、配置页工具栏「保存」、配置页每行「保存」、开机载入
- 失败弹「保存失败。」不再静默

自检：283 项路径全部唯一、滑条值都在 min-max 内、多选勾选长度与选项数一致，0 问题。

### 2. 功能简介只有 242 条，且中英串表

网页 309 条，Unity 只抓到 242 条。根因是提取器用一条正则把 `TIPS` 的 `en:{...}` 和 `zh:{...}` 混在一起抓，
后面的 zh 覆盖前面的 en —— 英文模式下会冒出中文简介。

改成 `_tips_block()` 分块抓，schema 导出 `tips`（中）+ `tips_en`（英）两张表，
`GsI18n.Tip(key)` 按当前语言选表、缺了互退。现在 **309 / 309**，补齐 67 条。

交互也照网页重做：触发区从整行收窄到 label（行右侧开关滑条不再误触）、悬停 0.45s 才弹、
淡入 0.12s 带 2px 上移、淡出 0.10s 从当前 alpha 起算、样式对齐 `.tip`（圆角 6 / rgba(9,11,17,.97) / 1px 边框）。

### 3. 视角页右侧的交互式 ESP 预览整块没写

网页 `透视绘制` 页右栏有 300×500 的预览侧窗，24 个元素点了就真画。Unity 侧一直缺。

新增 `App/GsEspPreview.cs`（720 行）：24 个标记层（主要 6 / 标记 14 / 物品 4）+ 骨骼 12 段折线 + 8 个关节，
齿轮下拉 5 项动画开关（残影 / 脉冲 / 扫描线 / 抖动 / 淡入淡出）、帮助卡、底部「管理元素」面板。
角色图从 HTML 的 base64 解出（`Resources/esp_model.png`，90,744 字节，250×383）。
只在透视页出现，切页自动关。

### 4. 齿轮面板三类控件不显示

| 现象 | 根因 |
| --- | --- |
| 手雷预测前 3 行（破片/烟雾/闪光弹）整行空白 | `"multi"` 在 `GearSpec.Kind` 里落到 `default: Plain`，而 `GsGearPop` 的 switch 没有 `Plain` 分支 → 整行不画 |
| 「铁片标记」「3D 框」「伤害数字」右侧的开关没了 | `col` 行只读 `v`（主色值），`sw`/`on` 两个字段没解析，`GearSpec` 连字段都没有 |
| 「命中颜色」只画出一个色点 | `v2`（第二色点）没解析 |

修完：`GearSpec` 补 `V2/Sw/On/Checked` 四个字段；`GsGearPop` 加 `multi` 分支（142px 宽，对齐 `.gear-pop .combo[data-multi]`）；
`col` 行按网页顺序从右往左摆 开关 → 第二色点 → 主色点，换色抽成 `CycleColor()` + 六色 `Palette`。

顺带对齐多选三处口径：分隔符 `·` 改逗号、空选显示 `Select`、勾选超两项折叠成「前两项, +N」。

### 5. 侧栏分组标题不跟语言

`GAME` / `VISUALS` / `MISC` / `CONFIG` 四个标题在中文模式下不动。schema 里 `groupGame` 这些 key 一直都在，
`GroupDef` 也有 `Key` 字段，`I18N.zh` 里也有译文 —— 就差 `GsChrome.cs` 建标题那行没查表：

```csharp
// 原来
gt.text = s.Groups[t.G].Text;
// 现在
gt.text = GsI18n.T(s.Groups[t.G].Key, s.Groups[t.G].Text);
```

现在显示 游戏 / 视觉 / 杂项 / 配置。

### 6. 全中文适配审计

按 VS Code 中文版的思路查了一遍：

- `I18N.en` / `I18N.zh` 各 **597** 条，key 完全对齐，缺 0
- 页面 `data-i18n` 引用 **470** 个，缺 key 0
- `OPT_ZH` 补齐 `Left` / `Right` / `Auto`（「吸附到屏幕边缘」下拉在中文态显示英文）
- 修：轴弹窗标题兜底硬编码英文、多选空态与兜底预览没走 `Opt()`
- 修：提取器把 `<span class="preview">` 里的中文原文直接存进 schema 当初始值（覆盖 / 云层 / 关闭 / 全部移除 / 狙击准星,穿透 五条），
  改成按 `data-index` 从英文选项名取，schema 里中文 preview 从 6 条降到 0
- **有意保留英文**：品牌 `Gamesense` / `best cheat`、键帽名、枪弹型号、`Scav`/`Boss`/`BTR`/`HUD` 这类塔科夫术语、ESP 演示人名

### 7. 呼出键与游戏内光标

- 呼出键 Insert 不灵：笔记本小键盘 NumLock 打开时发的是 `Keypad0` 而不是 `Insert`。改成 **F12 主键 + Insert 备用**
- **全工程原先零 Cursor 处理** —— 编辑器里看不出来，进游戏必挂：EFT 把鼠标锁在准星上，窗口弹出来拖不动点不着。
  `SetVisible` 开窗记下原状态并解锁、关窗还原；`GsDriver.LateUpdate` 帧末持续压住（EFT 的 `CursorController` 每帧都会锁回去）
- 关主窗时一并收掉所有浮层，原来关了再开会叠着上一轮的弹层

### 8. 功能简介关窗残留

关菜单后简介还留在屏幕上（关之前鼠标停在简介上）。根因：`GsTip` 挂在常驻节点上不归主窗管，
`PointerExit` 又只在鼠标移动时触发，按 F12 时鼠标没动过。

修：`GsTip` 记住宿主控件，`LateUpdate` 每帧确认宿主还在不在，没了立刻收；`CloseFloatingLayers()` 里也主动 `Hide()` 一次。
这条同时管住了切页 / 切语言重建 / 卡片联动重建三种情况。

### 9. 目录整理

- 33 张自动截图 + 截图脚本 + 作废清单 → `_backup\web_screens_2026-12-12\`（53 个文件）
- `06_UI_Preview_Web` 现在只剩 `index.html` / `ui_schema.json` / `README.md`
- 验收方式改为：代码审查 + `check.ps1` 编译 + `audit.ps1` 结构审计

### 当前数字

| 项 | 值 |
| --- | --- |
| `index.html` | 491,411 字节 / 6,157 行 |
| `ui_schema.json` | 170,152 字节（166 KB） |
| 页 / tab / 子页签 / 卡 / 行 | 9 / 10 / 16 / 56 / 302 |
| I18N 中英 | 597 / 597 |
| 选项翻译 / 功能简介 | 159 / 309（中英各一份） |
| 齿轮面板 / 项 | 15 / 66 |
| Unity 脚本 | 32 个 / 9,524 行 |

### 还没做（预览工程做不了）

接插件本体时才能处理，`06_Preview_Unity` 里没有 EFT 程序集引用：

- **Esc 冲突**：EFT 自己也监听 Esc，关菜单时会同时弹游戏的暂停菜单
- **输入穿透**：菜单开着时鼠标点击会传给角色（开枪 / 走动）
- **存档路径**：从 `Application.persistentDataPath` 改到 `BepInEx\config\Gamesense\`

---

## 一、这轮改了什么（推平重建，12-12 白天）

原来是 15 个手写脚本、约 4,400 行，功能行、卡片、页签全部硬编码在 C# 里。
HTML 一共 309 条功能行、56 张卡、16 个子页签，硬编码必然对不上，而且 HTML 一改就得跟着改一遍。

所以**整个 `Assets/Gamesense` 推平重建**，改成数据驱动：

```
index.html  ──(Python 提取器)──▶  ui_schema.json  ──(Unity 通用渲染器)──▶  界面
```

- 结构、文案 key、控件参数、齿轮配置、轴行弹窗、悬停提示，全部从 HTML 抽成 `ui_schema.json`（142 KB）。
- Unity 只负责"拿到数据怎么画"，不再关心具体是哪一行。
- 以后 HTML 改了，重跑一次提取器 + 换掉 Resources 里的 json 就同步，不用改 C#。

旧代码完整备份在：`D:\Gamesense\_backup\unity_gamesense_2026-12-12\`
旧版验收文档：`D:\Gamesense\_backup\README_验收_2026-12-11_旧版.md`

---

## 二、文件结构（22 个文件 / 3,813 行）

```
Assets/Gamesense/
├─ Core/                 基础层
│  ├─ GsTheme.cs         全部 CSS 真值（颜色/尺寸/字号/时长），改外观只改这里
│  ├─ GsEase.cs          缓动曲线（cubic-bezier(.22,1,.36,1) = OutQuint）
│  ├─ GsTween.cs         补间引擎，所有时长自动除以 AnimSpeed
│  ├─ GsSprites.cs       程序化贴图：圆角九宫格 / 圆 / 圆环 / 柔边阴影
│  ├─ GsFonts.cs         运行时把 ttf 转 TMP 动态字体，segoeui + Deng + seguisym
│  ├─ GsJson.cs          极简 JSON 解析（不引第三方库）
│  ├─ GsSchema.cs        json → 内存模型（Page / Card / Row / GearSpec …）
│  ├─ GsI18n.cs          中英切换，英文查 en 表，中文查 zh 表 + 下拉 OPT_ZH
│  └─ GsUI.cs            建节点工具 + 指针事件汇总（GsPointer）
├─ Widgets/              控件
│  ├─ GsSwitch.cs        30×17 开关，圆钮 1.5→14.5px，.28s
│  ├─ GsSlider.cs        3px 轨道 + 11px 白点 + 46×23 数值框，可拖
│  ├─ GsCombo.cs         下拉 + 全局弹层（单选/多选都支持）
│  ├─ GsMisc.cs          动作按钮 .act / 齿轮 .gear / 色点 .dotcol / 箭头 .chev / 悬停提示
│  └─ GsScroll.cs        竖向滚动 + 3px 自绘滚动条
├─ Build/                组装
│  ├─ GsRowFactory.cs    一行（row / wr / slider-row 三种布局）
│  ├─ GsCardFactory.cs   一张卡（head 绝对定位 + body 圆角深底）
│  ├─ GsPageFactory.cs   一页（子页签条 + 两列卡片 + 滚动）
│  └─ GsChrome.cs        左侧导航 + 顶栏（Save / 搜索 / 设置）
├─ App/
│  ├─ GsWindow.cs        窗口总装：阴影、圆角底、拖动、入场、页面切换
│  ├─ GsPops.cs          齿轮弹层 + 轴行弹窗（物资感知 / 声音指示）
│  ├─ GsSettings.cs      设置面板（语言 / 动画速度 / 界面缩放）
│  └─ GsBootstrap.cs     运行时入口 + Insert 呼出
└─ Resources/
   ├─ ui_schema.json     ← 界面数据（从 HTML 生成，142 KB）
   ├─ Fonts/             Deng.ttf / segoeui.ttf / seguisym.ttf
   └─ Icons/
```

---

## 三、怎么验收

1. 打开 `D:\Gamesense\06_Preview_Unity`（Unity 6000.5.7f1）。
2. **新建一个空场景**（工程里现在只留着 TMP 官方示例场景，别在那些场景里 Play）。
3. 点 Play。
4. 主界面自动出现；按 **Insert** 或 **F6** 收起 / 呼出；**Esc** 依次关弹层 → 关窗口。

窗口固定 830×580，屏幕居中，按住空白处可拖动。

---

## 四、已经对齐的细节（可逐条对照 HTML）

**外壳**
- 830×580，圆角 7，底 `#060A12`，1px 外描边 `rgba(255,255,255,.04)`，柔边投影代替 box-shadow
- 入场 0.32s：透明 0→1 + 下移 6px→0

**侧栏（190 宽）**
- `Gamesense` 19px 字重 800 字距 1.5、`best cheat` 10px 字距 2
- 分组标题 GAME / VISUALS / MISC / CONFIG，12px、白 50%
- tab 170×31、圆角 5、图标 13px + 文字 14px、选中底色 `rgba(11,18,35,.55)`
- 切页时底色和文字色 0.28s 渐变，图标转 accent

**顶栏（高 50）**
- Save 按钮 100×30、圆角 4、底色 `#08090E`、12.5px 灰字，hover 变白
- 右侧搜索框 152×28 + 设置齿轮，两者不重叠
- 底边 1px 分隔线，下方留 10px

**卡片**
- `card-head` 绝对定位在左上，左偏移 12、高 20，前面 `◈` 10px accent
- body 底 `#050910`、1px `rgba(255,255,255,.03)`、圆角 6、内边距 8/12/10
- 卡与卡 12px；左右两列各 302 宽，按 buildPcols 的权重算法分列（和 HTML 同一套规则）

**行**
- 常规行 34 高、上下 5、标签 13.5px、行间 1px `#0A0F19`（首行无线）
- 开关行的标签：关＝灰 `#82858F`，开＝纯白（对应 CSS `.row:has(.switch)`）
- 世界页用紧凑变体：行高 31、标签 12.5px、间距 7、滑条 104 宽
- 滑条行：标签和轨道各占一半，右端 46×23 数值框
- 长文本一律单行 + 省略号，和 CSS 的 nowrap / ellipsis 一致

**控件**
- 开关 0.28s，轨道 `#060A12` ↔ `#0B1223`，圆钮 14px，关＝灰、开＝accent
- 滑条轨道 3px `#0B111C`，白点 11px，拖动吸附步进，数值 11px
- 下拉 24 高、最小 138 宽、底色 `#0A0F19`、圆角 4、13px、右侧 `▾`
- 动作按钮 `.act` 高 24、accent 16% 底 + 44% 描边、按下位移 1px
- 齿轮 18×18、圆角 3、hover 白底
- 弹层 0.16s 入场：透明 0→1 + 上移 4px→0

**页面**
- 子页签内边距 6×14、圆角 6、13px 字重 600；选中白字 + accent 14% 底 + 底部 2px 下划线
- 每页 0.30s 入场：透明 + 下移 10px + 缩放 .994→1
- 锁定态（战斗页 Light 在 Rage 开启时）：非注释行整体降到 35% 不透明，标题变 accent

---

## 五、这批还没做的（先说清楚）

1. **滑条数值框还不能手打数字** —— 目前只能拖。可编辑要接 TMP_InputField，下一批补。
2. **顶栏搜索框只有外观**（含 hover），没有真的过滤功能。
3. **配置页（configs）** 和 **设置面板内容**还没按 HTML 逐项对齐，目前是可用的简化版。
4. **右侧 ESP 预览窗**（透视绘制页那张人形图）没做。
5. **齿轮弹层的色点**点击只是循环几个预设色，没有取色板。
6. 描述文字的高度是按字数估算行数的，个别长句可能多留白或少留白——指出哪张卡，我按卡调。

---

## 六、改外观的正确姿势

- 颜色 / 尺寸 / 字号 / 动画时长 → 只改 `Core/GsTheme.cs`
- 某一类控件的结构 → 改对应的 `Widgets/Gs*.cs`
- 界面内容（文案、行、控件类型、齿轮配置）→ **不要改 C#**，改 `index.html` 后重跑：
  ```
  python C:\Users\Administrator\Doubao\chats\2026-12-10\new-chat-2\_export_schema.py
  ```
  再把新的 `ui_schema.json` 拷到 `Assets/Gamesense/Resources/`

---

## 七、离线编译校验

不启动 Unity 也能查语法错误：

```
pwsh -NoProfile -File D:\Gamesense\_offlinecheck\check.ps1
```

成功会输出 `OK: compiled clean`。当前状态：通过。
