using System.IO;
using TMPro;
using UnityEngine;

namespace Gamesense.Ui;

/// <summary>
/// 字体解析：优先复用场景里已有的 TMP 字体；失败则从系统字体生成中文字体资产并缓存。
/// 注意：运行时生成 TTC 的 faceIndex 与覆盖率在 48982 尚未实测，首版先借场景字体，
/// 生成路径作为兜底（见 10_UI技术定稿 第 2.4 / 第 7 节待实测项）。
/// </summary>
public sealed class FontProvider
{
    private TMP_FontAsset _cached;
    private bool _triedGenerate;

    /// <summary>取一个可用于 TextMeshProUGUI 的字体资产。</summary>
    public TMP_FontAsset Resolve()
    {
        if (_cached != null) return _cached;

        // 策略 A：借场景里已有的 TMP 字体（参考 LostMod HudText 做法）
        try
        {
            var sceneTmp = Object.FindObjectOfType<TextMeshProUGUI>();
            if (sceneTmp != null && sceneTmp.font != null)
            {
                _cached = sceneTmp.font;
                return _cached;
            }
        }
        catch (System.Exception ex)
        {
            Plugin.LogSource.LogWarning($"[Font] 借场景字体失败：{ex.Message}");
        }

        // 策略 B：从系统字体生成（兜底，未实测）
        if (!_triedGenerate)
        {
            _triedGenerate = true;
            _cached = TryGenerateSystemFont();
        }

        // 兜底：TMP 默认字体
        if (_cached == null)
        {
            _cached = TMP_Settings.defaultFontAsset;
            Plugin.LogSource.LogWarning("[Font] 未取得可用字体，回退 TMP 默认字体（中文可能缺字形）");
        }
        return _cached;
    }

    private static TMP_FontAsset TryGenerateSystemFont()
    {
        // 优先雅黑（TTC），其次黑体（单文件，无 faceIndex 歧义）
        var candidates = new (string path, int faceIndex)[]
        {
            (@"C:\Windows\Fonts\msyh.ttc", 0),
            (@"C:\Windows\Fonts\simhei.ttf", 0),
        };
        foreach (var (path, face) in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var asset = TMP_FontAsset.CreateFontAsset(path, face, 90, 5,
                    UnityEngine.TextCore.LowLevel.GlyphRenderMode.SMOOTH, 512, 512);
                if (asset != null)
                {
                    Plugin.LogSource.LogInfo($"[Font] 已从系统字体生成：{path}");
                    return asset;
                }
            }
            catch (System.Exception ex)
            {
                Plugin.LogSource.LogWarning($"[Font] 生成 {path} 失败：{ex.Message}");
            }
        }
        return null;
    }
}
