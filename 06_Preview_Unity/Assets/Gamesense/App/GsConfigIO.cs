// GsConfigIO.cs — 顶栏「保存」的落盘实现
//
// 网页里对应的是 persist() + localStorage.setItem(LS_KEY, JSON.stringify(cfg))，
// 这里换成磁盘上的 .cfg 纯文本，便于在资源管理器里直接看、直接改、直接备份。
//
// 索引路径固定成 page.block.col.card.row 五级数字坐标，跟 schema 结构一一对应，
// 不用行文字当键 —— 否则切一次语言键就全变了，旧存档必然错位。

using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsConfigIO
    {
        public const string DefaultName = "default";
        const string Header = "# Gamesense config v1";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static string Dir => Path.Combine(Application.persistentDataPath, "Gamesense");

        /// <summary>
        /// cfg 根目录。插件里由 Plugin 调 SetRoot 注入（%APPDATA%\Gamesense 或 \Gamesense-beta）；
        /// 预览工程没有注入，直接给 persistentDataPath 下的 Gamesense，IsBeta() 因此判定为正式版。
        /// </summary>
        public static string Root => Dir;

        public static string FileOf(string name)
        {
            if (string.IsNullOrEmpty(name)) name = DefaultName;
            return Path.Combine(Dir, name + ".cfg");
        }

        public static bool Exists(string name) { return File.Exists(FileOf(name)); }

        /// <summary>
        /// 把整套 UI 当前值序列化成 cfg 文本。
        /// 预览工程只做界面演示，不做序列化 —— 返回 null，
        /// GsAutoSave 拿到 null 就会安静跳过，不会误写文件。
        /// </summary>
        public static string Build() => null;

        public static bool WriteFile(string path, string text) => false;

        /// <summary>
        /// 打开 cfg 落点目录。编辑器里就是 persistentDataPath\Gamesense。
        /// 目录可能被手动删过，先补建一次再拉资源管理器，否则 explorer 会开到父级去。
        /// </summary>
        public static bool OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                Debug.Log("[Gamesense] 打开配置目录：" + Dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + Dir.Replace('/', '\\') + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 打开配置文件夹失败：" + e.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------ 存

        /// <summary>把当前 schema 里所有可保存控件（开关/滑条/下拉/多选/色点）的值写盘。</summary>
        public static bool Save(string name)
        {
            var s = GsI18n.S;
            if (s == null) { Debug.LogWarning("[Gamesense] schema 未就绪，保存跳过"); return false; }
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder(16384);
                sb.AppendLine(Header);
                sb.Append("lang=").AppendLine(GsI18n.Lang);

                int count = 0;
                for (int pi = 0; pi < s.Pages.Count; pi++)
                {
                    var pg = s.Pages[pi];
                    for (int bi = 0; bi < pg.Blocks.Count; bi++)
                    {
                        var bl = pg.Blocks[bi];
                        for (int ci = 0; ci < bl.Cols.Count; ci++)
                        {
                            var col = bl.Cols[ci];
                            for (int ki = 0; ki < col.Count; ki++)
                            {
                                var card = col[ki];
                                for (int ri = 0; ri < card.Rows.Count; ri++)
                                {
                                    string v = Encode(card.Rows[ri]);
                                    if (v == null) continue;   // act/plain/note 没有可变状态
                                    sb.Append(pi).Append('.').Append(bi).Append('.').Append(ci)
                                      .Append('.').Append(ki).Append('.').Append(ri)
                                      .Append('=').AppendLine(v);
                                    count++;
                                }
                            }
                        }
                    }
                }

                string p = FileOf(name);
                File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[Gamesense] 已保存 " + count + " 项 -> " + p);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 保存失败: " + e.Message);
                return false;
            }
        }

        /// <summary>控件当前状态 -> 文本。返回 null 表示这个控件不需要保存。</summary>
        static string Encode(RowDef r)
        {
            switch (r.Kind)
            {
                case RowKind.Switch:
                    return r.On ? "1" : "0";
                case RowKind.Slider:
                    return r.Val.ToString("R", Inv);
                case RowKind.Dot:
                    return r.Col ?? "";
                case RowKind.Combo:
                    if (r.Multi)
                    {
                        var bits = new StringBuilder(r.Checked.Count);
                        for (int i = 0; i < r.Checked.Count; i++) bits.Append(r.Checked[i] ? '1' : '0');
                        return bits.ToString();
                    }
                    return r.Idx.ToString(Inv);
                default:
                    return null;
            }
        }

        // ------------------------------------------------------------------ 读

        /// <summary>把 .cfg 里的值套回 schema。返回实际应用了多少项。</summary>
        public static int Load(string name)
        {
            var s = GsI18n.S;
            if (s == null) return 0;
            string p = FileOf(name);
            if (!File.Exists(p)) return 0;
            try
            {
                var lines = File.ReadAllLines(p, Encoding.UTF8);
                int applied = 0, skipped = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln) || ln[0] == '#') continue;
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = ln.Substring(0, eq);
                    // lang= 这类全局项不套到行上
                    if (key == "lang") continue;
                    string val = ln.Substring(eq + 1);
                    var r = Find(s, key);
                    if (r == null) { skipped++; continue; }
                    if (Decode(r, val)) applied++;
                    else skipped++;
                }
                Debug.Log("[Gamesense] 已载入 " + applied + " 项" + (skipped > 0 ? "（跳过 " + skipped + " 项）" : "") + " <- " + p);
                return applied;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 载入失败: " + e.Message);
                return 0;
            }
        }

        static RowDef Find(UiSchema s, string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return null;
            int pi = Int(parts[0]), bi = Int(parts[1]), ci = Int(parts[2]), ki = Int(parts[3]), ri = Int(parts[4]);
            if (pi < 0 || bi < 0 || ci < 0 || ki < 0 || ri < 0) return null;
            if (pi >= s.Pages.Count) return null;
            var pg = s.Pages[pi];
            if (bi >= pg.Blocks.Count) return null;
            var bl = pg.Blocks[bi];
            if (ci >= bl.Cols.Count) return null;
            var col = bl.Cols[ci];
            if (ki >= col.Count) return null;
            var card = col[ki];
            if (ri >= card.Rows.Count) return null;
            return card.Rows[ri];
        }

        static int Int(string t)
        {
            int v;
            return int.TryParse(t, NumberStyles.Integer, Inv, out v) ? v : -1;
        }

        static bool Decode(RowDef r, string v)
        {
            if (v == null) return false;
            switch (r.Kind)
            {
                case RowKind.Switch:
                    r.On = v == "1";
                    r.Value = r.On;
                    return true;

                case RowKind.Slider:
                    float f;
                    if (!float.TryParse(v, NumberStyles.Float, Inv, out f)) return false;
                    if (float.IsNaN(f) || float.IsInfinity(f)) return false;
                    r.Val = Mathf.Clamp(f, r.Min, r.Max);
                    return true;

                case RowKind.Dot:
                    r.Col = v;
                    return true;

                case RowKind.Combo:
                    if (r.Multi)
                    {
                        for (int i = 0; i < r.Checked.Count; i++)
                            r.Checked[i] = i < v.Length && v[i] == '1';
                        return true;
                    }
                    int idx;
                    if (!int.TryParse(v, NumberStyles.Integer, Inv, out idx)) return false;
                    r.Idx = r.Opts.Count == 0 ? 0 : Mathf.Clamp(idx, 0, r.Opts.Count - 1);
                    return true;
            }
            return false;
        }
    }
}
