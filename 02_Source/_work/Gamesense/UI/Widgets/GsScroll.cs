// GsScroll.cs — 竖向滚动容器 + 细滚动条（3px，可拖）
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsScroll : MonoBehaviour
    {
        readonly int _uid = GsUI.NextUid();
        public ScrollRect Rect { get; private set; }
        public RectTransform Content { get; private set; }
        public RectTransform Viewport { get; private set; }

        RectTransform _bar, _handle;
        CanvasGroup _barCg;
        bool _hoverBar, _dragging;
        float _wheelTarget;
        bool _wheelBusy;

        public static GsScroll Create(Transform parent, float x, float y, float w, float h, float padRight = 0f)
        {
            var rt = GsUI.Place(parent, "scroll", x, y, w, h);
            var sc = rt.gameObject.AddComponent<GsScroll>();
            var sr = rt.gameObject.AddComponent<ScrollRect>();
            sc.Rect = sr;

            var vp = GsUI.Fill(rt, "viewport", 0f, 0f, padRight, 0f);
            vp.gameObject.AddComponent<RectMask2D>();
            sc.Viewport = vp;
            sr.viewport = vp;

            var content = GsUI.Rect(vp, "content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);
            sc.Content = content;
            sr.content = content;

            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            // ScrollRect 自己的滚轮/惯性会和下面的手写滚动打架：它 LateUpdate 里按自己算出的
            // content/view bounds 把 content 往回夹，表现就是"滚一下就弹回顶部"。
            // 这里直接停用，只借它保存 viewport/content 引用，滚动全部由 Wheel/DragHandle 手写。
            sr.enabled = false;

            // 滚动条：热区 9px 宽（之前 3px，鼠标根本抓不住），视觉条仍是 3px 居中
            var bar = GsUI.Place(rt, "bar", w - 9f, 2f, 9f, h - 4f);
            sc._bar = bar;
            sc._barCg = bar.gameObject.AddComponent<CanvasGroup>();
            sc._barCg.alpha = 0f;

            // 轨道底（只视觉）
            var barImg = bar.gameObject.AddComponent<Image>();
            barImg.color = new Color(1f, 1f, 1f, 0.04f);
            barImg.raycastTarget = false;
            barImg.sprite = GsSprites.RoundRect(2);
            barImg.type = Image.Type.Sliced;

            var handle = GsUI.Place(bar, "handle", 3f, 0f, 3f, 40f);
            sc._handle = handle;
            var hImg = handle.gameObject.AddComponent<Image>();
            hImg.color = new Color(1f, 1f, 1f, 0.16f);
            hImg.raycastTarget = false;          // 拖动热区交给整条 bar，不跟 3px 的视觉条较劲
            hImg.sprite = GsSprites.RoundRect(2);
            hImg.type = Image.Type.Sliced;

            // 整条 9px 都能按能拖
            var hitRt = GsUI.Fill(bar, "hit", 0f, 0f, 0f, 0f);
            var hitImg = hitRt.gameObject.AddComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0.001f);
            hitImg.raycastTarget = true;

            var hp = hitRt.gameObject.AddComponent<GsPointer>();
            hp.Enter = () => { sc._hoverBar = true; sc._barCg.alpha = 1f; hImg.color = new Color(1f, 1f, 1f, 0.3f); };
            hp.Exit = () => { sc._hoverBar = false; hImg.color = new Color(1f, 1f, 1f, 0.16f); sc.FadeBar(); };
            hp.DownE = _ => sc._dragging = true;
            hp.UpE = _ => sc._dragging = false;
            hp.DragE = e => sc.DragHandle(e);

            // 空白区的滚轮热区。之前这里只有一张 Image、没有 GsPointer，
            // 滚轮会落到已停用的 ScrollRect 上；现在也接到同一个手写 Wheel。
            var wheelHit = GsUI.Fill(rt, "wheelHit", 0, 0, 0, 0).gameObject.AddComponent<Image>();
            wheelHit.color = new Color(0, 0, 0, 0.001f);
            wheelHit.raycastTarget = true;
            wheelHit.transform.SetSiblingIndex(0);   // 放最底层，不挡子控件
            var whp = wheelHit.gameObject.AddComponent<GsPointer>();
            whp.WheelE = e => sc.Wheel(e.scrollDelta.y);

            sr.onValueChanged.AddListener(_ => sc.UpdateHandle());
            return sc;
        }

        public void SetContentHeight(float h)
        {
            if (Content == null) return;
            // 每次设高度都把锚点/pivot 重新钉在顶部：ScrollRect 的 layout 回调、或者别处
            // 复用这个 RectTransform 时会把锚点改回居中/底部，一旦不是顶部对齐，
            // 内容整体就会偏到视口下方（表现就是"列表挤在底部、上面一片空白"）。
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.sizeDelta = new Vector2(0f, h);
            Content.anchoredPosition = Vector2.zero;
            UpdateHandle();
        }

        public void ScrollToTop()
        {
            // 滚轮补间还在跑的话会把手动归位的位置又拉回去，先杀掉
            GsTween.KillKey("wheel_" + _uid);
            _wheelBusy = false;
            if (Content != null) Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, 0f);
            UpdateHandle();
        }

        /// 滚轮：不是直接跳，走一段短补间，和网页滚轮的平滑手感对齐。
        /// 连续滚多格时以当前目标为基准累加，不会因为每格都从头插值而抖。
        public void Wheel(float dy)
        {
            if (Content == null || Viewport == null) return;
            float vh = Viewport.rect.height;
            float ch = Content.rect.height;
            float scrollable = ch - vh;
            if (scrollable <= 0.5f) return;

            // content 的 pivot 钉在顶部：内容往上走（露出后面的行）= anchoredPosition.y 变大。
            // 所以滚轮 delta 要取反，夹取区间是 [0, scrollable]，不是负区间。
            float step = -dy * 100f;
            if (Mathf.Abs(step) < 0.01f) return;

            float from = _wheelBusy ? _wheelTarget : Content.anchoredPosition.y;
            _wheelTarget = Mathf.Clamp(from + step, 0f, scrollable);
            _wheelBusy = true;

            GsTween.KillKey("wheel_" + _uid);
            GsTween.Run("wheel_" + _uid, Content.anchoredPosition.y, _wheelTarget, 0.14f, v =>
            {
                if (Content == null) return;
                Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, v);
                UpdateHandle();
            }, () => { _wheelBusy = false; });
        }

        void UpdateHandle()
        {
            if (_handle == null || Viewport == null || Content == null) return;
            float vh = Viewport.rect.height;
            float ch = Content.rect.height;
            if (ch <= vh + 0.5f)
            {
                if (_barCg != null) _barCg.alpha = 0f;
                return;
            }
            float ratio = vh / ch;
            float hh = Mathf.Max(24f, (vh - 4f) * ratio);
            float scrollable = ch - vh;
            // pivot/anchor 都贴顶部，往下滚时 anchoredPosition.y 从 0 往正数增，
            // 直接用 y 除以可滚距离就是滚动条比例
            float p = scrollable > 0.01f ? Mathf.Clamp01(Content.anchoredPosition.y / scrollable) : 0f;
            float top = p * ((vh - 4f) - hh);
            _handle.sizeDelta = new Vector2(_handle.sizeDelta.x, hh);
            _handle.anchoredPosition = new Vector2(3f, -top);
            if (!_hoverBar && !_dragging) FadeBar();
        }

        void FadeBar()
        {
            if (_barCg == null) return;
            float target = (Content != null && Viewport != null && Content.rect.height > Viewport.rect.height + 0.5f) ? 0.55f : 0f;
            GsTween.Run("bar_" + _uid, _barCg.alpha, target, 0.2f, v => { if (_barCg != null) _barCg.alpha = v; });
        }

        void DragHandle(PointerEventData e)
        {
            if (Content == null || Viewport == null) return;
            // 手动拖手柄期间不能让滚轮补间继续改位置，否则拖完还会被拉回去
            GsTween.KillKey("wheel_" + _uid);
            _wheelBusy = false;
            float vh = Viewport.rect.height;
            float ch = Content.rect.height;
            float hh = _handle.sizeDelta.y;
            float track = (vh - 4f) - hh;
            if (track <= 0.01f) return;
            float dy = e.delta.y;
            float scrollable = Mathf.Max(0.01f, ch - vh);
            // 屏幕坐标 y 向上为正：手柄往上拖 dy>0，内容要往下露（看前面的行），
            // 也就是 anchoredPosition.y 变小，所以 delta 取反，区间是 [0, scrollable]
            float delta = -dy / track * scrollable;
            float next = Mathf.Clamp(Content.anchoredPosition.y + delta, 0f, scrollable);
            Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, next);
            UpdateHandle();
        }
    }
}
