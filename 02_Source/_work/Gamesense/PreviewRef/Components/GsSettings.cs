using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 运行期设置中心：动画速度、自动保存开关、语言（独立于 cfg 持久化）。
    /// 预览阶段用 PlayerPrefs 模拟持久化；回灌插件后语言可改存独立文件/注册表，
    /// 不随 cfg 切换或重启丢失。
    /// </summary>
    public static class GsSettings
    {
        /// <summary>动画速度倍率（1 = 原速），作用于 GsAnim 所有补间时长。</summary>
        public static float AnimSpeed = 1f;

        /// <summary>自动保存 cfg 开关：开启后，开关/滑条变化静默保存，不弹通知。</summary>
        public static bool AutoSave = true;

        /// <summary>当前语言（独立持久化，与当前 cfg 无关）。</summary>
        public static string Language = "English";

        private const string LangKey = "gs_language";

        /// <summary>启动时读取持久化的语言。</summary>
        public static void LoadPersistent()
        {
            Language = PlayerPrefs.GetString(LangKey, "English");
        }

        /// <summary>切换语言并永久保存；切 cfg / 重启都不改变，除非用户自己再改。</summary>
        public static void SetLanguage(string lang)
        {
            Language = lang;
            PlayerPrefs.SetString(LangKey, lang);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 开关 / 滑条变化时调用：自动保存开启则静默保存当前配置，不弹 Toast、不打扰。
        /// 注意：tab 切换、下拉选择、语言切换不调用本方法（不触发自动保存，避免无谓开销）。
        /// 预览仅占位；真实插件在此把当前设置序列化写回 cfg 文件。
        /// </summary>
        public static void RequestAutoSave()
        {
            if (!AutoSave) return;
            // 静默保存：不 GsToast、不通知。真实实现：序列化当前功能状态到当前 cfg。
        }
    }
}
