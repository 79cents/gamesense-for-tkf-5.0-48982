// GsSound.cs — 所有功能音效共用的音频服务
//
// 约定（方便后续命中音效、击杀音效等直接接入）：
//   - 音频文件统一放在插件同目录 sounds\ 下，不嵌入 dll；玩家可自行替换 / 添加 .wav
//   - 每个音效在 schema 里配两条隐藏行：
//       <prefix>Vol   slider  0..100   音量百分比
//       <prefix>Audio audio   file     当前选中的文件名
//   - 功能侧只调 GsSound.PlayKey("snAudio", "snVol", "Sense.wav", 50f)
//   - 齿轮弹层里用 {"k":"snAudio","type":"audio","v":"Sense.wav","volk":"snVol"} 自动生成选择+试听
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsSound
    {
        // 100% 滑条对应 0.6 峰值增益，和原感知音效的响度刻度保持一致
        const float MasterGain = 0.6f;
        const int MaxDataBytes = 64 * 1024 * 1024;

        class CacheEntry
        {
            public AudioClip Clip;
            public long Stamp;
        }

        static AudioSource _src;
        static readonly Dictionary<string, CacheEntry> _cache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        static string _dir;

        public static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                string baseDir = "";
                try
                {
                    var asm = typeof(GsSound).Assembly;
                    string loc = asm != null ? asm.Location : null;
                    if (!string.IsNullOrEmpty(loc)) baseDir = Path.GetDirectoryName(loc) ?? "";
                }
                catch { }
                _dir = Path.Combine(baseDir, "sounds");
                return _dir;
            }
        }

        static string SafeName(string file)
        {
            if (string.IsNullOrEmpty(file)) return "";
            try { return Path.GetFileName(file); }
            catch { return file; }
        }

        /// 某个音量滑条当前的增益（0..MasterGain），供试听和播放共用
        public static float VolumeOf(string volKey, float defPercent = 50f)
        {
            float pct = defPercent;
            if (!string.IsNullOrEmpty(volKey))
            {
                var r = GsVars.Get(volKey);
                if (r != null) pct = r.Val;
            }
            if (float.IsNaN(pct) || float.IsInfinity(pct)) pct = defPercent;
            return Mathf.Clamp01(pct / 100f) * MasterGain;
        }

        /// 按 schema 里的隐藏行播放：fileKey 选文件、volKey 读音量；选了但文件没了就回落默认音频
        public static void PlayKey(string fileKey, string volKey, string defaultFile, float defPercent = 50f)
        {
            try
            {
                string file = GsVars.Str(fileKey, defaultFile);
                if (string.IsNullOrEmpty(file)) file = defaultFile;
                var clip = LoadClip(file);
                if (clip == null && !string.IsNullOrEmpty(defaultFile) &&
                    !string.Equals(SafeName(file), SafeName(defaultFile), StringComparison.OrdinalIgnoreCase))
                {
                    clip = LoadClip(defaultFile);
                }
                if (clip == null) return;
                EnsureSource();
                if (_src == null) return;
                _src.PlayOneShot(clip, VolumeOf(volKey, defPercent));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 音效播放失败 " + fileKey + " - " + e.Message);
            }
        }

        /// 直接播放 sounds 目录下的某个文件（试听 / 特殊用途）
        public static void PlayFile(string file, float volume)
        {
            try
            {
                var clip = LoadClip(file);
                if (clip == null) return;
                EnsureSource();
                if (_src == null) return;
                _src.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 音效播放失败 " + file + " - " + e.Message);
            }
        }

        /// 列出 sounds 目录下所有可选的 wav（按文件名排序）
        public static List<string> ListFiles()
        {
            var list = new List<string>();
            try
            {
                string dir = Dir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var arr = Directory.GetFiles(dir, "*.wav");
                for (int i = 0; i < arr.Length; i++)
                {
                    string n = Path.GetFileName(arr[i]);
                    if (!string.IsNullOrEmpty(n)) list.Add(n);
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            return list;
        }

        /// 打开 sounds 文件夹，方便玩家把自定义 wav 丢进去
        public static void OpenFolder()
        {
            try
            {
                string dir = Dir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                try
                {
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
                    return;
                }
                catch { }
                Application.OpenURL("file:///" + dir.Replace('\\', '/'));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 打开音效文件夹失败：" + e.Message);
            }
        }

        public static void ClearCache() => _cache.Clear();

        static void EnsureSource()
        {
            if (_src != null) return;
            var go = new GameObject("~GsSoundAudio");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _src = go.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0f;
            _src.loop = false;
            _src.volume = 1f;
        }

        static AudioClip LoadClip(string file)
        {
            string name = SafeName(file);
            if (string.IsNullOrEmpty(name)) return null;
            string path = Path.Combine(Dir, name);
            if (!File.Exists(path)) return null;
            try
            {
                long stamp = File.GetLastWriteTimeUtc(path).Ticks;
                CacheEntry ce;
                if (_cache.TryGetValue(name, out ce) && ce != null && ce.Stamp == stamp && ce.Clip != null)
                    return ce.Clip;
                var clip = LoadWav(path);
                if (clip != null)
                    _cache[name] = new CacheEntry { Clip = clip, Stamp = stamp };
                return clip;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 音频加载失败 " + name + " - " + e.Message);
                return null;
            }
        }

        static AudioClip LoadWav(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] b = File.ReadAllBytes(path);
                if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE")
                    return null;
                int pos = 12;
                int audioFormat = 1, channels = 1, rate = 44100, bits = 16;
                int dataOff = -1, dataLen = 0;
                while (pos + 8 <= b.Length)
                {
                    string id = Encoding.ASCII.GetString(b, pos, 4);
                    int sz = BitConverter.ToInt32(b, pos + 4);
                    if (id == "fmt " && pos + 24 <= b.Length)
                    {
                        audioFormat = BitConverter.ToInt16(b, pos + 8);
                        channels = BitConverter.ToInt16(b, pos + 10);
                        rate = BitConverter.ToInt32(b, pos + 12);
                        bits = BitConverter.ToInt16(b, pos + 22);
                    }
                    else if (id == "data")
                    {
                        dataOff = pos + 8;
                        dataLen = Mathf.Min(sz, b.Length - dataOff);
                        break;
                    }
                    if (sz < 0) break;
                    pos += 8 + sz + (sz & 1);
                }
                // 兼容 WAVE_FORMAT_EXTENSIBLE（0xFFFE）
                if (audioFormat != 1 && audioFormat != 0xFFFE) return null;
                if (dataOff < 0 || dataLen <= 0 || channels <= 0 || rate <= 0) return null;
                if (bits != 8 && bits != 16 && bits != 24 && bits != 32) return null;
                if (dataLen > MaxDataBytes) dataLen = MaxDataBytes;

                int bytesPerSample = bits / 8;
                int frameBytes = bytesPerSample * channels;
                int frames = dataLen / frameBytes;
                if (frames <= 0) return null;

                float[] samples = new float[frames * channels];
                for (int f = 0; f < frames; f++)
                {
                    int off = dataOff + f * frameBytes;
                    for (int c = 0; c < channels; c++)
                    {
                        int o = off + c * bytesPerSample;
                        float v;
                        if (bits == 8)
                            v = (b[o] - 128) / 128f;
                        else if (bits == 16)
                            v = BitConverter.ToInt16(b, o) / 32768f;
                        else if (bits == 24)
                        {
                            int x = b[o] | (b[o + 1] << 8) | (b[o + 2] << 16);
                            if ((x & 0x800000) != 0) x |= ~0xFFFFFF;
                            v = x / 8388608f;
                        }
                        else
                            v = BitConverter.ToInt32(b, o) / 2147483648f;
                        samples[f * channels + c] = v;
                    }
                }
                var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), frames, channels, rate, false);
                clip.SetData(samples, 0);
                return clip;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] WAV 读取失败 " + path + " - " + e.Message);
                return null;
            }
        }
    }
}