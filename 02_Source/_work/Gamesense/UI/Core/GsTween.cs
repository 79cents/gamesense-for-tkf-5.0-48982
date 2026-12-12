// GsTween.cs — 极简补间。CSS 的 transition 在这里对应成一次补间调用
// 所有时长都会除以 AnimScale（设置面板里 0.5–2.0），跟 HTML 的 /var(--anim-scale) 一致
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public class GsTween : MonoBehaviour
    {
        class Job
        {
            public string Key;
            public float From, To, Dur, T;
            public Func<float, float> Ease;
            public Action<float> OnUpdate;
            public Action OnDone;
            public bool Dead;
        }

        static GsTween _inst;
        readonly List<Job> _jobs = new List<Job>();
        readonly List<Job> _add = new List<Job>();

        public static float Speed = 1f;   // --anim-scale

        public static GsTween Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsTween");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsTween>();
                }
                return _inst;
            }
        }

        /// 时长按 AnimScale 缩放
        public static float D(float sec)
        {
            float s = Mathf.Approximately(Speed, 0f) ? 1f : Speed;
            return sec / s;
        }

        public static void Run(string key, float from, float to, float durSec,
                               Action<float> onUpdate, Action onDone = null,
                               Func<float, float> ease = null)
        {
            var inst = Inst;
            if (!string.IsNullOrEmpty(key))
            {
                for (int i = 0; i < inst._jobs.Count; i++)
                    if (inst._jobs[i].Key == key) inst._jobs[i].Dead = true;
                for (int i = 0; i < inst._add.Count; i++)
                    if (inst._add[i].Key == key) inst._add[i].Dead = true;
            }
            var j = new Job
            {
                Key = key, From = from, To = to,
                Dur = Mathf.Max(0.0001f, D(durSec)),
                Ease = ease ?? GsEase.OutQuint,
                OnUpdate = onUpdate, OnDone = onDone, T = 0f
            };
            if (j.Dur <= 0.0011f)   // 极短就直接落到终点，省一帧
            {
                j.OnUpdate?.Invoke(to);
                j.OnDone?.Invoke();
                return;
            }
            j.OnUpdate?.Invoke(from);
            inst._add.Add(j);
        }

        /// 只跑一次回调用（延迟）
        public static void Delay(float sec, Action cb)
        {
            Run(null, 0f, 1f, sec, null, cb, GsEase.Linear);
        }

        public static void KillKey(string key)
        {
            if (_inst == null || string.IsNullOrEmpty(key)) return;
            for (int i = 0; i < _inst._jobs.Count; i++)
                if (_inst._jobs[i].Key == key) _inst._jobs[i].Dead = true;
            // 同一帧刚入队、还没并进 _jobs 的也要杀掉，否则 KillKey 后它下一帧照样跑
            for (int i = 0; i < _inst._add.Count; i++)
                if (_inst._add[i].Key == key) _inst._add[i].Dead = true;
        }

        void Update()
        {
            if (_add.Count > 0)
            {
                _jobs.AddRange(_add);
                _add.Clear();
            }
            if (_jobs.Count == 0) return;

            float dt = Time.unscaledDeltaTime;
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                var j = _jobs[i];
                if (j.Dead) { _jobs.RemoveAt(i); continue; }
                j.T += dt;
                float t = Mathf.Clamp01(j.T / j.Dur);
                float v = Mathf.LerpUnclamped(j.From, j.To, j.Ease(t));
                j.OnUpdate?.Invoke(v);
                if (t >= 1f)
                {
                    j.OnDone?.Invoke();
                    _jobs.RemoveAt(i);
                }
            }
        }
    }
}
