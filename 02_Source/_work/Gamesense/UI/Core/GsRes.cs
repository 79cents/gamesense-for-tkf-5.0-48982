// GsRes.cs — 插件版资源层：从 dll 嵌入资源读 schema / 配置模板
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

        }
}
