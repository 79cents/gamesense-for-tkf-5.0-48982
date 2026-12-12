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

        static TMP_FontAsset Build(string resPath)
        {
            try
            {
                var f = Resources.Load<Font>(resPath);
                if (f == null) return null;
                var fa = TMP_FontAsset.CreateFontAsset(
                    f, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    1024, 1024, AtlasPopulationMode.Dynamic, true);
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