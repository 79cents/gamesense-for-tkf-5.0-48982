// GsPrompt.cs — 通用单行输入弹窗（配置页重命名 / 脚本页重命名共用）
//
// 挂在当前页面的根节点下，盖住页面内容；确认后把去掉首尾空白的字符串交给回调，
// 取消 / 点遮罩 / Esc 都只关闭弹窗，不触发回调。
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public sealed class GsPrompt : MonoBehaviour
    {
        static GameObject _root;
        static GsPrompt _inst;
        Action<string> _onOk;
        TMP_InputField _inf;

        public static bool IsOpen => _root != null;

        /// <summary>挂在主窗口上（覆盖侧栏 + 内容区），侧栏用户名、配置重命名、脚本重命名共用。</summary>
        public static void ShowOnMain(string title, string initial, string okLabel, string cancelLabel,
                                      string placeholder, Action<string> onOk)
        {
            var w = GsWindow.Instance;
            if (w == null || w.Win == null) return;
            Show(w.Win, GsTheme.WinW, GsTheme.WinH, title, initial, okLabel, cancelLabel, placeholder, onOk);
        }

        public static void Show(RectTransform parent, float w, float h, string title, string initial,
                                string okLabel, string cancelLabel, string placeholder, Action<string> onOk)
        {
            Close();
            if (parent == null) return;
            GsPopup.HideNow();      // 菜单还停在淡出途中也会抢点击/遮住弹窗，这里直接收干净

            var rootRt = GsUI.Place(parent, "gsPrompt", 0f, 0f, w, h);
            rootRt.SetAsLastSibling();
            var rootImg = rootRt.gameObject.AddComponent<Image>();
            rootImg.color = new Color(0f, 0f, 0f, 0.55f);
            rootImg.raycastTarget = true;
            _root = rootRt.gameObject;
            _inst = _root.AddComponent<GsPrompt>();
            _inst._onOk = onOk;

            var bdPtr = GsUI.Pointer(rootImg);
            bdPtr.ClickE = _ => Close();

            const float boxW = 360f, boxH = 158f;
            var box = GsUI.Panel(rootRt, "box", (w - boxW) * 0.5f, (h - boxH) * 0.5f, boxW, boxH,
                                 GsTheme.PopupBg, 7, new Color(1f, 1f, 1f, 0.10f), 1f);
            box.raycastTarget = true;
            // 吃掉弹窗面板内部的点击：否则点空白/标题会冒泡到全屏遮罩，把弹窗当成「点外面」直接关掉
            var block = GsUI.Pointer(box);
            block.ClickE = _ => { };

            GsUI.TxtIn(box.rectTransform, "title", title ?? "", 14f, GsTheme.Text, TextAlignmentOptions.Left,
                       18f, 14f, 18f, boxH - 14f - 20f);

            // 输入框：结构同顶栏搜索框，AddComponent 前先 SetActive(false)
            var fieldBox = GsUI.Panel(box.rectTransform, "field", 18f, 44f, boxW - 36f, 32f,
                                      GsTheme.Field, 4, GsTheme.BorderSoft, 1f);
            var inRt = GsUI.Fill(fieldBox.rectTransform, "input", 9f, 0f, 9f, 0f);
            var inBg = inRt.gameObject.AddComponent<Image>();
            inBg.color = new Color(0f, 0f, 0f, 0.001f);
            inBg.raycastTarget = true;

            var areaRt = GsUI.Fill(inRt, "textArea", 0f, 0f, 0f, 0f);
            areaRt.gameObject.AddComponent<RectMask2D>();

            var txRt = GsUI.Fill(areaRt, "text", 0f, 0f, 0f, 0f);
            var tx = txRt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.fontSize = 13f;
            tx.color = GsTheme.Text;
            tx.alignment = TextAlignmentOptions.Left;
            tx.raycastTarget = true;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            tx.text = initial ?? "";

            var phRt = GsUI.Fill(areaRt, "ph", 0f, 0f, 0f, 0f);
            var ph = phRt.gameObject.AddComponent<TextMeshProUGUI>();
            ph.font = GsFonts.Main;
            ph.fontSize = 13f;
            ph.color = GsTheme.TextDisabled;
            ph.alignment = TextAlignmentOptions.Left;
            ph.raycastTarget = false;
            ph.text = placeholder ?? "";

            inRt.gameObject.SetActive(false);
            var inf = inRt.gameObject.AddComponent<TMP_InputField>();
            inf.textViewport = areaRt;
            inf.textComponent = tx;
            inf.placeholder = ph;
            inf.fontAsset = GsFonts.Main;
            inf.caretWidth = 1;
            inf.customCaretColor = true;
            inf.caretColor = GsTheme.Accent;
            inf.selectionColor = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f);
            inf.lineType = TMP_InputField.LineType.SingleLine;
            inf.characterLimit = 40;
            inf.text = initial ?? "";
            inf.onSubmit.AddListener(s => { if (_inst != null) _inst.Confirm(s); else Close(); });
            inRt.gameObject.SetActive(true);
            _inst._inf = inf;

            var focus = inRt.gameObject.AddComponent<GsPromptFocus>();
            focus.Field = inf;

            // 按钮：取消 / 确认
            float bw = 78f, bh = 30f, by = boxH - 18f - bh;
            float okX = boxW - 18f - bw;
            float cancelX = okX - 8f - bw;
            PromptBtn(box.rectTransform, "cancel", cancelX, by, bw, bh, cancelLabel, false, Close);
            PromptBtn(box.rectTransform, "ok", okX, by, bw, bh, okLabel, true, () =>
            {
                if (_inst != null) _inst.Confirm(_inst._inf != null ? _inst._inf.text : "");
            });
        }

        static void PromptBtn(Transform parent, string name, float x, float y, float w, float h,
                              string label, bool primary, Action onClick)
        {
            var fill = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.03f);
            var bd = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.10f);
            var img = GsUI.Panel(parent, name, x, y, w, h, fill, 4, bd, 1f);
            var tx = GsUI.TxtIn(img.rectTransform, "t", label ?? "", 12.5f,
                                primary ? Color.white : GsTheme.TextSoft, TextAlignmentOptions.Center);
            var ptr = GsUI.Pointer(img);
            ptr.ClickE = _ => onClick?.Invoke();
            Color baseFill = fill;
            Color hover = primary
                ? new Color(GsTheme.Accent.r + 0.06f, GsTheme.Accent.g + 0.06f, GsTheme.Accent.b + 0.06f, 1f)
                : new Color(1f, 1f, 1f, 0.07f);
            ptr.Enter = () => { img.color = hover; tx.color = Color.white; };
            ptr.Exit = () => { img.color = baseFill; if (!primary) tx.color = GsTheme.TextSoft; };
        }

        void Confirm(string raw)
        {
            string val = (raw ?? "").Trim();
            var cb = _onOk;
            _onOk = null;
            Close();
            try { cb?.Invoke(val); } catch (Exception e) { Debug.LogWarning("[Gamesense] 输入弹窗回调异常：" + e.Message); }
        }

        public static void Close()
        {
            if (_root != null)
            {
                _root.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
                else UnityEngine.Object.DestroyImmediate(_root);
            }
            _root = null;
            _inst = null;
        }
    }

    /// <summary>弹窗打开后下一帧把焦点放到输入框上，省得玩家再点一下。</summary>
    public sealed class GsPromptFocus : MonoBehaviour
    {
        public TMP_InputField Field;
        int _startFrame;

        void OnEnable() { _startFrame = Time.frameCount; }

        void Update()
        {
            if (Field == null) { Destroy(this); return; }
            if (Time.frameCount <= _startFrame) return;
            try
            {
                Field.Select();
                Field.ActivateInputField();
            }
            catch { }
            Destroy(this);
        }
    }
}