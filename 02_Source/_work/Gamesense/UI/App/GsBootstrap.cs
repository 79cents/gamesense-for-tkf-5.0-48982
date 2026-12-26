// GsBootstrap.cs — 插件版入口：由 Plugin.Load() 挂常驻驱动节点，第一帧才真正建窗
// 与预览版的差别：
//   1. 没有 [RuntimeInitializeOnLoadMethod]（插件在 Unity 启动后才加载，那个时机早过去了）
//   2. schema 从 dll 嵌入资源读，不走 Resources.Load
//   3. 建窗推迟到第一个 Update —— Plugin.Load() 时 TMP_Settings 还没初始化，
//      这时 CreateFontAsset 会失败，字体全空
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Gamesense.UI
{
    public static class GsBootstrap
    {
        static GsWindow _win;
        static bool _failed;

        // 呼出键。默认 F12 + Insert，Plugin.Load() 会按 BepInEx 配置覆盖。
        public static KeyCode[] MenuKeys = { KeyCode.F12, KeyCode.Insert };

        public static GsWindow Window { get { return _win; } }
        public static bool Ready { get { return _win != null; } }

        /// 由 Plugin.Load() 调用：挂一个常驻驱动节点，建窗交给它的第一个 Update
        public static void Attach()
        {
            if (_failed) return;
            var drv = new GameObject("~GsDriver");
            Object.DontDestroyOnLoad(drv);
            drv.AddComponent<GsDriver>();
            Debug.Log("[Gamesense] 驱动已挂载，等待第一帧建窗");
        }

        /// 真正建窗。失败返回 false 并记 _failed，之后不再重试（避免每帧刷日志）
        internal static bool Build()
        {
            if (_win != null) return true;

            var json = GsRes.Text("ui_schema.json");
            if (string.IsNullOrEmpty(json))
            {
                _failed = true;
                Debug.LogError("[Gamesense] ui_schema.json 读不到，菜单无法创建");
                return false;
            }

            UiSchema schema;
            try
            {
                schema = UiSchema.FromJson(json);
            }
            catch (System.Exception e)
            {
                _failed = true;
                Debug.LogError("[Gamesense] schema 解析失败：" + e);
                return false;
            }

            if (schema.Pages == null || schema.Pages.Count == 0)
            {
                _failed = true;
                Debug.LogError("[Gamesense] schema 里没有页面，检查提取器输出");
                return false;
            }

            GsI18n.S = schema;
            GsI18n.Lang = GsPrefs.GetString("gs_lang", "zh");   // 记住上次选的语言，首次给中文

            // 字体必须在建窗之前确认可用。
            // 2026-12-12 实测：字体拿不到时 TMP 会退回游戏默认字体，而那个的 fallback 链里挂着
            // [DON'T USE! SimSun-Chinese SDF]（图集不可读），中文每字刷一条警告，
            // 最后 EFT.LocalizationManager.UpdateFonts 清它时 native crash。
            // 所以宁可整个菜单不出现，也不能把游戏的字体链卷进来。
            var font = GsFonts.Main;
            if (font == null)
            {
                _failed = true;
                Debug.LogError("[Gamesense] 系统字体建不出来，放弃建窗（避免触发游戏的坏字体资产）");
                return false;
            }

            // 字体不含中文时必须切英文：中文走 TMP 全局 fallback 会碰到
            // [DON'T USE! SimSun-Chinese SDF]，进而触发游戏本地化流程的 native crash。
            if (!GsFonts.HasCjk && GsI18n.Lang == "zh")
            {
                GsI18n.Lang = "en";
                GsPrefs.SetString("gs_lang", "en");
                GsPrefs.Save();
                Debug.LogWarning("[Gamesense] 字体不含中文字形，界面强制英文（" + GsFonts.Source + "）");
            }

            try
            {
                // 上次用的是哪份就读哪份；那份被玩家删了退回 default。
                // 两份都不在（首次安装）时 Load 会在 File.Exists 那步 return 0，
                // 界面回落到 schema 里的默认值 —— 是个能正常开机的状态，不是崩溃。
                var last = GsPrefs.GetString("gs_last_cfg", GsConfigIO.DefaultName);
                if (string.IsNullOrEmpty(last) || !GsConfigIO.Exists(last)) last = GsConfigIO.DefaultName;
                int n = GsConfigIO.Load(last);
                GsConfigs.Cur = last;
                Debug.Log("[Gamesense] 启动载入配置：" + last + "（" + n + " 项生效）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 配置载入失败（不影响使用）：" + e.Message);
            }

            // 菜单缩放 / 强调色要在建第一张画布之前套上，否则进游戏永远是 100% + 默认蓝，
            // 得点一次设置按钮（SyncState）才跳回自己选的值。
            GsSettings.ApplySavedPrefs();

            _win = GsWindow.Create(schema);
            if (_win == null)
            {
                _failed = true;
                Debug.LogError("[Gamesense] 窗口创建失败");
                return false;
            }

            // ESP 画布挂在字体确认可用之后建：它里面的文字控件跟菜单走同一套 TMP 字体，
            // 字体没就绪就建，框会先出来、字全是空白。
            GsEsp.Init();
            GsSense.Init();
            GsCabinet.Init();
            GsFlea.Init();
            GsVisual.Init();
            GsEnv.Init();
            GsFps.Init();
            GsAmmoHud.Init();
            GsRaidValue.Init();
            GsScriptManager.Init();

            var _ = GsHotkeys.Inst;              // 绑定按键的运行时派发（菜单关着也生效）
            Debug.Log("[Gamesense] UI 就绪：" + schema.Pages.Count + " 页 / " + schema.Tabs.Count + " tab"
                      + " / 语言=" + GsI18n.Lang);

            // 启动动画。它会先把窗口压下去，5.2 秒后 OnDestroy 里再把窗口交回来，
            // 所以玩家进游戏看到的顺序是：暗幕 + GS 变 Game sense → 菜单自己出现。
            GsSplash.Play();
            return true;
        }
    }

    // 帧末统一收口要排在所有游戏相机/倍镜更新器之后：EFT 的 OpticCameraUpdaterRs.LateUpdate
    // 会更新光学相机位姿/FOV，若驱动先跑，开镜过渡与切倍率时 ESP 会拿到上一帧矩阵，
    // 表现为开镜那几帧框/骨骼整体跳一下或错位。
    [DefaultExecutionOrder(20000)]
    public class GsDriver : MonoBehaviour
    {
        static bool MenuKeyDown()
        {
            var keys = GsBootstrap.MenuKeys;
            if (keys == null || keys.Length == 0) return Input.GetKeyDown(KeyCode.F12);
            for (int i = 0; i < keys.Length; i++)
            {
                if ((int)keys[i] == 0) continue;
                if (Input.GetKeyDown(keys[i])) return true;
            }
            return false;
        }

        void Update()
        {
            GsPerf.BeginUpdate();
            UpdateCore();
            GsPerf.EndUpdate();
        }

        void UpdateCore()
        {
            if (!GsBootstrap.Ready)
            {
                // 建窗失败就彻底停手，不再每帧重试
                if (!GsBootstrap.Build()) { enabled = false; }
                return;   // 刚建好这一帧不处理按键，免得同一次 F12 又把它关掉
            }

            // 实体快照每 0.1 秒自己节流，这里每帧调一下就行。
            // 放在启动动画检查之前：动画期间也得扫，否则动画一结束 ESP 会空一帧。
            long pt0 = Stopwatch.GetTimestamp();
            GsWorld.Tick(Time.unscaledTime);
            GsPerf.Mark(GsPerf.SlotWorld, pt0);

            // 地图自己 0.25 秒认一次图，换图时才重载底图纹理。
            pt0 = Stopwatch.GetTimestamp();
            GsMap.Tick(Time.unscaledTime);
            GsPerf.Mark(GsPerf.SlotMapTick, pt0);

            // 感知：触发键/自动扫描/景深脉冲（用 unscaled 时间，暂停界面里也维持）
            pt0 = Stopwatch.GetTimestamp();
            GsSense.Tick(Time.unscaledDeltaTime);
            GsPerf.Mark(GsPerf.SlotSenseTick, pt0);

            // 连锁开抽屉：自动搜索链（面板没开时空转）
            GsCabinet.Tick(Time.unscaledDeltaTime);

            // 跳蚤市场快捷上架：悬停一键上架 / 按住显示价格
            GsFlea.Tick(Time.unscaledDeltaTime);

            // 视觉页：FOV 开关/滑条与第三人称相机
            GsVisual.Tick(Time.unscaledDeltaTime);

            // 视觉页：帧率显示（角落 FPS 文本）
            GsFps.Tick(Time.unscaledDeltaTime);
            GsTraderScroll.Tick(Time.unscaledDeltaTime);
            GsSearchEnh.Tick(Time.unscaledDeltaTime);
            GsItemTint.Tick(Time.unscaledDeltaTime);
            GsAmmoHud.Tick(Time.unscaledDeltaTime);
            pt0 = Stopwatch.GetTimestamp();
            GsChams.Tick(Time.unscaledDeltaTime);
            GsPerf.Mark(GsPerf.SlotChams, pt0);
            GsEnv.Tick(Time.unscaledDeltaTime);
            GsRaidValue.Tick(Time.unscaledDeltaTime);
            GsQuickDeposit.Tick(Time.unscaledDeltaTime);
            GsHideout.Tick(Time.unscaledDeltaTime);

            // JS 加载器：每帧派发 onTick（单脚本异常/超时只停用它自己，不拖累这一帧）
            pt0 = Stopwatch.GetTimestamp();
            GsScriptManager.Tick(Time.unscaledDeltaTime);
            GsPerf.Mark(GsPerf.SlotScript, pt0);

            // 启动动画期间不响应呼出键和 Esc：窗口这时候是关着的，
            // 让它中途弹出来会和动画的淡出叠在一起。
            if (GsSplash.IsPlaying) return;

            if (MenuKeyDown())
            {
                var w = GsWindow.Instance;
                if (w == null)
                {
                    Debug.LogWarning("[Gamesense] 收到呼出键，但窗口实例为空（重建中？）");
                }
                else
                {
                    w.Toggle();
                    Debug.Log("[Gamesense] 呼出键命中 -> " + (w.Visible ? "呼出" : "收起"));
                }
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (GsCtxMenu.IsCapturing) return;                              // 右键小菜单正在等按键
                if (GsKeyCap.IsCapturing) return;                              // 弹层内嵌胶囊正在等按键（它自己处理 Esc）
                if (Time.unscaledTime - GsKeybinds.LastEscAt < 0.05f) return;   // Esc 刚被快捷键窗口用来取消等待
                if (GsItemBrowser.IsOpen) { GsItemBrowser.Hide(); return; }    // 物品浏览窗层序最高，先关它
                if (GsPrompt.IsOpen) { GsPrompt.Close(); return; }             // 输入弹窗（配置/脚本重命名）
                if (GsPopup.IsOpen) { GsPopup.Hide(); return; }
                if (GsCtxMenu.IsOpen) { GsCtxMenu.Hide(); return; }
                if (GsKeybinds.IsOpen) { GsKeybinds.Hide(); return; }
                if (GsSettings.IsOpen) { GsSettings.Hide(); return; }
                if (GsColorPop.IsOpen) { GsColorPop.Hide(); return; }
                if (GsGearPop.IsOpen) { GsGearPop.Hide(); return; }
                if (GsAxisPop.IsOpen) { GsAxisPop.Hide(); return; }
                if (GsEspPreview.CloseTopLayer()) return;
                var w = GsWindow.Instance;
                if (w != null && w.Visible) w.SetVisible(false);
            }
        }

        void LateUpdate()
        {
            GsPerf.BeginLate();
            try { LateUpdateCore(); }
            finally { GsPerf.EndLate(); }
        }

        void LateUpdateCore()
        {
            // EFT 的 CursorController 每帧都会把光标锁回准星。只在开窗那一刻设一次会被它盖掉，
            // 表现就是菜单弹出来了、鼠标却拖不动点不着。所以在帧末持续压住，直到窗口关闭。
            if (!GsBootstrap.Ready) return;

            // 视野压在帧末：相机位姿和游戏自己的 FOV 重算都跑完，这里写才不会被盖掉
            GsVisual.LateTick();
            GsEnv.LateTick();

            // ESP 跟着帧末走：这一帧的相机矩阵已经算完，画出来的框不会慢一帧。
            // 菜单开不开都画，只是菜单 sortingOrder 更高会把它压住。
            long pt0 = Stopwatch.GetTimestamp();
            GsEsp.Draw();
            GsPerf.Mark(GsPerf.SlotEsp, pt0);

            pt0 = Stopwatch.GetTimestamp();
            GsSense.Draw();
            GsPerf.Mark(GsPerf.SlotSenseDraw, pt0);

            pt0 = Stopwatch.GetTimestamp();
            GsMap.Draw();
            GsPerf.Mark(GsPerf.SlotMapDraw, pt0);

            GsScriptManager.LateDraw();

            var w = GsWindow.Instance;

            // 菜单没开：每帧兜底，确认我们那份 EventSystem 没在背后占着 current。
            // 它占着却在 Process() 里提前 return 的话，游戏 UI 就等于没有输入模块 ——
            // 仓库格子拖不动、背包右键菜单跑到左下角，都是这个造成的。
            if (w == null || !w.Visible)
            {
                if (UnityEngine.EventSystems.EventSystem.current == GsUI.OwnEventSystem)
                    GsUI.SleepEventSystem();
                return;
            }

            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            // 进图之后 EFT 会把自己的 EventSystem 停掉，EventSystem.current 变 null，
            // uGUI 从此没人派发事件 —— 菜单能弹、鼠标点不着。每帧确认一次，丢了就抢回来。
            if (UnityEngine.EventSystems.EventSystem.current != GsUI.OwnEventSystem)
                GsUI.ClaimEventSystem();
        }

        void OnDestroy()
        {
            // 插件被卸载/重载时把客户端时间、天气、环境光、后处理全部还原
            try { GsEnv.ResetAll(); } catch { }
            try { GsSkeletonWorld.Shutdown(); } catch { }
            try { GsScriptManager.Shutdown(); } catch { }
        }
    }
}
