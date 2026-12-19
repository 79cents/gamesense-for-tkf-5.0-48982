// GsTraderScroll.cs — 杂项 · 商人界面 · 商人拓展栏（2026-12-19 新建）
//
// 移植 LostMod「商人拓展栏」(TraderScrollFeature + TraderScrollWidget)：
//   商人页的商人卡条（场景里叫 TraderCards，挂在其父节点视口下）超过一屏时，
//   给卡条挂一个横向 ScrollRect + 视口 RectMask2D，滚轮就能左右滚动看完全部商人卡；
//   卡条宽度按所有可见子卡的实际左/右边界算出来重设（LostMod 同款算法：neededWidth）。
//   张数 <= 9 不处理（原版放得下，不注入）；关闭开关或离开商人页自动撤销。
//   每次检查 0.25 秒一次（跟 LostMod 一样不用 Harmony，纯轮询）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsTraderScroll
    {
        public static void Tick(float dt) { }
    }
}
#else
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsTraderScroll
    {
        static float _nextPoll;
        static bool _injected;
        static RectTransform _cards, _viewport;
        static ScrollRect _sr;
        static RectMask2D _mask;
        static Vector2 _savedSize;
        static int _injectedCount;
        static float _injectedW;
        static bool _warned;

        public static void Tick(float dt)
        {
            try
            {
                bool on = GsVars.B("trOn", false);
                if (!on)
                {
                    if (_injected) Undo();
                    return;
                }
                float now = Time.unscaledTime;

                // 注入态复核：对象被销毁（离开商人页）或卡数/宽度变了 → 撤销重来
                if (_injected)
                {
                    if (_cards == null || _sr == null || _viewport == null)
                    {
                        Reset();
                        return;
                    }
                    int cc = _cards.childCount;
                    float cw = _cards.rect.width;
                    if (cc != _injectedCount || Mathf.Abs(cw - _injectedW) > 1f)
                    {
                        Undo();
                        _nextPoll = now;
                        return;
                    }
                    float sp = GsVars.F("trSpeed", 45f);
                    float sens = -sp;
                    if (_sr.scrollSensitivity != sens) _sr.scrollSensitivity = sens;
                    return;
                }

                if (now < _nextPoll) return;
                _nextPoll = now + 0.25f;

                var go = GameObject.Find("TraderCards");
                if (go == null) return;
                var cards = go.transform as RectTransform;
                if (cards == null) return;
                var viewport = cards.parent as RectTransform;
                if (viewport == null) return;

                int total = cards.childCount;
                if (total <= 9) return;

                float active = 0;
                float minX = cards.position.x - cards.rect.width * cards.pivot.x * cards.lossyScale.x;
                float maxX = minX;
                for (int i = 0; i < total; i++)
                {
                    var ch = cards.GetChild(i) as RectTransform;
                    if (ch == null || !ch.gameObject.activeInHierarchy) continue;
                    active++;
                    float lx = ch.position.x - ch.rect.width * ch.pivot.x * ch.lossyScale.x;
                    float rx = lx + ch.rect.width * ch.lossyScale.x;
                    if (lx < minX) minX = lx;
                    if (rx > maxX) maxX = rx;
                }
                if (active <= 0) return;
                if (Mathf.Approximately(cards.lossyScale.x, 0f)) return;

                float neededWidth = (maxX - minX) / cards.lossyScale.x;
                float viewportW = viewport.rect.width;
                if (neededWidth <= viewportW + 1f) return;   // 放得下就不注入

                Inject(cards, viewport, neededWidth, total);
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[Gamesense] 商人拓展栏异常（首次告警，后续静默）：" + e.Message);
                }
            }
        }

        static void Inject(RectTransform cards, RectTransform viewport, float neededWidth, int count)
        {
            var old = cards.GetComponent<ScrollRect>();
            if (old != null) UnityEngine.Object.Destroy(old);

            _cards = cards;
            _viewport = viewport;
            _savedSize = cards.sizeDelta;

            var sr = cards.gameObject.AddComponent<ScrollRect>();
            sr.content = cards;
            sr.viewport = viewport;
            sr.horizontal = true;
            sr.vertical = false;
            sr.movementType = (ScrollRect.MovementType)1;   // Clamped
            sr.scrollSensitivity = -GsVars.F("trSpeed", 45f);   // 滚轮方向取反（跟 LostMod 一致）
            _sr = sr;

            _mask = viewport.GetComponent<RectMask2D>();
            if (_mask == null) _mask = viewport.gameObject.AddComponent<RectMask2D>();

            float nativeW = cards.rect.width;
            float vw = viewport.rect.width;
            float extra = Mathf.Max(0f, neededWidth - nativeW);
            float targetW = Mathf.Max(neededWidth, vw + extra);
            cards.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetW);

            _injected = true;
            _injectedCount = count;
            _injectedW = cards.rect.width;
            Debug.Log("[Gamesense] 商人拓展栏已注入：卡数=" + count + " 视口宽=" + vw.ToString("F0")
                      + " 内容宽=" + _injectedW.ToString("F0") + " 速度=" + sr.scrollSensitivity.ToString("F0"));
        }

        static void Undo()
        {
            try
            {
                if (_sr != null) UnityEngine.Object.Destroy(_sr);
                if (_mask != null && _viewport != null) UnityEngine.Object.Destroy(_mask);
                if (_cards != null) _cards.sizeDelta = _savedSize;
            }
            catch { }
            Reset();
        }

        static void Reset()
        {
            _injected = false;
            _cards = null;
            _viewport = null;
            _sr = null;
            _mask = null;
        }
    }
}
#endif