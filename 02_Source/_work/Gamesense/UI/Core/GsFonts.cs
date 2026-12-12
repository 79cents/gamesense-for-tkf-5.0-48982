// GsFonts.cs — 插件版字体：多路尝试从系统 ttf/ttc 建 TMP 动态字体资产
//
// 2026-12-12 首次进游戏的教训（日志实证）：
//   1. Font.CreateDynamicFontFromOSFont 在 48982 上不可用，报
//      "ICall with signature UnityEngine.Font::Internal_CreateDynamicFont was not resolved"
//      → 三个字体全 null → 退回 TMP_Settings.defaultFontAsset
//   2. 游戏默认字体是 Jovanny Lemonad（不含中文），它的 fallback 链里挂着
//      [DON'T USE! SimSun-Chinese SDF] —— 名字就写着别用，图集是不可读的坏资产。
//      中文每补一个字就刷一条警告（实测 5,900 条），最后 EFT.LocalizationManager.UpdateFonts
//      去 ClearFontAssetData 清它，native crash 0xC0000005。
//
// 所以这里定死三条：
//   · 绝不再写 TMP_Settings.defaultFontAsset / fallbackFontAssets，宁可没字也不碰游戏的坏资产
//   · 优先自建（CreateFontAsset 走文件路径，绕开 Font.Internal_CreateDynamicFont）
//   · 自建失败才借场景字体，且此时 HasCjk=false，界面强制英文 + 过滤非 ASCII
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Gamesense.UI
{
    public static class GsFonts
    {
        static TMP_FontAsset _main;
        static bool _tried;

        /// <summary>字体是否自带中文字形。false 时界面必须走英文，否则会触发游戏的坏字体资产。</summary>
        public static bool HasCjk { get; private set; }

        /// <summary>字体来源，日志用。</summary>
        public static string Source { get; private set; }

        const int SamplingSize = 64;
        const int AtlasSize = 1024;

        static readonly string[] CjkFiles =
        {
            @"C:\Windows\Fonts\msyh.ttc",     // Microsoft YaHei，中文 Windows 必装
            @"C:\Windows\Fonts\simhei.ttf",   // SimHei
            @"C:\Windows\Fonts\Deng.ttf",     // DengXian
            @"C:\Windows\Fonts\simsun.ttc",   // SimSun
        };

        static readonly string[] SymFiles =
        {
            @"C:\Windows\Fonts\seguisym.ttf",  // Segoe UI Symbol：⌕ ⚙ ⇄ ⇣ ⊕ ⌄ ✕
            @"C:\Windows\Fonts\segoeuib.ttf",
        };

        public static TMP_FontAsset Main
        {
            get
            {
                if (_tried) return _main;
                _tried = true;

                var cjk = FirstAvailable(CjkFiles);
                if (cjk != null)
                {
                    HasCjk = true;
                    Source = "自建中文";

                    var sym = FirstAvailable(SymFiles);
                    if (sym != null)
                    {
                        sym.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                        if (cjk.fallbackFontAssetTable == null)
                            cjk.fallbackFontAssetTable = NewList();
                        if (!cjk.fallbackFontAssetTable.Contains(sym))
                            cjk.fallbackFontAssetTable.Add(sym);
                    }
                    _main = cjk;
                    return _main;
                }

                // 自建全失败：借场景里已有的 TMP 字体（12-10 那版就是这么跑起来的）。
                // 它不含中文，所以 HasCjk=false，调用方必须切英文。
                var borrowed = BorrowSceneFont();
                if (borrowed != null)
                {
                    HasCjk = false;
                    Source = "借用场景字体 " + borrowed.name;
                    _main = borrowed;
                    Debug.LogWarning("[Gamesense] 自建字体失败，借用场景字体：" + borrowed.name
                                     + "（不含中文，界面将强制英文）");
                    return _main;
                }

                HasCjk = false;
                Source = "无";
                Debug.LogError("[Gamesense] 没有任何可用字体，界面文字不会显示");
                return null;
            }
        }

        // IL2CPP 里 fallbackFontAssetTable 是 Il2CppSystem.Collections.Generic.List
        static Il2CppSystem.Collections.Generic.List<TMP_FontAsset> NewList()
        {
            return new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
        }

        static TMP_FontAsset BorrowSceneFont()
        {
            try
            {
                var t = Object.FindObjectOfType<TextMeshProUGUI>();
                if (t != null && t.font != null) return t.font;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 借场景字体失败：" + e.Message);
            }
            return null;
        }

        static TMP_FontAsset FirstAvailable(string[] paths)
        {
            for (int i = 0; i < paths.Length; i++)
            {
                var fa = Build(paths[i]);
                if (fa != null) return fa;
            }
            return null;
        }

        /// <summary>
        /// 从字体文件建动态资产。两种 render mode 各试一次 —— 它们内部走的
        /// TextCore native 路径不完全相同，一个被裁剪不代表另一个也不行。
        /// </summary>
        static TMP_FontAsset Build(string path)
        {
            if (!System.IO.File.Exists(path)) return null;

            var modes = new[] { GlyphRenderMode.SMOOTH, GlyphRenderMode.SDFAA };
            for (int i = 0; i < modes.Length; i++)
            {
                try
                {
                    var fa = TMP_FontAsset.CreateFontAsset(
                        path, 0, SamplingSize, 5, modes[i], AtlasSize, AtlasSize);

                    if (fa == null) continue;
                    fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    fa.name = "Gs_" + System.IO.Path.GetFileNameWithoutExtension(path);
                    Debug.Log("[Gamesense] 字体已建：" + path + "（" + modes[i] + "）");
                    return fa;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[Gamesense] 建字体失败 " + path + " / " + modes[i] + "：" + e.Message);
                }
            }
            return null;
        }

        /// <summary>
        /// 没有中文字形时，把非 ASCII 字符换成安全替代，
        /// 避免 TMP 去全局 fallback 表里找（那里挂着游戏的坏字体资产）。
        /// </summary>
        public static string Sanitize(string s)
        {
            if (HasCjk || string.IsNullOrEmpty(s)) return s;

            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c))
                {
                    sb.Append('?');
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) i++;
                    continue;
                }
                if (char.IsLowSurrogate(c)) { sb.Append('?'); continue; }
                sb.Append(c <= 0x7E ? c : '?');
            }
            return sb.ToString();
        }
    }
}
