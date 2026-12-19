// GsFps.cs — 视觉页：帧率显示（只显示帧率，2026-12-19 新增）
//
// 画法跟 GsEsp 一样自建 ScreenSpaceOverlay 画布（sortingOrder 6900，低于 ESP 的 7000 和菜单的 8000），
// 只放一个 TMP 文本，池里就这一个对象，每 0.25 秒刷新一次文字，平时零分配。
//
// 为什么不用 OnGUI：OnGUI 永远盖在菜单之上，开菜单时帧率会压在菜单上面；
// 走画布的话菜单（8000）一弹出来自然把帧率盖住，和 ESP 的层级规矩一致。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsFps
    {
        public static void Init() { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsFps
    {
        const int Order = 6900;
        const float RefreshSec = 0.25f;

        static Canvas _cv;
        static CanvasScaler _sc;
        static GraphicRaycaster _ray;
        static RectTransform _root;
        static TextMeshProUGUI _txt;
        static bool _built;

        static int _frames;
        static float _acc;
        static int _lastPos = -1;
        static float _layoutSize = -1f;
        static float _layoutScale = -1f;

        public static void Init()
        {
            if (_built) return;
            try { Build(); }
            catch (Exception e) { Debug.LogWarning("[Gamesense] FPS 画布创建失败：" + e.Message); }
        }

        static void Build()
        {
            var go = new GameObject("GsFpsCanvas");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RectTransform>();

            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = Order;

            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            sc.referencePixelsPerUnit = 100f;

            // 平时不加 GraphicRaycaster，只有自定义位置时临时开启来接住拖拽点击
            _cv = cv;
            _sc = sc;
            _root = (RectTransform)go.transform;
            _ray = go.AddComponent<GraphicRaycaster>();
            _ray.enabled = false;

            var t = GsUI.Txt(_root, "fps", "", 16f, new Color(1f, 1f, 1f, 0.92f), TextAlignmentOptions.TopRight);
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.gameObject.SetActive(false);
            _txt = t;

            _built = true;
        }

        public static void Tick(float dt)
        {
            if (!_built || _txt == null) return;
            try
            {
                bool on = GsVars.B("fpsOn", false) && !GsSplash.IsPlaying;
                if (!on)
                {
                    if (_txt.gameObject.activeSelf) _txt.gameObject.SetActive(false);
                    _frames = 0;
                    _acc = 0f;
                    return;
                }
                if (!_txt.gameObject.activeSelf) _txt.gameObject.SetActive(true);

                _frames++;
                _acc += dt;
                if (_acc >= RefreshSec)
                {
                    // 按 0.25 秒窗口算平均帧率，比逐帧倒数稳定得多，数字不会一直跳
                    float fps = _frames / _acc;
                    _frames = 0;
                    _acc = 0f;
                    string s = Mathf.RoundToInt(fps).ToString() + " FPS";
                    if (_txt.text != s) _txt.text = s;
                }

                float size = Mathf.Clamp(GsVars.F("fpsSize", 16f), 10f, 30f);
                int pos = Mathf.Clamp(GsVars.I("fpsPos", 0), 0, 4);

                // 自定义位置时：菜单打开则浮到菜单上方并接管点击，方便直接拖动摆放
                bool menuVis = GsWindow.Instance != null && GsWindow.Instance.Visible;
                bool modal = GsHudPos.ModalOpen();
                bool interact = pos == 4 && !modal && (menuVis || (Cursor.visible && Cursor.lockState != CursorLockMode.Locked));
                int order = (pos == 4 && menuVis && !modal) ? 8200 : Order;
                if (_cv != null && _cv.sortingOrder != order) _cv.sortingOrder = order;
                if (_ray != null && _ray.enabled != interact) _ray.enabled = interact;
                if (_txt.raycastTarget != interact) _txt.raycastTarget = interact;

                Layout(pos, size);
            }
            catch { /* 帧率显示出问题也不能影响游戏 */ }
        }

        static void Layout(int pos, float size)
        {
            float ui = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            if (_sc != null && Mathf.Abs(_sc.scaleFactor - ui) > 0.0001f) _sc.scaleFactor = ui;

            var rt = _txt.rectTransform;
            float h = Mathf.Max(22f, size * 1.8f);

            if (pos == 4)
            {
                // 自定义位置：左下锚点 + 归一化坐标，拖动画面上的帧率文字即可摆放
                _lastPos = -99;
                float pref = 0f;
                try { pref = _txt.preferredWidth; } catch { }
                if (pref <= 1f) pref = string.IsNullOrEmpty(_txt.text) ? 70f : _txt.text.Length * size * 0.62f;
                float cw = Mathf.Clamp(pref + 4f, 40f, 220f);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0f, 0f);
                rt.sizeDelta = new Vector2(cw, h);
                _txt.fontSize = size;
                _txt.alignment = TextAlignmentOptions.BottomLeft;
                float rw = _root != null ? _root.rect.width : Screen.width / ui;
                float rh = _root != null ? _root.rect.height : Screen.height / ui;
                if (rw <= 0f) rw = Screen.width / ui;
                if (rh <= 0f) rh = Screen.height / ui;
                float maxX = Mathf.Max(0f, rw - cw);
                float maxY = Mathf.Max(0f, rh - h);
                Vector2 n = GsHudPos.Get("fps", new Vector2(1f, 1f));
                rt.anchoredPosition = new Vector2(n.x * maxX, n.y * maxY);
                GsHudPos.HandleDrag("fps", rt, _root, cw, h);
                return;
            }

            if (pos == _lastPos && Mathf.Abs(_layoutSize - size) < 0.01f && Mathf.Abs(_layoutScale - ui) < 0.0001f) return;
            _lastPos = pos;
            _layoutSize = size;
            _layoutScale = ui;

            float w = 220f;
            float mx = 16f, my = 12f;
            switch (pos)
            {
                case 1: // Top Left
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.anchoredPosition = new Vector2(mx, -my);
                    _txt.alignment = TextAlignmentOptions.TopLeft;
                    break;
                case 2: // Bottom Right
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
                    rt.pivot = new Vector2(1f, 0f);
                    rt.anchoredPosition = new Vector2(-mx, my);
                    _txt.alignment = TextAlignmentOptions.BottomRight;
                    break;
                case 3: // Bottom Left
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                    rt.pivot = new Vector2(0f, 0f);
                    rt.anchoredPosition = new Vector2(mx, my);
                    _txt.alignment = TextAlignmentOptions.BottomLeft;
                    break;
                default: // Top Right
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-mx, -my);
                    _txt.alignment = TextAlignmentOptions.TopRight;
                    break;
            }
            rt.sizeDelta = new Vector2(w, h);
            _txt.fontSize = size;
        }
    }
}
#endif