// GsEsp.cs — 绘制层：把 GsWorld 的快照画到屏幕上
//
// 为什么不用 OnGUI：
//   1. OnGUI 永远画在所有 Canvas 之上，且不受 sortingOrder 管 —— 菜单弹出来会被它盖住；
//   2. 每个控件一个 Draw call 级别的开销，几十个框就掉帧；
//   3. EFT 自己也有 OnGUI 的东西（sptushonka 的叠加层），混在一起没法控制层级。
//
// 为什么不自建一堆 GameObject 每帧 new：
//   一局里实体数量随时在变，跟着增删对象会让 GC 每隔几秒抖一次。
//   这里开工时一次性建 PoolSize 个框，之后只改位置和颜色，一个都不新建。
//
// 层级：sortingOrder 7000，低于菜单的 8000。
//   菜单开着的时候 ESP 被压在下面，这是故意的 —— 开菜单就是想看菜单。
#if UNITY_EDITOR

namespace Gamesense.UI
{
    public static class GsEsp
    {
        public static bool Ready => false;   // 编辑器里没有 ESP 画布，Draw 是空桩
        public static void Init() { }
        public static void Draw() { }
    }
}

#else

using System;
using System.Collections.Generic;
using EFT.HealthSystem;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsEsp
    {
        const int Order = 7000;
        const int PoolSize = 48;
        const float EdgeMin = 1f;

        class Box
        {
            public RectTransform Root;
            public Image Fill;
            public Image Top, Bottom, Left, Right;
            public TMP_Text Label;
            public Image HpChestBg, HpChestFill;
            public Image HpHeadBg, HpHeadFill;
            // 骨骼 5 段：头-颈、颈-脊椎、脊椎-骨盆、颈-左手、颈-右手
            public Image Sk0, Sk1, Sk2, Sk3, Sk4;
            // 头圈：一个小的空心方框
            public Image HR0, HR1, HR2, HR3;
            // 人物轮廓：外圈加粗描边
            public Image OutTop, OutBottom, OutLeft, OutRight;
            public string LastText;
            public bool On;
        }

        class LootBox
        {
            public RectTransform Root;
            public Image Dot;
        }

        const int LootPoolSize = 64;

        static Canvas _cv;
        static RectTransform _root;
        static readonly List<Box> _pool = new List<Box>(PoolSize);
        static readonly List<LootBox> _loot = new List<LootBox>(LootPoolSize);
        static bool _built;

        static Camera _cam;
        static float _camNext;
        static bool _logged;

        public static bool Ready => _built;

        public static void Init()
        {
            if (_built) return;
            Build();
        }

        static void Build()
        {
            var go = new GameObject("GsEspCanvas");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RectTransform>();

            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = Order;

            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            sc.referencePixelsPerUnit = 100f;

            // 故意不加 GraphicRaycaster：ESP 只负责画，不参与鼠标命中，
            // 加了它会跟菜单抢射线，仓库/背包又要点不着。

            _cv = cv;
            _root = (RectTransform)go.transform;

            for (int i = 0; i < PoolSize; i++)
                _pool.Add(MakeBox(i));

            for (int i = 0; i < LootPoolSize; i++)
                _loot.Add(MakeLootBox(i));

            _built = true;
            HideAll();
        }

        static LootBox MakeLootBox(int idx)
        {
            var lb = new LootBox();
            var root = GsUI.Rect(_root, "loot" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(7f, 7f);
            root.gameObject.SetActive(false);
            lb.Root = root;

            var dot = GsUI.Rect(root, "dot");
            var img = dot.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.raycastTarget = false;
            img.color = Color.white;
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 1f);
            dot.pivot = new Vector2(0f, 1f);
            dot.anchoredPosition = Vector2.zero;
            dot.sizeDelta = new Vector2(7f, 7f);
            lb.Dot = img;

            return lb;
        }

        static Box MakeBox(int idx)
        {
            var b = new Box();

            var root = GsUI.Rect(_root, "esp" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(40f, 80f);
            root.gameObject.SetActive(false);
            b.Root = root;

            b.Fill = MakeImage(root, "fill");

            b.Top = MakeImage(root, "top");
            b.Bottom = MakeImage(root, "bottom");
            b.Left = MakeImage(root, "left");
            b.Right = MakeImage(root, "right");

            // 血条挂在框左侧外面：胸在内（贴框）、头在外。
            // 具体位置与高度每帧由 DrawHp 算，这里只把四个 Image 建出来。
            b.HpChestBg = MakeImage(root, "hpchest_bg");
            b.HpChestFill = MakeImage(root, "hpchest_fill");
            b.HpHeadBg = MakeImage(root, "hphead_bg");
            b.HpHeadFill = MakeImage(root, "hphead_fill");

            var lbl = GsUI.Txt(root, "lbl", "", 12f, Color.white, TextAlignmentOptions.Center);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 3f);
            lrt.sizeDelta = new Vector2(220f, 18f);
            b.Label = lbl;

            // 骨骼线和头圈默认不激活：不显示时 Unity 根本不渲染，白留着不花钱
            b.Sk0 = MakeImage(root, "sk0");
            b.Sk1 = MakeImage(root, "sk1");
            b.Sk2 = MakeImage(root, "sk2");
            b.Sk3 = MakeImage(root, "sk3");
            b.Sk4 = MakeImage(root, "sk4");
            b.HR0 = MakeImage(root, "hr0");
            b.HR1 = MakeImage(root, "hr1");
            b.HR2 = MakeImage(root, "hr2");
            b.HR3 = MakeImage(root, "hr3");
            b.OutTop = MakeImage(root, "otop");
            b.OutBottom = MakeImage(root, "obot");
            b.OutLeft = MakeImage(root, "oleft");
            b.OutRight = MakeImage(root, "oright");
            b.OutTop.gameObject.SetActive(false);
            b.OutBottom.gameObject.SetActive(false);
            b.OutLeft.gameObject.SetActive(false);
            b.OutRight.gameObject.SetActive(false);

            return b;
        }

        static Image MakeImage(Transform p, string n)
        {
            var rt = GsUI.Rect(p, n);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.raycastTarget = false;
            img.color = Color.white;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1f, 1f);
            return img;
        }

        static Camera Cam()
        {
            // Camera.main 每次调用都要在场景里找 tag，别每帧都问。
            // 半秒一刷，开镜切到 BaseOpticCamera(Clone) 时最多差半秒。
            float now = Time.unscaledTime;
            if (_cam != null && now < _camNext) return _cam;
            _camNext = now + 0.5f;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }

        static void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++) Hide(_pool[i]);
            for (int i = 0; i < _loot.Count; i++)
                if (_loot[i].Root != null) _loot[i].Root.gameObject.SetActive(false);
        }

        static void Hide(Box b)
        {
            if (b == null || !b.On) return;
            b.On = false;
            if (b.Root != null) b.Root.gameObject.SetActive(false);
        }

        static Color Pick(string name)
        {
            switch (name)
            {
                case "Red":    return new Color(1f, 0.28f, 0.32f, 1f);
                case "Green":  return new Color(0.32f, 0.95f, 0.48f, 1f);
                case "Purple": return new Color(0.72f, 0.45f, 1f, 1f);
                case "Orange": return new Color(1f, 0.62f, 0.22f, 1f);
                default:       return new Color(0.36f, 0.72f, 1f, 1f);   // Blue
            }
        }

        /// 阵营筛选（多选）：Boss 这一档目前没有单独的枚举值，先按 Other 处理。
        static bool Pass(EspKind k)
        {
            var r = GsVars.Get("eFaction");
            if (r == null || r.Opts == null || r.Opts.Count == 0) return true;
            if (r.Checked == null || r.Checked.Count == 0) return true;
            if (r.Checked.Count > 0 && r.Checked[0]) return true;      // 全部
            bool hit = false;
            for (int i = 1; i < r.Opts.Count && i < r.Checked.Count; i++)
            {
                if (!r.Checked[i]) continue;
                string o = r.Opts[i];
                if (string.Equals(o, "PMC", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.PmcBear || k == EspKind.PmcUsec)) hit = true;
                else if (string.Equals(o, "Scav", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.Scav || k == EspKind.Gifter)) hit = true;
                else if (string.Equals(o, "Boss", StringComparison.OrdinalIgnoreCase) && k == EspKind.Other) hit = true;
            }
            return hit;
        }

        public static void Draw()
        {
            if (!_built) return;

            bool show = GsVars.B("pEsp", true) && GsWorld.InRaid;
            if (!show) { HideAll(); return; }

            var cam = Cam();
            if (cam == null) { HideAll(); return; }

            float s = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;

            // 坐标不能拿 Screen.width / Screen.height 当基准。
            // WorldToScreenPoint 给的是「相机自己的渲染目标」坐标系（cam.pixelWidth / pixelHeight），
            // 而画布是 ScreenSpaceOverlay，活在实际输出分辨率上。
            // 一旦游戏开了 DLSS / FSR / 渲染缩放，这两个尺寸就不一样了 ——
            // 直接用 Screen.height 减，框会整体缩小并往右下偏，看上去就是满屏小点。
            // 正确做法：先把屏幕坐标归一化到 0~1，再乘画布的实际尺寸，两边尺寸差多少都不影响。
            float canvasW = _root.rect.width;
            float canvasH = _root.rect.height;
            float camW = cam.pixelWidth;
            float camH = cam.pixelHeight;
            if (camW < 1f || camH < 1f || canvasW < 1f || canvasH < 1f) { HideAll(); return; }

            if (!_logged)
            {
                _logged = true;
                Debug.Log("[Gamesense] ESP 环境  Screen=" + Screen.width + "x" + Screen.height
                          + "  Cam=" + camW + "x" + camH
                          + "  Canvas=" + Mathf.RoundToInt(canvasW) + "x" + Mathf.RoundToInt(canvasH)
                          + "  UiScale=" + s.ToString("0.00"));
            }

            string style = GsVars.Opt("eBoxStyle", "2D Box");
            bool boxOn = !string.Equals(style, "Off", StringComparison.OrdinalIgnoreCase);
            bool corner = style.IndexOf("Corner", StringComparison.OrdinalIgnoreCase) >= 0;
            bool fillOn = GsVars.B("eFill", false);
            float fillA = Mathf.Clamp01(GsVars.F("eFillOpacity", 18f) / 100f);
            float thick = Mathf.Max(EdgeMin, GsVars.F("eThick", 1f));
            bool nameOn = GsVars.B("pName", false);
            bool distOn = GsVars.B("pDist", true);
            bool hpOn = GsVars.B("pHealth", true);
            bool skelOn = GsVars.B("pSkeleton", false);
            bool headOn = GsVars.B("eHead", false);
            bool lootOn = GsVars.B("lEsp", true);
            bool outlineOn = GsVars.B("pOutline", false);
            float distMax = GsVars.F("pRender", 200f);
            float font = Mathf.Clamp(GsVars.F("eFontSize", 12f), 8f, 20f);

            Color baseCol = Pick(GsVars.Opt("pColor", "Blue"));

            int used = 0;
            var list = GsWorld.Entities;
            for (int i = 0; i < list.Count && used < _pool.Count; i++)
            {
                var e = list[i];
                if (e.Kind == EspKind.Me) continue;      // 不给自己画框
                bool alive = e.Alive;
                if (!alive && !outlineOn) continue;   // 尸体轮廓只在开启轮廓时绘制
                if (e.Dist <= 0f || e.Dist > distMax) continue;
                if (!Pass(e.Kind)) continue;

                Vector3 hs, fs;
                try
                {
                    hs = cam.WorldToScreenPoint(e.Head);
                    fs = cam.WorldToScreenPoint(e.Feet);
                }
                catch { continue; }

                // z <= 0 表示点在相机背后，WorldToScreenPoint 会把它折到屏幕另一侧，
                // 不挡掉的话会在身后冒出一个反转的框
                if (hs.z <= 0.05f || fs.z <= 0.05f) continue;

                float top = (1f - hs.y / camH) * canvasH;
                float bot = (1f - fs.y / camH) * canvasH;
                float boxH = bot - top;
                if (boxH < 6f) continue;                 // 比一个字还小，画了也没有信息量

                float boxW = boxH * 0.45f;               // 人体宽高比约 0.45，蹲下会被透视自然压窄
                float midX = ((hs.x + fs.x) * 0.5f / camW) * canvasW;
                float left = midX - boxW * 0.5f;

                var b = _pool[used++];
                b.On = true;
                if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
                b.Root.anchoredPosition = new Vector2(left, -top);
                b.Root.sizeDelta = new Vector2(boxW, boxH);

                if (alive)
                {
                    DrawEdges(b, boxOn, corner, boxW, boxH, thick, baseCol);
                    DrawFill(b, fillOn, fillA, baseCol);
                    DrawText(b, e, nameOn, distOn, baseCol, font);
                    DrawHp(b, e, hpOn, boxH);
                    DrawBones(b, e, cam, camW, camH, canvasW, canvasH, skelOn, headOn, thick, baseCol);
                    DrawOuter(b, outlineOn, boxW, boxH, Mathf.Max(2f, thick + 1.5f), new Color(1f, 0.90f, 0.35f, 0.95f));
                }
                else
                {
                    DrawEdges(b, false, false, boxW, boxH, thick, baseCol);
                    DrawFill(b, false, 0f, baseCol);
                    DrawText(b, e, false, false, baseCol, font);
                    DrawHp(b, e, false, boxH);
                    DrawBones(b, e, cam, camW, camH, canvasW, canvasH, false, false, thick, baseCol);
                    DrawOuter(b, true, boxW, boxH, 2f, new Color(1f, 0.32f, 0.32f, 0.70f));
                }
            }

            for (int i = used; i < _pool.Count; i++) Hide(_pool[i]);

            DrawLoot(cam, camW, camH, canvasW, canvasH, lootOn, Mathf.Min(distMax, 80f));
        }

        static readonly Color LootCol = new Color(1f, 0.86f, 0.30f, 0.95f);

        /// <summary>世界坐标 → 画布坐标。统一走「先归一化再乘」，跟主框一套换算，不各写一份。</summary>
        static bool W2S(Camera cam, Vector3 wp, float camW, float camH, float canvasW, float canvasH, out Vector2 v)
        {
            v = Vector2.zero;
            Vector3 s;
            try { s = cam.WorldToScreenPoint(wp); } catch { return false; }
            if (s.z <= 0.05f) return false;
            v = new Vector2(s.x / camW * canvasW, (1f - s.y / camH) * canvasH);
            return true;
        }

        /// <summary>一条线段。RectTransform 用 pivot(0,0.5) + 旋转实现，比 LineRenderer 省事也不吃材质。</summary>
        static void Seg(Image img, Vector2 a, Vector2 b, float t, Color c)
        {
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f) { if (img.gameObject.activeSelf) img.gameObject.SetActive(false); return; }

            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            img.color = c;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(a.x, -a.y);
            rt.sizeDelta = new Vector2(len, t);
            // 画布 y 向下为正，RectTransform 的旋转是逆时针为正，所以 dy 要取反
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg);
        }

        static void HideSeg(Image img)
        {
            if (img != null && img.gameObject.activeSelf) img.gameObject.SetActive(false);
        }

        static void DrawBones(Box b, EspEntity e, Camera cam,
                              float camW, float camH, float canvasW, float canvasH,
                              bool skelOn, bool headOn, float thick, Color c)
        {
            // W2S 给的是整张画布坐标；骨骼线挂在 b.Root 下，锚点是框的左上角，
            // 必须先减去框原点，否则整副骨架会再叠加一次框的 left/top 偏移，跑到别处去。
            Vector2 origin = new Vector2(b.Root.anchoredPosition.x, -b.Root.anchoredPosition.y);

            if (!skelOn)
            {
                HideSeg(b.Sk0); HideSeg(b.Sk1); HideSeg(b.Sk2); HideSeg(b.Sk3); HideSeg(b.Sk4);
            }
            else if (!e.HasBones)
            {
                HideSeg(b.Sk0); HideSeg(b.Sk1); HideSeg(b.Sk2); HideSeg(b.Sk3); HideSeg(b.Sk4);
            }
            else
            {
                Vector2 head = Vector2.zero, neck = Vector2.zero, pelvis = Vector2.zero, lp = Vector2.zero, rp = Vector2.zero;
                Vector2 hc = Vector2.zero;
                // 不能写成 a && b && c：短路求值会让后面没走到的 out 参数停在未赋值状态
                bool h1 = W2S(cam, e.Head, camW, camH, canvasW, canvasH, out head);
                if (h1) head -= origin;
                bool h2 = W2S(cam, e.Neck, camW, camH, canvasW, canvasH, out neck);
                if (h2) neck -= origin;
                bool h3 = W2S(cam, e.Pelvis, camW, camH, canvasW, canvasH, out pelvis);
                if (h3) pelvis -= origin;
                bool chunk = W2S(cam, e.HeadCenter, camW, camH, canvasW, canvasH, out hc);
                if (chunk) hc -= origin;
                bool ok = h1 && h2 && h3;

                if (!ok)
                {
                    HideSeg(b.Sk0); HideSeg(b.Sk1); HideSeg(b.Sk2); HideSeg(b.Sk3); HideSeg(b.Sk4);
                }
                else
                {
                    // 骨架的头部连到真实头骨中心；没有头骨就退回头顶
                    Seg(b.Sk0, chunk ? hc : head, neck, thick, c);

                    // 脊椎取不到就连到脖子上，绝不能让 out 参数停在 (0,0) ——
                    // 那会画出一条从屏幕左上角斜拉到骨盆的长线
                    Vector2 spinePt = neck;
                    Vector2 tmp;
                    if (W2S(cam, e.Spine, camW, camH, canvasW, canvasH, out tmp))
                    {
                        tmp -= origin;
                        spinePt = tmp;
                        Seg(b.Sk1, neck, tmp, thick, c);
                    }
                    else
                        HideSeg(b.Sk1);

                    Seg(b.Sk2, spinePt, pelvis, thick, c);

                    if (W2S(cam, e.LPalm, camW, camH, canvasW, canvasH, out lp))
                    {
                        lp -= origin;
                        Seg(b.Sk3, neck, lp, thick, c);
                    }
                    else
                        HideSeg(b.Sk3);

                    if (W2S(cam, e.RPalm, camW, camH, canvasW, canvasH, out rp))
                    {
                        rp -= origin;
                        Seg(b.Sk4, neck, rp, thick, c);
                    }
                    else
                        HideSeg(b.Sk4);
                }
            }

            if (!headOn)
            {
                HideSeg(b.HR0); HideSeg(b.HR1); HideSeg(b.HR2); HideSeg(b.HR3);
                return;
            }

            Vector2 h;
            if (!W2S(cam, e.HeadCenter, camW, camH, canvasW, canvasH, out h))
            {
                HideSeg(b.HR0); HideSeg(b.HR1); HideSeg(b.HR2); HideSeg(b.HR3);
                return;
            }
            h -= origin;

            // 头圈按框高取，远了自动缩，不会在远处糊成一坨
            float size = Mathf.Clamp(b.Root.sizeDelta.y * 0.13f, 7f, 28f);
            float x0 = h.x - size * 0.5f, x1 = h.x + size * 0.5f;
            float y0 = h.y - size * 0.5f, y1 = h.y + size * 0.5f;
            Seg(b.HR0, new Vector2(x0, y0), new Vector2(x1, y0), thick, c);
            Seg(b.HR1, new Vector2(x1, y0), new Vector2(x1, y1), thick, c);
            Seg(b.HR2, new Vector2(x1, y1), new Vector2(x0, y1), thick, c);
            Seg(b.HR3, new Vector2(x0, y1), new Vector2(x0, y0), thick, c);
        }

        
        static void DrawLoot(Camera cam, float camW, float camH, float canvasW, float canvasH,
                             bool on, float maxDist)
        {
            int used = 0;
            if (on)
            {
                var list = GsWorld.Loot;
                for (int i = 0; i < list.Count && used < _loot.Count; i++)
                {
                    var lm = list[i];
                    if (lm.Dist <= 0.1f || lm.Dist > maxDist) continue;

                    Vector2 v;
                    if (!W2S(cam, lm.Pos, camW, camH, canvasW, canvasH, out v)) continue;

                    var lb = _loot[used++];
                    if (!lb.Root.gameObject.activeSelf) lb.Root.gameObject.SetActive(true);
                    lb.Root.anchoredPosition = new Vector2(v.x - 3.5f, -v.y - 3.5f);
                    // 距离越近越亮，远的一层淡色，避免满屏同样刺眼
                    float k = Mathf.Clamp01(1f - lm.Dist / Mathf.Max(1f, maxDist));
                    lb.Dot.color = new Color(LootCol.r, LootCol.g, LootCol.b, 0.30f + 0.65f * k);
                }
            }

            for (int i = used; i < _loot.Count; i++)
                if (_loot[i].Root.gameObject.activeSelf) _loot[i].Root.gameObject.SetActive(false);
        }

        static void DrawEdges(Box b, bool on, bool corner, float w, float h, float t, Color c)
        {
            b.Top.gameObject.SetActive(on);
            b.Bottom.gameObject.SetActive(on);
            b.Left.gameObject.SetActive(on);
            b.Right.gameObject.SetActive(on);
            if (!on) return;

            // 四角模式：每条边只画靠左上的一端，长度取框短边的三成。
            // 严格来说应该是八段，但四段已经能看出"四角"，且省一半的 Image。
            float segW = corner ? Mathf.Min(w * 0.30f, h * 0.22f) : w;
            float segH = corner ? Mathf.Min(h * 0.22f, w * 0.30f) : h;

            b.Top.color = c;
            b.Top.rectTransform.anchoredPosition = Vector2.zero;
            b.Top.rectTransform.sizeDelta = new Vector2(segW, t);

            b.Bottom.color = c;
            b.Bottom.rectTransform.anchoredPosition = new Vector2(corner ? w - segW : 0f, -(h - t));
            b.Bottom.rectTransform.sizeDelta = new Vector2(segW, t);

            b.Left.color = c;
            b.Left.rectTransform.anchoredPosition = Vector2.zero;
            b.Left.rectTransform.sizeDelta = new Vector2(t, segH);

            b.Right.color = c;
            b.Right.rectTransform.anchoredPosition = new Vector2(w - t, corner ? -(h - segH) : 0f);
            b.Right.rectTransform.sizeDelta = new Vector2(t, segH);
        }

        static void DrawOuter(Box b, bool on, float w, float h, float t, Color c)
        {
            if (b == null) return;
            if (b.OutTop == null) return;
            if (!on)
            {
                if (b.OutTop.gameObject.activeSelf) b.OutTop.gameObject.SetActive(false);
                if (b.OutBottom.gameObject.activeSelf) b.OutBottom.gameObject.SetActive(false);
                if (b.OutLeft.gameObject.activeSelf) b.OutLeft.gameObject.SetActive(false);
                if (b.OutRight.gameObject.activeSelf) b.OutRight.gameObject.SetActive(false);
                return;
            }
            float o = 3f + t;
            if (!b.OutTop.gameObject.activeSelf) b.OutTop.gameObject.SetActive(true);
            if (!b.OutBottom.gameObject.activeSelf) b.OutBottom.gameObject.SetActive(true);
            if (!b.OutLeft.gameObject.activeSelf) b.OutLeft.gameObject.SetActive(true);
            if (!b.OutRight.gameObject.activeSelf) b.OutRight.gameObject.SetActive(true);
            b.OutTop.color = c; b.OutBottom.color = c; b.OutLeft.color = c; b.OutRight.color = c;
            var rt = b.OutTop.rectTransform;
            rt.anchoredPosition = new Vector2(-o, o);
            rt.sizeDelta = new Vector2(w + o * 2f, t);
            rt = b.OutBottom.rectTransform;
            rt.anchoredPosition = new Vector2(-o, -(h + o));
            rt.sizeDelta = new Vector2(w + o * 2f, t);
            rt = b.OutLeft.rectTransform;
            rt.anchoredPosition = new Vector2(-o, o);
            rt.sizeDelta = new Vector2(t, h + o * 2f);
            rt = b.OutRight.rectTransform;
            rt.anchoredPosition = new Vector2(w + o - t, o);
            rt.sizeDelta = new Vector2(t, h + o * 2f);
        }

        static void DrawFill(Box b, bool on, float a, Color c)
        {
            b.Fill.gameObject.SetActive(on);
            if (!on) return;
            c.a = a;
            b.Fill.color = c;
        }

        static void DrawText(Box b, EspEntity e, bool nameOn, bool distOn, Color c, float font)
        {
            string txt = "";
            if (nameOn && !string.IsNullOrEmpty(e.Nick)) txt = e.Nick;
            if (distOn)
            {
                string d = Mathf.RoundToInt(e.Dist).ToString() + "m";
                txt = txt.Length > 0 ? txt + "  " + d : d;
            }

            bool show = txt.Length > 0;
            if (b.Label.gameObject.activeSelf != show) b.Label.gameObject.SetActive(show);
            if (!show) { b.LastText = null; return; }

            if (b.LastText != txt)
            {
                b.Label.text = txt;          // TMP 每次赋值都要重建 mesh，内容没变就别碰
                b.LastText = txt;
            }
            b.Label.fontSize = font;
            b.Label.color = c;
            var lrt = b.Label.rectTransform;
            lrt.anchoredPosition = new Vector2(0f, 3f);
        }

        // 血条：只画胸和头。
        //
        // 塔科夫是部位致死 —— 头或胸归零立刻倒下，胃和四肢归零只是黑肢、照样能开枪。
        // 所以不做「总血量百分比」：那个数字跟"还剩几枪"是脱钩的。
        // 参考实现（sailro-EFT-Trainer / LostMod）都是走 IBaseHealthController.GetBodyPartHealth，
        // 这个方法在父接口上，不从泛型基类拿，正好绕开 ActiveHealthController.Health 那个坑。
        static readonly Color HpOk  = new Color(0.34f, 0.92f, 0.50f, 1f);
        static readonly Color HpMid = new Color(0.98f, 0.80f, 0.28f, 1f);
        static readonly Color HpBad = new Color(0.96f, 0.32f, 0.32f, 1f);
        static readonly Color HpBack = new Color(0f, 0f, 0f, 0.55f);

        /// 胸和头的预警刻度不一样：头只有 35 血，掉到一半就是随时会死。
        static Color HpColor(float r, float midAt, float badAt)
        {
            if (r <= badAt) return HpBad;
            if (r <= midAt) return HpMid;
            return HpOk;
        }

        static void SetBar(Image bg, Image fill, float left, float h, float w, float ratio, Color col)
        {
            var brt = bg.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = new Vector2(left, 0f);
            brt.sizeDelta = new Vector2(w, h);
            bg.color = HpBack;

            var frt = fill.rectTransform;
            frt.anchorMin = frt.anchorMax = new Vector2(0f, 0f);
            frt.pivot = new Vector2(0.5f, 0f);
            frt.anchoredPosition = Vector2.zero;
            frt.sizeDelta = new Vector2(w, h * Mathf.Clamp01(ratio));
            fill.color = col;
        }

        static void DrawHp(Box b, EspEntity e, bool on, float boxH)
        {
            float chestR, headR;
            bool ok = false;

            chestR = 1f; headR = 1f;
            try
            {
                var hc = e.Raw != null ? e.Raw.HealthController : null;
                if (hc != null)
                {
                    var chest = hc.GetBodyPartHealth(EBodyPart.Chest, false);
                    var head = hc.GetBodyPartHealth(EBodyPart.Head, false);
                    if (chest.Maximum > 0.01f)
                    {
                        chestR = Mathf.Clamp01(chest.Current / chest.Maximum);
                        if (head.Maximum > 0.01f) headR = Mathf.Clamp01(head.Current / head.Maximum);
                        ok = true;
                    }
                }
            }
            catch { ok = false; }

            // 读不到数值就整组不画 —— 宁可没有，也不给一条假的满血条
            bool show = on && ok;
            if (b.HpChestBg.gameObject.activeSelf != show)
            {
                b.HpChestBg.gameObject.SetActive(show);
                b.HpChestFill.gameObject.SetActive(show);
                b.HpHeadBg.gameObject.SetActive(show);
                b.HpHeadFill.gameObject.SetActive(show);
            }
            if (!show) return;

            const float w = 3f;
            float headH = Mathf.Max(8f, boxH * 0.40f);   // 头只有 35 血，条短一点就够区分

            // 胸贴框（内），头在外侧
            SetBar(b.HpChestBg, b.HpChestFill, -(w * 0.5f + 3f), boxH, w, chestR, HpColor(chestR, 0.60f, 0.30f));
            SetBar(b.HpHeadBg,  b.HpHeadFill,  -(w * 1.5f + 5f), headH, w, headR,  HpColor(headR,  0.70f, 0.40f));
        }
    }
}

#endif
