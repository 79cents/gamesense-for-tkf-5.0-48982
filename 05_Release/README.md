# 05_Release · 发布打包

这里放的是**发布包的源**，不是产物。产物（zip）丢到 `D:\打包\gs正式版\` 去传群和云盘。

```
05_Release\
├── _package.ps1                 打包脚本
├── 1-先看这个 安装说明.txt       装之前看的
├── 3-装完怎么用.txt             装完看的
└── 4-出问题看这里.txt           出问题看的
```

## 打一版

```powershell
.\05_Release\_package.ps1
```

版本号从 `Plugin.cs` 读，说明书里的 `vX.Y.Z` 会被自动换成当前版本 ——
升版本不用手改说明书。dll 从 `02_Source\_work\Gamesense\bin\Debug\net10.0\` 取，
所以先编译再打包。

产物名字固定是 `Gamesense-v<版本>-正式版.zip`，落在 `D:\打包\gs正式版\`。

## 为什么源里不放 dll

放了就会不同步：工程改完重新编译，源里躺着还是上一次的 dll，
打出来的包跟实际跑的不是一个东西。现在每次打包都从编译产物现取。

## 为什么不打 pdb

`Gamesense.pdb` 里有源码绝对路径和行号。发给玩家没任何用，只是把本地目录结构漏出去。
`03_Build\` 里归档时才留 pdb，方便自己看堆栈。

## 包里的结构

玩家解压后看到的是这个顺序，文件名本身就是操作顺序：

```
Gamesense-v<版本>-正式版\
├── 1-先看这个 安装说明.txt
├── 2-把里面的东西拖进游戏文件夹\      ← 整个拖进游戏根目录，合并就行
│   ├── BepInEx\plugins\Gamesense\
│   │   ├── Gamesense.dll             客户端
│   │   ├── Jint.dll                  JS 加载器运行时
│   │   ├── Acornima.dll              JS 加载器解析器
│   │   ├── Items.json                感知的物品清单
│   │   ├── images\                   感知的图标（60 个）
│   │   ├── sounds\                   感知音效（2 个）
│   │   ├── shaders\                  模型上色 / 视觉环境 Shader
│   │   └── maps\                     地图底图（70 个，含各楼层 .raw、layers.txt、questpoints.txt）
│   └── SPT_Runtime\user\mods\Gamesense\
│       └── Gamesense.Server.dll      服务端（邮件给予 / 跳蚤行情）
├── 3-装完怎么用.txt
└── 4-出问题看这里.txt
```

`2-` 这一层已经把两边的目录都铺好了，玩家不用自己建文件夹 ——
这是压掉「放错层级」这个最高频问题的关键，改包结构时别把这个顺序打乱。

## 运行时资源从哪来

`_assets\`（**不入库**，约 195 MB）：`images\` 60 个、`Items.json`、`sounds\` 2 个、
`maps\` 70 个。图标和物品清单由 `_mapbuild\build_sense_assets.py` 生成，
地图底图由 `_mapbuild` 那套 `raw.ps1` / `toraw.py` 从游戏数据重建。
`_package.ps1` 直接从 `_assets\` 取，缺一个文件会直接报错停下，不会打出残缺的包。

服务端 dll 从 `02_Source\_work\Gamesense.Server\bin\Release\net10.0\` 取，
所以发版前要**两个工程都编译**：

```powershell
dotnet build 02_Source\_work\Gamesense\Gamesense.csproj -c Debug
dotnet build 02_Source\_work\Gamesense.Server\Gamesense.Server.csproj -c Release
```
