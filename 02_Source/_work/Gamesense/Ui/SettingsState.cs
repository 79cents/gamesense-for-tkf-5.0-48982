using BepInEx.Configuration;

namespace Gamesense.Ui;

/// <summary>
/// 运行期设置状态：动画速度、自动保存开关、独立持久化的语言。
/// 语言与当前 cfg 解耦：选一次永久保存，切 cfg / 重启都不变，仅用户手动改才变。
/// 预览台用 PlayerPrefs，插件侧由 Plugin 绑定 BepInEx ConfigEntry 持久化。
/// </summary>
public static class SettingsState
{
    /// <summary>动画速度倍率（1 = 原速），作用于所有补间时长。</summary>
    public static float AnimSpeed = 1f;

    /// <summary>自动保存 cfg：开启后开关/滑条变化静默保存，不弹通知。</summary>
    public static bool AutoSave = true;

    /// <summary>当前语言（独立持久化，与当前 cfg 无关）。</summary>
    public static string Language = "English";

    private static ConfigEntry<string> _langEntry;
    private static ConfigEntry<bool> _autoSaveEntry;
    private static ConfigFile _cfg;

    /// <summary>由 Plugin.Load 调用，绑定配置项并回填当前值。</summary>
    public static void Bind(ConfigFile cfg)
    {
        _cfg = cfg;
        _langEntry = cfg.Bind("2. 界面", "Language", "English",
            "界面语言（English / 中文）。独立保存，切 cfg 与重启都保留。");
        _autoSaveEntry = cfg.Bind("2. 界面", "AutoSave", true,
            "自动保存 cfg：开关/滑条变化静默落盘，纯导航不触发。");

        Language = string.IsNullOrWhiteSpace(_langEntry.Value) ? "English" : _langEntry.Value;
        AutoSave = _autoSaveEntry.Value;
    }

    /// <summary>切换语言并永久写入；切 cfg / 重启不改变，除非用户再改。</summary>
    public static void SetLanguage(string lang)
    {
        Language = lang;
        if (_langEntry != null) { _langEntry.Value = lang; _cfg?.Save(); }
    }

    public static void SetAutoSave(bool on)
    {
        AutoSave = on;
        if (_autoSaveEntry != null) { _autoSaveEntry.Value = on; _cfg?.Save(); }
    }

    /// <summary>
    /// 开关 / 滑条变化时调用：自动保存开启则静默保存当前配置，不弹通知。
    /// tab 切换、下拉导航、语言切换不调用本方法，避免无谓开销。
    /// 真实实现：序列化当前功能状态写回 cfg 文件；本轮先留钩子。
    /// </summary>
    public static void NotifyValueChanged()
    {
        if (!AutoSave) return;
        // TODO(回灌): 序列化功能状态到当前 cfg，静默不通知。
    }
}
