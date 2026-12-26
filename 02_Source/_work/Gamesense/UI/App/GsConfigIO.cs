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

        /// <summary>改名就是改文件名，两者是一回事（Id 即文件名）。目标已存在则拒绝，别静默覆盖别人的配置。
        /// default 也允许改名：玩家本来就会点第一行的默认配置去重命名，不能点了没反应。</summary>
        public static bool Rename(string from, string to)
        {
            if (string.IsNullOrEmpty(from)) return false;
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
            // 只有一份 cfg 都没有（首次安装）才释放出厂默认。
            // 玩家把默认配置改名后目录里已经有文件，这里不能再偷偷造一份 default.cfg 回来。
            try
            {
                if (Directory.Exists(Dir))
                {
                    var any = Directory.GetFiles(Dir, "*.cfg");
                    if (any != null && any.Length > 0) return false;
                }
            }
            catch { }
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
            sb.AppendLine("vers=2");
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
            // 快捷键绑定（右键功能行/快捷键窗口里的那套 GsKeybinds.Binds）不在 schema 坐标里，
            // 单独用注释行存进同一份 cfg。用 '#' 开头：旧版读取器会当注释忽略，不增加 skipped。
            sb.AppendLine("# keybinds=1");
            try
            {
                var binds = GsKeybinds.Binds;
                for (int i = 0; i < binds.Count; i++)
                {
                    var b = binds[i];
                    if (b == null || string.IsNullOrEmpty(b.FuncKey)) continue;
                    string checks = "";
                    if (b.Checks != null && b.Checks.Count > 0)
                    {
                        var cs = new StringBuilder(b.Checks.Count);
                        for (int k = 0; k < b.Checks.Count; k++) cs.Append(b.Checks[k] ? '1' : '0');
                        checks = cs.ToString();
                    }
                    sb.Append("# bind=")
                      .Append(KbEnc(b.FuncKey)).Append('|')
                      .Append(KbEnc(b.Key)).Append('|')
                      .Append(((int)b.Code).ToString(Inv)).Append('|')
                      .Append(b.Hold ? '1' : '0').Append('|')
                      .Append(b.Show ? '1' : '0').Append('|')
                      .Append(b.NewVal ? '1' : '0').Append('|')
                      .Append(b.Num.ToString("R", Inv)).Append('|')
                      .Append(b.Opt.ToString(Inv)).Append('|')
                      .Append(KbEnc(checks)).Append('|')
                      .Append(((int)b.Kind).ToString(Inv)).Append('|')
                      .Append(KbEnc(b.FuncName)).Append('|')
                      .Append(KbEnc(b.Path)).Append('|')
                      .Append(KbEnc(b.ValText)).AppendLine();
                }
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 序列化快捷键失败：" + e.Message); }
            return sb.ToString();
        }

        static string KbEnc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
            catch { return ""; }
        }

        static string KbDec(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }

        /// <summary>把 cfg 里的 # keybinds / # bind 行还原进 GsKeybinds.Binds。</summary>
        static void LoadKeybinds(string[] lines)
        {
            bool hasSection = false;
            var list = new List<KbBind>();
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln == null) continue;
                if (ln == "# keybinds=1") { hasSection = true; continue; }
                if (!ln.StartsWith("# bind=", StringComparison.Ordinal)) continue;
                hasSection = true;
                var p = ln.Substring(7).Split('|');
                if (p.Length < 13) continue;
                try
                {
                    int code, opt, kind;
                    float num;
                    if (!int.TryParse(p[2], NumberStyles.Integer, Inv, out code)) code = 0;
                    if (!float.TryParse(p[6], NumberStyles.Float, Inv, out num)) num = 0f;
                    if (!int.TryParse(p[7], NumberStyles.Integer, Inv, out opt)) opt = -1;
                    if (!int.TryParse(p[9], NumberStyles.Integer, Inv, out kind)) kind = (int)RowKind.Switch;
                    string key = KbDec(p[1]);
                    var b = new KbBind
                    {
                        FuncKey = KbDec(p[0]),
                        Key = key,
                        Code = code != 0 ? (KeyCode)code : GsHotkeys.ParseKey(key),
                        Hold = p[3] == "1",
                        Show = p[4] != "0",
                        NewVal = p[5] == "1",
                        Num = num,
                        Opt = opt,
                        Kind = (RowKind)kind,
                        FuncName = KbDec(p[10]),
                        Path = KbDec(p[11]),
                        ValText = KbDec(p[12]),
                    };
                    string cs = KbDec(p[8]);
                    if (!string.IsNullOrEmpty(cs))
                    {
                        b.Checks = new List<bool>(cs.Length);
                        for (int k = 0; k < cs.Length; k++) b.Checks.Add(cs[k] == '1');
                    }
                    if (!string.IsNullOrEmpty(b.FuncKey)) list.Add(b);
                }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 跳过损坏的快捷键记录：" + e.Message); }
            }
            // 没有快捷键段的旧 cfg 保持现状（启动时由各模块补默认键），不误删当前绑定
            if (!hasSection) return;
            GsKeybinds.Binds.Clear();
            GsKeybinds.Binds.AddRange(list);
            Debug.Log("[Gamesense] 已载入快捷键 " + list.Count + " 条");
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

        // ------------------------------------------------------------------ 元信息（创建者 / 修改时间）

        /// <summary>从 cfg 头部读取创建者（# author=xxx）。老文件没有这行返回空串。</summary>
        public static string ReadAuthor(string name)
        {
            try
            {
                var p = FileOf(name);
                if (!File.Exists(p)) return "";
                using (var sr = new StreamReader(p, Encoding.UTF8, true))
                {
                    for (int i = 0; i < 16; i++)
                    {
                        string ln = sr.ReadLine();
                        if (ln == null) break;
                        if (ln.StartsWith("# author=")) return GsUser.Clean(ln.Substring(9));
                        if (ln.Length > 0 && ln[0] != '#' && ln.StartsWith("schema=")) break;
                    }
                }
            }
            catch { }
            return "";
        }

        /// <summary>读取一份 cfg 的展示元信息：作者（没有就退回本机用户名）+ 文件最后修改时间。</summary>
        public static void ReadMeta(string name, out string author, out DateTime modified)
        {
            author = ReadAuthor(name);
            if (string.IsNullOrEmpty(author)) author = GsUser.Name;
            try
            {
                var p = FileOf(name);
                modified = File.Exists(p) ? File.GetLastWriteTime(p) : DateTime.Now;
            }
            catch { modified = DateTime.Now; }
        }

        /// <summary>在 Build() 的 Header 行后插入 # author=...；已有文件保留原创建者，新文件写当前用户名。</summary>
        public static string StampAuthor(string text, string name)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string author = ReadAuthor(name);
            if (string.IsNullOrEmpty(author)) author = GsUser.Name;
            author = GsUser.Clean(author);
            if (author.Length == 0) author = GsUser.DefaultName;
            string nl = text.IndexOf("\r\n") >= 0 ? "\r\n" : "\n";
            string line = "# author=" + author + nl;
            int at = text.IndexOf('\n');
            return at >= 0 ? text.Substring(0, at + 1) + line + text.Substring(at + 1) : line + text;
        }

        /// <summary>按目标文件名生成 cfg 全文（带创建者头）。主线程调用。</summary>
        public static string BuildFor(string name)
        {
            return StampAuthor(Build(), name);
        }

        /// <summary>同步保存（手动点保存、启动迁移这类必须立刻落盘的地方用）。</summary>
        public static bool Save(string name)
        {
            string text = BuildFor(name);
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
                    if (r.Key == "aiKey") return r.BindKey ?? "";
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

                bool legacyRemap = false;
                bool visualRemap = false;
                bool mergeWorldRemap = false;
                bool crosshairRemap = false;
                bool crosshairMergeRemap = false;
                bool aimRemap = false;
                bool legitRemap = false;
                bool combatRemap = false;
                bool raidValueRemap = false;
                bool stable050Remap = false;
                int vers = 1;
                int miscPi = -1, cabPi = -1, cabBi = -1, cabCi = -1, cabKi = -1;
                int visPi = -1;
                int mergeWorldPi = -1;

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
                            // 1fd900cd -> 当前：正式版 0.5.0 结构（独立视觉/世界/藏身处页）并入世界页与杂项子页，
// 页面/卡片索引全部重排；按旧五级坐标显式映射，避免正式版升级后旧配置被整份拒绝。
                            if (v0 == "1fd900cd" && cur != v0)
                            {
                                stable050Remap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（正式版 0.5.0 布局重排）");
                            }
                            // 71825e66 -> 当前：ESP·模型透视卡片末尾追加骨骼独立配色与粗细隐藏行
                            // （skelVisCustom / skelVisColor / skelHidColor / skelThick），并把 pSkeleton 改为可见行；
                            // 原有行索引不变，旧配置直接按原坐标载入，新行取默认值。
                            else if (v0 == "71825e66" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增骨骼设置行在卡片末尾，按原坐标直接载入");
                            }
                            // bc9690fd -> 当前：战斗·暴力主功能卡片末尾追加「射击距离」滑条（rgDist），
                            // 原有行索引不变，旧配置直接按原坐标载入，新行取默认 250m。
                            else if (v0 == "bc9690fd" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增暴力射击距离行在卡片末尾，按原坐标直接载入");
                            }
                            // 059ccb1a -> 当前：环境调节卡片末尾追加「更明亮的室内」开关与隐藏滑条（vIndoorOn / vIndoor），
                            // 原有行索引不变，旧配置直接按原坐标载入，新行取默认值（关闭 / 75%）。
                            else if (v0 == "059ccb1a" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增更明亮的室内行在环境卡片末尾，按原坐标直接载入");
                            }
                            // 82998a75 -> 当前：ESP·物资卡片末尾追加「仅可见」隐藏开关（lLootVisibleOnly），
                            // 原有行索引不变，旧配置直接按原坐标载入，新行取默认值（关闭）。
                            else if (v0 == "82998a75" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增物资仅可见行在卡片末尾，按原坐标直接载入");
                            }
                            // 7753c072 / 5739144c -> 当前：战局收益从杂项·仓库管理移到世界·视觉左列（帧率下方），
                            // 同时帧率卡从视觉 block col1 整理到 col0 末尾；藏身处沿用上一版已并入杂项的布局（旧 page 6 行自动跳过）。
                            // 这里用旧指纹做精确坐标重映射：rvOn/rvPos、fps*、修理增强三组值不丢且不会错位。
                            else if ((v0 == "7753c072" || v0 == "5739144c") && cur != v0)
                            {
                                raidValueRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），战局收益移到世界·视觉，按旧坐标映射载入");
                            }
                            // 3eaa34ae / 8ad1ef1e -> 当前：藏身处·核心的两行从开关改成椭圆按钮点击单次触发（RowKind.Act），
                            // 行坐标/数量不变；旧配置里这两行的开关值忽略，其余配置正常载入。
                            else if ((v0 == "3eaa34ae" || v0 == "8ad1ef1e") && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），藏身处核心改为按钮点击单次触发，按原坐标直接载入");
                            }
                            // 58032b73 -> 当前：schemas 末尾追加「藏身处」页面（page index 6），
                            // 原有页面/卡片/行索引全部不变，旧配置直接按原坐标载入，新页取默认值。
                            else if (v0 == "58032b73" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增藏身处页面在 pages 末尾，按原索引直接载入");
                            }
                            // 2736a54f -> 当前：战斗页拆成「杂项 / 自瞄」两个子页，原来的「战斗 · 自瞄」卡片
                            // 从 0.0.1.6 拆到 自瞄子页：前 8 行 -> 0.1.0.0，后 5 行 -> 0.1.1.0。
                            else if (v0 == "2736a54f" && cur != v0)
                            {
                                aimRemap = true;
                                legitRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（战斗页拆分为杂项/自瞄子页 + NL Legitbot 自瞄重排）");
                            }
                            // 54a31073 -> 当前：自瞄子页改成 Neverlose Legitbot 布局（主功能 / 杂项类），
                            // 保留 启用 / 快捷键 / 瞄准部位 / 视野范围 / 自动开火 / 显示 FOV，其余旧行丢弃。
                            else if (v0 == "54a31073" && cur != v0)
                            {
                                legitRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（NL Legitbot 自瞄重排）");
                            }
                            // 3aca10a0 -> 当前：战斗页末尾追加「暴力」子页（block2），原有页面/卡片/行索引都没动，
                            // 旧配置按原坐标直接套，新子页取默认值。
                            else if (v0 == "3aca10a0" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增暴力子页在战斗页末尾，按原索引直接载入");
                            }
                            // ebe8bbb3 -> 当前：准星从「世界」第三个子页并入「世界设置」卡片末尾（block1 col0 card2）。
                            else if (v0 == "ebe8bbb3" && cur != v0 && LocateMergeWorld(s, out mergeWorldPi))
                            {
                                crosshairMergeRemap = true;
                                combatRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（准星并入世界设置 + 战斗页子页/杂项重排）");
                            }
                            // 54731d22 -> 当前：战斗·其他卡片追加手雷行，同时战斗页子页顺序改为 自瞄/暴力/杂项、杂项卡片重新分组。
                            else if (v0 == "54731d22" && cur != v0)
                            {
                                combatRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（战斗页子页/杂项重排）");
                            }
                            // e82d18a5 -> 当前：战斗页子页签顺序改为 自瞄 / 暴力 / 杂项（blocks 同步重排），
                            // 杂项页卡片重新分组为两列六卡；所有行按旧行 key 映射到新坐标。
                            else if (v0 == "e82d18a5" && cur != v0)
                            {
                                combatRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（战斗子页顺序 自瞄/暴力/杂项 + 杂项卡片重排）");
                            }
                            // de9727c8 -> 当前：战斗页末尾追加「战斗 · 自瞄」卡片（col1 末尾），
                            // 已有卡片和行索引都没变，直接按旧坐标载入，新卡取默认值。
                            else if (v0 == "de9727c8" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增自瞄卡片在战斗页末尾，按原索引直接载入");
                            }
                            // e75dd065 -> 当前：环境调节卡片末尾追加了两个隐藏色点行（vNightColor / vLightColor），
                            // 原有行索引不变，直接按原坐标载入，新行取默认颜色。
                            else if (v0 == "e75dd065" && cur != v0)
                            {
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），新增行在环境卡片末尾，按原索引直接载入");
                            }
                            // d0dea9d0 / d7c4db44 -> 当前：视觉页把 场景光照 / 夜间模式与后处理 / 天气与雾效 / 天空与客户端时间
                            // 四张卡合并为一张「环境调节」并重排了左右两列的卡片顺序，其余页未变。
                            else if ((v0 == "d0dea9d0" || v0 == "d7c4db44") && cur != v0
                                && LocateVisualPage(s, out visPi))
                            {
                                visualRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（视觉页环境卡片合并/重排）");
                            }
                            // aa792d18 -> 当前：准星子页从「战斗」移到「世界」第三个子页（视觉 / 世界设置 / 准星）。
                            else if (v0 == "aa792d18" && cur != v0 && LocateMergeWorld(s, out mergeWorldPi))
                            {
                                crosshairRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（准星移到世界）");
                            }
                            // 405b248b -> 当前：原「视觉」页并入「世界」页作为子页（视觉 / 世界设置），
                            // 命中反馈、物品背景、命中音效移到世界设置；准星移到世界·准星；世界之后的杂项/配置页索引前移 1。
                            else if (v0 == "405b248b" && cur != v0 && LocateMergeWorld(s, out mergeWorldPi))
                            {
                                mergeWorldRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（视觉并入世界）");
                            }
                            // 连锁开抽屉卡片从 杂项→搜索 移到 战斗→杂项：
                            //   · 战斗主杂项列末尾追加卡片，原有卡片/行索引不变；
                            //   · 杂项页删掉空的「搜索」子页，后面的 flea/trader/manage 块索引整体前移 1。
                            // 旧指纹 013d888e / 20d6ab6c 的配置按此映射载入，避免整份被丢弃或值错位。
                            else if ((v0 == "013d888e" || v0 == "20d6ab6c") && cur == "7995d47c"
                                && LocateLegacyRemap(s, out miscPi, out cabPi, out cabBi, out cabCi, out cabKi))
                            {
                                legacyRemap = true;
                                Debug.Log("[Gamesense] 配置来自上一版结构（" + v0 + " -> " + cur + "），已按旧索引映射载入（连锁开抽屉迁到战斗·杂项，杂项其余子页前移）");
                            }
                            else
                            {
                                Debug.LogWarning("[Gamesense] 配置结构指纹不符（配置 " + v0 + " / 当前 " + cur
                                                 + "），已忽略整份配置，界面回落到默认值。删掉该 cfg 可恢复出厂默认。");
                                return 0;
                            }
                        }
                    }
                    else if (k0 == "lang")
                    {
                        var lang = v0 == "zh" ? "zh" : "en";
                        if (GsI18n.Lang != lang) GsI18n.Lang = lang;
                        GsPrefs.SetString("gs_lang", lang);
                    }
                    else if (k0 == "vers") vers = Int(v0);
                    else if (k0 == "scale") GsSettings.ApplyScalePercent(Int(v0));
                    else if (k0 == "accent") GsSettings.ApplyAccentHex(v0);
                }

                // 快捷键和 schema 坐标无关，校验通过后直接恢复进 GsKeybinds.Binds
                LoadKeybinds(lines);

                int applied = 0, skipped = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln) || ln[0] == '#') continue;
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = ln.Substring(0, eq);
                    // 全局项在第一遍已经处理过，别再当坐标去匹配
                    if (key == "schema" || key == "lang" || key == "scale" || key == "accent" || key == "vers") continue;
                    string val = ln.Substring(eq + 1);
                    if (legacyRemap) key = RemapLegacyKey(key, miscPi, cabPi, cabBi, cabCi, cabKi);
                    if (visualRemap) key = RemapVisualKey(key, visPi);
                    if (mergeWorldRemap) key = RemapMergeWorldKey(key, mergeWorldPi);
                    if (crosshairRemap) key = RemapCrosshairOnlyKey(key, mergeWorldPi);
                    if (crosshairMergeRemap) key = RemapCrosshairIntoWorldKey(key, mergeWorldPi);
                    if (combatRemap) key = RemapCombatMiscKey(key);
                    if (aimRemap) key = RemapAimTabKey(key);
                    if (legitRemap) key = RemapLegitAimKey(s, key);
                    if (raidValueRemap) key = RemapRaidValueKey(key);
                    if (stable050Remap) key = RemapStable050Key(key);
                    var r = Find(s, key);
                    if (r == null) { skipped++; continue; }
                    if (Decode(r, val))
                    {
                        // 旧版默认配置把 vRain 存成 0%，导致只打开雨开关不下雨；老配置一次性迁移成 60%
                        if (vers < 2 && r.Key == "vRain" && r.Kind == RowKind.Slider && r.Val <= 0.01f) r.Val = 60f;
                        applied++;
                    }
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

        static bool LocateLegacyRemap(UiSchema s, out int miscPi, out int cabPi, out int cabBi, out int cabCi, out int cabKi)
        {
            miscPi = -1; cabPi = -1; cabBi = -1; cabCi = -1; cabKi = -1;
            for (int pi = 0; pi < s.Pages.Count; pi++)
            {
                var pg = s.Pages[pi];
                if (pg.Id == "misc") miscPi = pi;
                for (int bi = 0; bi < pg.Blocks.Count; bi++)
                {
                    var bl = pg.Blocks[bi];
                    for (int ci = 0; ci < bl.Cols.Count; ci++)
                    {
                        var col = bl.Cols[ci];
                        for (int ki = 0; ki < col.Count; ki++)
                        {
                            if (col[ki].Title == "cardCabinet")
                            {
                                cabPi = pi; cabBi = bi; cabCi = ci; cabKi = ki;
                            }
                        }
                    }
                }
            }
            return miscPi >= 0 && cabPi >= 0;
        }

        static bool LocateVisualPage(UiSchema s, out int visPi)
        {
            visPi = -1;
            for (int pi = 0; pi < s.Pages.Count; pi++)
                if (s.Pages[pi].Id == "visual") { visPi = pi; break; }
            return visPi >= 0;
        }

        /// <summary>
        /// 旧视觉页（四张环境卡分开）坐标 → 新视觉页（合并为一张 cardVisEnv 且两列重排）坐标。
        /// 旧：col0 = Fov(6) / VisLights(4) / Fps(3) / ItemTint(20)；col1 = VisLook(7) / VisWeather(6) / VisSky(2) / Hit / AmmoHud
        /// 新：col0 = Fov / Hit / ItemTint / AmmoHud；col1 = Env(VisLights+VisLook+VisWeather+VisSky) / Fps
        /// </summary>
        static string RemapVisualKey(string key, int visPi)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi != visPi || bi != 0) return key;
            string pre = pi + ".0.";
            if (ci == 0)
            {
                switch (ki)
                {
                    case 0: return key;                              // cardFov 原地
                    case 1: return pre + "1.0." + ri;                // VisLights → Env 前 4 行
                    case 2: return pre + "1.1." + ri;                // Fps → col1 card1
                    case 3: return pre + "0.2." + ri;                // ItemTint → col0 card2
                }
            }
            else if (ci == 1)
            {
                switch (ki)
                {
                    case 0: return pre + "1.0." + (4 + ri);          // VisLook → Env 偏移 4
                    case 1: return pre + "1.0." + (11 + ri);         // VisWeather → Env 偏移 11
                    case 2: return pre + "1.0." + (17 + ri);         // VisSky → Env 偏移 17
                    case 3: return pre + "0.1." + ri;                // HitFeedback → col0 card1
                    case 4: return pre + "0.3." + ri;                // AmmoHud → col0 card3
                }
            }
            return key;
        }

        static bool LocateMergeWorld(UiSchema s, out int worldPi)
        {
            worldPi = -1;
            for (int pi = 0; pi < s.Pages.Count; pi++)
                if (s.Pages[pi].Id == "world") { worldPi = pi; break; }
            return worldPi >= 0;
        }

        /// <summary>
        /// 旧版（405b248b）坐标 → 合并后「世界」页坐标。
        /// 旧 pi=worldPi 是视觉页：col0=Fov/HitFeedback/ItemTint/AmmoHud，col1=VisEnv/Fps；
        /// 旧 pi=worldPi+1 是世界页：block0/col0/card0=WorldAudio；更后面的页（杂项等）前移 1。
        /// 新 worldPi：block0(视觉) col0=Fov/AmmoHud，col1=VisEnv/Fps；
        ///             block1(世界设置) col0=HitFeedback/WorldAudio，col1=ItemTint。
        /// </summary>
        static string RemapCrosshairOnlyKey(string key, int worldPi)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi == 0 && bi == 1 && ci == 0 && ki == 0)
                return worldPi + ".1.0.2." + ri;      // 旧 战斗·准星 -> 世界设置 col0 card2
            return key;
        }

        /// <summary>上一版（ebe8bbb3）：准星独立子页 block2 col0 card0 → 世界设置 block1 col0 card2。</summary>
        static string RemapCrosshairIntoWorldKey(string key, int worldPi)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi == worldPi && bi == 2 && ci == 0 && ki == 0)
                return worldPi + ".1.0.2." + ri;
            return key;
        }

        /// <summary>
        /// 2736a54f -> 54a31073：战斗页拆成「杂项 / 自瞄」子页。
        /// 旧：block0 col1 card6 = cardAim（13 行：0..7 基础设置，8..12 静默/开火/扳机/FOV圈/360）。
        /// 新：block1(自瞄) col0 card0 = 前 8 行，col1 card0 = 后 5 行。
        /// </summary>
        static string RemapAimTabKey(string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi == 0 && bi == 0 && ci == 1 && ki == 6)
                return ri <= 7 ? "0.1.0.0." + ri : "0.1.1.0." + (ri - 8);
            return key;
        }

        static string RemapMergeWorldKey(string key, int worldPi)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi == 0 && bi == 1)
            {
                if (ci == 0 && ki == 0) return worldPi + ".1.0.2." + ri;   // 旧 战斗·准星 -> 世界设置 col0 card2
                return key;
            }
            string pre = worldPi + ".";
            if (pi == worldPi)
            {
                if (bi != 0) return key;
                if (ci == 0)
                {
                    switch (ki)
                    {
                        case 0: return pre + "0.0.0." + ri;   // Fov -> 视觉 col0 card0
                        case 1: return pre + "1.0.0." + ri;   // HitFeedback -> 世界设置 col0 card0
                        case 2: return pre + "1.1.0." + ri;   // ItemTint -> 世界设置 col1 card0
                        case 3: return pre + "0.0.1." + ri;   // AmmoHud -> 视觉 col0 card1
                    }
                }
                else if (ci == 1)
                {
                    switch (ki)
                    {
                        case 0: return pre + "0.1.0." + ri;   // VisEnv -> 视觉 col1 card0
                        case 1: return pre + "0.1.1." + ri;   // Fps -> 视觉 col1 card1
                    }
                }
                return key;
            }
            if (pi == worldPi + 1)
            {
                if (bi == 0 && ci == 0 && ki == 0)
                    return pre + "1.0.1." + ri;               // WorldAudio -> 世界设置 col0 card1
                return key;
            }
            if (pi > worldPi + 1)                             // 旧杂项在 world 之后，合并后前移 1 页
                return (pi - 1) + "." + bi + "." + ci + "." + ki + "." + ri;
            return key;
        }

        /// <summary>7753c072 / 5739144c 旧坐标 → 战局收益移入世界·视觉后的坐标。</summary>
        static string RemapRaidValueKey(string key)
        {
            // 战局收益：杂项·仓库管理 col0 card0 → 世界·视觉 col0 card3（帧率卡下方）
            if (key.StartsWith("5.3.0.0.", StringComparison.Ordinal))
                return "4.0.0.3." + key.Substring(8);
            // 修理增强：原仓库管理 col0 card1 前移到 col0 card0
            if (key.StartsWith("5.3.0.1.", StringComparison.Ordinal))
                return "5.3.0.0." + key.Substring(8);
            // 帧率显示：原视觉 col1 card1 整理到 col0 card2（战局收益上方）
            if (key.StartsWith("4.0.1.1.", StringComparison.Ordinal))
                return "4.0.0.2." + key.Substring(8);
            return key;
        }

        /// <summary>正式版 0.5.0（1fd900cd）旧坐标 → 当前正式版布局坐标。</summary>
        static string RemapStable050Key(string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;

            // 旧 0=地图 / 1=感知 / 2=ESP；新 0=ESP / 1=地图 / 2=感知
            if (pi == 0) return "1." + bi + "." + ci + "." + ki + "." + ri;
            if (pi == 1) return "2." + bi + "." + ci + "." + ki + "." + ri;
            if (pi == 2) return "0." + bi + "." + ci + "." + ki + "." + ri;

            // 旧 3=视觉页：合并进新 3=世界页（视觉子页 + 世界设置子页）
            if (pi == 3)
            {
                if (bi == 0 && ci == 0 && ki == 0) return "3.0.0.0." + ri;   // FOV
                if (bi == 0 && ci == 0 && ki == 1) return "3.0.0.1." + ri;   // 弹药 HUD
                if (bi == 0 && ci == 1 && ki == 0) return "3.0.1.0." + ri;   // 环境调节
                if (bi == 0 && ci == 1 && ki == 1) return "3.0.0.2." + ri;   // 帧率
                if (bi == 0 && ci == 1 && ki == 2) return "3.1.1.0." + ri;   // 物品背景 → 世界设置
                return key;
            }

            // 旧 4=世界页（空投/迫击炮/火车）→ 新世界设置 wOther（行序不变）
            if (pi == 4 && bi == 0 && ci == 0 && ki == 0)
                return "3.1.0.0." + ri;

            // 旧 5=杂项页（存档/搜索/跳蚤/给予/商人/仓库管理）
            if (pi == 5)
            {
                if (bi == 0 && ci == 0 && ki == 0) return "4.0.0.0." + ri;   // 技能
                if (bi == 1) return "4.1." + ci + "." + ki + "." + ri;       // 搜索子页（卡片结构不变）
                if (bi == 2) return "4.2.0.0." + ri;                         // 跳蚤
                if (bi == 3) return "4.0.1.0." + ri;                         // 给予 → 存档子页 cardGiveMail
                if (bi == 4) return "4.3.0.0." + ri;                         // 商人
                if (bi == 5)
                {
                    if (ci == 0 && ki == 0) return "3.0.0.3." + ri;          // 战局收益 → 世界·视觉
                    if (ci == 0 && ki == 1) return "4.4.0.0." + ri;          // 修理增强
                    if (ci == 1 && ki == 0) return "4.4.1.0." + ri;          // 快速归仓
                }
                return key;
            }

            // 旧 6=藏身处独立页 → 新杂项·藏身处子页
            if (pi == 6)
            {
                if (bi == 0 && ci == 0 && ki == 0) return "4.5.0.0." + ri;   // 核心
                if (bi == 0 && ci == 1 && ki == 0) return "4.5.1.0." + ri;   // 材料
                return key;
            }
            return key;
        }

        /// <summary>旧 schema（013d888e / 20d6ab6c）坐标 → 新 schema（7995d47c）坐标。</summary>
        static string RemapLegacyKey(string key, int miscPi, int cabPi, int cabBi, int cabCi, int cabKi)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;

            if (pi != miscPi) return key;              // 其它页面坐标未变
            if (bi == 0) return key;                   // 杂项·存档 未变
            if (bi == 1)                               // 旧 杂项·搜索（cardCabinet）→ 战斗·杂项·cardCabinet
            {
                if (ci != 0 || ki != 0) return key;
                return cabPi + "." + cabBi + "." + cabCi + "." + cabKi + "." + ri;
            }
            // 旧 2=flea / 3=trader / 4=manage → 新 1=flea / 2=trader / 3=manage
            return pi + "." + (bi - 1) + "." + ci + "." + ki + "." + ri;
        }

        /// <summary>
        /// 54a31073 -> 当前：自瞄子页重排为 NL Legitbot。
        /// 旧 block1：col0 card0 行 0..7 = 启用/按键/部位/FOV/速度/距离/仅可见/忽略队友；
        /// col1 card0 行 0..4 = 静默/自动开火/扳机/FOV圈/360。
        /// 新结构只保留 启用、快捷键、命中优先级(原部位)、视野范围、自动开火、显示FOV，其余旧行放弃并回落新默认值。
        /// </summary>
        /// <summary>
        /// e82d18a5 -> bc9690fd：战斗页子页签顺序改为 自瞄 / 暴力 / 杂项，blocks 同步重排；
        /// 杂项页重新分为两列六卡：col0 = 角色增强 / 武器增强 / 治疗与防护，
        /// col1 = 装填与搜索 / 投掷与交互 / 快捷行动。自动键和隐藏齿轮行按旧行 key 搬新坐标。
        /// </summary>
        static string RemapCombatMiscKey(string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi != 0) return key;                 // 其它页面坐标未变
            if (bi == 1) return "0.0." + ci + "." + ki + "." + ri;   // 旧自瞄 block1 -> 新 block0
            if (bi == 2) return "0.1." + ci + "." + ki + "." + ri;   // 旧暴力 block2 -> 新 block1
            if (bi != 0) return key;                 // 以下处理旧杂项 block0 -> 新 block2
            const string np = "0.2.";
            if (ci == 0)
            {
                if (ki == 0)                         // 旧 通用 cardCombatMisc（14 行）
                {
                    if (ri == 0 || ri == 1 || ri == 2) return np + "0.0." + ri;   // cNoRecoil / cReload / svStam
                    if (ri >= 3 && ri <= 11) return np + "1.0." + (ri - 3);       // alOn + 8 个隐藏 al* -> 装填与搜索
                    if (ri == 12) return np + "1.2.0";                            // exNow -> 快捷行动
                    if (ri == 13) return np + "0.0.3";                            // bushOn -> 角色增强第 4 行
                }
                else if (ki == 1 && ri >= 0 && ri <= 2) return np + "1.2." + (ri + 1);  // wAirDrop / wMortar / wTrain
            }
            else if (ci == 1)
            {
                if (ki == 0 && ri >= 0 && ri <= 3) return np + "0.1." + ri;       // cardWeaponEnh 原位搬到 col0
                if (ki == 1 && ri >= 0 && ri <= 2) return np + "0.2." + ri;       // cardHealEnh
                if (ki == 2 && ri == 0) return np + "0.2.3";                      // psOn -> 治疗与防护第 4 行
                if (ki == 3)                                                      // cardCombatExtra
                {
                    if (ri == 0) return np + "1.1.0";                             // qtOn
                    if (ri == 1) return np + "1.1.13";                            // osOn -> 投掷与交互最后
                    if (ri == 2) return np + "1.1.1";                             // gnWarnOn
                    if (ri == 3) return np + "1.1.2";                             // gnArcOn
                    if (ri >= 4 && ri <= 13) return np + "1.1." + (ri - 1);       // 10 个隐藏 gn*
                }
                if (ki == 4 && ri >= 0 && ri <= 2) return np + "1.0." + (ri + 9); // cardSearchEnh
                if (ki == 5 && ri >= 0 && ri <= 4) return np + "1.0." + (ri + 12); // cardCabinet
            }
            return key;
        }

        static string RemapLegitAimKey(UiSchema s, string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 5) return key;
            int pi, bi, ci, ki, ri;
            if (!int.TryParse(parts[0], NumberStyles.None, Inv, out pi)
                || !int.TryParse(parts[1], NumberStyles.None, Inv, out bi)
                || !int.TryParse(parts[2], NumberStyles.None, Inv, out ci)
                || !int.TryParse(parts[3], NumberStyles.None, Inv, out ki)
                || !int.TryParse(parts[4], NumberStyles.None, Inv, out ri))
                return key;
            if (pi != 0 || bi != 1 || ki != 0 || ci > 1) return key;
            string tk = null;
            if (ci == 0)
            {
                switch (ri)
                {
                    case 0: tk = "aiOn"; break;
                    case 1: tk = "aiKey"; break;
                    case 2: tk = "aiPrio"; break;
                    case 3: tk = "aiFov"; break;
                    default: return "";                 // 旧速度/距离/仅可见/忽略队友已废弃
                }
            }
            else
            {
                switch (ri)
                {
                    case 1: tk = "aiAutoFire"; break;
                    case 3: tk = "aiDrawFov"; break;
                    default: return "";                 // 旧静默/扳机/360 已废弃
                }
            }
            string found = FindRowCoord(s, tk);
            return found ?? "";
        }

        static string FindRowCoord(UiSchema s, string rowKey)
        {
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
                                if (card.Rows[ri].Key == rowKey)
                                    return pi + "." + bi + "." + ci + "." + ki + "." + ri;
                        }
                    }
                }
            }
            return null;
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
                    if (r.Key == "aiKey")
                    {
                        if (string.IsNullOrEmpty(v)) { r.BindKey = ""; return true; }
                        // 旧版 aiKey 是固定选项下拉：0=右键 1=左键 2=左Shift 3=左Alt 4=始终
                        if (v.Length == 1 && v[0] >= '0' && v[0] <= '4')
                        {
                            switch (v[0])
                            {
                                case '0': r.BindKey = "Mouse1"; break;
                                case '1': r.BindKey = "Mouse0"; break;
                                case '2': r.BindKey = "LeftShift"; break;
                                case '3': r.BindKey = "LeftAlt"; break;
                                default: r.BindKey = ""; break;
                            }
                            return true;
                        }
                        r.BindKey = v;
                        return true;
                    }
                    if (r.Multi)
                    {
                        // 旧版 aiPart（5 位：头/颈/胸/骨盆/大腿）→ 新版 12 位 aiPrio。
                        if (r.Key == "aiPrio" && !string.IsNullOrEmpty(v) && v.Length == 5)
                        {
                            for (int i = 0; i < r.Checked.Count; i++) r.Checked[i] = false;
                            if (r.Checked.Count >= 12)
                            {
                                r.Checked[0] = v[0] == '1';                       // Head
                                if (v[1] == '1') r.Checked[1] = true;             // Neck -> Upper chest
                                r.Checked[2] = v[2] == '1';                       // Spine3 -> Chest
                                r.Checked[5] = v[3] == '1';                       // Pelvis
                                if (v[4] == '1') { r.Checked[8] = true; r.Checked[9] = true; } // Thigh -> both thighs
                            }
                            return true;
                        }
                        // 旧版 aiPart 是单选 idx（0=头/1=颈/...），新 schema 改成多选位串；
                        // 短数字（"0".."4"）按旧单选迁移成只勾对应那一项，避免整项变成全不选。
                        if (r.Key == "aiPart" && !string.IsNullOrEmpty(v) && v.Length <= 2
                            && int.TryParse(v, NumberStyles.Integer, Inv, out int oldIdx))
                        {
                            int oi = r.Opts.Count == 0 ? 0 : Mathf.Clamp(oldIdx, 0, r.Opts.Count - 1);
                            for (int i = 0; i < r.Checked.Count; i++) r.Checked[i] = (i == oi);
                            return true;
                        }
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
