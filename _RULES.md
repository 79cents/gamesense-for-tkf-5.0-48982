# Gamesense 项目文件规则

## 目录职责
- `01_References`：只读参考。禁止修改、删除，禁止往里写新代码。
- `02_Source\_work`：唯一写代码的地方。
- `02_Source\snapshots`：已验证可用的快照。只允许新建文件夹 + 完整复制，禁止修改已有快照。
- `03_Build`：编译输出，可随时清空。
- `04_Test`：部署与测试记录。
- `05_Release`：只从 snapshots 里最终的 final 版本打包。
- `06_UI_Preview_Web`：网页预览原型（单文件 index.html），定稿后落进 `Ui\*.cs`。
- `06_Preview_Unity`：Unity 预览工程，只改 `Assets\Gamesense` 下的脚本。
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

## 干活顺序
- 每次开工先读这份文件，再看 `00_Docs\02_项目大纲.md` 确认当前阶段。
- 改完 Unity 脚本先跑 `pwsh -File D:\Gamesense\_offlinecheck\check.ps1`，
  看到 `OK: compiled clean` 再让用户开引擎验收（不要在外部改完就让他 Play）。
