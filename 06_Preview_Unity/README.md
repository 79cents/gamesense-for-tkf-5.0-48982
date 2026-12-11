# 预览启动说明 / Preview Launch Guide

本工程是 **Unity 预览台**：不用建场景、不用挂对象，Play 后脚本自动建 Canvas 弹出菜单。
This Unity project is a preview stage: no scene to build, no object to wire.
Press Play and the script auto-builds the Canvas and shows the menu.

编辑器版本 / Editor version：**6000.5.7f1**（与游戏同版本 / same as the game）
工程路径 / Project path：`D:\Gamesense\06_Preview_Unity`

---

## 中文步骤

1. 打开 **Unity Hub**（你截图里这个窗口）。
2. 左侧选 **项目 / Projects**，点右上角 **添加 / Add**（不是"新建项目"）。
3. 选到文件夹 `D:\Gamesense\06_Preview_Unity` 这一层再确认——
   这层里面要能看到 `Assets`、`Packages`、`ProjectSettings` 三个文件夹。
4. 项目出现在列表，"编辑器版本"列显示 `6000.5.7f1`，点 **打开 / Open**。
   - 若 Hub 提示缺该版本：我们已装在 `D:\u\6000.5.7f1`，在 Hub 的
     **安装 / Installs** 里把它指过去；不要升级到 6.6。
5. 首次打开会导入资源并编译，等右下角进度条走完（可能几分钟），Console 无红错。
6. **不用新建或打开任何场景**。直接点顶部工具栏绿色 **▶ 播放键**，或按 `Ctrl+P`。
7. Game 视图里自动出现 Gamesense 菜单；测完再点一次 ▶ 停止。

## English Steps

1. Open **Unity Hub** (the window in your screenshot).
2. Go to **Projects**, click **Add** (top-right) — do **not** click New Project.
3. Select the folder `D:\Gamesense\06_Preview_Unity` itself; it must contain
   `Assets`, `Packages`, `ProjectSettings`.
4. The project appears; Editor version shows `6000.5.7f1`. Click **Open**.
   - If Hub says the version is missing: it is installed at `D:\u\6000.5.7f1`;
     point Hub's **Installs** to it. Do not upgrade to 6.6.
5. First open imports and compiles; wait for the progress bar to finish (a few minutes),
   no red errors in Console.
6. **No scene to open.** Click the green **▶ Play** button on the top toolbar,
   or press `Ctrl+P`.
7. The Gamesense menu appears in the Game view automatically; press ▶ again to stop.

---

## 常见问题 / Troubleshooting

- **Play 后菜单不出现 / Menu missing after Play**：先看 Console 红字；多半是首次
  编译还没跑完，等编译结束再 Play。
- **版本不一致弹窗 / Version mismatch prompt**：选"使用已安装的 6000.5.7f1 打开"，
  不要升级 / Choose the installed 6000.5.7f1, do not upgrade。
- **不要 / Never**：用 Hub 新建项目、单独添加 `Assets` 文件夹、或把工程复制到中文/带空格路径。
- 改完脚本编辑器会自动重编译；若卡在旧界面，先停 Play 再编译。
