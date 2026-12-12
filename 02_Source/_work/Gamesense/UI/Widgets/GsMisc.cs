// GsMisc.cs — 小控件：动作按钮 .act、齿轮 .gear、色点 .dotcol、箭头 .chev、悬停提示
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsMisc
    {
        /// .act —— 高 24，两侧 11px 内边距，accent 16% 底 + 44% 描边
        public static TextMeshProUGUI Act(Transform p, float rightX, float centerY, string label, Action onClick)
        {
            var probe = GsUI.Txt(p, "actProbe", label, GsTheme.FsAct, GsTheme.AccentHi);
            float tw = probe.GetPreferredValues(label, 0f, 0f).x;
            float w = Mathf.Ceil(tw + 22f);
            probe.gameObject.SetActive(false);          // Destroy 要到帧末，先关掉，否则测宽文字会闪一帧
            UnityEngine.Object.Destroy(probe.gameObject);

            var rt = GsUI.Place(p, "act", rightX - w, centerY - GsTheme.ActH * 0.5f, w, GsTheme.ActH);

            var bd = GsUI.Img(rt, "bd", GsTheme.AccentA(0.44f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(4); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(rt, "bg", GsTheme.AccentA(0.16f));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1, 1); grt.offsetMax = new Vector2(-1, -1);
            bg.sprite = GsSprites.RoundRect(3); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var txt = GsUI.TxtIn(rt, "t", label, GsTheme.FsAct, GsTheme.AccentHi, TextAlignmentOptions.Center);
            var txtRt = txt.rectTransform;

            var ptr = GsUI.Pointer(bg);
            ptr.Enter = () =>
            {
                bg.color = GsTheme.AccentA(0.42f);
                txt.color = Color.white;
            };
            ptr.Exit = () =>
            {
                bg.color = GsTheme.AccentA(0.16f);
                txt.color = GsTheme.AccentHi;
                txtRt.anchoredPosition = Vector2.zero;
            };
            ptr.DownE = _ => { txtRt.anchoredPosition = new Vector2(0f, -1f); };
            ptr.UpE = _ => { txtRt.anchoredPosition = Vector2.zero; };
            ptr.ClickE = _ => onClick?.Invoke();
            return txt;
        }

        /// .gear —— 18×18，圆角 3
        public static void Gear(Transform p, float x, float yCenter, Action onClick)
        {
            var rt = GsUI.Place(p, "gear", x, yCenter - GsTheme.GearSize * 0.5f, GsTheme.GearSize, GsTheme.GearSize);
            var bg = GsUI.Img(rt, "bg", new Color(0, 0, 0, 0));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(3); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var g = GsUI.TxtIn(rt, "g", "⚙", 11f, new Color(1f, 1f, 1f, 0.42f), TextAlignmentOptions.Center);

            var ptr = GsUI.Pointer(bg);
            ptr.Enter = () => { g.color = Color.white; bg.color = new Color(1f, 1f, 1f, 0.08f); };
            ptr.Exit = () => { g.color = new Color(1f, 1f, 1f, 0.42f); bg.color = new Color(0f, 0f, 0f, 0f); };
            ptr.ClickE = _ => onClick?.Invoke();
        }

        /// .dotcol —— 12×12 圆点，外圈 1px 白色 14%
        public static Image Dot(Transform p, float x, float yCenter, Color fill, Action onClick, string name = "dot")
        {
            var rt = GsUI.Place(p, name, x, yCenter - GsTheme.DotSize * 0.5f, GsTheme.DotSize, GsTheme.DotSize);

            var ring = GsUI.Img(rt, "ring", new Color(1f, 1f, 1f, 0.14f));
            var rrt = ring.rectTransform;
            rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
            ring.sprite = GsSprites.Circle((int)GsTheme.DotSize);
            ring.type = Image.Type.Simple;

            var core = GsUI.Img(rt, "core", fill);
            var crt = core.rectTransform;
            crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one;
            crt.offsetMin = new Vector2(1f, 1f); crt.offsetMax = new Vector2(-1f, -1f);
            core.sprite = GsSprites.Circle((int)GsTheme.DotSize - 2);
            core.type = Image.Type.Simple;
            core.raycastTarget = true;

            var ptr = GsUI.Pointer(core);
            ptr.Enter = () => rt.localScale = Vector3.one * 1.15f;
            ptr.Exit = () => rt.localScale = Vector3.one;
            ptr.ClickE = _ => onClick?.Invoke();
            return core;
        }

        /// .chev —— 行尾箭头，点了弹轴配置
        public static void Chev(Transform p, float x, float yCenter, Action onClick)
        {
            var rt = GsUI.Place(p, "chev", x, yCenter - 10f, 14f, 20f);
            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            hit.raycastTarget = true;
            var t = GsUI.TxtIn(rt, "t", "›", 13f, GsTheme.TextSoft, TextAlignmentOptions.Center);
            var ptr = hit.gameObject.AddComponent<GsPointer>();
            ptr.Enter = () => { t.color = Color.white; };
            ptr.Exit = () => { t.color = GsTheme.TextSoft; };
            ptr.ClickE = _ => onClick?.Invoke();
        }
    }

    /// 悬停提示（深色小框，11px）
    public class GsTip : MonoBehaviour
    {
        static GsTip _inst;
        RectTransform _box;
        RectTransform _titleRt, _msgRt;
        TextMeshProUGUI _title, _txt;
        Image _bg;
        CanvasGroup _cg;
        RectTransform _anchor;      // 当前这张提示挂在哪个控件上，用来判断宿主是不是已经没了

        public static GsTip Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsTip");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsTip>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsTipCanvas", 9600, transform);
            var root = (RectTransform)cv.transform;
            _box = GsUI.Place(root, "tip", 0, 0, 200, 28);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.interactable = false;

            // CSS .tip：background rgba(9,11,17,.97) + 1px popup-border + 圆角 6
            _bg = GsUI.Img(_box, "bg", new Color(9f / 255f, 11f / 255f, 17f / 255f, 0.97f));
            var brt = _bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            _bg.sprite = GsSprites.RoundRect(6); _bg.type = Image.Type.Sliced;

            var _bd = GsUI.Img(_box, "bd", GsTheme.PopupBorder);
            var _brt = _bd.rectTransform;
            _brt.anchorMin = Vector2.zero; _brt.anchorMax = Vector2.one;
            _brt.offsetMin = Vector2.zero; _brt.offsetMax = Vector2.zero;
            _bd.sprite = GsSprites.RoundRect(6); _bd.type = Image.Type.Sliced;
            _bd.transform.SetAsFirstSibling();

            _titleRt = GsUI.Place(_box, "b", 10f, 7f, 180f, 17f);
            _title = GsUI.TxtIn(_titleRt, "t", "", 12f, GsTheme.Text, TextAlignmentOptions.Left);
            _msgRt = GsUI.Place(_box, "i", 10f, 26f, 180f, 18f);
            _txt = GsUI.TxtIn(_msgRt, "t", "", GsTheme.FsTip, GsTheme.TextSoft, TextAlignmentOptions.TopLeft);
            _box.gameObject.SetActive(false);
        }

        public static void Show(RectTransform anchor, string text) => Show(anchor, null, text);

        // 悬停多久才弹：网页是立即弹，但那样扫过列表时一直在闪、挡视线，所以这里压一道延迟
        public const float HoverDelay = 0.45f;
        static int _seq;
        const string WaitKey = "tipwait";

        /// 鼠标停在标签上：等 HoverDelay 秒还没移开才弹，移开就取消
        public static void ShowAfterHover(RectTransform anchor, string title, string desc)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(desc)) return;
            if (GsCtxMenu.IsOpen) return;
            _ = Inst;                        // 先建出来，避免第一次悬停时卡一下
            int my = ++_seq;
            GsTween.KillKey(WaitKey);
            GsTween.Run(WaitKey, 0f, 1f, HoverDelay, _ => { }, () =>
            {
                if (_inst == null || _seq != my) return;
                DoShow(anchor, title, desc);
            });
        }

        /// 两行提示：标题是功能名，下面一句大白话（对应 CSS .tip b / .tip i）
        public static void Show(RectTransform anchor, string title, string desc)
        {
            ++_seq;                          // 立即显示时把还没到点的延迟弹窗作废
            GsTween.KillKey(WaitKey);
            DoShow(anchor, title, desc);
        }

        static void DoShow(RectTransform anchor, string title, string desc)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(desc)) return;
            // 右键菜单开着的时候不要跟着弹提示，两层浮窗会叠在一起
            if (GsCtxMenu.IsOpen) return;
            var i = Inst;
            bool hasTitle = !string.IsNullOrEmpty(title);
            i._anchor = anchor;

            i._title.text = hasTitle ? title : "";
            i._titleRt.gameObject.SetActive(hasTitle);
            i._txt.text = desc ?? "";

            float w = 120f;
            if (hasTitle)
            {
                var s1 = i._title.GetPreferredValues(title, 0f, 0f);
                w = Mathf.Max(w, Mathf.Ceil(s1.x) + 20f);
            }
            float descH = 0f;
            if (!string.IsNullOrEmpty(desc))
            {
                i._txt.enableWordWrapping = true;
                var s2 = i._txt.GetPreferredValues(desc, 190f, 0f);
                w = Mathf.Max(w, Mathf.Ceil(s2.x) + 20f);
                var s3 = i._txt.GetPreferredValues(desc, Mathf.Max(100f, Mathf.Min(190f, w - 20f)), 0f);
                descH = Mathf.Max(15f, Mathf.Ceil(s3.y));
            }
            w = Mathf.Min(210f, w);
            float h = 7f + (hasTitle ? 20f : 0f) + descH + 8f;

            i._box.sizeDelta = new Vector2(w, h);
            i._titleRt.sizeDelta = new Vector2(w - 20f, 17f);
            i._titleRt.anchoredPosition = new Vector2(10f, -7f);
            i._msgRt.sizeDelta = new Vector2(w - 20f, descH + 2f);
            i._msgRt.anchoredPosition = new Vector2(10f, hasTitle ? -27f : -7f);

            i._box.anchorMin = i._box.anchorMax = new Vector2(0f, 1f);
            i._box.pivot = new Vector2(0f, 1f);

            // 四角必须手算：GetWorldCorners 的参数在 interop 里是 Il2CppStructArray<Vector3>，
            // 传 Vector3[] 只是单向往 native 拷，调用后托管数组不会回写，
            // 拿到的永远是四个 (0,0,0)，提示会全跑到屏幕左下角去。
            var corners = new Vector3[4];
            GsUI.WorldCorners(anchor, corners);      // 0 左下 / 1 左上，屏幕像素
            var parent = (RectTransform)i._box.parent;
            var cv = GsUI.CanvasSize(parent);
            float s = GsUI.ScaleOf(parent);
            float ws = w * s, hs = h * s;             // 画布本地尺寸换成屏幕像素再比
            const float gap = 4f;

            float left = corners[0].x;
            float y = (corners[0].y - hs - gap >= 2f)
                      ? corners[0].y - gap            // 挂行下方：框的左上角在行左下角上 4px
                      : corners[1].y + hs + gap;      // 下方放不下就翻到行上方
            if (y - hs < 2f) y = Mathf.Min(cv.y - 2f, hs + 2f);
            if (y > cv.y - 2f) y = cv.y - 2f;

            float x = Mathf.Clamp(left, 2f, Mathf.Max(2f, cv.x - ws - 2f));
            i._box.position = new Vector3(x, y, 0f);

            i._box.SetAsLastSibling();
            i._box.gameObject.SetActive(true);

            // CSS .tip 的入场：opacity 0→1 同时 translateY(2px)→0，0.12s。
            // 这里 basePos 每次都是刚算好的目标位置，不会因为中途重弹而累加漂移
            GsTween.KillKey("tipout");
            var rt = i._box;
            var cg = i._cg;
            var basePos = rt.localPosition;
            if (cg != null) cg.alpha = 0f;
            GsTween.Run("tipin", 0f, 1f, 0.12f, t =>
            {
                if (cg != null) cg.alpha = t;
                if (rt != null)
                    rt.localPosition = new Vector3(basePos.x, basePos.y - 2f * (1f - t), basePos.z);
            });
        }

        public static void Hide()
        {
            var i = _inst;
            if (i == null) return;
            _seq++;                          // 作废还没到点的延迟弹窗
            GsTween.KillKey(WaitKey);
            GsTween.KillKey("tipin");
            if (i._box == null || !i._box.gameObject.activeSelf) return;
            var box = i._box; var cg = i._cg;
            if (cg == null) { box.gameObject.SetActive(false); return; }
            // 移开就淡出；从当前透明度起算，正在淡入时也不会先跳到全实再消失
            float a0 = cg.alpha;
            if (a0 <= 0.01f) { box.gameObject.SetActive(false); return; }
            GsTween.Run("tipout", a0, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                        () => { if (box != null) box.gameObject.SetActive(false); });
        }

        void LateUpdate()
        {
            // 这张卡挂在常驻节点上，不归主窗管。关窗（F12 / Esc）或者切页把宿主销毁掉之后，
            // 鼠标根本没动过，PointerExit 不会来，提示就一直悬在屏幕上。所以每帧确认一次宿主还在。
            if (_box == null || !_box.gameObject.activeSelf) return;
            if (_anchor != null && _anchor.gameObject.activeInHierarchy) return;

            // 宿主都没了，淡出没意义，直接收掉；下一帧 activeSelf 就是 false，不会反复进来
            GsTween.KillKey("tipin");
            GsTween.KillKey("tipout");
            if (_cg != null) _cg.alpha = 0f;
            _box.gameObject.SetActive(false);
            _anchor = null;
        }
    }
}
