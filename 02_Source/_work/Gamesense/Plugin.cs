using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace Gamesense;

[BepInPlugin("com.gamesense.tarkov", "Gamesense", "0.1.0")]
public sealed class Plugin : BasePlugin
{
    public const string Guid = "com.gamesense.tarkov";
    public const string Version = "0.1.0";

    public static ManualLogSource LogSource;

    private static ConfigEntry<bool> _enabled;
    private static ConfigEntry<string> _hotkey;
    private static ConfigEntry<int> _sortingOrder;
    private static ConfigEntry<bool> _debugLog;

    private static Harmony _harmony;
    private static Ui.UiHost _host;
    private static bool _errShown;

    public override void Load()
    {
        LogSource = Log;
        _enabled = Config.Bind("1. 通用", "Enabled", true, "总开关。关闭后框架不再管理 Canvas 与呼出。");
        _hotkey = Config.Bind("1. 通用", "Hotkey", "Insert", "呼出/收起菜单的按键（KeyCode 名称）。");
        _sortingOrder = Config.Bind("3. 渲染", "SortingOrder", 30000, "主 Canvas 渲染层级，越大越靠前。");
        _debugLog = Config.Bind("4. 诊断", "DebugLog", false, "输出详细调试日志。");

        Ui.SettingsState.Bind(Config);

        _host = new Ui.UiHost();
        _harmony = new Harmony(Guid);

        // 主驱动：TarkovApplication.Update 在应用全程存在（主菜单 / 藏身处 / 战局均每帧调用），
        // 保证任意界面按 Insert 都能呼出。GamePlayerOwner.LateUpdate 仅战局内存在，作为兜底补充。
        bool patchedGlobal = TryPatch(typeof(EFT.TarkovApplication), "Update", nameof(OnAppUpdate));
        bool patchedPlayer = TryPatch(typeof(EFT.GamePlayerOwner), "LateUpdate", nameof(OnPlayerLateUpdate));

        if (!patchedGlobal && !patchedPlayer)
        {
            LogSource.LogError("[Plugin] 找不到可挂载的每帧回调，UI 帧驱动未挂载。");
        }
        else
        {
            LogSource.LogInfo($"[Plugin] Gamesense v{Version} 已加载。全局驱动={patchedGlobal}，战局兜底={patchedPlayer}。");
        }
    }

    private bool TryPatch(Type owner, string method, string callback)
    {
        try
        {
            var m = AccessTools.Method(owner, method);
            if (m == null)
            {
                LogSource.LogWarning($"[Plugin] 找不到 {owner.Name}.{method}，跳过。");
                return false;
            }
            _harmony.Patch(m, null, new HarmonyMethod(typeof(Plugin), callback));
            return true;
        }
        catch (Exception ex)
        {
            LogSource.LogError($"[Plugin] 挂载 {owner.Name}.{method} 失败：{ex.Message}");
            return false;
        }
    }

    private static void OnAppUpdate() => TickFrame();

    private static void OnPlayerLateUpdate() => TickFrame();

    private static void TickFrame()
    {
        try
        {
            if (!_enabled.Value) return;

            if (!_host.IsReady)
            {
                _host.EnsureBuilt(_sortingOrder.Value);
            }

            var key = ParseKey(_hotkey.Value);
            bool pressed = (int)key != 0 && Input.GetKeyDown(key);
            _host.Tick(pressed, Time.deltaTime);
        }
        catch (Exception ex)
        {
            if (!_errShown)
            {
                _errShown = true;
                LogSource.LogError("[Plugin] TickFrame 异常：" + ex);
            }
        }
    }

    private static KeyCode ParseKey(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return KeyCode.Insert;
        try
        {
            return (KeyCode)Enum.Parse(typeof(KeyCode), s.Trim(), ignoreCase: true);
        }
        catch
        {
            return KeyCode.Insert;
        }
    }
}
