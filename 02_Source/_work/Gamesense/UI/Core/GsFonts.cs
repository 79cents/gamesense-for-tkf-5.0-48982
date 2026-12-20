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
        static TMP_FontAsset _heavy;
        static bool _triedHeavy;

        /// <summary>字体是否自带中文字形。false 时界面必须走英文，否则会触发游戏的坏字体资产。</summary>
        public static bool HasCjk { get; private set; }

        /// <summary>字体来源，日志用。</summary>
        public static string Source { get; private set; }

        // 48 采样对界面字号（9~22）已经足够清晰；2048 图集 + 多图集支持避免中文用满后
        // 掉进 TMP 全局 fallback（那里挂着坏的 SimSun 资产，字会变成宋体并狂刷警告）。
        const int SamplingSize = 48;
        const int AtlasSize = 2048;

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
                    Prewarm(cjk);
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

        // 启动动画用的特粗字重。和 Main 分开：Main 是界面正文字，Heavy 只给大字号标题用，
        // 互不影响。
        // 采样给到 320：SDF 的清晰上限大约是本值的 1.2 倍，也就是 380px，4K 下字高
        // 钳到 320 也在这个范围内。之前用 160（上限约 190px），1080p 的 200px 刚好卡线，
        // 4K 会明显发糊。
        // 图集 4096：320 采样 + 12 padding 一个字形占 344px 见方，2048 只塞得下 25 格，
        // 4096 能塞 121 格，留足余量。Alpha8 的 4096 是 16MB，只建一次，可以接受。
        static readonly string[] HeavyFiles =
        {
            @"C:\Windows\Fonts\seguibl.ttf",   // Segoe UI Black，Win10/11 自带
            @"C:\Windows\Fonts\segoeuib.ttf",  // 没有 Black 就退 Bold
            @"C:\Windows\Fonts\ariblk.ttf",    // Arial Black
            @"C:\Windows\Fonts\impact.ttf",    // Impact
        };

        /// <summary>
        /// 特粗字重，专给启动动画这种大字号标题用。全部自建失败时退回 Main，
        /// 保证动画至少能出字（字重偏细但不会空白）。
        /// </summary>
        public static TMP_FontAsset Heavy
        {
            get
            {
                if (_triedHeavy) return _heavy;
                _triedHeavy = true;

                for (int i = 0; i < HeavyFiles.Length; i++)
                {
                    var fa = Build(HeavyFiles[i], 320, 12, 4096);
                    if (fa != null)
                    {
                        Source = Source ?? "自建中文";
                        _heavy = fa;
                        return _heavy;
                    }
                }

                Debug.LogWarning("[Gamesense] 特粗字体一个都建不出来，启动动画退回界面字体");
                _heavy = Main;
                return _heavy;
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

        // 预先把 schema 与少量代码内写死文案的字符加入图集：
        // 避免第一次显示某段文字时才现场补字（多图集切换瞬间掉到坏 fallback 的风险）。
        static void Prewarm(TMP_FontAsset fa)
        {
            if (fa == null) return;
            try
            {
                string schema = GsRes.Text("ui_schema.json") ?? "";
                const string extra =
                    "交互式 ESP 预览 墙后 头部 上胸 胸 下胸 腹 骨盆 右臂 左臂 右大腿 左大腿 右脚 左脚";
                var seen = new System.Collections.Generic.HashSet<char>();
                var sb = new System.Text.StringBuilder(schema.Length + extra.Length);
                for (int pass = 0; pass < 2; pass++)
                {
                    string src = pass == 0 ? schema : extra;
                    for (int i = 0; i < src.Length; i++)
                    {
                        char c = src[i];
                        if (c < 0x20 || c == 0x7F) continue;
                        if (seen.Add(c)) sb.Append(c);
                    }
                }
                string s = sb.ToString();
                string missing;
                bool ok = fa.TryAddCharacters(s, out missing, false);
                Debug.Log("[Gamesense] 字体预热：" + s.Length + " 个字符，结果=" + ok +
                          "，缺字=" + (missing != null ? missing.Length : 0));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 字体预热失败：" + e.Message);
            }
        }

        /// <summary>
        /// 从字体文件建动态资产。两种 render mode 各试一次 —— 它们内部走的
        /// TextCore native 路径不完全相同，一个被裁剪不代表另一个也不行。
        /// </summary>
        static TMP_FontAsset Build(string path, int sampling = SamplingSize, int padding = 5, int atlas = AtlasSize)
        {
            if (!System.IO.File.Exists(path)) return null;

            var modes = new[] { GlyphRenderMode.SMOOTH, GlyphRenderMode.SDFAA };
            for (int i = 0; i < modes.Length; i++)
            {
                try
                {
                    var fa = TMP_FontAsset.CreateFontAsset(
                        path, 0, sampling, padding, modes[i], atlas, atlas,
                        AtlasPopulationMode.Dynamic, true);

                    if (fa == null) continue;
                    fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    try { fa.isMultiAtlasTexturesEnabled = true; } catch { }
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
