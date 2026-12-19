// GsConfigIO.cs — 顶栏「保存」的落盘实现
//
// 网页里对应的是 persist() + localStorage.setItem(LS_KEY, JSON.stringify(cfg))，
// 这里换成磁盘上的 .cfg 纯文本，便于在资源管理器里直接看、直接改、直接备份。
//
// 索引路径固定成 page.block.col.card.row 五级数字坐标，跟 schema 结构一一对应，
// 不用行文字当键 —— 否则切一次语言键就全变了，旧存档必然错位。

using System;
using System.Collections.Generic;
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

        // 存档目录：插件里由 Plugin.Load() 注入 %APPDATA%\Gamesense，实际 cfg 落在它的 cfg\ 子目录；
        // 没注入时退回 Unity 的 persistentDataPath（预览工程用这条）
        static string _root, _dir;

        /// <summary>Gamesense 根目录（cfg\ 的上一级，将来放 audio\、icons\）。</summary>
        public static string Root
        {
            get
            {
                if (!string.IsNullOrEmpty(_root)) return _root;
                return Path.Combine(Application.persistentDataPath, "Gamesense");
            }
        }

        /// <summary>cfg 文件所在目录。</summary>
        public static string Dir
        {
            get
            {
                if (!string.IsNullOrEmpty(_dir)) return _dir;
                return Path.Combine(Root, "cfg");
            }
        }

        /// <summary>
        /// 由 Plugin 调一次。传入 Gamesense 根目录，cfg 自动落到 root\cfg\。
        /// 分级是为了以后音频、图标进来时不用再把 cfg 挪一遍。
        /// </summary>
        public static void SetRoot(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            _root = folder;
            _dir = Path.Combine(folder, "cfg");
        }

        /// <summary>旧接口：直接把 cfg 目录指死（预览工程用）。</summary>
        public static void SetDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir)) _dir = dir;
        }

        public static string FileOf(string name)
        {
            if (string.IsNullOrEmpty(name)) name = DefaultName;
            return Path.Combine(Dir, name + ".cfg");
        }

        public static bool Exists(string name) { return File.Exists(FileOf(name)); }

        // ------------------------------------------------------------------ 名字

        /// <summary>
        /// 把显示名洗成能当文件名的形式：只挡 Windows 非法字符和控制字符，去首尾空白与结尾的点。
        /// 中文原样保留 —— 玩家在资源管理器里要能一眼认出「哪份是我的」，
        /// 之前用 c18f7a2b1c3_1 这种时间戳 hex 当文件名，等于逼他逐个打开看。
        /// </summary>
        public static string SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return DefaultName;
            const string bad = "\\/:*?\"<>|";
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c < 32 || bad.IndexOf(c) >= 0) continue;
                sb.Append(c);
            }
            var s = sb.ToString().Trim().TrimEnd('.');
            return s.Length == 0 ? DefaultName : s;
        }

        // ------------------------------------------------------------------ 列目录

        /// <summary>
        /// 列出现有 cfg（不带扩展名），default 固定排第一，其余按文件修改时间从新到旧。
        /// 读的是磁盘而不是内存 —— 玩家手动往 %APPDATA%\Gamesense\cfg 里拷一份进来，
        /// 打开配置页就该立刻看见，不需要重启。
        /// </summary>
        public static List<string> List()
        {
            var r = new List<string>();
            try
            {
                Directory.CreateDirectory(Dir);
                var files = Directory.GetFiles(Dir, "*.cfg");
                var ents = new List<(string name, DateTime t)>(files.Length);
                for (int i = 0; i < files.Length; i++)
                {
                    var n = Path.GetFileNameWithoutExtension(files[i]);
                    if (string.IsNullOrEmpty(n)) continue;
                    ents.Add((n, File.GetLastWriteTime(files[i])));
                }
                ents.Sort((a, b) => b.t.CompareTo(a.t));

                bool hasDefault = false;
                for (int i = 0; i < ents.Count; i++) if (ents[i].name == DefaultName) { hasDefault = true; break; }
                if (hasDefault) r.Add(DefaultName);          // 磁盘上没有就绝不掺假，交给调用方决定要不要造
                for (int i = 0; i < ents.Count; i++)
                    if (ents[i].name != DefaultName) r.Add(ents[i].name);
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 列配置失败：" + e.Message); }
            return r;
        }

        // ------------------------------------------------------------------ 改名 / 删除

        /// <summary>default 是救援用的最后一份，任何路径都不许删它。</summary>
        public static bool Delete(string name)
        {
            if (string.IsNullOrEmpty(name) || name == DefaultName) return false;
            try
            {
                var p = FileOf(name);
                if (File.Exists(p)) File.Delete(p);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 删除配置失败：" + e.Message); return false; }
        }

        /// <summary>改名就是改文件名，两者是一回事（Id 即文件名）。目标已存在则拒绝，别静默覆盖别人的配置。</summary>
        public static bool Rename(string from, string to)
        {
            if (string.IsNullOrEmpty(from) || from == DefaultName) return false;
            to = SafeName(to);
            if (string.Equals(to, from, StringComparison.Ordinal)) return true;
            if (File.Exists(FileOf(to))) return false;
            try
            {
                var a = FileOf(from);
                if (!File.Exists(a)) return true;    // 文件本来就不在，允许改名成功，下次保存会按新名生成
                File.Move(a, FileOf(to));
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 重命名失败：" + e.Message); return false; }
        }

        /// <summary>
        /// 用资源管理器打开 cfg 目录。目录被玩家删掉时先补建一次再开，
        /// 否则 explorer 会弹「找不到路径」。失败只写日志，不往界面抛。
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
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 打开配置文件夹失败：" + e.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------ 结构指纹

        /// <summary>
        /// schema 的结构指纹（FNV-1a，取 8 位 hex）。
        /// 键是 page.block.col.card.row 五级索引 —— 加一行或者删一行，同一张卡片后面的行
        /// 全部前移/后移一位，老 cfg 的值就会静默落到别的开关上。加载前先比这个再决定要不要套。
        /// </summary>
        public static string Fingerprint()
        {
            var s = GsI18n.S;
            if (s == null) return "0";
            unchecked
            {
                uint h = 2166136261u;
                for (int pi = 0; pi < s.Pages.Count; pi++)
                {
                    var pg = s.Pages[pi];
                    h = (h ^ (uint)pg.Blocks.Count) * 16777619u;
                    for (int bi = 0; bi < pg.Blocks.Count; bi++)
                    {
                        var bl = pg.Blocks[bi];
                        h = (h ^ (uint)bl.Cols.Count) * 16777619u;
                        for (int ci = 0; ci < bl.Cols.Count; ci++)
                        {
                            var col = bl.Cols[ci];
                            h = (h ^ (uint)col.Count) * 16777619u;
                            for (int ki = 0; ki < col.Count; ki++)
                            {
                                var card = col[ki];
                                h = (h ^ (uint)card.Rows.Count) * 16777619u;
                                for (int ri = 0; ri < card.Rows.Count; ri++)
                                {
                                    h = (h ^ (uint)(int)card.Rows[ri].Kind) * 16777619u;
                                }
                            }
                        }
                    }
                }
                return h.ToString("x8");
            }
        }

        // ------------------------------------------------------------------ 出厂默认

        /// <summary>
        /// 把 dll 里嵌的 default.cfg 释放到配置目录。
        /// 已经有一份就绝不覆盖 —— 玩家可能正靠它玩，覆盖等于悄悄删了他的配置。
        /// 释放时把 scale 那一行按本机分辨率算好再写，所以同一个资源文件在 1080p / 1440p / 4K 上都合适。
        /// </summary>
        public static bool ReleaseDefault()
        {
            var p = FileOf(DefaultName);
            if (File.Exists(p)) return false;
            try
            {
                Directory.CreateDirectory(Dir);
                var txt = ReadRes("Gamesense.res.default.cfg");
                if (txt == null)
                {
                    Debug.LogWarning("[Gamesense] dll 里找不到嵌入的 default.cfg，出厂默认没释放");
                    return false;
                }
                File.WriteAllText(p, InjectAutoScale(txt), new UTF8Encoding(false));
                Debug.Log("[Gamesense] 已释放出厂默认配置 -> " + p);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 释放出厂默认失败：" + e.Message);
                return false;
            }
        }

        static string ReadRes(string name)
        {
            var asm = typeof(GsConfigIO).Assembly;
            var st = asm.GetManifestResourceStream(name);
            if (st == null) return null;
            using (st)
            using (var rd = new StreamReader(st, Encoding.UTF8))
                return rd.ReadToEnd();
        }

        /// <summary>
        /// 按屏幕算一个合适的缩放写进首部。
        /// 1920×1080 当 100% 基准，乘 1.25 让 1080p 落到 125%，再夹到 [90, 200]：
        /// 低于 90 字看不清，高于 200 窗口比屏幕还大（0.3.6 的 ClampToCanvas 就是为这个加的）。
        /// </summary>
        static string InjectAutoScale(string txt)
        {
            float f = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f) * 1.25f;
            int pct = Mathf.RoundToInt(Mathf.Clamp(f, 0.9f, 2f) * 100f);
            var lines = new List<string>(txt.Replace("\r\n", "\n").Split('\n'));
            int insertAt = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith("scale="))            // 资源里写了具体值就替换掉
                {
                    lines[i] = "scale=" + pct;
                    return string.Join("\r\n", lines);
                }
                if (insertAt < 0 && lines[i].StartsWith(Header)) insertAt = i + 1;
            }
            if (insertAt >= 0) lines.Insert(insertAt, "scale=" + pct);
            return string.Join("\r\n", lines);
        }

        // ------------------------------------------------------------------ 存

        /// <summary>
        /// 把当前 schema 所有可保存控件的值序列化成 cfg 全文。
        /// 只能在主线程调用 —— 里面读 PlayerPrefs（scale/accent）和 GsI18n.S，
        /// 从写盘线程碰这些会直接崩（IL2CPP 的 Unity API 不是线程安全的）。
        /// </summary>
        public static string Build()
        {
            var s = GsI18n.S;
            if (s == null) return null;
            var sb = new StringBuilder(16384);
            sb.AppendLine(Header);
            // 首部四项全局设置。scale/accent 必须进 cfg ——
            // 只放 PlayerPrefs 的话，玩家换一台机器、或者把 cfg 发给别人，
            // 功能全过去了而界面大小和颜色留在原地，两边对不上。
            sb.Append("schema=").AppendLine(Fingerprint());
            sb.Append("lang=").AppendLine(GsI18n.Lang);
            sb.Append("scale=").Append(Mathf.RoundToInt(GsSettings.CurrentScale * 100f).ToString(Inv)).AppendLine();
            sb.Append("accent=").AppendLine(GsSettings.CurrentAccentHex);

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
                            }
                        }
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 把一段 cfg 全文写到 path。纯文件 IO，任何线程都能调。
        /// 先写 .tmp 再原子替换 —— 写到一半断电也不会留下半截文件，要么旧版要么新版。
        /// </summary>
        public static bool WriteFile(string path, string text)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    // 某些文件系统不支持 File.Replace，退回删了再搬
                    try { File.Replace(tmp, path, null); }
                    catch { File.Delete(path); File.Move(tmp, path); }
                }
                else File.Move(tmp, path);
                return true;
            }
            catch { return false; }
        }

        /// <summary>同步保存（手动点保存、启动迁移这类必须立刻落盘的地方用）。</summary>
        public static bool Save(string name)
        {
            string text = Build();
            if (text == null) { Debug.LogWarning("[Gamesense] schema 未就绪，保存跳过"); return false; }
            string p = FileOf(name);
            if (!WriteFile(p, text)) { Debug.LogError("[Gamesense] 保存失败 -> " + p); return false; }
            Debug.Log("[Gamesense] 已保存 -> " + p);
            return true;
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
                case RowKind.Audio:
                    return r.File ?? "";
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

                // 第一遍只处理首部全局项。语言要先切好，第二遍套行时才是对的文案 ——
                // 而且 scale 必须在建画布之前生效（CanvasScaler 初始化时读 GsUI.UiScale）。
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln) || ln[0] == '#') continue;
                    int e0 = ln.IndexOf('=');
                    if (e0 <= 0) continue;
                    string k0 = ln.Substring(0, e0);
                    string v0 = ln.Substring(e0 + 1).Trim();
                    if (k0 == "schema")
                    {
                        // 键是五级索引，schema 少一行/多一行，同卡片后面的行会整体错位。
                        // 错位是静默的 —— 界面会显示「载入成功」但值全落在别的开关上，比报错更难查。
                        var cur = Fingerprint();
                        if (!string.IsNullOrEmpty(v0) && v0 != cur)
                        {
                            Debug.LogWarning("[Gamesense] 配置结构指纹不符（配置 " + v0 + " / 当前 " + cur
                                             + "），已忽略整份配置，界面回落到默认值。删掉该 cfg 可恢复出厂默认。");
                            return 0;
                        }
                    }
                    else if (k0 == "lang")
                    {
                        var lang = v0 == "zh" ? "zh" : "en";
                        if (GsI18n.Lang != lang) GsI18n.Lang = lang;
                        PlayerPrefs.SetString("gs_lang", lang);
                    }
                    else if (k0 == "scale") GsSettings.ApplyScalePercent(Int(v0));
                    else if (k0 == "accent") GsSettings.ApplyAccentHex(v0);
                }

                int applied = 0, skipped = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln) || ln[0] == '#') continue;
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = ln.Substring(0, eq);
                    // 全局项在第一遍已经处理过，别再当坐标去匹配
                    if (key == "schema" || key == "lang" || key == "scale" || key == "accent") continue;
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

                case RowKind.Audio:
                    r.File = v ?? "";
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
