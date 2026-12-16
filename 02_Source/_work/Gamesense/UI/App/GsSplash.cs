// GsSplash.cs — 插件版启动动画：GS 紧贴 → 滑到固定位置站定 → 左右各自长出字母 → Game sense
//
// 和 Unity 预览版 06_Preview_Unity\Assets\Gamesense\App\GsSplash.cs 是同一套时间轴和几何，
// 差异只在接口：这里走 GsUI.MakeCanvas / GsFonts.Heavy / GsWindow.Instance（实例方法），
// 预览版走 GsUI.MakeCanvas / GsFonts.Heavy / GsWindow.Instance（静态）。
//
// 两个必须绕开的坑，都是实测踩出来的：
//   1. 不能用 GsTween —— 它内部 D() 会除以 AnimScale（设置面板 0.5~2.0），
//      玩家调到 0.5 启动动画就变 10 秒、调到 2.0 只剩 2.6 秒。这里自己累加 unscaledDeltaTime。
//   2. 单帧时间必须夹到 0.1 秒。建窗那一帧要等场景加载 + UI 搭建 + TMP 字体采样，
//      unscaledDeltaTime 经常一两秒，不夹住的话 _t 第一帧就跳到字母段，
//      表现成「GS 出现和分开完全没有，直接开始长字母」。
//
// 擦出方式：每个字母一个 RectMask2D 壳，壳宽 = 字形宽 × 进度，从 0 长到满，
// 字母像是被从左边擦出来，同时把后面的字母往右顶。

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsSplash : MonoBehaviour
    {
        // ── 时间轴（秒）──────────────────────────────────────────
        const float TOTAL     = 5.20f;
        const float SCRIM_IN  = 0.30f;
        const float SPLIT_A   = 0.90f;
        const float SPLIT_B   = 1.60f;
        const float OUT_A     = 4.45f;
        const float OUT_B     = 5.15f;

        // ── 排版基准（1920×1080 下的像素值，实际按屏幕高度等比放大）──
        const float BASE_FONT = 200f;
        const float BASE_GAP  = 46f;
        const float BASE_W    = 1920f;
        const float BASE_H    = 1080f;

        static readonly string LEFT_WORD  = "Game";
        static readonly string RIGHT_WORD = "sense";
        static readonly float[] L_T0 = { 0.30f, 1.60f, 2.10f, 2.60f };
        static readonly float[] L_D  = { 0.60f, 0.50f, 0.50f, 0.50f };
        static readonly float[] R_T0 = { 0.36f, 1.60f, 2.10f, 2.60f, 3.10f };
        static readonly float[] R_D  = { 0.54f, 0.50f, 0.50f, 0.50f, 0.50f };

        static readonly Color MainColor = new Color32(0xF2, 0xF5, 0xFA, 0xFF);
        static readonly Color ScrimColor = new Color(0.016f, 0.024f, 0.039f, 1f);

        // ── 运行时状态 ───────────────────────────────────────────
        class Letter
        {
            public string ch;
            public float  t0, dur;
            public float  w;              // 字形完整宽度
            public RectTransform shell;   // 被 RectMask2D 裁剪的壳
            public TextMeshProUGUI tmp;   // 留着引用，宽度兜底时要改字号重新量
            public bool   left;
        }

        Canvas      _canvas;
        CanvasGroup _group;
        Image       _scrim;
        readonly List<Letter> _ls = new List<Letter>();
        float _t;
        float _W, _H, _font, _gap;
        float _finalL, _finalR, _tightL, _tightR;
        float _leftW, _rightW;
        bool  _built;

        /// <summary>动画是否正在播。GsDriver 靠它屏蔽呼出键，避免动画期间菜单被翻出来。</summary>
        public static bool IsPlaying { get; private set; }

        /// <summary>起播。窗口先压下去（不是盖住——暗幕挡不干净），播完由 OnDestroy 交回。</summary>
        public static void Play()
        {
            IsPlaying = true;

            var win = GsWindow.Instance;
            if (win != null) win.SetVisible(false);

            var go = new GameObject("~GsSplash");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<GsSplash>();
        }

        void OnDestroy()
        {
            IsPlaying = false;
            if (_canvas != null) Destroy(_canvas.gameObject);

            // 动画播完把菜单交出来——启动画面接菜单，玩家不用再按一次 F12
            var win = GsWindow.Instance;
            if (win != null) win.SetVisible(true);
        }

        void Start()
        {
            try { Build(); }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Gamesense] 启动动画构建失败：" + e.Message);
                Destroy(gameObject);
            }
        }

        // ── 构建 ─────────────────────────────────────────────────
        void Build()
        {
            _canvas = GsUI.MakeCanvas("GsSplashCanvas", 9000);
            if (_canvas == null)
            {
                Debug.LogWarning("[Gamesense] 启动动画画布建不出来，跳过");
                Destroy(gameObject);
                return;
            }
            Object.DontDestroyOnLoad(_canvas.gameObject);

            // 屏幕像素 → Canvas 逻辑单位。
            // GsUI.MakeCanvas 会把 CanvasScaler.scaleFactor 设成 UiScale（设置面板里的界面缩放）。
            // ConstantPixelSize + 1.5 倍时，Canvas 的逻辑宽只有 1920/1.5 = 1280，
            // 还拿 Screen.width = 1920 去算居中，整条字就右移、右边被切掉（实机截图上就是 Game se|）。
            var scaler = _canvas.GetComponent<CanvasScaler>();
            float ui = (scaler != null && scaler.scaleFactor > 0.01f) ? scaler.scaleFactor : 1f;
            _W = Screen.width  / ui;
            _H = Screen.height / ui;

            float k = _H / BASE_H;          // 按高度等比缩放，2560×1600 也保持同样观感
            // 字号上下限。上限 320 是 SDF 清晰上限（Heavy 采样 320，清晰到约 380px），
            // 下限 160 是 720p 那种小屏的下限，再小就看不清了。
            // 钳制后间距按同比例跟着走，保持设计稿里的字距观感。
            _font = Mathf.Clamp(BASE_FONT * k, 160f, 320f);
            _gap  = BASE_GAP * (_font / BASE_FONT);

            var root = _canvas.GetComponent<RectTransform>();

            _group = _canvas.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable  = false;

            // 暗幕：压暗背景，让字浮起来。alpha 随 SCRIM_IN 渐入
            // 不能写 new GameObject(name, typeof(A), typeof(B)) —— IL2CPP 里那个重载吃的是
            // Il2CppReferenceArray<Il2CppSystem.Type>，传不进 System.Type[]，编译期报 CS1503。
            var srt = GsUI.Rect(root, "scrim");
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;
            _scrim = srt.gameObject.AddComponent<Image>();
            _scrim.color = new Color(ScrimColor.r, ScrimColor.g, ScrimColor.b, 0f);
            _scrim.raycastTarget = false;

            var font = GsFonts.Heavy;
            if (font == null)
            {
                Debug.LogWarning("[Gamesense] 启动动画拿不到字体，跳过");
                Destroy(gameObject);
                return;
            }

            BuildWord(root, font, LEFT_WORD,  L_T0, L_D, true);
            BuildWord(root, font, RIGHT_WORD, R_T0, R_D, false);
            MeasureAnchors();
            FitWidth();

            _built = true;
            Debug.Log("[Gamesense] 启动动画开始（" + TOTAL + "s）");
        }

        void BuildWord(RectTransform root, TMP_FontAsset font, string word,
                       float[] t0s, float[] durs, bool left)
        {
            for (int i = 0; i < word.Length; i++)
            {
                // 壳：RectMask2D 裁剪，宽度就是擦出进度
                var srt = GsUI.Rect(root, "m_" + word[i] + i);
                srt.gameObject.AddComponent<RectMask2D>();
                srt.anchorMin = new Vector2(0f, 0.5f);
                srt.anchorMax = new Vector2(0f, 0.5f);
                srt.pivot     = new Vector2(0f, 0.5f);
                srt.sizeDelta = new Vector2(0f, _font * 1.6f);
                srt.anchoredPosition = Vector2.zero;

                // 字形本身
                var trt = GsUI.Rect(srt, "t_" + word[i] + i);
                var tmp = trt.gameObject.AddComponent<TextMeshProUGUI>();
                tmp.font      = font;
                tmp.fontSize  = _font;
                tmp.text      = word[i].ToString();
                tmp.color     = MainColor;
                tmp.raycastTarget = false;
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                // 游戏带的 TMP 版本对 textWrappingMode 支持不一定一致，
                // 用老的 enableWordWrapping 最稳（csproj 里已抑制 CS0618）
                tmp.enableWordWrapping = false;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.margin    = Vector4.zero;

                trt.anchorMin = new Vector2(0f, 0.5f);
                trt.anchorMax = new Vector2(0f, 0.5f);
                trt.pivot     = new Vector2(0f, 0.5f);
                trt.anchoredPosition = Vector2.zero;
                trt.sizeDelta = new Vector2(_font * 2f, _font * 1.6f);

                // 量出真实字宽（TMP 的 preferredWidth 依赖当前字号，必须先设好字号再量）
                tmp.ForceMeshUpdate();
                float w = tmp.preferredWidth;
                if (w <= 1f) w = _font * 0.55f;          // 兜底，避免宽度为 0 时整个字看不见

                trt.sizeDelta = new Vector2(w + _font * 0.06f, _font * 1.6f);

                _ls.Add(new Letter {
                    ch = word[i].ToString(), t0 = t0s[i], dur = durs[i],
                    w = w, shell = srt, tmp = tmp, left = left
                });
            }
        }

        void MeasureAnchors()
        {
            _leftW = 0f; _rightW = 0f;
            foreach (var l in _ls)
            {
                if (l.left) _leftW  += l.w;
                else        _rightW += l.w;
            }
            float total = _leftW + _gap + _rightW;
            _finalL = (_W - total) * 0.5f;
            _finalR = _finalL + _leftW + _gap;

            // 紧贴状态：G 和 s 相邻、整体居中
            float wG = 0f, wS = 0f;
            foreach (var l in _ls)
            {
                if (l.left  && l.ch == "G") wG = l.w;
                if (!l.left && l.ch == "s") wS = l.w;
            }
            _tightL = (_W - (wG + wS)) * 0.5f;
            _tightR = _tightL + wG;
        }

        /// <summary>
        /// 宽度兜底。等比缩放只保证「字占屏高比例恒定」，窄屏 / 方屏 / 窄窗口下
        /// 整条 Game sense 可能横向超出屏幕（4:3、5:4 就会）。这里比对安全区
        /// （左右各留 7%），超了就整体缩一档：字号、字距、每个字形一起缩，
        /// 缩完重新量宽度、重算锚点。这是「任何分辨率都不溢出」的真正保障。
        /// </summary>
        void FitWidth()
        {
            const float SafeRatio = 0.86f;          // 左右各留 7%
            float avail = _W * SafeRatio;
            int pass = 0;

            while (pass < 2)                        // 量出来的宽度有取整误差，最多修两轮
            {
                float total = _leftW + _gap + _rightW;
                if (total <= avail || total <= 1f) break;

                float s = avail / total;
                _font *= s;
                _gap  *= s;

                for (int i = 0; i < _ls.Count; i++)
                {
                    var l = _ls[i];
                    l.tmp.fontSize = _font;
                    l.tmp.ForceMeshUpdate();
                    float w = l.tmp.preferredWidth;
                    if (w <= 1f) w = _font * 0.55f;
                    l.w = w;
                    l.tmp.rectTransform.sizeDelta = new Vector2(w + _font * 0.06f, _font * 1.6f);
                }

                MeasureAnchors();
                pass++;
            }

            if (pass > 0)
                Debug.Log("[Gamesense] 启动动画按屏幕宽度收缩：字号 " + _font.ToString("0")
                          + " / 安全区 " + avail.ToString("0") + "px");
        }

        // ── 每帧 ─────────────────────────────────────────────────
        void Update()
        {
            if (!_built) return;

            // 单帧上限 0.1 秒。建窗那一帧要等场景加载 + UI 搭建 + TMP 字体采样，
            // unscaledDeltaTime 经常一两秒，不夹住的话 _t 第一帧就跳到字母段。
            float dt = Time.unscaledDeltaTime;
            if (dt > 0.1f) dt = 0.1f;
            _t += dt;

            if (_t >= TOTAL)
            {
                Debug.Log("[Gamesense] 启动动画结束，实际用时 " + _t.ToString("0.00") + "s");
                Destroy(gameObject);
                return;
            }

            float pScrim = OutCubic(Range(_t, 0f, SCRIM_IN));
            float pSplit = InOutQuad(Range(_t, SPLIT_A, SPLIT_B));
            float pOut   = OutCubic(Range(_t, OUT_A, OUT_B));

            if (_scrim != null)
            {
                var c = _scrim.color;
                _scrim.color = new Color(c.r, c.g, c.b, 0.72f * pScrim);
            }
            _group.alpha = 1f - pOut;

            float gx = _tightL + (_finalL - _tightL) * pSplit;
            float sx = _tightR + (_finalR - _tightR) * pSplit;

            float lx = gx, rx = sx;
            for (int i = 0; i < _ls.Count; i++)
            {
                var l = _ls[i];
                float p = OutCubic(Range(_t, l.t0, l.t0 + l.dur));
                float cw = l.w * p;

                l.shell.sizeDelta = new Vector2(cw, _font * 1.6f);

                float x = l.left ? lx : rx;
                l.shell.anchoredPosition = new Vector2(x, 0f);

                if (l.left) lx += cw;
                else        rx += cw;
            }
        }

        // ── 缓动（和 HTML 侧同一套曲线）──────────────────────────
        static float Range(float t, float a, float b)
        {
            if (b <= a) return t >= b ? 1f : 0f;
            float v = (t - a) / (b - a);
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }
        static float OutCubic(float t) { t = 1f - t; return 1f - t * t * t; }
        static float InOutQuad(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
    }
}
