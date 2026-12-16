// GsFonts.cs — 运行时把 Resources/Fonts/*.ttf 转成 TMP 动态字体资产
// 主字体 segoeui（拉丁/数字），fallback 依次 Deng（中文）、seguisym（符号）
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsFonts
    {
        static TMP_FontAsset _main;
        static bool _tried;

        public static TMP_FontAsset Main
        {
            get
            {
                if (_tried) return _main;
                _tried = true;

                var latin = Build("Fonts/segoeui");
                var cjk = Build("Fonts/Deng");
                var sym = Build("Fonts/seguisym");

                // Deng 转资产失败时，退回系统等线/雅黑，保证中文不出方块
                if (cjk == null)
                {
                    try
                    {
                        var os = Font.CreateDynamicFontFromOSFont(
                            new[] { "DengXian", "Microsoft YaHei", "SimHei", "Arial Unicode MS" }, 40);
                        if (os != null) cjk = TMP_FontAsset.CreateFontAsset(os);
                    }
                    catch { /* 忽略 */ }
                }

                _main = latin ?? cjk ?? TMP_Settings.defaultFontAsset;
                if (_main != null)
                {
                    _main.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    if (_main.fallbackFontAssetTable == null)
                        _main.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (cjk != null && cjk != _main && !_main.fallbackFontAssetTable.Contains(cjk))
                        _main.fallbackFontAssetTable.Add(cjk);
                    if (sym != null && sym != _main && !_main.fallbackFontAssetTable.Contains(sym))
                        _main.fallbackFontAssetTable.Add(sym);
                }
                return _main;
            }
        }

        static TMP_FontAsset _heavy;
        static bool _heavyTried;

        /// <summary>
        /// 超粗字重（Segoe UI Black）。只给启动动画那种大标题用，
        /// 常规界面继续走 Main，免得整站字重变粗。
        /// 采样 320 / 图集 4096：SDF 清晰上限约为采样的 1.2 倍（≈380px），
        /// 4K 下字高钳到 320 也在这个范围内；160 采样在 4K 会明显发糊。
        /// 建不出来就退回 Main，不让启动动画因为缺字体整块不显示。
        /// </summary>
        public static TMP_FontAsset Heavy
        {
            get
            {
                if (_heavyTried) return _heavy;
                _heavyTried = true;
                _heavy = Build("Fonts/seguibl", 320, 12, 4096) ?? Main;
                return _heavy;
            }
        }

        /// <summary>
        /// 插件版用它在字体缺中文字时把非 ASCII 换成 '?'。
        /// Unity 预览里字体资产固定（Deng 兜中文），不需要降级，直通。
        /// </summary>
        public static string Sanitize(string s) => s;

        static TMP_FontAsset Build(string resPath, int sampling = 90, int padding = 9, int atlas = 1024)
        {
            try
            {
                var f = Resources.Load<Font>(resPath);
                if (f == null) return null;
                var fa = TMP_FontAsset.CreateFontAsset(
                    f, sampling, padding, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    atlas, atlas, AtlasPopulationMode.Dynamic, true);
                if (fa == null) return null;
                fa.name = "Gs_" + System.IO.Path.GetFileNameWithoutExtension(resPath);
                fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                return fa;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 字体加载失败 " + resPath + " : " + e.Message);
                return null;
            }
        }
    }
}