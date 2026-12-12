// GsJson.cs — 极简 JSON 解析（不引第三方库，Unity/IL2CPP 都能过）
// Parse 返回 Dictionary<string,object> / List<object> / string / double / bool / null
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gamesense.UI
{
    public static class GsJson
    {
        public static object Parse(string s)
        {
            int i = 0;
            SkipWs(s, ref i);
            return ParseValue(s, ref i);
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                // \uFEFF 是 UTF-8 BOM。TextAsset 带 BOM 时第一个字符就是它，
                // 不跳过会落到 ParseNumber 的兜底分支，整个 schema 被解析成一个数字 0。
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\uFEFF') i++;
                else break;
            }
        }

        static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                if (s[i] != '"') { i++; continue; }
                string k = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                object v = ParseValue(s, ref i);
                d[k] = v;
            }
            return d;
        }

        static List<object> ParseArray(string s, ref int i)
        {
            var list = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                list.Add(ParseValue(s, ref i));
            }
            return list;
        }

        static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 3 < s.Length)
                            {
                                int code = int.Parse(s.Substring(i, 4), NumberStyles.HexNumber);
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        case '/': sb.Append('/'); break;
                        case '\\': sb.Append('\\'); break;
                        case '"': sb.Append('"'); break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static double ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') i++;
                else break;
            }
            if (i == start) { i++; return 0; }
            double.TryParse(s.Substring(start, i - start), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out var v);
            return v;
        }

        // ---------- 取值助手 ----------
        public static Dictionary<string, object> Obj(object o) => o as Dictionary<string, object>;
        public static List<object> Arr(object o) => o as List<object>;

        public static string Str(Dictionary<string, object> d, string k, string def = null)
        {
            if (d != null && d.TryGetValue(k, out var v) && v != null) return v as string ?? v.ToString();
            return def;
        }

        public static float Num(Dictionary<string, object> d, string k, float def = 0f)
        {
            if (d != null && d.TryGetValue(k, out var v) && v != null)
            {
                if (v is double dd) return (float)dd;
                if (v is string ss && float.TryParse(ss, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return f;
            }
            return def;
        }

        public static int Int(Dictionary<string, object> d, string k, int def = 0)
        {
            return (int)Num(d, k, def);
        }

        public static bool Bool(Dictionary<string, object> d, string k, bool def = false)
        {
            if (d != null && d.TryGetValue(k, out var v) && v != null)
            {
                if (v is bool b) return b;
                if (v is double dd) return dd != 0;
            }
            return def;
        }

        public static List<object> ListOf(Dictionary<string, object> d, string k)
        {
            if (d != null && d.TryGetValue(k, out var v)) return v as List<object>;
            return null;
        }

        public static Dictionary<string, string> StrMap(Dictionary<string, object> d, string k)
        {
            var src = Obj(null);
            if (d != null && d.TryGetValue(k, out var v)) src = v as Dictionary<string, object>;
            if (src == null) return new Dictionary<string, string>();
            var r = new Dictionary<string, string>();
            foreach (var kv in src) r[kv.Key] = kv.Value as string ?? "";
            return r;
        }
    }
}
