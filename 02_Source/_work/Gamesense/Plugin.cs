// Plugin.cs — Gamesense 主插件入口（BepInEx 5 / IL2CPP）
//
// 职责只有三件：
//   1. 把配置目录指到 BepInEx\config\Gamesense，挂上 UI 驱动节点
//   2. 菜单开着时拦掉 EFT 的玩家输入（否则点界面按钮会同时在游戏里开枪 / 走路 / 击发 Esc）
//   3. 提供 BepInEx 配置项（总开关、呼出键、诊断日志）
//
// 界面本身全部在 UI\ 下，不依赖 EFT 类型 —— 这样预览工程和插件能共用同一套代码。
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace Gamesense
{
    [BepInPlugin(Guid, "Gamesense", Version)]
    public sealed class Plugin : BasePlugin
    {
        public const string Guid = "com.gamesense.tarkov";
        public const string Author = "79c1nt";
        public const string Version = "0.5.1";

        public static ManualLogSource LogSource;

        static ConfigEntry<bool> _enabled;
        static ConfigEntry<string> _hotkeyMain;
        static ConfigEntry<string> _hotkeyAlt;
        static ConfigEntry<bool> _debugLog;
        static ConfigEntry<bool> _blockInput;

        static Harmony _harmony;

        public override void Load()
        {
            LogSource = Log;

            _enabled = Config.Bind("1. 通用", "Enabled", true,
                "总开关。关闭后不挂界面，也不拦输入。");
            _hotkeyMain = Config.Bind("2. 呼出", "HotkeyMain", "F12",
                "呼出 / 收起菜单的主键，填 Unity KeyCode 名称（F12 / Insert / Home …）。");
            _hotkeyAlt = Config.Bind("2. 呼出", "HotkeyAlt", "Insert",
                "备用呼出键。F12 在 Steam 里默认是截图键，留一个备用的。");
            _blockInput = Config.Bind("3. 交互", "BlockGameInput", true,
                "菜单打开时拦截游戏输入。关了之后点界面会在游戏里同时开枪 / 走动。");
            _debugLog = Config.Bind("4. 诊断", "DebugLog", false,
                "输出详细日志（schema 统计、每次呼出）。");

            if (!_enabled.Value)
            {
                LogSource.LogInfo("[Gamesense] 配置里已关闭，跳过加载。");
                return;
            }

            // 存档目录：%APPDATA%\Gamesense\cfg\*.cfg
            // 不用 BepInEx.Paths（IL2CPP 版的 Paths 类整体不可访问，CS0117），
            // 也不往游戏根目录建 —— 装到 Program Files 的机器没写权限。
            // %APPDATA% 是每用户目录，一定存在、一定可写、不需要管理员。
            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData)) appData = Environment.GetEnvironmentVariable("APPDATA");
                if (string.IsNullOrEmpty(appData)) throw new InvalidOperationException("拿不到 %APPDATA%");

                var root = System.IO.Path.Combine(appData, "Gamesense");
                var dir = System.IO.Path.Combine(root, "cfg");
                System.IO.Directory.CreateDirectory(dir);

                // 老版本存在 BepInEx\config\Gamesense 下，搬一次，别让玩家的配置凭空消失
                try
                {
                    var oldDir = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(Config.ConfigFilePath) ?? "", "Gamesense");
                    if (System.IO.Directory.Exists(oldDir))
                    {
                        foreach (var f in System.IO.Directory.GetFiles(oldDir, "*.cfg"))
                        {
                            var to = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(f));
                            if (!System.IO.File.Exists(to)) System.IO.File.Copy(f, to);
                        }
                    }
                }
                catch (Exception e) { LogSource.LogWarning("[Gamesense] 旧配置迁移跳过：" + e.Message); }

                Gamesense.UI.GsConfigIO.SetRoot(root);

                // 一份 cfg 都没有（新装、或者玩家手动清空）就从 dll 里放一份出厂默认出来。
                // 判据是文件而不是目录 —— 玩家常常只删了 default.cfg 而文件夹还在，
                // 按目录判断会以为「已经有配置了」直接跳过，结果他一份都没有、界面全回硬编码默认值。
                if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "default.cfg")))
                    Gamesense.UI.GsConfigIO.ReleaseDefault();

                // 身份无条件打印 —— 正式版和测试版混装时，这是日志里唯一能一眼看出装的是哪个的地方
                LogSource.LogInfo("[Gamesense] v" + Version + " by " + Author + "  配置目录：" + dir);
                if (_debugLog.Value) LogSource.LogInfo("[Gamesense] DebugLog 已开启");
            }
            catch (Exception e)
            {
                LogSource.LogWarning("[Gamesense] 配置目录创建失败，改用 persistentDataPath：" + e.Message);
            }

            // 呼出键写进 UI 层（UI 层不认识 BepInEx 配置，只认 KeyCode）
            Gamesense.UI.GsBootstrap.MenuKeys = new[]
            {
                ParseKey(_hotkeyMain.Value, KeyCode.F12),
                ParseKey(_hotkeyAlt.Value, KeyCode.Insert),
            };

            // 界面驱动
            try
            {
                Gamesense.UI.GsBootstrap.Attach();
            }
            catch (Exception e)
            {
                LogSource.LogError("[Gamesense] UI 挂载失败：" + e);
                return;
            }

            // 输入拦截
            _harmony = new Harmony(Guid);
            TryBlockInput();

            // 感知：挂钩死亡回调（记录尸体点；漏挂时由存活列表消失兜底）
            try { Gamesense.UI.GsSense.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 感知死亡挂钩异常：" + e.Message); }

            // 连锁开抽屉：打开文件柜抽屉时显示同一柜子的所有抽屉并自动搜索
            try { Gamesense.UI.GsCabinet.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 连锁开抽屉挂载异常：" + e.Message); }

            // 跳蚤市场快捷上架 / 快捷出售（移植 SPT-FastInFleaSell + LostMod 的出售选项）
            try { Gamesense.UI.GsFlea.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 跳蚤快捷上架挂载异常：" + e.Message); }

            // 视觉：FOV 覆盖（第三人称不需要补丁，走相机组件）
            try { Gamesense.UI.GsVisual.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 视觉 FOV 挂载异常：" + e.Message); }

            // 视觉环境：客户端时间 / 天气雾效 / 天空亮度 / 后处理
            try { Gamesense.UI.GsEnv.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 视觉环境挂载异常：" + e.Message); }

            // 启动即预加载模型/后处理 Shader bundle，进战局无需等待
            try { Gamesense.UI.GsChams.Init(); } catch { }

            // 倍镜 ESP：捕获 ScopeOverlayRenderer 实例以读取游戏生成的镜片遮罩
            try { Gamesense.UI.GsScopeMask.Install(_harmony); } catch { }

            // 地图空投落地监听
            try { Gamesense.UI.GsMap.Install(_harmony); } catch { }

            // 搜索增强：尸体自动搜索 + 搜索时右键菜单
            try { Gamesense.UI.GsSearchEnh.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 搜索增强挂载异常：" + e.Message); }

            // 物品背景：按基准价分档着色物品格
            try { Gamesense.UI.GsItemTint.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 物品背景挂载异常：" + e.Message); }

            // 杂项·微调：移除灌木减速
            try { Gamesense.UI.GsTweaks.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 移除灌木减速挂载异常：" + e.Message); }

            // 修理增强：右键列出全部修理方式 / 局内修理包修理
            try { Gamesense.UI.GsRepairEnh.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 修理增强挂载异常：" + e.Message); }

            // 快速归仓：仓库容器面板加「归仓 / 转移」按钮
            try { Gamesense.UI.GsQuickDeposit.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 快速归仓挂载异常：" + e.Message); }

            // 藏身处：瞬间完成建造/升级/生产 + 一键补材料
            try { Gamesense.UI.GsHideout.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 藏身处挂载异常：" + e.Message); }

            // 战局收益：战局内常驻 HUD + 结算界面显示本局最终收益
            try { Gamesense.UI.GsRaidValue.Install(_harmony); }
            catch (System.Exception e) { LogSource.LogWarning("[Gamesense] 战局收益挂载异常：" + e.Message); }

            // 崩溃兜底：managed 异常抛出来的那一刻先同步刷一次盘。
            // 异步队列在崩溃路径上大概率来不及跑完，native crash 更是拦不住 —— 那种只能靠 0.5 秒防抖窗口。
            try { Application.logMessageReceived += OnLogMessage; } catch { }

            LogSource.LogInfo("[Gamesense] v" + Version + " 已加载。呼出键 "
                              + _hotkeyMain.Value + " / " + _hotkeyAlt.Value);
        }

        public override bool Unload()
        {
            try { Application.logMessageReceived -= OnLogMessage; } catch { }
            try { Gamesense.UI.GsAutoSave.ForceSync(); } catch { }
            try { _harmony?.UnpatchSelf(); } catch { }
            return true;
        }

        static void OnLogMessage(string cond, string stack, LogType type)
        {
            if (type != LogType.Exception) return;
            try { Gamesense.UI.GsAutoSave.ForceSync(); } catch { }
        }

        // ---------------------------------------------------------------- 输入拦截

        static bool TryBlockInput()
        {
            var t = AccessTools.TypeByName("EFT.GamePlayerOwner");
            if (t == null)
            {
                LogSource.LogWarning("[Gamesense] 找不到 EFT.GamePlayerOwner，输入拦截未挂载"
                                     + "（菜单开着时点界面会同时传给角色）");
                return false;
            }

            // TranslateInput 是 GamePlayerOwner 把键鼠翻译成玩家动作的唯一入口。
            // 在它前面挡一刀，射击 / 移动 / Esc 全断，而且不影响游戏自己的其他 Update。
            var m = AccessTools.Method(t, "TranslateInput");
            if (m == null)
            {
                LogSource.LogWarning("[Gamesense] 找不到 GamePlayerOwner.TranslateInput，输入拦截跳过");
                return false;
            }

            var prefix = new HarmonyMethod(typeof(Plugin).GetMethod(nameof(BlockInputPrefix),
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic));
            _harmony.Patch(m, prefix);
            LogSource.LogInfo("[Gamesense] 输入拦截已挂载：GamePlayerOwner.TranslateInput");
            return true;
        }

        // Harmony Prefix：返回 false 就跳过原方法
        static bool BlockInputPrefix()
        {
            try
            {
                if (!_blockInput.Value) return true;
                var w = Gamesense.UI.GsWindow.Instance;
                if (w == null || !w.Visible) return true;

                // 菜单开着，或还有浮层没关 —— 游戏都不该收到输入
                return false;
            }
            catch
            {
                return true;   // 出任何异常都放行，宁可漏拦也不能把玩家卡住
            }
        }

        // ---------------------------------------------------------------- 小工具

        static KeyCode ParseKey(string s, KeyCode fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            try
            {
                var k = (KeyCode)Enum.Parse(typeof(KeyCode), s.Trim(), true);
                return (int)k == 0 ? fallback : k;
            }
            catch
            {
                LogSource.LogWarning("[Gamesense] 呼出键名无效：" + s + "，用 " + fallback);
                return fallback;
            }
        }
    }
}
