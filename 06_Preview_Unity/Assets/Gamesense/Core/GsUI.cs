// GsUI.cs — uGUI 的通用搭建工具。坐标约定：父级左上角为原点，x 向右，y 向下（跟 CSS 一致）
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsUI
    {
        // ---------- 基本节点 ----------
        public static RectTransform Rect(Transform p, string n)
        {
            var go = new GameObject(n, typeof(RectTransform));
            go.transform.SetParent(p, false);
            var rt = (RectTransform)go.transform;
            rt.localScale = Vector3.one;
            return rt;
        }

        /// 左上锚点定位
        public static RectTransform Place(Transform p, string n, float x, float y, float w, float h)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// 四边内缩
        public static RectTransform Fill(Transform p, string n, float l, float t, float r, float b)
        {
            var rt = Rect(p, n);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// 水平撑满、顶部固定高度
        public static RectTransform Band(Transform p, string n, float top, float h, float l = 0f, float r = 0f)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(l, -(top + h));
            rt.offsetMax = new Vector2(-r, -top);
            return rt;
        }

        /// 贴底撑满
        public static RectTransform BandBottom(Transform p, string n, float bottom, float h, float l = 0f, float r = 0f)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(l, bottom);
            rt.offsetMax = new Vector2(-r, bottom + h);
            return rt;
        }

        // ---------- 图形 ----------
        public static Image Img(Transform p, string n, Color c)
        {
            var rt = Rect(p, n);
            // 默认铺满父容器。RectTransform 新建出来是 100x100 居中，
            // 漏设锚点就会在界面正中出现一块 100x100 的实色方块。
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        public static Image Img(Transform p, string n, float x, float y, float w, float h, Color c)
        {
            var img = Img(p, n, c);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return img;
        }

        public static Image Panel(Transform p, string n, float x, float y, float w, float h, Color fill, int radius, Color? border = null, float bw = 1f)
        {
            var holder = Place(p, n, x, y, w, h);
            if (border.HasValue)
            {
                var b = Img(holder, "bd", border.Value);
                var brt = b.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                b.sprite = GsSprites.RoundRect(radius);
                b.type = Image.Type.Sliced;
            }
            var f = Img(holder, "bg", fill);
            var frt = f.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            if (border.HasValue && bw > 0f)
            {
                frt.offsetMin = new Vector2(bw, bw);
                frt.offsetMax = new Vector2(-bw, -bw);
            }
            else
            {
                frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            }
            f.sprite = GsSprites.RoundRect(radius);
            f.type = Image.Type.Sliced;
            return f;
        }

        public static void Radius(Image img, int r)
        {
            if (img == null) return;
            img.sprite = GsSprites.RoundRect(r);
            img.type = Image.Type.Sliced;
        }

        // ---------- 文字 ----------
        public static TextMeshProUGUI Txt(Transform p, string n, string s, float size, Color c,
                                          TextAlignmentOptions al = TextAlignmentOptions.Left)
        {
            var rt = Rect(p, n);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = GsFonts.Main;
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = al;
            t.raycastTarget = false;
            t.richText = true;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.extraPadding = false;
            return t;
        }

        public static TextMeshProUGUI Txt(Transform p, string n, float x, float y, float w, float h,
                                          string s, float size, Color c,
                                          TextAlignmentOptions al = TextAlignmentOptions.Left)
        {
            var t = Txt(p, n, s, size, c, al);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return t;
        }

        public static TextMeshProUGUI TxtIn(RectTransform host, string n, string s, float size, Color c,
                                            TextAlignmentOptions al = TextAlignmentOptions.Left,
                                            float l = 0f, float t = 0f, float r = 0f, float b = 0f)
        {
            var rt = Fill(host, n, l, t, r, b);
            var tx = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.text = s;
            tx.fontSize = size;
            tx.color = c;
            tx.alignment = al;
            tx.raycastTarget = false;
            tx.richText = true;
            tx.enableWordWrapping = false;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            return tx;
        }

        // ---------- 交互 ----------
        public static GsPointer Pointer(Graphic g)
        {
            if (g == null) return null;
            g.raycastTarget = true;
            var p = g.gameObject.GetComponent<GsPointer>();
            if (p == null) p = g.gameObject.AddComponent<GsPointer>();
            return p;
        }

        public static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            var c = g.color; c.a = a; g.color = c;
        }

        // ---------- Canvas ----------
        public static Canvas MakeCanvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var cv = go.GetComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = order;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = 1f;
            sc.referencePixelsPerUnit = 100f;
            return cv;
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("GsEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        // ---------- 工具 ----------
        static int _uidSeq;
        /// 补间用的唯一键（GetInstanceID 在 Unity 6.5 已废弃）
        public static int NextUid() => ++_uidSeq;

        /// 估算一段文字在给定字号下的像素宽：CJK 按全角、西文按半角。
        /// 用来给 note / desc 算换行行数，之前统一按 0.55 倍算，中文会少算一半导致文字被裁。
        public static float TextW(string s, float fs)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x2E80 && c <= 0x9FFF) w += fs;          // 汉字
                else if (c >= 0x3000 && c <= 0x303F) w += fs;     // 中文标点
                else if (c >= 0xFF01 && c <= 0xFF60) w += fs;     // 全角
                else if (c == ' ') w += fs * 0.26f;
                else if (c >= 'A' && c <= 'Z') w += fs * 0.60f;
                else if (c >= '0' && c <= '9') w += fs * 0.55f;
                else w += fs * 0.50f;
            }
            return w;
        }

        /// 锁卡提示条的高度（含 margin-bottom）。GSRowFactory 建行和 CardFactory 算卡高必须用同一个值
        public static float NoteH(string text, float w)
        {
            if (string.IsNullOrEmpty(text)) return 20f;
            float avail = Mathf.Max(40f, w - GsTheme.LockNotePadH * 2f - 2f);
            float tw = TextW(text, GsTheme.FsLockNote);
            int lines = Mathf.Max(1, Mathf.CeilToInt(tw / avail));
            return GsTheme.LockNotePadV * 2f
                 + lines * GsTheme.FsLockNote * GsTheme.LockNoteLh
                 + GsTheme.LockNoteMb + 2f;
        }

        /// 卡底说明文字的高度（CSS line-height 1.55）
        public static float DescH(string text, float w)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float avail = Mathf.Max(40f, w);
            float tw = TextW(text, GsTheme.FsDesc);
            int lines = Mathf.Max(1, Mathf.CeilToInt(tw / avail));
            return lines * GsTheme.FsDesc * 1.55f + 6f;
        }

        public static string Ellipsis(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max) return s;
            return s.Substring(0, Mathf.Max(0, max - 1)) + "…";
        }

        public static void DestroyChildren(Transform t)
        {
            if (t == null) return;
            // Object.Destroy 要到帧末才真正消失，同一帧里"清空 + 重建"会让旧节点
            // 继续渲染一帧，叠在新内容上就是一块多余的底。先 SetActive(false) 立刻移出渲染。
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i);
                if (c == null) continue;
                c.gameObject.SetActive(false);
                c.SetParent(null, false);
                UnityEngine.Object.Destroy(c.gameObject);
            }
        }
    }

    /// 行级右键处理器。行内任何控件收到右键，都会沿父链找到它，
    /// 这样右键点开关/滑条/下拉也能出快捷键窗口，而不是当成左键使。
    public class GsRowRightClick : MonoBehaviour
    {
        public Action<PointerEventData> OnRight;
    }

    /// 指针事件汇总，替代一堆小脚本
    public class GsPointer : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public Action Enter, Exit;
        public Action<PointerEventData> ClickE, DownE, UpE, BeginDragE, DragE, EndDragE, WheelE;
        public Action<PointerEventData> RightE;
        public bool Raycast = true;

        const PointerEventData.InputButton LB = PointerEventData.InputButton.Left;

        public void OnPointerEnter(PointerEventData e) { if (Raycast) Enter?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { if (Raycast) Exit?.Invoke(); }

        public void OnPointerClick(PointerEventData e)
        {
            if (!Raycast) return;
            // 右键绝不落到左键逻辑：先问行级处理器（行内控件也能冒上去），再问自己的 RightE
            if (e.button != LB)
            {
                var row = GetComponentInParent<GsRowRightClick>();
                if (row != null && row.OnRight != null) { row.OnRight(e); return; }
                RightE?.Invoke(e);
                return;
            }
            ClickE?.Invoke(e);
        }

        // 按下/抬起只认左键，否则右键按在滑条上会直接开始拖
        public void OnPointerDown(PointerEventData e) { if (Raycast && e.button == LB) DownE?.Invoke(e); }
        public void OnPointerUp(PointerEventData e) { if (Raycast && e.button == LB) UpE?.Invoke(e); }
        public void OnBeginDrag(PointerEventData e) { if (Raycast) BeginDragE?.Invoke(e); }
        public void OnDrag(PointerEventData e) { if (Raycast) DragE?.Invoke(e); }
        public void OnEndDrag(PointerEventData e) { if (Raycast) EndDragE?.Invoke(e); }
        public void OnScroll(PointerEventData e)
        {
            if (!Raycast) return;
            if (WheelE != null) { WheelE(e); return; }
            // GsPointer 自己就是射线命中的第一个 IScrollHandler，Unity 不会再往上冒泡，
            // 必须手动转给父级滚动区，否则挂了 GsPointer 的控件上滚轮全废
            var gs = GetComponentInParent<GsScroll>();
            if (gs != null) { gs.Wheel(e.scrollDelta.y); return; }
            var sr = GetComponentInParent<ScrollRect>();
            if (sr != null && sr.isActiveAndEnabled) sr.OnScroll(e);
        }
    }

    /// 行级搜索过滤：顶栏搜索框输入时按功能名筛行（对应 CSS .row.filtered）
    public class GsRowFilter : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<GsRowFilter> All
            = new System.Collections.Generic.List<GsRowFilter>();

        public string Text = "";

        // 注意：不能在 OnDisable 里注销。搜索把行 SetActive(false) 之后，
        // 再清空搜索词时要能把它重新打开——所以只在真正销毁时移除。
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDestroy() { All.Remove(this); }
    }
}
