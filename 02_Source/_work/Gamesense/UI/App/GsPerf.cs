// GsPerf.cs — 低开销帧耗时取证
// 只在帧时间 > 34ms（低于约 29 帧）或插件自身耗时 > 8ms 时限频打印一次，
// 用来区分“插件 CPU 开销”与“游戏自身/GC/GPU 卡顿”，并定位到具体模块。
// 正常情况下只做 Stopwatch 时间戳相减，不分配字符串、不写日志。
using System;
using System.Diagnostics;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsPerf
    {
        public const int SlotWorld = 0;
        public const int SlotMapTick = 1;
        public const int SlotChams = 2;
        public const int SlotEsp = 3;
        public const int SlotSenseTick = 4;
        public const int SlotSenseDraw = 5;
        public const int SlotAim = 6;
        public const int SlotRage = 7;
        public const int SlotMapDraw = 8;
        public const int SlotScript = 9;
        public const int SlotCount = 10;

        static readonly string[] Names =
        {
            "世界扫描", "地图Tick", "上色", "ESP绘制", "感知Tick", "感知绘制",
            "自瞄", "暴力自瞄", "地图绘制", "脚本"
        };

        static readonly long[] _acc = new long[SlotCount];
        static long _upStart, _lateStart;
        static double _upMs, _lateMs, _freq;
        static float _coolUntil;
        static int _logsLeft = 80;

        static double Ms(long ticks)
        {
            if (_freq <= 0.0) { _freq = Stopwatch.Frequency; if (_freq <= 0.0) _freq = 1.0; }
            return ticks * 1000.0 / _freq;
        }

        public static void Mark(int slot, long t0)
        {
            if ((uint)slot < SlotCount)
                _acc[slot] += Stopwatch.GetTimestamp() - t0;
        }

        public static void BeginUpdate()
        {
            Array.Clear(_acc, 0, _acc.Length);
            _upStart = Stopwatch.GetTimestamp();
        }

        public static void EndUpdate()
        {
            _upMs = Ms(Stopwatch.GetTimestamp() - _upStart);
        }

        public static void BeginLate()
        {
            _lateStart = Stopwatch.GetTimestamp();
        }

        public static void EndLate()
        {
            _lateMs = Ms(Stopwatch.GetTimestamp() - _lateStart);
            double dt = Time.unscaledDeltaTime * 1000.0;
            double plugin = _upMs + _lateMs;
            if (dt < 34.0 && plugin < 8.0) return;
            // 局外加载界面本来帧时间就长，只在局内或插件自身明显耗时的时候记
            if (!GsWorld.InRaid && plugin < 8.0) return;
            float now = Time.unscaledTime;
            if (now < _coolUntil || _logsLeft <= 0) return;
            _coolUntil = now + 1.5f;
            _logsLeft--;

            int best1 = -1, best2 = -1, best3 = -1;
            for (int i = 0; i < SlotCount; i++)
            {
                double v = Ms(_acc[i]);
                if (best1 < 0 || v > Ms(_acc[best1])) { best3 = best2; best2 = best1; best1 = i; }
                else if (best2 < 0 || v > Ms(_acc[best2])) { best3 = best2; best2 = i; }
                else if (best3 < 0 || v > Ms(_acc[best3])) { best3 = i; }
            }
            double topSum = 0.0;
            string top = "";
            if (best1 >= 0) { double v = Ms(_acc[best1]); topSum += v; if (v >= 0.05) top += Names[best1] + "=" + v.ToString("0.0"); }
            if (best2 >= 0) { double v = Ms(_acc[best2]); topSum += v; if (v >= 0.05) top += (top.Length > 0 ? " " : "") + Names[best2] + "=" + v.ToString("0.0"); }
            if (best3 >= 0) { double v = Ms(_acc[best3]); topSum += v; if (v >= 0.05) top += (top.Length > 0 ? " " : "") + Names[best3] + "=" + v.ToString("0.0"); }
            double other = Math.Max(0.0, plugin - topSum);
            UnityEngine.Debug.Log("[Gamesense] 性能采样: 帧=" + dt.ToString("0.0") + "ms 插件=" + plugin.ToString("0.0")
                + "ms (Update " + _upMs.ToString("0.0") + " / Late " + _lateMs.ToString("0.0") + ")"
                + (top.Length > 0 ? " | " + top : "") + " | 其余=" + other.ToString("0.0") + "ms");
        }
    }
}