// GsScriptManager.cs — JS 脚本加载器运行时（Jint 沙箱）
//
// 设计要点（与玩家约定）：
//   - 脚本文件放在插件同目录 scripts\*.js，玩家可自由增删改；头部可用注释声明元信息：
//       // @id        稳定标识（可选，缺省用文件名；改显示名/换文件名都不丢配置）
//       // @name      显示名称
//       // @author    作者
//       // @version   版本
//       // @desc      简介
//   - 每个脚本一个独立 Jint Engine，关掉 CLR 访问，不交出任何 .NET / Unity / EFT 对象；
//     宿主只暴露纯数值/字符串回调，脚本拿到的数据都是 prelude 里 JSON.parse 出来的纯 JS 对象。
//   - 脚本读写文件、网络、请求管理员权限等能力一律没有：宿主只提供游戏数据读取、屏幕绘制、
//     自己的 KV 存储、通知、按键查询、sounds\ 目录内音效播放。
//   - 脚本配置独立存放在 %APPDATA%\Gamesense\scripts\data\<id>.json，不进主 cfg，
//     所以主 cfg 指纹、配置切换、以及分享 cfg 给没装该脚本的人都不会报错或丢配置。
//   - 某个脚本抛异常 / 死循环只停掉它自己，不影响插件、游戏和其他脚本。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Jint;
using UnityEngine;

namespace Gamesense.UI
{
    public sealed class ScriptEntry
    {
        public string Id = "";
        public string FileName = "";
        public string FilePath = "";
        public string ManifestName = "";
        public string Author = "";
        public string Mtime = "";       // 文件最后修改时间（本地时间，显示用）
        public string Version = "";
        public string Desc = "";
        public string CustomTitle = "";
        public bool Enabled = true;     // 玩家意愿（持久化）
        public bool Running;            // 引擎已加载且 onLoad 通过
        public string Error = "";       // 最近一次错误（空 = 正常）
        public int DrawCalls;

        public string Title
        {
            get
            {
                if (!string.IsNullOrEmpty(CustomTitle)) return CustomTitle;
                if (!string.IsNullOrEmpty(ManifestName)) return ManifestName;
                return Path.GetFileNameWithoutExtension(FileName);
            }
        }

        internal Engine Engine;
        internal Dictionary<string, string> Storage;
        internal bool StorageDirty;
        internal float NextSaveAt;
        internal const int MaxStorageBytes = 256 * 1024;
    }

    internal sealed class ScriptState
    {
        public bool Enabled = true;
        public string CustomTitle = "";
    }

    public static class GsScriptManager
    {
        const int MaxScripts = 64;
        const double CallTimeoutMs = 50.0;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static readonly List<ScriptEntry> Entries = new List<ScriptEntry>();
        public static int Revision { get; private set; }
        public static bool Initialized { get; private set; }

        static readonly Dictionary<string, ScriptState> _states =
            new Dictionary<string, ScriptState>(StringComparer.OrdinalIgnoreCase);
        static bool _wasInRaid;

        // ------------------------------------------------------------------ 目录
        public static string PluginDir
        {
            get
            {
                try
                {
                    var loc = typeof(GsScriptManager).Assembly.Location;
                    if (!string.IsNullOrEmpty(loc)) return Path.GetDirectoryName(loc) ?? "";
                }
                catch { }
                return AppDomain.CurrentDomain.BaseDirectory ?? "";
            }
        }

        /// <summary>玩家放 .js 的目录：插件同目录 \scripts\。</summary>
        public static string ScriptsDir => Path.Combine(PluginDir, "scripts");
        public static string DataRoot => Path.Combine(GsConfigIO.Root, "scripts");
        public static string DataDir => Path.Combine(DataRoot, "data");
        public static string TrashDir => Path.Combine(ScriptsDir, "_trash");
        static string StateFile => Path.Combine(DataRoot, "state.txt");

        static void Bump() { Revision++; }

        // ------------------------------------------------------------------ 启动 / 退出
        public static void Init()
        {
            if (Initialized) return;
            Initialized = true;
            _wasInRaid = false;
            try
            {
                Directory.CreateDirectory(ScriptsDir);
                Directory.CreateDirectory(DataRoot);
                Directory.CreateDirectory(DataDir);
                WriteReadmeIfMissing();
                LoadStates();
                Sync();
                Debug.Log("[Gamesense][Script] JS 加载器就绪：脚本目录 " + ScriptsDir + "，发现 " + Entries.Count + " 个脚本");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense][Script] 初始化失败（不影响其他功能）：" + e.Message);
            }
        }

        public static void Shutdown()
        {
            try
            {
                for (int i = 0; i < Entries.Count; i++)
                {
                    if (Entries[i].StorageDirty) SaveStorage(Entries[i], true);
                    UnloadEngine(Entries[i], true);
                }
                SaveStates();
            }
            catch { }
            GsScriptDraw.Shutdown();
            Entries.Clear();
            _states.Clear();
            Initialized = false;
        }

        static void WriteReadmeIfMissing()
        {
            try
            {
                string p = Path.Combine(ScriptsDir, "README.txt");
                if (File.Exists(p)) return;
                File.WriteAllText(p, ReadmeText, new UTF8Encoding(false));
            }
            catch { }
        }

        // ------------------------------------------------------------------ 状态持久化
        static void LoadStates()
        {
            _states.Clear();
            try
            {
                if (!File.Exists(StateFile)) return;
                var lines = File.ReadAllLines(StateFile, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 3) continue;
                    string kind = parts[0], id = parts[1];
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!_states.TryGetValue(id, out var st))
                    {
                        st = new ScriptState();
                        _states[id] = st;
                    }
                    if (kind == "enabled") st.Enabled = parts[2] == "1";
                    else if (kind == "name") st.CustomTitle = parts[2] ?? "";
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense][Script] 读取脚本状态失败（按默认处理）：" + e.Message);
                _states.Clear();
            }
        }

        static void SaveStates()
        {
            try
            {
                Directory.CreateDirectory(DataRoot);
                var sb = new StringBuilder();
                sb.AppendLine("# Gamesense JS Loader state v1");
                foreach (var kv in _states)
                {
                    var st = kv.Value;
                    if (st == null) continue;
                    sb.Append("enabled\t").Append(kv.Key).Append('\t').Append(st.Enabled ? "1" : "0").Append('\n');
                    if (!string.IsNullOrEmpty(st.CustomTitle))
                        sb.Append("name\t").Append(kv.Key).Append('\t')
                          .Append((st.CustomTitle ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')).Append('\n');
                }
                WriteAtomic(StateFile, sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense][Script] 保存脚本状态失败：" + e.Message);
            }
        }

        static ScriptState StateOf(string id)
        {
            if (!_states.TryGetValue(id, out var st))
            {
                st = new ScriptState();
                _states[id] = st;
            }
            return st;
        }

        static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        // ------------------------------------------------------------------ 扫描 / 清单
        sealed class DiskScript
        {
            public string Path, FileName, Id, Name, Author, Version, Desc, Mtime;
        }

        static DiskScript ParseDisk(string path)
        {
            var d = new DiskScript
            {
                Path = path,
                FileName = Path.GetFileName(path),
                Id = "",
                Name = "",
                Author = "",
                Version = "",
                Desc = "",
                Mtime = ""
            };
            try { d.Mtime = GsUser.FmtTime(File.GetLastWriteTime(path)); } catch { }
            try
            {
                var lines = File.ReadAllLines(path, Encoding.UTF8);
                int limit = Math.Min(lines.Length, 60);
                for (int i = 0; i < limit; i++)
                {
                    string s = (lines[i] ?? "").Trim();
                    if (s.Length == 0) continue;
                    if (!s.StartsWith("//")) break;
                    s = s.Substring(2).Trim();
                    if (!s.StartsWith("@")) continue;
                    s = s.Substring(1);
                    int sp = s.IndexOfAny(new[] { ' ', '\t', ':' });
                    string k, v;
                    if (sp < 0) { k = s; v = ""; }
                    else { k = s.Substring(0, sp).Trim(); v = s.Substring(sp + 1).Trim().TrimStart(':').Trim(); }
                    k = k.ToLowerInvariant();
                    if (k == "id") d.Id = SanitizeId(v);
                    else if (k == "name") d.Name = Clip(v, 48);
                    else if (k == "author") d.Author = Clip(v, 32);
                    else if (k == "version") d.Version = Clip(v, 16);
                    else if (k == "desc" || k == "description") d.Desc = Clip(v, 120);
                }
            }
            catch { }
            if (string.IsNullOrEmpty(d.Id))
                d.Id = SanitizeId(Path.GetFileNameWithoutExtension(path));
            if (string.IsNullOrEmpty(d.Id)) d.Id = "script";
            return d;
        }

        static string SanitizeId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < 40; i++)
            {
                char c = s[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')
                    sb.Append(c);
            }
            return sb.ToString().Trim('.');
        }

        static string Clip(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max);
        }

        static List<DiskScript> ScanDisk()
        {
            var list = new List<DiskScript>();
            try
            {
                Directory.CreateDirectory(ScriptsDir);
                var files = Directory.GetFiles(ScriptsDir, "*.js");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length && list.Count < MaxScripts; i++)
                {
                    var d = ParseDisk(files[i]);
                    string id = d.Id;
                    if (!used.Add(id))
                    {
                        int n = 2;
                        while (!used.Add(id + "_" + n)) n++;
                        d.Id = id + "_" + n;
                    }
                    list.Add(d);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense][Script] 扫描脚本目录失败：" + e.Message);
            }
            return list;
        }

        /// <summary>按磁盘现状增量同步脚本列表：新文件加入并启动，被删掉的卸载并移除，已有的保留运行状态。</summary>
        public static void Sync()
        {
            if (!Initialized) return;
            var disk = ScanDisk();
            var byPath = new Dictionary<string, ScriptEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Entries.Count; i++) byPath[Entries[i].FilePath] = Entries[i];

            // 移除磁盘上已经不存在的
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var e = Entries[i];
                if (!File.Exists(e.FilePath))
                {
                    if (e.StorageDirty) SaveStorage(e, true);
                    UnloadEngine(e, true);
                    Entries.RemoveAt(i);
                }
            }

            // 先按路径保留旧条目，再整体按磁盘顺序重组，保证 id 唯一
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < disk.Count; i++)
            {
                var d = disk[i];
                if (usedIds.Contains(d.Id))
                {
                    int n = 2;
                    while (!usedIds.Contains(d.Id + "_" + n)) n++;
                    d.Id = d.Id + "_" + n;
                }
                usedIds.Add(d.Id);

                byPath.TryGetValue(d.Path, out var e);
                if (e == null)
                {
                    e = new ScriptEntry
                    {
                        Id = d.Id,
                        FileName = d.FileName,
                        FilePath = d.Path,
                        ManifestName = d.Name,
                        Author = d.Author,
                        Mtime = d.Mtime,
                        Version = d.Version,
                        Desc = d.Desc
                    };
                    var st = StateOf(e.Id);
                    e.Enabled = st.Enabled;
                    e.CustomTitle = st.CustomTitle ?? "";
                    if (e.Enabled) LoadEngine(e);
                    Entries.Add(e);
                }
                else
                {
                    e.FileName = d.FileName;
                    e.ManifestName = d.Name;
                    e.Author = d.Author;
                    e.Mtime = d.Mtime;
                    e.Version = d.Version;
                    e.Desc = d.Desc;
                    // 只要 id 没变就保留运行中的引擎；id 变了说明作者改了 @id，按新 id 重载
                    if (!string.Equals(e.Id, d.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        UnloadEngine(e, true);
                        e.Id = d.Id;
                        e.Storage = null;      // 按新 id 重新读独立存储
                        var st2 = StateOf(e.Id);
                        e.Enabled = st2.Enabled;
                        e.CustomTitle = st2.CustomTitle ?? "";
                        if (e.Enabled) LoadEngine(e);
                    }
                }
            }
            // 清理被移除条目的进程内实例（保留 _states 和 storage 文件，重新放回脚本还能接上）
            Bump();
        }

        /// <summary>重载全部：卸载所有引擎、重新读脚本状态、重新扫描并从磁盘加载。</summary>
        public static void ReloadAll()
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].StorageDirty) SaveStorage(Entries[i], true);
                UnloadEngine(Entries[i], true);
            }
            Entries.Clear();
            LoadStates();
            _wasInRaid = GsWorld.InRaid;
            Sync();
        }

        // ------------------------------------------------------------------ 加载 / 卸载引擎
        public static void ReloadScript(ScriptEntry e)
        {
            if (e == null) return;
            if (!File.Exists(e.FilePath))
            {
                e.Error = "文件不存在";
                e.Running = false;
                Bump();
                return;
            }
            // 重新读一遍 manifest，作者可能改了名字/版本
            var d = ParseDisk(e.FilePath);
            if (!string.IsNullOrEmpty(d.Name)) e.ManifestName = d.Name;
            e.Author = d.Author;
            e.Mtime = d.Mtime;
            e.Version = d.Version;
            e.Desc = d.Desc;
            LoadEngine(e);
            Bump();
        }

        static void LoadEngine(ScriptEntry e)
        {
            if (e.StorageDirty) SaveStorage(e, true);
            UnloadEngine(e, false);
            e.Error = "";
            e.Running = false;
            string code;
            try { code = File.ReadAllText(e.FilePath, Encoding.UTF8); }
            catch (Exception ex)
            {
                FailEntry(e, "读取失败：" + ex.Message);
                return;
            }
            if (string.IsNullOrWhiteSpace(code))
            {
                FailEntry(e, "脚本内容为空");
                return;
            }
            EnsureStorage(e);
            try
            {
                var eng = CreateEngine(e);
                e.Engine = eng;
                ResetConstraints(eng);
                eng.Execute(Prelude);
                ResetConstraints(eng);
                eng.Execute(code);
                RunningInvoke(e, "__gsLoad", null, true);
                e.Running = true;
                e.Error = "";
                Debug.Log("[Gamesense][Script] 已启动：" + e.Title + " (" + e.Id + ")");
            }
            catch (Exception ex)
            {
                string msg = FriendlyError(ex);
                try { if (e.Engine != null) { ResetConstraints(e.Engine); e.Engine.Invoke("__gsUnload"); } } catch { }
                e.Engine = null;
                e.Running = false;
                e.Error = msg;
                Debug.LogWarning("[Gamesense][Script] 加载失败 " + e.Title + "：" + msg);
            }
        }

        static void FailEntry(ScriptEntry e, string msg)
        {
            e.Engine = null;
            e.Running = false;
            e.Error = msg;
            Debug.LogWarning("[Gamesense][Script] " + e.Title + "：" + msg);
        }

        static void UnloadEngine(ScriptEntry e, bool clearError)
        {
            if (e == null) return;
            var eng = e.Engine;
            e.Engine = null;
            e.Running = false;
            if (eng != null)
            {
                try
                {
                    ResetConstraints(eng);
                    eng.Invoke("__gsUnload");
                }
                catch { }
            }
            if (clearError) e.Error = "";
        }

        static void EnsureStorage(ScriptEntry e)
        {
            if (e.Storage != null) return;
            e.Storage = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string p = StoragePath(e);
                if (!File.Exists(p)) return;
                var txt = File.ReadAllText(p, Encoding.UTF8);
                var obj = GsJson.Parse(txt) as Dictionary<string, object>;
                if (obj == null) return;
                foreach (var kv in obj)
                {
                    if (kv.Key == null) continue;
                    string raw = kv.Value as string;
                    if (raw == null) continue;
                    e.Storage[kv.Key] = raw;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Gamesense][Script] 读取 " + e.Id + " 的脚本数据失败（按空处理）：" + ex.Message);
                e.Storage.Clear();
            }
        }

        static string StoragePath(ScriptEntry e)
        {
            string id = SanitizeId(e.Id);
            if (string.IsNullOrEmpty(id)) id = "script";
            return Path.Combine(DataDir, id + ".json");
        }

        static void SaveStorage(ScriptEntry e, bool force)
        {
            if (e == null) return;
            if (e.Storage == null) return;
            if (!e.StorageDirty && !force) return;
            try
            {
                Directory.CreateDirectory(DataDir);
                var sb = new StringBuilder();
                sb.Append('{');
                bool first = true;
                foreach (var kv in e.Storage)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(Esc(kv.Key)).Append("\":\"").Append(Esc(kv.Value ?? "null")).Append('"');
                }
                sb.Append('}');
                WriteAtomic(StoragePath(e), sb.ToString());
                e.StorageDirty = false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Gamesense][Script] 保存 " + e.Id + " 的脚本数据失败：" + ex.Message);
            }
        }

        static void ResetConstraints(Engine eng)
        {
            try { eng.Constraints.Reset(); } catch { }
        }

        static void RunningInvoke(ScriptEntry e, string fn, object[] args, bool loadPhase)
        {
            var eng = e.Engine;
            if (eng == null) throw new InvalidOperationException("脚本未加载");
            // 每次调脚本前 Reset：Jint 的超时 / 最大语句数按单次调用重新计时、计数
            ResetConstraints(eng);
            if (args == null || args.Length == 0) eng.Invoke(fn);
            else eng.Invoke(fn, args);
        }

        static Engine CreateEngine(ScriptEntry e)
        {
            Engine eng = null;
            eng = new Engine(o =>
            {
                o.Strict(false);
                o.TimeoutInterval(TimeSpan.FromMilliseconds(CallTimeoutMs));
                o.MaxStatements(1500000);
                o.LimitMemory(24_000_000);
            });
            eng.SetValue("__gsLog", new Action<string>(s => ScriptLog(e, s)));
            eng.SetValue("__gsNotify", new Action<string, string>((t, m) =>
            {
                try { GsNotify.Notify(Clip(t, 32), Clip(m, 180), 3f); } catch { }
            }));
            eng.SetValue("__gsStorageGet", new Func<string, string>(k => StorageGet(e, k)));
            eng.SetValue("__gsStorageSet", new Action<string, string>((k, v) => StorageSet(e, k, v)));
            eng.SetValue("__gsRaid", new Func<string>(() => RaidJson()));
            eng.SetValue("__gsPlayers", new Func<string>(() => PlayersJson()));
            eng.SetValue("__gsLoot", new Func<string>(() => LootJson()));
            eng.SetValue("__gsCorpses", new Func<string>(() => CorpsesJson()));
            eng.SetValue("__gsW2S", new Func<double, double, double, string>(W2SJson));
            eng.SetValue("__gsScreen", new Func<string>(() => "{\"width\":" + Screen.width + ",\"height\":" + Screen.height + "}"));
            eng.SetValue("__gsKeyDown", new Func<string, bool>(KeyDown));
            eng.SetValue("__gsKeyHeld", new Func<string, bool>(KeyHeld));
            eng.SetValue("__gsSound", new Func<string, double, bool>(ScriptSound));
            eng.SetValue("__gsDrawText", new Action<double, double, string, double, string, int>((x, y, text, size, color, align) =>
            {
                if (e.DrawCalls++ > 500) return;
                GsScriptDraw.AddText((float)x, (float)y, text, (float)size, GsScriptDraw.ParseColor(color), align);
            }));
            eng.SetValue("__gsDrawLine", new Action<double, double, double, double, string, double>((x1, y1, x2, y2, color, thick) =>
            {
                if (e.DrawCalls++ > 500) return;
                GsScriptDraw.AddLine((float)x1, (float)y1, (float)x2, (float)y2, GsScriptDraw.ParseColor(color), (float)thick);
            }));
            eng.SetValue("__gsDrawRect", new Action<double, double, double, double, string>((x, y, w, h, color) =>
            {
                if (e.DrawCalls++ > 500) return;
                GsScriptDraw.AddRect((float)x, (float)y, (float)w, (float)h, GsScriptDraw.ParseColor(color));
            }));
            return eng;
        }

        static void ScriptLog(ScriptEntry e, string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (s.Length > 200) s = s.Substring(0, 200);
            Debug.Log("[Script:" + e.Id + "] " + s);
        }

        static string StorageGet(ScriptEntry e, string key)
        {
            EnsureStorage(e);
            if (string.IsNullOrEmpty(key)) return null;
            if (key.Length > 64) key = key.Substring(0, 64);
            return e.Storage.TryGetValue(key, out var raw) ? raw : null;
        }

        static void StorageSet(ScriptEntry e, string key, string jsonValue)
        {
            EnsureStorage(e);
            if (string.IsNullOrEmpty(key)) return;
            if (key.Length > 64) key = key.Substring(0, 64);
            if (jsonValue == null) jsonValue = "null";
            if (jsonValue.Length > 64 * 1024) return;
            int total = 0;
            foreach (var kv in e.Storage) total += kv.Key.Length + (kv.Value != null ? kv.Value.Length : 0);
            if (total > ScriptEntry.MaxStorageBytes) return;
            e.Storage[key] = jsonValue;
            if (!e.StorageDirty)
            {
                e.StorageDirty = true;
                e.NextSaveAt = Time.unscaledTime + 0.8f;   // 防抖只在首次变脏时计时，持续写也能每 0.8s 落一次盘
            }
        }

        // ------------------------------------------------------------------ 对外操作
        public static void SetEnabled(ScriptEntry e, bool on)
        {
            if (e == null) return;
            var st = StateOf(e.Id);
            st.Enabled = on;
            e.Enabled = on;
            if (on)
            {
                LoadEngine(e);
            }
            else
            {
                if (e.StorageDirty) SaveStorage(e, true);
                UnloadEngine(e, true);
            }
            SaveStates();
            Bump();
        }

        public static void RenameScript(ScriptEntry e, string newTitle)
        {
            if (e == null) return;
            newTitle = (newTitle ?? "").Trim();
            if (newTitle.Length > 40) newTitle = newTitle.Substring(0, 40);
            e.CustomTitle = newTitle;
            var st = StateOf(e.Id);
            st.CustomTitle = newTitle;
            SaveStates();
            Bump();
        }

        public static bool DeleteScript(ScriptEntry e)
        {
            if (e == null) return false;
            try
            {
                if (e.StorageDirty) SaveStorage(e, true);
                UnloadEngine(e, true);
                if (File.Exists(e.FilePath))
                {
                    Directory.CreateDirectory(TrashDir);
                    string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
                    string dst = Path.Combine(TrashDir, Path.GetFileNameWithoutExtension(e.FileName) + "_" + stamp + ".js");
                    try { File.Move(e.FilePath, dst); }
                    catch { File.Delete(e.FilePath); }
                }
                Entries.Remove(e);
                Bump();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Gamesense][Script] 删除脚本失败：" + ex.Message);
                return false;
            }
        }

        public static ScriptEntry CreateNewScript()
        {
            try
            {
                Directory.CreateDirectory(ScriptsDir);
                int n = 1;
                string path, id;
                do
                {
                    id = "my_script_" + n;
                    path = Path.Combine(ScriptsDir, id + ".js");
                    n++;
                } while (File.Exists(path) || _states.ContainsKey(id));

                string title = GsI18n.IsZh ? ("我的脚本 " + (n - 1)) : ("My Script " + (n - 1));
                string content = NewScriptTemplate(id, title);
                File.WriteAllText(path, content, new UTF8Encoding(false));
                var st = StateOf(id);
                st.Enabled = true;
                st.CustomTitle = "";
                Sync();
                SaveStates();
                Bump();
                for (int i = 0; i < Entries.Count; i++)
                    if (string.Equals(Entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Entries[i];
                return null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Gamesense][Script] 新建脚本失败：" + ex.Message);
                return null;
            }
        }

        public static bool OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(ScriptsDir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + ScriptsDir.Replace('/', '\\') + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense][Script] 打开脚本目录失败：" + e.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------ 每帧
        public static void Tick(float dt)
        {
            if (!Initialized) return;
            GsScriptDraw.BeginFrame();
            bool inRaid = false;
            try { inRaid = GsWorld.InRaid; } catch { }
            if (inRaid != _wasInRaid)
            {
                _wasInRaid = inRaid;
                string ev = inRaid ? "raidStart" : "raidEnd";
                for (int i = 0; i < Entries.Count; i++)
                {
                    var e = Entries[i];
                    if (!e.Running || e.Engine == null) continue;
                    try
                    {
                        ResetConstraints(e.Engine);
                        e.Engine.Invoke("__gsDispatch", ev, "{}");
                    }
                    catch (Exception ex) { RuntimeFail(e, ex); }
                }
            }

            float now = Time.unscaledTime;
            for (int i = 0; i < Entries.Count; i++)
            {
                var e = Entries[i];
                if (e.Running && e.Engine != null)
                {
                    e.DrawCalls = 0;
                    try
                    {
                        // 每次调用前 Reset：Jint 的超时 / 最大语句数按单次调用重新计时、计数
                        ResetConstraints(e.Engine);
                        e.Engine.Invoke("__gsTick", (double)dt);
                    }
                    catch (Exception ex) { RuntimeFail(e, ex); }
                }
                if (e.StorageDirty && now >= e.NextSaveAt) SaveStorage(e, false);
            }
        }

        static void RuntimeFail(ScriptEntry e, Exception ex)
        {
            string msg = FriendlyError(ex);
            e.Error = msg;
            e.Running = false;
            var eng = e.Engine;
            e.Engine = null;
            if (eng != null)
            {
                try { ResetConstraints(eng); eng.Invoke("__gsUnload"); } catch { }
            }
            if (e.StorageDirty) SaveStorage(e, true);
            Debug.LogWarning("[Gamesense][Script] 脚本 " + e.Title + " 运行出错已停用：" + msg);
            Bump();
        }

        public static void LateDraw()
        {
            if (!Initialized) return;
            GsScriptDraw.Render();
        }

        static string FriendlyError(Exception ex)
        {
            string s = "";
            try { s = ex.Message ?? ex.GetType().Name; }
            catch { s = "未知错误"; }
            if (string.IsNullOrEmpty(s)) s = ex.GetType().Name;
            int nl = s.IndexOf('\n');
            if (nl > 0) s = s.Substring(0, nl);
            s = s.Trim();
            if (s.Length > 160) s = s.Substring(0, 160) + "…";
            return s;
        }

        // ------------------------------------------------------------------ 游戏数据读取（转 JSON）
        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static string F(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return "0";
            return v.ToString("0.###", Inv);
        }

        static string D(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            return v.ToString("0.##", Inv);
        }

        static string B(bool b) => b ? "true" : "false";

        static string RaidJson()
        {
            var sb = new StringBuilder(160);
            sb.Append('{');
            sb.Append("\"inRaid\":").Append(B(GsWorld.InRaid));
            sb.Append(",\"inHideout\":").Append(B(GsWorld.InHideout));
            sb.Append(",\"location\":\"").Append(Esc(GsWorld.LocationId ?? "")).Append('"');
            var p = GsWorld.MyPos;
            sb.Append(",\"local\":{\"x\":").Append(F(p.x))
              .Append(",\"y\":").Append(F(p.y))
              .Append(",\"z\":").Append(F(p.z))
              .Append(",\"yaw\":").Append(F(GsWorld.MyYaw)).Append('}');
            sb.Append('}');
            return sb.ToString();
        }

        static Camera MainCam()
        {
            try { return Camera.main; } catch { return null; }
        }

        /// <summary>世界坐标 → 屏幕左上原点像素坐标。返回 false 表示在相机后面/不可见。</summary>
        static bool W2S(Vector3 wp, Camera cam, out float sx, out float sy, out bool onScreen)
        {
            sx = 0f; sy = 0f; onScreen = false;
            if (cam == null) return false;
            try
            {
                var s = cam.WorldToScreenPoint(wp);
                if (s.z <= 0.05f) return false;
                int cw = cam.pixelWidth > 0 ? cam.pixelWidth : Screen.width;
                int ch = cam.pixelHeight > 0 ? cam.pixelHeight : Screen.height;
                sx = s.x;
                sy = ch - s.y;
                onScreen = sx >= 0f && sx <= cw && sy >= 0f && sy <= ch;
                return true;
            }
            catch { return false; }
        }

        static void AppendScreen(StringBuilder sb, Vector3 wp, Camera cam)
        {
            sb.Append('{');
            if (W2S(wp, cam, out float x, out float y, out bool on))
            {
                sb.Append("\"x\":").Append(F(x)).Append(",\"y\":").Append(F(y))
                  .Append(",\"onScreen\":").Append(B(on));
            }
            else
            {
                sb.Append("\"x\":0,\"y\":0,\"onScreen\":false");
            }
            sb.Append('}');
        }

        static string PlayersJson()
        {
            var sb = new StringBuilder(2048);
            sb.Append('[');
            var cam = MainCam();
            var list = GsWorld.Entities;
            bool first = true;
            int count = 0;
            for (int i = 0; i < list.Count && count < 80; i++)
            {
                EspEntity en;
                try { en = list[i]; } catch { continue; }
                if (en.Kind == EspKind.Me) continue;
                if (!first) sb.Append(',');
                first = false;
                count++;
                Vector3 head = en.HeadCenter.sqrMagnitude > 0.001f ? en.HeadCenter : en.Head;
                sb.Append('{');
                sb.Append("\"name\":\"").Append(Esc(en.Nick ?? "")).Append('"');
                sb.Append(",\"kind\":\"").Append(Esc(en.Kind.ToString())).Append('"');
                sb.Append(",\"dist\":").Append(F(en.Dist));
                sb.Append(",\"alive\":").Append(B(en.Alive));
                sb.Append(",\"visible\":").Append(B(en.Visible));
                sb.Append(",\"hasHp\":").Append(B(en.HasHp));
                sb.Append(",\"hp\":").Append(F(en.HpCur)).Append(",\"hpMax\":").Append(F(en.HpMax))
                  .Append(",\"hpRatio\":").Append(F(en.HpRatio));
                sb.Append(",\"hasArmor\":").Append(B(en.HasArmor)).Append(",\"armor\":").Append(F(en.ArmorPct))
                  .Append(",\"armorClass\":").Append(en.ArmorClass);
                sb.Append(",\"hasHelmet\":").Append(B(en.HasHelmet)).Append(",\"helmet\":").Append(F(en.HelmetPct))
                  .Append(",\"helmetClass\":").Append(en.HelmetClass);
                sb.Append(",\"hasWeapon\":").Append(B(en.HasWeapon))
                  .Append(",\"weapon\":\"").Append(Esc(en.WeaponName ?? "")).Append('"')
                  .Append(",\"ammo\":").Append(en.WeaponAmmo).Append(",\"ammoMax\":").Append(en.WeaponAmmoMax);
                sb.Append(",\"aiming\":").Append(B(en.IsAiming))
                  .Append(",\"searching\":").Append(B(en.IsSearching))
                  .Append(",\"crouching\":").Append(B(en.IsCrouching))
                  .Append(",\"prone\":").Append(B(en.IsProne))
                  .Append(",\"sprinting\":").Append(B(en.IsSprinting));
                sb.Append(",\"pos\":{\"x\":").Append(F(en.Chest.x)).Append(",\"y\":").Append(F(en.Chest.y))
                  .Append(",\"z\":").Append(F(en.Chest.z)).Append('}');
                sb.Append(",\"head\":{\"x\":").Append(F(head.x)).Append(",\"y\":").Append(F(head.y))
                  .Append(",\"z\":").Append(F(head.z)).Append('}');
                sb.Append(",\"feetPos\":{\"x\":").Append(F(en.Feet.x)).Append(",\"y\":").Append(F(en.Feet.y))
                  .Append(",\"z\":").Append(F(en.Feet.z)).Append('}');
                sb.Append(",\"screen\":"); AppendScreen(sb, en.Chest, cam);
                sb.Append(",\"headScreen\":"); AppendScreen(sb, head, cam);
                sb.Append(",\"feetScreen\":"); AppendScreen(sb, en.Feet, cam);
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        static string LootJson()
        {
            var sb = new StringBuilder(2048);
            sb.Append('[');
            var cam = MainCam();
            var list = GsWorld.Loot;
            bool first = true;
            int count = 0;
            for (int i = 0; i < list.Count && count < 120; i++)
            {
                LootMark l;
                try { l = list[i]; } catch { continue; }
                if (!first) sb.Append(',');
                first = false;
                count++;
                sb.Append('{');
                sb.Append("\"name\":\"").Append(Esc(l.Name ?? "")).Append('"');
                sb.Append(",\"price\":").Append(D(l.Price));
                sb.Append(",\"count\":").Append(l.Count);
                sb.Append(",\"tier\":").Append((int)l.Tier);
                sb.Append(",\"banned\":").Append(B(l.Banned));
                sb.Append(",\"dist\":").Append(F(l.Dist));
                sb.Append(",\"pos\":{\"x\":").Append(F(l.Pos.x)).Append(",\"y\":").Append(F(l.Pos.y))
                  .Append(",\"z\":").Append(F(l.Pos.z)).Append('}');
                sb.Append(",\"screen\":"); AppendScreen(sb, l.Pos, cam);
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        static string CorpsesJson()
        {
            var sb = new StringBuilder(1024);
            sb.Append('[');
            var cam = MainCam();
            var list = GsWorld.CorpseMarks;
            bool first = true;
            int count = 0;
            for (int i = 0; i < list.Count && count < 48; i++)
            {
                CorpseMark c;
                try { c = list[i]; } catch { continue; }
                if (!first) sb.Append(',');
                first = false;
                count++;
                sb.Append('{');
                sb.Append("\"name\":\"").Append(Esc(c.Name ?? "")).Append('"');
                sb.Append(",\"role\":\"").Append(Esc(c.Role ?? "")).Append('"');
                sb.Append(",\"kind\":\"").Append(Esc(c.Kind.ToString())).Append('"');
                sb.Append(",\"dist\":").Append(F(c.Dist));
                sb.Append(",\"visible\":").Append(B(c.Visible));
                sb.Append(",\"pos\":{\"x\":").Append(F(c.Pos.x)).Append(",\"y\":").Append(F(c.Pos.y))
                  .Append(",\"z\":").Append(F(c.Pos.z)).Append('}');
                sb.Append(",\"screen\":"); AppendScreen(sb, c.Pos, cam);
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        static string W2SJson(double x, double y, double z)
        {
            var cam = MainCam();
            var wp = new Vector3((float)x, (float)y, (float)z);
            bool ok = W2S(wp, cam, out float sx, out float sy, out bool on);
            return "{\"ok\":" + B(ok) + ",\"x\":" + F(sx) + ",\"y\":" + F(sy) + ",\"onScreen\":" + B(on) + "}";
        }

        // ------------------------------------------------------------------ 按键 / 音效
        static bool ResolveKey(string name, out KeyCode kc)
        {
            kc = KeyCode.None;
            if (string.IsNullOrEmpty(name)) return false;
            name = name.Trim();
            if (name.Length == 1)
            {
                char c = char.ToUpperInvariant(name[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    if (Enum.TryParse<KeyCode>(c == '0' ? "Alpha0" : c >= '1' && c <= '9' ? "Alpha" + c : c.ToString(), out kc))
                        return true;
                }
            }
            if (name.Equals("mouse0", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Mouse0; return true; }
            if (name.Equals("mouse1", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Mouse1; return true; }
            if (name.Equals("mouse2", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Mouse2; return true; }
            if (name.Equals("lmb", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Mouse0; return true; }
            if (name.Equals("rmb", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Mouse1; return true; }
            if (name.Equals("space", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.Space; return true; }
            if (name.Equals("shift", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.LeftShift; return true; }
            if (name.Equals("ctrl", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.LeftControl; return true; }
            if (name.Equals("alt", StringComparison.OrdinalIgnoreCase)) { kc = KeyCode.LeftAlt; return true; }
            return Enum.TryParse<KeyCode>(name, true, out kc) && kc != KeyCode.None;
        }

        static bool KeyDown(string name)
        {
            try { return ResolveKey(name, out var kc) && Input.GetKeyDown(kc); }
            catch { return false; }
        }

        static bool KeyHeld(string name)
        {
            try { return ResolveKey(name, out var kc) && Input.GetKey(kc); }
            catch { return false; }
        }

        static bool ScriptSound(string name, double volume)
        {
            try
            {
                if (string.IsNullOrEmpty(name)) return false;
                name = Path.GetFileName(name.Trim());
                if (string.IsNullOrEmpty(name)) return false;
                if (!name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return false;
                if (!File.Exists(Path.Combine(GsSound.Dir, name))) return false;
                if (double.IsNaN(volume) || double.IsInfinity(volume)) volume = 0.6;
                GsSound.PlayFile(name, Mathf.Clamp01((float)volume));
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ 模板 / 文档
        static string NewScriptTemplate(string id, string title)
        {
            string author = Clip(GsUser.Name, 32);
            if (author.Length == 0) author = GsUser.DefaultName;
            return
                "// @id " + id + "\n" +
                "// @name " + title + "\n" +
                "// @author " + author + "\n" +
                "// @version 1.0\n" +
                "// @desc 新建脚本模板：修改这个文件后点「重载」即可生效\n" +
                "//\n" +
                "// 生命周期：onLoad() / onTick(dt) / onUnload() 可选；也可以 ctx.on(\"raidStart\", fn)\n" +
                "// 示例：战局中在屏幕左上角显示存活人数与帧间隔\n" +
                "\n" +
                "var blink = 0;\n" +
                "\n" +
                "function onLoad(ctx) {\n" +
                "  ctx.log(\"脚本已加载\");\n" +
                "}\n" +
                "\n" +
                "function onTick(ctx, dt) {\n" +
                "  var r = ctx.raid();\n" +
                "  if (!r.inRaid) return;\n" +
                "  blink += dt;\n" +
                "  var ps = ctx.players();\n" +
                "  var alive = 0;\n" +
                "  for (var i = 0; i < ps.length; i++) if (ps[i].alive) alive++;\n" +
                "  ctx.draw.text(24, 24, \"敌人: \" + alive, { size: 16, color: \"#FFFFFF\", align: \"left\" });\n" +
                "}\n";
        }

        const string ReadmeText =
            "Gamesense JS 加载器（v1）\r\n" +
            "==============================\r\n\r\n" +
            "把 .js 文件放进这个目录，打开游戏菜单「JS 加载器」页即可看到并启用/停用/重命名。\r\n" +
            "脚本配置（ctx.storage）保存在 %APPDATA%\\Gamesense\\scripts\\data\\，与主 cfg 分开。\r\n\r\n" +
            "一、脚本头部元信息（// 注释，可选）\r\n" +
            "  // @id 唯一标识（只用字母数字 _ - .；缺省用文件名；改显示名或换文件名不丢配置）\r\n" +
            "  // @name 显示名称\r\n" +
            "  // @author 作者\r\n" +
            "  // @version 版本\r\n" +
            "  // @desc 简介\r\n\r\n" +
            "二、生命周期（全局函数，都可选）\r\n" +
            "  function onLoad(ctx) {}\r\n" +
            "  function onTick(ctx, dt) {}      // 每帧调用，dt 为秒\r\n" +
            "  function onUnload(ctx) {}\r\n" +
            "  也可在 onLoad 里 ctx.on(\"tick\", fn) / ctx.on(\"raidStart\", fn) / ctx.on(\"raidEnd\", fn)\r\n\r\n" +
            "三、ctx API\r\n" +
            "  ctx.log(...args)                      输出到 BepInEx 日志\r\n" +
            "  ctx.notify(title, msg)                右上角通知\r\n" +
            "  ctx.raid()                            { inRaid, inHideout, location, local:{x,y,z,yaw} }\r\n" +
            "  ctx.players()                         敌人数组：name, kind, dist, alive, visible, hp, hpMax, hpRatio,\r\n" +
            "                                        armor, helmet, weapon, ammo, aiming, crouching, prone, sprinting,\r\n" +
            "                                        pos{x,y,z}, head, feetPos, screen{x,y,onScreen}, headScreen, feetScreen\r\n" +
            "  ctx.loot()                            物资数组：name, price, count, tier, banned, dist, pos, screen\r\n" +
            "  ctx.corpses()                         尸体数组：name, role, kind, dist, visible, pos, screen\r\n" +
            "  ctx.worldToScreen(x, y, z)            { ok, x, y, onScreen }（屏幕左上原点像素）\r\n" +
            "  ctx.screen()                          { width, height }\r\n" +
            "  ctx.storage.get(key, def) / ctx.storage.set(key, value)   每个脚本独立的永久存储（JSON 值，<=256KB）\r\n" +
            "  ctx.keyDown(\"F2\") / ctx.keyHeld(\"F2\")  支持字母数字、F1-F12、Space、Shift、Ctrl、Alt、LMB/RMB/Mouse0\r\n" +
            "  ctx.sound.play(\"Sense.wav\", 0.6)      只能播放插件 sounds\\ 目录内已有的 .wav\r\n" +
            "  ctx.draw.text(x, y, text, { size: 14, color: \"#FFFFFF\", align: \"left\" })\r\n" +
            "  ctx.draw.line(x1, y1, x2, y2, { color: \"#FFFFFF\", thickness: 1 })\r\n" +
            "  ctx.draw.rect(x, y, w, h, { fill: \"#00000080\" })\r\n" +
            "  ctx.draw.box(x, y, w, h, { color: \"#3DE08A\", thickness: 1, fill: \"#00000040\" })\r\n" +
            "  ctx.draw.circle(cx, cy, r, { color: \"#FFFFFF\", thickness: 1 })\r\n" +
            "  颜色支持 #RGB / #RRGGBB / #RRGGBBAA；绘制坐标是屏幕像素，左上角为 (0,0)\r\n\r\n" +
            "四、安全边界\r\n" +
            "  脚本不能访问文件系统、网络、进程、注册表、.NET/Unity 对象，也不能开线程或下载程序；\r\n" +
            "  宿主只提供上面的安全 API，所以把脚本分享给别人不会让对方电脑有被读文件/装木马的风险。\r\n" +
            "  每个脚本独立引擎，单个脚本报错、死循环只停用它自己，不影响游戏、插件和其他脚本。\r\n";

        // ------------------------------------------------------------------ JS prelude
        const string Prelude = """
(function (g) {
  var H = {
    log: g.__gsLog, notify: g.__gsNotify,
    sget: g.__gsStorageGet, sset: g.__gsStorageSet,
    raid: g.__gsRaid, players: g.__gsPlayers, loot: g.__gsLoot, corpses: g.__gsCorpses,
    w2s: g.__gsW2S, screen: g.__gsScreen,
    keyDown: g.__gsKeyDown, keyHeld: g.__gsKeyHeld, sound: g.__gsSound,
    text: g.__gsDrawText, line: g.__gsDrawLine, rect: g.__gsDrawRect
  };
  var names = ["__gsLog", "__gsNotify", "__gsStorageGet", "__gsStorageSet", "__gsRaid", "__gsPlayers",
               "__gsLoot", "__gsCorpses", "__gsW2S", "__gsScreen", "__gsKeyDown", "__gsKeyHeld",
               "__gsSound", "__gsDrawText", "__gsDrawLine", "__gsDrawRect"];
  for (var i = 0; i < names.length; i++) { try { g[names[i]] = undefined; } catch (e) {} }

  var handlers = {};
  function on(name, fn) { if (typeof fn === 'function') { (handlers[name] || (handlers[name] = [])).push(fn); } }

  var ctx = {};
  ctx.api = "gamesense-js/1";
  ctx.log = function () {
    var a = [];
    for (var i = 0; i < arguments.length; i++) a.push(String(arguments[i]));
    H.log(a.join(' '));
  };
  ctx.notify = function (title, msg) {
    H.notify(title == null ? "" : String(title), msg == null ? "" : String(msg));
  };
  ctx.raid = function () { return JSON.parse(H.raid()); };
  ctx.players = function () { return JSON.parse(H.players()); };
  ctx.loot = function () { return JSON.parse(H.loot()); };
  ctx.corpses = function () { return JSON.parse(H.corpses()); };
  ctx.worldToScreen = function (x, y, z) { return JSON.parse(H.w2s(Number(x) || 0, Number(y) || 0, Number(z) || 0)); };
  ctx.screen = function () { var s = JSON.parse(H.screen()); return { width: s.width, height: s.height }; };
  ctx.storage = {
    get: function (key, def) {
      var raw = H.sget(String(key));
      if (raw === null || raw === undefined) return def;
      try { return JSON.parse(raw); } catch (e) { return def; }
    },
    set: function (key, val) {
      var raw;
      try { raw = JSON.stringify(val); } catch (e) { raw = "null"; }
      if (raw === undefined) raw = "null";
      H.sset(String(key), String(raw));
    }
  };
  ctx.keyDown = function (k) { return !!H.keyDown(String(k)); };
  ctx.keyHeld = function (k) { return !!H.keyHeld(String(k)); };
  ctx.key = ctx.keyDown;
  ctx.sound = {
    play: function (name, vol) { return !!H.sound(String(name), vol == null ? 0.6 : Number(vol)); }
  };
  ctx.draw = {
    text: function (x, y, text, opt) {
      var size = 14, color = "#FFFFFF", align = "left";
      if (typeof opt === 'number') size = opt;
      else if (opt) {
        if (opt.size != null) size = Number(opt.size);
        if (opt.color != null) color = String(opt.color);
        if (opt.align != null) align = String(opt.align);
      }
      var a = align === 'center' ? 1 : (align === 'right' ? 2 : 0);
      H.text(Number(x) || 0, Number(y) || 0, String(text), size, color, a);
    },
    line: function (x1, y1, x2, y2, opt) {
      var color = "#FFFFFF", t = 1;
      if (typeof opt === 'string') color = opt;
      else if (opt) {
        if (opt.color != null) color = String(opt.color);
        if (opt.thickness != null) t = Number(opt.thickness);
      }
      H.line(Number(x1) || 0, Number(y1) || 0, Number(x2) || 0, Number(y2) || 0, color, t);
    },
    rect: function (x, y, w, h, opt) {
      var fill = "#FFFFFF";
      if (typeof opt === 'string') fill = opt;
      else if (opt) {
        if (opt.fill != null) fill = String(opt.fill);
        else if (opt.color != null) fill = String(opt.color);
      }
      H.rect(Number(x) || 0, Number(y) || 0, Number(w) || 0, Number(h) || 0, fill);
    },
    box: function (x, y, w, h, opt) {
      var color = "#FFFFFF", t = 1, fill = null;
      if (typeof opt === 'string') color = opt;
      else if (opt) {
        if (opt.color != null) color = String(opt.color);
        if (opt.thickness != null) t = Number(opt.thickness);
        if (opt.fill != null) fill = String(opt.fill);
      }
      x = Number(x) || 0; y = Number(y) || 0; w = Number(w) || 0; h = Number(h) || 0;
      if (fill) H.rect(x, y, w, h, fill);
      H.line(x, y, x + w, y, color, t);
      H.line(x + w, y, x + w, y + h, color, t);
      H.line(x + w, y + h, x, y + h, color, t);
      H.line(x, y + h, x, y, color, t);
    },
    circle: function (cx, cy, r, opt) {
      var color = "#FFFFFF", t = 1;
      if (typeof opt === 'string') color = opt;
      else if (opt) {
        if (opt.color != null) color = String(opt.color);
        if (opt.thickness != null) t = Number(opt.thickness);
      }
      cx = Number(cx) || 0; cy = Number(cy) || 0; r = Number(r) || 0;
      var n = 24, px = cx + r, py = cy;
      for (var i = 1; i <= n; i++) {
        var a = i / n * Math.PI * 2;
        var qx = cx + Math.cos(a) * r, qy = cy + Math.sin(a) * r;
        H.line(px, py, qx, qy, color, t);
        px = qx; py = qy;
      }
    }
  };
  ctx.on = function (name, fn) { on(String(name), fn); return ctx; };

  g.ctx = ctx;
  g.__gsLoad = function () { if (typeof onLoad === 'function') onLoad(ctx); };
  g.__gsTick = function (dt) {
    dt = Number(dt) || 0;
    if (typeof onTick === 'function') onTick(ctx, dt);
    var list = handlers["tick"];
    if (list) for (var i = 0; i < list.length; i++) list[i](dt, ctx);
  };
  g.__gsUnload = function () { if (typeof onUnload === 'function') onUnload(ctx); };
  g.__gsDispatch = function (name, json) {
    var data = JSON.parse(json || "{}");
    var list = handlers[name];
    if (list) for (var i = 0; i < list.length; i++) list[i](data, ctx);
    if (typeof onEvent === 'function') onEvent(name, data, ctx);
  };
})(this);
""";
    }
}