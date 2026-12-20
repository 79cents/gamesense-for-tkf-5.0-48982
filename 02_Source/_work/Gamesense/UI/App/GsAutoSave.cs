// GsAutoSave.cs — 交互自动落盘：脏标记 + 0.5s 防抖 + 8s 节流上限 + 原子写
using System;
using System.Threading;
using UnityEngine;

namespace Gamesense.UI
{
    /// <summary>
    /// 玩家每动一次控件就 Mark 一笔，主线程 Tick 里等「静默 0.5 秒」再落盘。
    /// 拖滑条时 onValueChanged 是每帧触发的，直接写盘会把帧率打穿；
    /// 防抖把它收敛成一次，崩溃时最多丢最后 0.5 秒的操作。
    ///
    /// 真正写文件在线程池上跑，主线程只负责序列化 —— 因为 Build 要读 PlayerPrefs，
    /// IL2CPP 下从非主线程碰 Unity API 会直接崩。
    /// </summary>
    public static class GsAutoSave
    {
        /// 静默多久算「改完了」。
        public const float Debounce = 0.5f;
        /// 一直在改、始终不静默时的强制上限，防止长按拖拽几秒一次都不写。
        public const float MaxDelay = 8f;

        static bool _on = true;
        static bool _dirty;
        static float _first, _last;

        static readonly object _io = new object();
        static int _ver, _done, _writes;
        static volatile string _err;

        public static bool Pending => _dirty;
        public static int WriteCount => _writes;
        public static void SetEnabled(bool v) => _on = v;

        /// <summary>某一行值变了。只置位 + 记时间，不碰磁盘。</summary>
        public static void Mark()
        {
            if (!_on) return;
            float now = Time.unscaledTime;
            if (!_dirty) { _dirty = true; _first = now; }
            _last = now;
        }

        /// <summary>立刻异步落盘（关菜单、切 cfg 这类明确的收尾点）。</summary>
        public static void Force()
        {
            if (!_dirty) return;
            _dirty = false;
            Submit();
        }

        /// <summary>立刻同步落盘（崩溃 / 退出，异步那一下可能来不及）。</summary>
        public static void ForceSync()
        {
            if (!_dirty) return;
            _dirty = false;
            string name = GsConfigs.Cur;
            if (string.IsNullOrEmpty(name)) return;
            string p = GsConfigIO.FileOf(name);
            string t = GsConfigIO.BuildFor(name);
            if (t != null) GsConfigIO.WriteFile(p, t);
        }

        /// <summary>GsWindow.Update 每帧调一次。</summary>
        public static void Tick()
        {
            if (_err != null) { var e = _err; _err = null; Debug.LogError("[Gamesense] 自动保存失败：" + e); }
            if (!_dirty) return;
            float now = Time.unscaledTime;
            if (now - _last < Debounce && now - _first < MaxDelay) return;
            _dirty = false;
            Submit();
        }

        static void Submit()
        {
            string name = GsConfigs.Cur;
            if (string.IsNullOrEmpty(name)) return;
            string path = GsConfigIO.FileOf(name);
            string text = GsConfigIO.BuildFor(name);
            if (text == null) return;

            int my = Interlocked.Increment(ref _ver);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                // lock 而不是攒队列：写 4 KB 只要一毫秒，过期任务进来直接退，
                // 比维护一个可能堆积的队列简单，也不会写乱顺序。
                lock (_io)
                {
                    if (my <= _done) return;              // 已经有更新的版本写完了
                    if (!GsConfigIO.WriteFile(path, text)) { _err = path; return; }
                    _done = my;
                    Interlocked.Increment(ref _writes);
                }
            });
        }
    }
}
