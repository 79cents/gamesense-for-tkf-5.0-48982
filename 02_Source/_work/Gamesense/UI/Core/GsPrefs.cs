// GsPrefs.cs — 本机小配置存储（替代 UnityEngine.PlayerPrefs）
//
// 为什么不用 PlayerPrefs：
//   SPT 5.0 正式版的 SPTushonka.Custom 把 9 个 PlayerPrefs icall 重定向到了
//   它自己的托管委托；新版 BepInEx/Il2CppInterop (1.6.26) 生成的 PlayerPrefs
//   使用新的 *_Injected 委托类型，Marshal.GetDelegateForFunctionPointer<T>
//   拿到 SPTushonka 注册的旧委托指针时会抛 InvalidCastException，导致
//   UnityEngine.PlayerPrefs 静态构造函数直接失败。插件自己落盘最稳。
//
// 存储位置：%APPDATA%\Gamesense\prefs.json（与 cfg 目录同级）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Gamesense.UI
{
    public static class GsPrefs
    {
        static readonly object _lock = new object();
        static Dictionary<string, string> _data;
        static bool _dirty;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Gamesense");
                return Path.Combine(dir, "prefs.json");
            }
        }

        static Dictionary<string, string> Data
        {
            get
            {
                if (_data != null) return _data;
                lock (_lock)
                {
                    if (_data != null) return _data;
                    var d = new Dictionary<string, string>(StringComparer.Ordinal);
                    try
                    {
                        string path = FilePath;
                        if (File.Exists(path))
                        {
                            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                            if (parsed != null)
                                foreach (var kv in parsed) d[kv.Key] = kv.Value;
                        }
                    }
                    catch { /* 配置损坏/不可读时退回默认值 */ }
                    _data = d;
                    return _data;
                }
            }
        }

        public static string GetString(string key, string defaultValue)
        {
            try
            {
                return Data.TryGetValue(key, out var v) && v != null ? v : defaultValue;
            }
            catch { return defaultValue; }
        }

        public static void SetString(string key, string value)
        {
            try
            {
                lock (_lock)
                {
                    Data[key] = value ?? "";
                    _dirty = true;
                }
            }
            catch { }
        }

        public static int GetInt(string key, int defaultValue)
        {
            try
            {
                string s = GetString(key, null);
                if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                    return v;
            }
            catch { }
            return defaultValue;
        }

        public static void SetInt(string key, int value)
        {
            SetString(key, value.ToString(CultureInfo.InvariantCulture));
        }

        public static float GetFloat(string key, float defaultValue)
        {
            try
            {
                string s = GetString(key, null);
                if (s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                    return v;
            }
            catch { }
            return defaultValue;
        }

        public static void SetFloat(string key, float value)
        {
            SetString(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        public static void Save()
        {
            try
            {
                lock (_lock)
                {
                    if (!_dirty && File.Exists(FilePath)) return;
                    string path = FilePath;
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    _dirty = false;
                }
            }
            catch { /* 写失败不影响游戏内运行 */ }
        }
    }
}