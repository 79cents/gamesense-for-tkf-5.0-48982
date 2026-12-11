# Gamesense 资源目录约定

本目录存放**代码画不出来、需要图片/字体文件**的外置资源，由运行时直接加载，
不写死在代码里，方便单独替换、打包和检查。

## 目录

```
Resources/
├── Icons/      # 图标 PNG（齿轮、搜索、各功能/侧栏图标、开关箭头等）
└── Fonts/      # 字体文件（TMP 用的 .ttf/.otf，解决缺字形）
```

## 加载方式（预览工程 / 最终插件通用）

Unity 会自动收集名为 `Resources` 的文件夹，运行时按相对路径加载，**不带扩展名**：

```csharp
// 图标 Sprite
var icon = Resources.Load<Sprite>("Icons/gear");

// 字体
var font = Resources.Load<TMP_FontAsset>("Fonts/msyh");
```

图标在 UI 里用 `Image.sprite = icon;` 赋值，不要再用 ASCII 字符（+/#/≡/● 等）
长期占位——ASCII 仅用于字体未就绪前的兜底显示。

## 命名约定

- 全小写 + 连字符：`gear.png`、`search.png`、`player-esp.png`，不要空格和大写。
- 一张图一个用途，不要把多图标拼进一张大图再切。
- 透明背景 PNG，建议 2x 分辨率导出（显示尺寸的 2 倍）。

## 最终 BepInEx 插件打包说明

回灌游戏后，Resources 内资源会被打进 DLL 或随包目录；若要**免打包热替换**，
可改放插件外置目录（如 `BepInEx/plugins/Gamesense/Icons/`），用 `File.ReadAllBytes`
+ `Sprite.Create` 加载。两条路线二选一，预览阶段统一走 Resources 即可。

## 当前占位状态

- 侧栏/顶栏图标、齿轮、搜索等暂用 ASCII 字符兜底；
- 字体暂用内置 LiberationSans，缺字形（▾/✓/emoji）问题待接入 Resources/Fonts 后统一解决。
