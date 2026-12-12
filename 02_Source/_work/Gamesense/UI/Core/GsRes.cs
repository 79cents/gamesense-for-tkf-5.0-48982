// GsRes.cs — 插件版资源层：从 dll 嵌入资源读 schema / 贴图，替代 Unity 工程的 Resources.Load
//
// 踩过的坑（2026-12-12 首次进游戏）：
//   ImageConversion.LoadImage 在 48982 上是未解析的 ICall（"ICall with signature
//   UnityEngine.ImageConversion::LoadImage was not resolved"），PNG 解码走不通。
//   所以立绘在构建期就转成 RGBA32 原始字节（esp_model.raw，250x383x4 = 383,000 字节），
//   运行时用 Texture2D.LoadRawTextureData —— 那个是 Texture2D 自己的 native 方法，不走 ImageConversion。
using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsRes
    {
        // 嵌入资源的 LogicalName 前缀，见 Gamesense.csproj 的 EmbeddedResource 段
        public const string Prefix = "Gamesense.res.";

        // 跟构建 esp_model.raw 时用的尺寸一致，改图必须同步改这两个数
        public const int ModelW = 250;
        public const int ModelH = 383;

        static Assembly _asm;
        static bool _warned;

        static Assembly Asm
        {
            get
            {
                if (_asm == null) _asm = Assembly.GetExecutingAssembly();
                return _asm;
            }
        }

        public static byte[] Bytes(string name)
        {
            try
            {
                using (var s = Asm.GetManifestResourceStream(Prefix + name))
                {
                    if (s == null)
                    {
                        if (!_warned)
                        {
                            _warned = true;
                            var all = string.Join(", ", Asm.GetManifestResourceNames());
                            Debug.LogError("[Gamesense] 嵌入资源缺失：" + Prefix + name + "；现有：" + all);
                        }
                        return null;
                    }
                    var buf = new byte[s.Length];
                    int off = 0;
                    while (off < buf.Length)
                    {
                        int n = s.Read(buf, off, buf.Length - off);
                        if (n <= 0) break;
                        off += n;
                    }
                    return buf;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 读嵌入资源失败 " + name + "：" + e);
                return null;
            }
        }

        public static string Text(string name)
        {
            var b = Bytes(name);
            if (b == null) return null;
            // schema 是 UTF-8 无 BOM，直接解码
            return new UTF8Encoding(false).GetString(b);
        }

        static Texture2D _model;
        static bool _modelTried;

        public static Texture2D ModelTexture
        {
            get
            {
                if (_modelTried) return _model;
                _modelTried = true;

                var b = Bytes("esp_model.raw");
                if (b == null) return null;

                int need = ModelW * ModelH * 4;
                if (b.Length != need)
                {
                    Debug.LogError("[Gamesense] esp_model.raw 尺寸不符：期望 " + need + " 实际 " + b.Length);
                    return null;
                }

                try
                {
                    var t = new Texture2D(ModelW, ModelH, TextureFormat.RGBA32, false);
                    // 不能用 LoadRawTextureData：它的 ICall 在 IL2CPP 里编成了
                    // Texture2D::LoadRawTextureDataImplArray，这个符号没导出来，
                    // 一调就抛 "ICall ... was not resolved"，立绘整块消失。
                    // SetPixels32 走的是另一条 ICall，GsSprites 里所有圆角 / 阴影贴图都靠它，实测可用。
                    var px = new Color32[ModelW * ModelH];
                    for (int i = 0, j = 0; i < px.Length; i++, j += 4)
                        px[i] = new Color32(b[j], b[j + 1], b[j + 2], b[j + 3]);
                    t.SetPixels32(px);
                    t.Apply(false, false);
                    t.wrapMode = TextureWrapMode.Clamp;
                    t.filterMode = FilterMode.Bilinear;
                    t.name = "gs_esp_model";
                    _model = t;
                    return _model;
                }
                catch (Exception e)
                {
                    Debug.LogError("[Gamesense] esp_model 载入异常：" + e);
                    return null;
                }
            }
        }

        static Sprite _modelSprite;

        public static Sprite ModelSprite
        {
            get
            {
                if (_modelSprite != null) return _modelSprite;
                var t = ModelTexture;
                if (t == null) return null;
                _modelSprite = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
                return _modelSprite;
            }
        }
    }
}
