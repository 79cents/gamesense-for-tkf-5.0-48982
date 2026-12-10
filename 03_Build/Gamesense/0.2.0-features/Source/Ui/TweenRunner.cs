using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.Ui;

/// <summary>
/// 极简自写缓动：不依赖 DOTween。每帧由 UiHost.Tick 驱动 Advance。
/// 所有曲线只取 Out（规范第四节），同一时间只动一个属性。
/// </summary>
public sealed class TweenRunner
{
    private sealed class Tween
    {
        public float StartTime;
        public float Duration;
        public Func<float, float> Ease;
        public Action<float> Apply;   // t = 0..1 的缓动后值
        public Action OnDone;
        public bool Active;
    }

    private readonly List<Tween> _tweens = new();
    private float _elapsed;

    /// <summary>启动一段缓动。duration 秒；onDone 可选。</summary>
    public void To(float duration, Func<float, float> ease, Action<float> apply, Action onDone = null)
    {
        if (duration <= 0f)
        {
            apply?.Invoke(1f);
            onDone?.Invoke();
            return;
        }
        _tweens.Add(new Tween
        {
            StartTime = _elapsed,
            Duration = duration,
            Ease = ease,
            Apply = apply,
            OnDone = onDone,
            Active = true,
        });
    }

    /// <summary>每帧调用，dt 为秒。</summary>
    public void Advance(float dt)
    {
        _elapsed += dt;
        for (var i = _tweens.Count - 1; i >= 0; i--)
        {
            var t = _tweens[i];
            if (!t.Active) continue;
            var p = (_elapsed - t.StartTime) / t.Duration;
            if (p >= 1f)
            {
                t.Apply?.Invoke(t.Ease(1f));
                t.Active = false;
                t.OnDone?.Invoke();
                _tweens.RemoveAt(i);
            }
            else
            {
                t.Apply?.Invoke(t.Ease(Mathf.Clamp01(p)));
            }
        }
    }

    public void Clear() => _tweens.Clear();

    // ---- 缓动公式（规范第四节 / 9.4） ----

    public static float OutQuad(float t) => 1f - (1f - t) * (1f - t);

    public static float OutQuint(float t) => 1f - Mathf.Pow(1f - t, 5f);

    public static float OutQuart(float t) => 1f - Mathf.Pow(1f - t, 4f);

    public static float OutBack(float t, float s = 1.70158f)
        => 1f + (s + 1f) * Mathf.Pow(t - 1f, 3f) + s * Mathf.Pow(t - 1f, 2f);

    /// <summary>NL 主曲线：cubic-bezier(0.22,1,0.36,1) 的近似，OutQuint 手感。</summary>
    public static float EaseOutNl(float t) => OutQuint(t);
}
