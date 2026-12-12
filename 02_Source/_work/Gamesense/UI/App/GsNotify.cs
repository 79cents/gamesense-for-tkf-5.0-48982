// GsNotify.cs — 通知 + 轻提示
// .notif 照源码 Notification.h：右上角 280×72、右侧 300px 飞入、底部 3px 倒计时条
// .toast 是底部居中的一句话提示（保存成功、语言切换、滑条触顶这类）
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsNotify : MonoBehaviour
    {
        // ---------- .notif 尺寸（CSS 逐条抄）----------
        const float NW = 280f;
        const float NH = 72f;
        const float NGap = 8f;
        const float NEdge = 12f;      // top:12px / right:12px
        const float LogoX = 12f, LogoY = 14f, LogoSz = 44f;
        const float TxX = 68f;
        const float BarInset = 4f, BarH = 3f, BarBottom = 2f;

        // ---------- .toast ----------
        const float ToastBottom = 24f;
        const float ToastPadX = 16f, ToastPadY = 9f;
        const float ToastFs = 13f;

        static GsNotify _inst;

        class Item
        {
            public GameObject Go;
            public RectTransform Rt;
            public Image BarFill;
            public float Elapsed;
            public float Dur;
            public float BarW;
            public bool Out;
        }

        readonly List<Item> _items = new List<Item>();
        RectTransform _layer;

        // toast
        RectTransform _toastBox;
        TextMeshProUGUI _toastTx;
        Image _toastBg;
        CanvasGroup _toastCg;
        float _toastLeft;

        static GsNotify Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsNotify");
                    Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsNotify>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsNotifyCanvas", 9500, transform);
            _layer = (RectTransform)cv.transform;

            // toast：底部居中
            _toastBox = GsUI.Rect(_layer, "toast");
            _toastBox.anchorMin = _toastBox.anchorMax = new Vector2(0.5f, 0f);
            _toastBox.pivot = new Vector2(0.5f, 0f);
            _toastBox.sizeDelta = new Vector2(200f, 36f);
            _toastBox.anchoredPosition = new Vector2(0f, ToastBottom);
            _toastCg = _toastBox.gameObject.AddComponent<CanvasGroup>();
            _toastCg.blocksRaycasts = false;
            _toastCg.interactable = false;
            _toastBg = GsUI.Img(_toastBox, "bg", GsTheme.Group);
            var trt = _toastBg.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            _toastBg.sprite = GsSprites.RoundRect(6); _toastBg.type = Image.Type.Sliced;
            _toastBg.raycastTarget = false;
            _toastTx = GsUI.TxtIn(_toastBox, "t", "", ToastFs, GsTheme.Text, TextAlignmentOptions.Center);
            _toastBox.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- 通知
        public static void Notify(string title, string msg, float dur = 3f)
        {
            var i = Inst;
            var it = new Item { Dur = Mathf.Max(0.4f, dur) };

            var rt = GsUI.Place(i._layer, "notif", 0f, 0f, NW, NH);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            it.Rt = rt;
            it.Go = rt.gameObject;

            var bg = GsUI.Img(rt, "bg", GsTheme.Hex("#080910"));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var bd = GsUI.Img(rt, "bd", new Color(1f, 1f, 1f, 0.03f));
            var drt = bd.rectTransform;
            drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;

            // logo：44×44 黑底圆角 10，中间一个 G
            var logoGo = GsUI.Place(rt, "logo", LogoX, LogoY, LogoSz, LogoSz);
            var logoBg = logoGo.gameObject.AddComponent<Image>();
            logoBg.color = Color.black;
            logoBg.sprite = GsSprites.RoundRect(10); logoBg.type = Image.Type.Sliced;
            logoBg.raycastTarget = false;
            var logoTx = GsUI.TxtIn(logoGo, "g", "G", 16f, Color.white, TextAlignmentOptions.Center);
            logoTx.characterSpacing = 0f;

            GsUI.TxtIn(rt, "title", title, 13f, Color.white, TextAlignmentOptions.Left,
                       TxX, 10f, 8f, 10f + 17f);
            GsUI.TxtIn(rt, "msg", msg ?? "", 12f, GsTheme.TextDisabled, TextAlignmentOptions.Left,
                       TxX, 31f, 8f, 31f + 15f);

            // 倒计时条
            var barRt = GsUI.Place(rt, "bar", BarInset, NH - BarBottom - BarH, NW - BarInset * 2f, BarH);
            var barBg = barRt.gameObject.AddComponent<Image>();
            barBg.color = GsTheme.Hex("#1E2332").a > 0 ? new Color(30f / 255f, 35f / 255f, 50f / 255f, 0.47f) : Color.clear;
            barBg.sprite = GsSprites.RoundRect(2); barBg.type = Image.Type.Sliced;
            barBg.raycastTarget = false;
            var fillRt = GsUI.Place(barRt, "i", 0f, 0f, NW - BarInset * 2f, BarH);
            it.BarFill = fillRt.gameObject.AddComponent<Image>();
            it.BarFill.color = GsTheme.Accent;
            it.BarFill.sprite = GsSprites.RoundRect(2); it.BarFill.type = Image.Type.Sliced;
            it.BarFill.raycastTarget = false;
            it.BarW = NW - BarInset * 2f;

            i._items.Add(it);
            i.Layout();

            // nfIn：从右侧 300px 飞进来
            Vector2 home = it.Rt.anchoredPosition;
            it.Rt.anchoredPosition = home + new Vector2(300f, 0f);
            var cg = it.Go.AddComponent<CanvasGroup>();
            cg.alpha = 0f;

            string key = "nf_" + GsUI.NextUid();
            GsTween.Run(key, 0f, 1f, 0.38f, t =>
            {
                if (it.Go == null) return;
                cg.alpha = t;
                it.Rt.anchoredPosition = Vector2.Lerp(home + new Vector2(300f, 0f), home, t);
            }, () => { if (cg != null) cg.alpha = 1f; });
        }

        void Layout()
        {
            float y = -NEdge;
            // 新的贴在下面，和 CSS 的 column 自上而下一致
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.Rt == null) continue;
                it.Rt.anchorMin = it.Rt.anchorMax = new Vector2(1f, 1f);
                it.Rt.pivot = new Vector2(1f, 1f);
                it.Rt.anchoredPosition = new Vector2(-NEdge, y);
                y -= NH + NGap;
            }
        }

        // ---------------------------------------------------------------- 轻提示
        public static void Toast(string msg, float dur = 2f)
        {
            if (string.IsNullOrEmpty(msg)) return;
            var i = Inst;
            i._toastTx.text = msg;
            var size = i._toastTx.GetPreferredValues(msg, 0f, 0f);
            float w = Mathf.Ceil(size.x) + ToastPadX * 2f;
            float h = Mathf.Ceil(size.y) + ToastPadY * 2f;
            i._toastBox.sizeDelta = new Vector2(w, h);
            i._toastBox.anchoredPosition = new Vector2(0f, ToastBottom);
            i._toastBox.gameObject.SetActive(true);
            i._toastBox.SetAsLastSibling();
            i._toastLeft = Mathf.Max(0.4f, dur);

            GsTween.KillKey("toast_out");      // 上一条的淡出不能把刚弹出来的这条关掉
            i._toastCg.alpha = 0f;
            GsTween.Run("toast_in", 0f, 1f, 0.20f, t =>
            {
                if (i._toastCg != null) i._toastCg.alpha = t;
            }, () => { if (i._toastCg != null) i._toastCg.alpha = 1f; });
        }

        void Update()
        {
            if (_items.Count > 0)
            {
                bool needLayout = false;
                for (int k = _items.Count - 1; k >= 0; k--)
                {
                    var it = _items[k];
                    if (it.Go == null) { _items.RemoveAt(k); needLayout = true; continue; }
                    it.Elapsed += Time.unscaledDeltaTime;

                    if (!it.Out && it.BarFill != null)
                    {
                        float left = Mathf.Clamp01(1f - it.Elapsed / it.Dur);
                        it.BarFill.rectTransform.sizeDelta = new Vector2(it.BarW * left, BarH);
                    }

                    if (!it.Out && it.Elapsed >= it.Dur)
                    {
                        // nfOut：1s 线性淡出
                        it.Out = true;
                        var go = it.Go;
                        var cg = go.GetComponent<CanvasGroup>();
                        string k2 = "nfo_" + GsUI.NextUid();
                        GsTween.Run(k2, 1f, 0f, 1f, t =>
                        {
                            if (cg != null) cg.alpha = t;
                        }, () =>
                        {
                            if (go != null) Object.Destroy(go);
                        });
                    }
                    else if (it.Out && it.Elapsed >= it.Dur + 1.05f)
                    {
                        _items.RemoveAt(k);
                        needLayout = true;
                    }
                }
                if (needLayout) Layout();
            }

            if (_toastLeft > 0f)
            {
                _toastLeft -= Time.unscaledDeltaTime;
                if (_toastLeft <= 0f && _toastBox != null && _toastBox.gameObject.activeSelf)
                {
                    var box = _toastBox; var cg = _toastCg;
                    GsTween.Run("toast_out", 1f, 0f, 0.2f, t => { if (cg != null) cg.alpha = t; },
                        () => { if (box != null) box.gameObject.SetActive(false); });
                }
            }
        }
    }
}
