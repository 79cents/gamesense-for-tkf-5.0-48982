// GsIconHover.cs — 顶栏小图标的悬停补间
// 对应 CSS：transition:color .15s ease-out-quint, background .15s ease-out-quint
// 只负责跑一个 0→1 的通道 k，具体哪几层亮、怎亮由调用方在 OnK 里算——
// 文件夹图标是两块圆角矩形要一起变色，齿轮只有一个字符，搜索框还要连底一起提亮，
// 三处插值规则都不同，统一成 k 比给每种情况设计一套字段省事。
using System;
using UnityEngine;

namespace Gamesense.UI
{
    public class GsIconHover : MonoBehaviour
    {
        public Action<float> OnK;      // 0 = 常态，1 = 悬停，中间值就是补间过程
        public float Dur = 0.15f;

        // 补间 key 用进程内自增号，不碰 GetInstanceID——
        // Unity 6 把它标成了 CS0619 错误级弃用（要求改 GetEntityId），插件引的 interop 版又不报错，
        // 两边共用同一份代码时只有计数器写法是安全的
        static int _seq;
        float _k;
        string _key;

        string Key { get { if (_key == null) _key = "ich" + (++_seq); return _key; } }

        public void Hot() { To(1f); }
        public void Rest() { To(0f); }

        void To(float target)
        {
            if (Mathf.Approximately(_k, target)) return;   // 已经在目标态就别重跑，避免抖动
            float from = _k;
            GsTween.Run(Key, from, target, Dur, v => { _k = v; OnK?.Invoke(v); }, null, GsEase.OutQuint);
        }

        // 界面重建时把补间掐掉，否则残帧还会打到已销毁的 Graphic 上
        void OnDisable() { GsTween.KillKey(Key); }
    }
}
