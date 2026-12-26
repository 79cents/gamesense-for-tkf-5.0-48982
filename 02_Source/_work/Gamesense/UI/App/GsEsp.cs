// GsEsp.cs — ESP v3 绘制层
// 设计目标：
//   · 2D/3D/四角框、填色、外描边、真实骨骼（按 PlayerBones 实时姿态）、头圈
//   · 可见 / 被遮挡 两套颜色（pOcclColor），可选只显示可见目标（eVisibleOnly）
//   · 总血量竖条 + 血量数字、护甲/头盔等级与耐久、武器名、弹药条
//   · 状态标记：瞄准、搜刮、蹲伏、趴下、冲刺、遮挡
//   · 尸体独立 2D 标记（从 GameWorld.LootList 的 Corpse 扫描）
//   · 战利品标签（沿用 v2 的距离过滤/价值档位/价格）
//   · FOV 圈
// 所有值都直接读 GsVars 的真实配置，与预览共用同一套 key。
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
using System.Globalization;
using System.Text;
using EFT.CameraControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsEsp
    {
        const int Order = 7000;
        const int PoolSize = 48;
        const int CorpsePoolSize = 24;
        const int LootPoolSize = 64;
        const int MaxLootLabels = 20;
        // 逐关节遮挡射线每帧最多 6 条（所有人物共享该预算），避免 20+ 敌人时同帧爆发几百条 Linecast
        const int JointVisBudget = 6;
        static int _visStart;
        static int _visLastCount;

        // 与预览（GsEspPreview）完全一致的 20 关节骨骼拓扑（18 段：含左右肩 18/19）
        const int SkelJoints = 20;
        static readonly int[] SkelSegA = { 1, 2, 3, 4, 3, 18, 6, 7, 3, 19, 9, 10, 5, 12, 13, 5, 15, 16 };
        static readonly int[] SkelSegB = { 2, 3, 4, 5, 18, 6, 7, 8, 19, 9, 10, 11, 12, 13, 14, 15, 16, 17 };
        static readonly int[] SkelDotIdx = { 1, 3, 5, 7, 10, 13, 16, 8, 11 };
        static readonly Vector3[] _jw = new Vector3[SkelJoints];
        static readonly Vector2[] _jp = new Vector2[SkelJoints];
        static readonly bool[] _jok = new bool[SkelJoints];
        static readonly bool[] _jps = new bool[SkelJoints];
        // 当前目标头部模型包围盒（BuildJoints 每帧填充，DrawBones 头圈复用）
        
        // 投影视图：主相机（镜外）或倍镜光学相机（镜内）。
        // map=0: 相机像素归一化后铺满画布；map=1: 相机 RT 归一化坐标经四点透视映射到镜片四边形。
        struct Homography8
        {
            public double a, b, c, d, e, f, g, h;

            public bool Map(float u, float v, out Vector2 p)
            {
                p = Vector2.zero;
                double den = g * u + h * v + 1.0;
                if (Math.Abs(den) < 1e-8) return false;
                double x = (a * u + b * v + c) / den;
                double y = (d * u + e * v + f) / den;
                if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
                    return false;
                p = new Vector2((float)x, (float)y);
                return true;
            }
        }

        struct ProjView
        {
            public Camera cam;
            public int map;
            public float srcW, srcH;
            public bool homOk;
            public Homography8 hom;
            public Vector2 bl, br, tr, tl;

            public bool Valid => cam != null && srcW > 1f && srcH > 1f;
            public Vector3 Position
            {
                get
                {
                    try { return cam != null ? cam.transform.position : Vector3.zero; }
                    catch { return Vector3.zero; }
                }
            }

            public bool TryProject(Vector3 wp, float canvasW, float canvasH, out Vector2 v)
            {
                v = Vector2.zero;
                if (cam == null || srcW < 1f || srcH < 1f) return false;
                Vector3 s;
                try { s = cam.WorldToScreenPoint(wp); }
                catch { return false; }
                if (s.z <= 0.05f) return false;
                float u = s.x / srcW;
                float vv = s.y / srcH;
                if (map == 1)
                {
                    if (homOk && hom.Map(u, vv, out v)) return true;
                    Vector2 bot = Vector2.Lerp(bl, br, u);
                    Vector2 top = Vector2.Lerp(tl, tr, u);
                    v = Vector2.Lerp(bot, top, vv);
                    return true;
                }
                v = new Vector2(u * canvasW, (1f - vv) * canvasH);
                return true;
            }

            public bool InFront(Vector3 wp)
            {
                if (cam == null) return false;
                try { return cam.WorldToScreenPoint(wp).z > 0.05f; }
                catch { return false; }
            }
        }

        // 倍镜屏幕可见区域：优先用游戏真实镜片遮罩位图（shape），失败回退椭圆近似（uAxis/vAxis 为半轴向量）
        struct ScopeRegion
        {
            public bool active;
            public Vector2 center, uAxis, vAxis;
            public Vector2 dispMin, dispMax;   // 当前帧镜片真实显示矩形（画布坐标，含校准）
            public float cw, ch;
            public GsScopeMask.MaskBitmap shape;

            public bool Contains(Vector2 p, float margin = 1.0f)
            {
                if (!active) return false;
                float det = uAxis.x * vAxis.y - uAxis.y * vAxis.x;
                if (Mathf.Abs(det) < 1e-4f) return false;
                Vector2 d = p - center;
                float u = (d.x * vAxis.y - d.y * vAxis.x) / det;
                float v = (-d.x * uAxis.y + d.y * uAxis.x) / det;
                return u * u + v * v <= margin * margin;
            }

            public bool Hit(Vector2 p, float margin = 1.0f)
            {
                if (!active) return false;
                if (shape != null && cw > 1f && ch > 1f)
                {
                    float mp = 1.5f + Mathf.Max(0f, margin - 1f) * 30f;
                    // 形状位图按当前帧显示矩形 dispMin..dispMax 做相对映射，镜片滑动/呼吸晃动都能跟住
                    if (shape.Contains(p, dispMin, dispMax, mp)) return true;
                    if (shape.full) return false;
                    // 位图边缘外再给一点容差：多点采样兜底
                    return shape.Contains(p, dispMin, dispMax, mp + 2.5f);
                }
                return Contains(p, margin);
            }

            public bool ClipSegment(Vector2 a, Vector2 b, out Vector2 ca, out Vector2 cb)
            {
                if (!active) { ca = a; cb = b; return true; }
                if (shape != null && cw > 1f && ch > 1f)
                    return shape.ClipSegment(a, b, dispMin, dispMax, 2.0f, out ca, out cb);
                return ClipSegEllipse(a, b, this, out ca, out cb);
            }
        }

        static string _scopeSig = "";
        static bool _scopeWasActive;
        static float _scopeLogAt;
        static float _scopeDiagAt;
        static int _scopeDiagCount;

        static bool SolveHomography(Vector2[] dst, out Homography8 h)
        {
            h = default;
            if (dst == null || dst.Length != 4) return false;
            double[,] m = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double x = (i == 1 || i == 2) ? 1.0 : 0.0;
                double y = (i >= 2) ? 1.0 : 0.0;
                double X = dst[i].x, Y = dst[i].y;
                int r = i * 2;
                m[r, 0] = x; m[r, 1] = y; m[r, 2] = 1; m[r, 3] = 0; m[r, 4] = 0; m[r, 5] = 0;
                m[r, 6] = -X * x; m[r, 7] = -X * y; m[r, 8] = X;
                m[r + 1, 0] = 0; m[r + 1, 1] = 0; m[r + 1, 2] = 0;
                m[r + 1, 3] = x; m[r + 1, 4] = y; m[r + 1, 5] = 1;
                m[r + 1, 6] = -Y * x; m[r + 1, 7] = -Y * y; m[r + 1, 8] = Y;
            }
            for (int col = 0; col < 8; col++)
            {
                int piv = col;
                double best = Math.Abs(m[col, col]);
                for (int r = col + 1; r < 8; r++)
                {
                    double a = Math.Abs(m[r, col]);
                    if (a > best) { best = a; piv = r; }
                }
                if (best < 1e-12) return false;
                if (piv != col)
                {
                    for (int c = col; c < 9; c++)
                    {
                        double t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t;
                    }
                }
                double inv = 1.0 / m[col, col];
                for (int c = col; c < 9; c++) m[col, c] *= inv;
                for (int r = 0; r < 8; r++)
                {
                    if (r == col) continue;
                    double f = m[r, col];
                    if (Math.Abs(f) < 1e-15) continue;
                    for (int c = col; c < 9; c++) m[r, c] -= f * m[col, c];
                }
            }
            h.a = m[0, 8]; h.b = m[1, 8]; h.c = m[2, 8]; h.d = m[3, 8];
            h.e = m[4, 8]; h.f = m[5, 8]; h.g = m[6, 8]; h.h = m[7, 8];
            return true;
        }

        static string _lensDiag = "fallback";

        static bool UsableBounds(Bounds b)
        {
            // 镜片网格可能贴在 XY / XZ / YZ 任一平面，不能用 x/y 判断有效；三轴任一有尺寸即有效。
            return b.size.x > 1e-4f || b.size.y > 1e-4f || b.size.z > 1e-4f;
        }

        static bool TryReadLensBounds(Renderer r, Mesh sightMesh, out Bounds lb)
        {
            lb = default;
            if (r != null)
            {
                // 优先取镜片实体 MeshFilter 的网格 bounds（外网可靠做法），localBounds 在 IL2CPP 下经常是 0。
                try
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        var m = mf.sharedMesh;
                        if (m != null)
                        {
                            var mb = m.bounds;
                            if (UsableBounds(mb)) { lb = mb; return true; }
                        }
                    }
                }
                catch { }
                try
                {
                    var b = r.localBounds;
                    if (UsableBounds(b)) { lb = b; return true; }
                }
                catch { }
            }
            if (sightMesh != null)
            {
                try
                {
                    var mb = sightMesh.bounds;
                    if (UsableBounds(mb)) { lb = mb; return true; }
                }
                catch { }
            }
            return false;
        }

        static bool ProjectLensBounds(Bounds lb, Transform tf, ProjView mainView, float cw, float ch,
                                      out Vector2 tl, out Vector2 tr, out Vector2 br, out Vector2 bl)
        {
            tl = tr = br = bl = Vector2.zero;
            if (tf == null) return false;
            Vector3 c = lb.center, e = lb.extents;
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            // 投影 bounds 的全部 8 个角点求屏幕 AABB：不假设镜片平面朝向，也能兼容不同倍镜网格。
            for (int i = 0; i < 8; i++)
            {
                Vector3 local = new Vector3(
                    c.x + ((i & 1) == 0 ? -e.x : e.x),
                    c.y + ((i & 2) == 0 ? -e.y : e.y),
                    c.z + ((i & 4) == 0 ? -e.z : e.z));
                Vector3 wp;
                Vector2 p;
                try { wp = tf.TransformPoint(local); } catch { return false; }
                if (!mainView.TryProject(wp, cw, ch, out p)) return false;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            float w = maxX - minX, h = maxY - minY;
            float minDim = Mathf.Min(cw, ch);
            if (w < minDim * 0.06f || h < minDim * 0.06f) return false;
            if (w > cw * 2.2f || h > ch * 2.2f) return false;
            // 开镜过渡中镜片可能还在屏幕边缘移动：只要求与屏幕范围有交集，不再强制贴屏幕中心。
            if (maxX < -cw * 0.1f || minX > cw * 1.1f || maxY < -ch * 0.1f || minY > ch * 1.1f) return false;

            tl = new Vector2(minX, minY);
            tr = new Vector2(maxX, minY);
            br = new Vector2(maxX, maxY);
            bl = new Vector2(minX, maxY);
            _lensDiag = Mathf.RoundToInt(w) + "x" + Mathf.RoundToInt(h)
                        + "@" + Mathf.RoundToInt((minX + maxX) * 0.5f) + "," + Mathf.RoundToInt((minY + maxY) * 0.5f);
            return true;
        }

        static bool TryProjectLensCandidate(Renderer r, Mesh sightMesh, Transform tf, string tag,
                                             ProjView mainView, float cw, float ch,
                                             out Vector2 tl, out Vector2 tr, out Vector2 br, out Vector2 bl)
        {
            tl = tr = br = bl = Vector2.zero;
            Bounds lb;
            if (!TryReadLensBounds(r, sightMesh, out lb)) return false;
            if (!ProjectLensBounds(lb, tf, mainView, cw, ch, out tl, out tr, out br, out bl)) return false;
            _lensDiag = tag + ":" + _lensDiag;
            return true;
        }

        static bool TryProjectLensQuad(OpticSight sight, ProjView mainView, float cw, float ch,
                                       out Vector2 tl, out Vector2 tr, out Vector2 br, out Vector2 bl)
        {
            tl = tr = br = bl = Vector2.zero;
            _lensDiag = "no-lens";
            if (sight == null || !mainView.Valid) { _lensDiag = "no-sight"; return false; }

            Renderer lens = null, body = null, decor = null;
            Transform scopeTf = null;
            Mesh sightMesh = null;
            try { lens = sight.LensRenderer; } catch { }
            try { body = sight.Renderer; } catch { }
            try { decor = sight.DecorLensRenderer; } catch { }
            try { scopeTf = sight.ScopeTransform; } catch { }
            try { sightMesh = sight.Mesh; } catch { }

            Transform lensTf = null;
            try { if (lens != null) lensTf = lens.transform; } catch { }
            if (lensTf == null)
            {
                try { if (body != null) lensTf = body.transform; } catch { }
            }
            if (lensTf == null) lensTf = scopeTf;

            // 依次：镜片渲染器 → OpticSight.Mesh（挂在镜片 transform）→ 通用 Renderer。
            if (lens != null && TryProjectLensCandidate(lens, sightMesh, lensTf, "LensRenderer",
                                                       mainView, cw, ch, out tl, out tr, out br, out bl))
            {
                // 顺带记录装饰镜片/外壳的投影尺寸，方便遮罩回退时对比真实显示范围（不改变主投影）
                if (decor != null && decor != lens && decor != body)
                {
                    string keep = _lensDiag;
                    Vector2 d1, d2, d3, d4;
                    if (TryProjectLensCandidate(decor, null, decor.transform, "DecorLens", mainView, cw, ch,
                                                out d1, out d2, out d3, out d4))
                        _lensDiag = keep + "+" + _lensDiag;
                    else
                        _lensDiag = keep;
                }
                return true;
            }
            if (sightMesh != null && TryProjectLensCandidate(null, sightMesh, lensTf, "SightMesh",
                                                          mainView, cw, ch, out tl, out tr, out br, out bl))
                return true;
            if (body != null && body != lens && TryProjectLensCandidate(body, sightMesh, body.transform, "Renderer",
                                                                       mainView, cw, ch, out tl, out tr, out br, out bl))
                return true;
            if (decor != null && decor != lens && decor != body &&
                TryProjectLensCandidate(decor, null, decor.transform, "DecorLens",
                                        mainView, cw, ch, out tl, out tr, out br, out bl))
                return true;

            // 最后尝试 ScopeTransform 子节点里名字像镜片/玻璃的 MeshFilter，避免误抓整把枪的枪身网格。
            try
            {
                Transform root = scopeTf;
                if (root != null)
                {
                    var mfs = root.GetComponentsInChildren<MeshFilter>(true);
                    if (mfs != null)
                    {
                        for (int i = 0; i < mfs.Length; i++)
                        {
                            var mf = mfs[i];
                            if (mf == null) continue;
                            string nm = (mf.gameObject != null ? mf.gameObject.name : "");
                            if (string.IsNullOrEmpty(nm)) continue;
                            string low = nm.ToLowerInvariant();
                            if (low.IndexOf("lens", StringComparison.Ordinal) < 0
                                && low.IndexOf("glass", StringComparison.Ordinal) < 0
                                && low.IndexOf("optic", StringComparison.Ordinal) < 0) continue;
                            var r2 = mf.GetComponent<Renderer>();
                            if (r2 == null) continue;
                            if (TryProjectLensCandidate(r2, null, r2.transform, "child:" + nm,
                                                       mainView, cw, ch, out tl, out tr, out br, out bl))
                                return true;
                        }
                    }
                }
            }
            catch { }

            tl = tr = br = bl = Vector2.zero;
            _lensDiag = "fail";
            return false;
        }

        static string SafeFov(Camera c)
        {
            try { return c.fieldOfView.ToString("0.0", CultureInfo.InvariantCulture); }
            catch { return "?"; }
        }

        static Camera _fbOpticCam;
        static float _fbOpticNextFind;
        static float _fbOpticLogAt;

        /// <summary>取光学相机；OpticCameraManager.Camera 偶发为空或未激活时，按名字从 Camera.allCameras 兜底（参考 sailro trainer 的 BaseOpticCamera(Clone) 查找）。</summary>
        static Camera ResolveOpticCamera(IOpticCameraManager om)
        {
            Camera oc = null;
            try { oc = om.Camera; } catch { oc = null; }
            if (oc != null && oc.enabled && oc.gameObject != null && oc.gameObject.activeInHierarchy) return oc;

            try
            {
                if (_fbOpticCam != null && _fbOpticCam.enabled && _fbOpticCam.gameObject != null && _fbOpticCam.gameObject.activeInHierarchy)
                    return _fbOpticCam;
            }
            catch { _fbOpticCam = null; }

            float now = Time.unscaledTime;
            if (now < _fbOpticNextFind) return null;
            _fbOpticNextFind = now + 0.5f;
            try
            {
                var cams = Camera.allCameras;
                if (cams != null)
                {
                    for (int i = 0; i < cams.Length; i++)
                    {
                        var c = cams[i];
                        if (c == null || c.gameObject == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                        string nm = c.gameObject.name;
                        if (string.IsNullOrEmpty(nm)) continue;
                        if (nm.IndexOf("OpticCamera", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _fbOpticCam = c;
                            if (now >= _fbOpticLogAt)
                            {
                                _fbOpticLogAt = now + 3f;
                                Debug.Log("ESP 倍镜相机: 管理器相机为空，按名称兜底命中 " + nm);
                            }
                            return c;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        static bool BuildOpticView(ProjView mainView, float canvasW, float canvasH,
                                   out ProjView opticView, out ScopeRegion mask)
        {
            opticView = default;
            mask = default;

            IOpticCameraManager om = null;
            try
            {
                var cm = CameraManager.Instance;
                if (cm != null) om = cm.OpticCameraManager;
            }
            catch { om = null; }
            if (om == null) return false;

            bool rendering = false;
            bool screenMode = true;
            bool rsMode = false;
            bool matched = false;
            try
            {
                var rs = om.TryCast<OpticCameraManagerRs>();
                if (rs != null)
                {
                    matched = true;
                    rsMode = true;
                    rendering = rs.IsAnyOpticCameraRendering;
                    screenMode = rs._isScreenMode;
                }
                else
                {
                    var old = om.TryCast<OpticCameraManager>();
                    if (old != null)
                    {
                        matched = true;
                        rendering = old.IsAnyOpticCameraRendering;
                        screenMode = false;
                    }
                }
            }
            catch { return false; }
            if (!matched)
            {
                // 兜底：拿不到具体管理器的渲染状态时，用光学相机是否激活判断
                try
                {
                    var c0 = om.Camera;
                    rendering = c0 != null && c0.enabled && c0.gameObject.activeInHierarchy;
                    screenMode = true;
                }
                catch { rendering = false; }
            }
            if (!rendering) return false;

            Camera oc = ResolveOpticCamera(om);
            if (oc == null) return false;

            float vw = 0f, vh = 0f;
            try { vw = oc.pixelWidth; vh = oc.pixelHeight; } catch { }
            if (vw < 2f || vh < 2f)
            {
                try
                {
                    var rt = om.RenderTarget;
                    if (rt != null) { vw = rt.width; vh = rt.height; }
                }
                catch { }
            }
            if (vw < 2f || vh < 2f)
            {
                vw = Screen.width; vh = Screen.height;
            }
            if (vw < 2f || vh < 2f) return false;

            OpticSight sight = null;
            try { sight = om.CurrentOpticSight; } catch { sight = null; }

            Vector2 tl, tr, br, bl;
            bool quadOk = TryProjectLensQuad(sight, mainView, canvasW, canvasH, out tl, out tr, out br, out bl);
            if (!quadOk)
            {
                // 兜底镜片方框：实测塔科夫常见倍镜可见光圈直径约为画布短边的 72%（半径 0.36），
                // 旧值 0.30 会整体缩小约 17%，导致开镜后框/骨骼比人物模型小一圈、外圈目标被切回主相机。
                float R = 0.36f * Mathf.Min(canvasW, canvasH);
                Vector2 c = new Vector2(canvasW * 0.5f, canvasH * 0.5f);
                tl = c + new Vector2(-R, -R); tr = c + new Vector2(R, -R);
                br = c + new Vector2(R, R); bl = c + new Vector2(-R, R);
            }

            Vector2 center = (tl + tr + br + bl) * 0.25f;
            Vector2 rightMid = (tr + br) * 0.5f, leftMid = (tl + bl) * 0.5f;
            Vector2 topMid = (tl + tr) * 0.5f, botMid = (bl + br) * 0.5f;
            mask.active = true;
            mask.center = center;
            mask.uAxis = (rightMid - leftMid) * 0.5f;
            mask.vAxis = (topMid - botMid) * 0.5f;
            mask.cw = canvasW;
            mask.ch = canvasH;
            float lx0 = Mathf.Min(Mathf.Min(tl.x, tr.x), Mathf.Min(br.x, bl.x));
            float lx1 = Mathf.Max(Mathf.Max(tl.x, tr.x), Mathf.Max(br.x, bl.x));
            float ly0 = Mathf.Min(Mathf.Min(tl.y, tr.y), Mathf.Min(br.y, bl.y));
            float ly1 = Mathf.Max(Mathf.Max(tl.y, tr.y), Mathf.Max(br.y, bl.y));
            mask.dispMin = new Vector2(lx0, ly0);
            mask.dispMax = new Vector2(lx1, ly1);
            if (screenMode)
            {
                // 全屏倍镜：油画模式覆盖整个屏幕，遮罩位图按整张画布坐标查询
                mask.dispMin = Vector2.zero;
                mask.dispMax = new Vector2(canvasW, canvasH);
            }
            mask.shape = GsScopeMask.Update(sight, oc, screenMode, canvasW, canvasH, center,
                                            new Vector2(lx0, ly0), new Vector2(lx1, ly1));

            // 遮罩采样成功时，用遮罩包围盒相对 LensRenderer 网格投影的比例/偏移校准映射四边形：
            // 每帧仍从最新网格投影出发（跟随镜片呼吸晃动），再按校准量缩放/平移，修正镜片边缘约 10% 的径向偏移。
            bool shapeRect = false;
            Vector2 dispMin = Vector2.zero, dispMax = Vector2.zero;
            var sb = mask.shape;
            if (!screenMode && sb != null && sb.hasRect)
            {
                shapeRect = true;
                float liveW = Mathf.Max(4f, lx1 - lx0), liveH = Mathf.Max(4f, ly1 - ly0);
                float halfW = liveW * 0.5f * sb.calSx;
                float halfH = liveH * 0.5f * sb.calSy;
                float cx = (lx0 + lx1) * 0.5f + sb.calDx;
                float cy = (ly0 + ly1) * 0.5f + sb.calDy;
                dispMin = new Vector2(cx - halfW, cy - halfH);
                dispMax = new Vector2(cx + halfW, cy + halfH);
                tl = new Vector2(dispMin.x, dispMin.y);
                tr = new Vector2(dispMax.x, dispMin.y);
                br = new Vector2(dispMax.x, dispMax.y);
                bl = new Vector2(dispMin.x, dispMax.y);
                center = new Vector2(cx, cy);
                mask.center = center;
                mask.uAxis = new Vector2(halfW, 0f);
                mask.vAxis = new Vector2(0f, -halfH);
                mask.dispMin = dispMin;
                mask.dispMax = dispMax;
            }

            opticView.cam = oc;
            opticView.srcW = vw;
            opticView.srcH = vh;
            opticView.bl = bl; opticView.br = br; opticView.tr = tr; opticView.tl = tl;
            if (!screenMode)
            {
                opticView.map = 1;
                Vector2[] dst = { bl, br, tr, tl };
                opticView.homOk = SolveHomography(dst, out opticView.hom);
            }
            else
            {
                opticView.map = 0;
                opticView.homOk = false;
            }

            string sig = (rsMode ? "RS" : "OLD") + (screenMode ? "/SCR" : "/LENS")
                         + "/fov=" + SafeFov(oc)
                         + "/px=" + Mathf.RoundToInt(vw) + "x" + Mathf.RoundToInt(vh)
                         + "/quad=" + (quadOk ? "lens" : "fallback")
                         + "/lens=" + _lensDiag
                         + "/mask=" + Mathf.RoundToInt(mask.center.x) + "," + Mathf.RoundToInt(mask.center.y)
                         + " " + Mathf.RoundToInt(mask.uAxis.magnitude * 2f) + "x" + Mathf.RoundToInt(mask.vAxis.magnitude * 2f)
                         + "/shape=" + (mask.shape != null ? (mask.shape.full ? "full" : (shapeRect ? "bmp+rect" : "bmp")) : "ellipse")
                         + (shapeRect ? "/disp=" + Mathf.RoundToInt(dispMin.x) + "," + Mathf.RoundToInt(dispMin.y)
                                        + "-" + Mathf.RoundToInt(dispMax.x) + "," + Mathf.RoundToInt(dispMax.y)
                                        + "/cal=" + sb.calSx.ToString("0.000") + "x" + sb.calSy.ToString("0.000") : "");
            // 日志指纹只保留稳定字段（倍率档/形状/校准比例），不带每帧晃动的像素坐标；
// 否则镜片呼吸晃动会让 sig 每帧都变，单局刷出 2000+ 行日志并拖慢开镜帧率。
            string stableSig = (rsMode ? "RS" : "OLD") + (screenMode ? "/SCR" : "/LENS")
                               + "/fov=" + SafeFov(oc)
                               + "/px=" + Mathf.RoundToInt(vw) + "x" + Mathf.RoundToInt(vh)
                               + "/quad=" + (quadOk ? "lens" : "fallback")
                               + "/shape=" + (mask.shape != null ? (mask.shape.full ? "full" : (shapeRect ? "bmp+rect" : "bmp")) : "ellipse")
                               + (shapeRect ? "/cal=" + sb.calSx.ToString("0.00") + "x" + sb.calSy.ToString("0.00") : "");
            float nowLog = Time.unscaledTime;
            if (!_scopeWasActive)
            {
                _scopeWasActive = true;
                _scopeSig = stableSig;
                _scopeLogAt = nowLog + 0.25f;
                try
                {
                    Debug.Log("[Gamesense] ESP 倍镜视图: " + sig
                              + " Screen=" + Screen.width + "x" + Screen.height
                              + " Canvas=" + Mathf.RoundToInt(canvasW) + "x" + Mathf.RoundToInt(canvasH));
                }
                catch { }
            }
            else if (_scopeSig != stableSig && nowLog >= _scopeLogAt)
            {
                _scopeSig = stableSig;
                _scopeLogAt = nowLog + 0.35f;
                try
                {
                    Debug.Log("[Gamesense] ESP 倍镜视图: " + sig
                              + " Screen=" + Screen.width + "x" + Screen.height
                              + " Canvas=" + Mathf.RoundToInt(canvasW) + "x" + Mathf.RoundToInt(canvasH));
                }
                catch { }
            }
            return true;
        }

        static bool PickView(ProjView mainView, bool hasOptic, ProjView opticView, ScopeRegion mask,
                             Vector3 probe, float canvasW, float canvasH, out ProjView view)
        {
            view = mainView;
            Vector2 p;
            const float margin = 1.04f;
            if (hasOptic)
            {
                if (opticView.TryProject(probe, canvasW, canvasH, out p) && mask.Hit(p, margin))
                {
                    view = opticView;
                    return true;
                }
            }
            if (mainView.TryProject(probe, canvasW, canvasH, out p))
            {
                if (hasOptic && mask.Hit(p, margin)) return false;
                view = mainView;
                return true;
            }
            return false;
        }

        // 线段 a→b 裁剪到椭圆镜片内（返回 false 表示整段在镜片外）
        static bool ClipSegEllipse(Vector2 a, Vector2 b, ScopeRegion mask, out Vector2 ca, out Vector2 cb)
        {
            ca = a; cb = b;
            if (!mask.active) return true;
            float det = mask.uAxis.x * mask.vAxis.y - mask.uAxis.y * mask.vAxis.x;
            if (Mathf.Abs(det) < 1e-4f) return true;
            Vector2 da = a - mask.center, db = b - mask.center;
            Vector2 ua = new Vector2((da.x * mask.vAxis.y - da.y * mask.vAxis.x) / det,
                                     (-da.x * mask.uAxis.y + da.y * mask.uAxis.x) / det);
            Vector2 ub = new Vector2((db.x * mask.vAxis.y - db.y * mask.vAxis.x) / det,
                                     (-db.x * mask.uAxis.y + db.y * mask.uAxis.x) / det);
            Vector2 d = ub - ua;
            float A = Vector2.Dot(d, d);
            float B = 2f * Vector2.Dot(ua, d);
            float C = Vector2.Dot(ua, ua) - 1f;
            if (A < 1e-8f) return C <= 1e-5f;
            float disc = B * B - 4f * A * C;
            if (disc < 0f) return false;
            float sq = Mathf.Sqrt(disc);
            float t0 = (-B - sq) / (2f * A);
            float t1 = (-B + sq) / (2f * A);
            float lo = Mathf.Max(0f, Mathf.Min(t0, t1));
            float hi = Mathf.Min(1f, Mathf.Max(t0, t1));
            if (hi <= lo + 1e-5f) return false;
            Vector2 u0 = ua + d * lo, u1 = ua + d * hi;
            // uv → 画布坐标
            ca = mask.center + mask.uAxis * u0.x + mask.vAxis * u0.y;
            cb = mask.center + mask.uAxis * u1.x + mask.vAxis * u1.y;
            return true;
        }

        // 椭圆镜片遮罩与屏幕矩形是否相交（采样九点 + 镜片中心落入矩形）
        static bool ScopeHitsRect(ScopeRegion mask, float x0, float y0, float x1, float y1, float margin)
        {
            if (!mask.active) return false;
            if (mask.center.x >= x0 && mask.center.x <= x1 && mask.center.y >= y0 && mask.center.y <= y1) return true;
            float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
            Vector2[] pts =
            {
                new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1),
                new Vector2(cx, y0), new Vector2(x1, cy), new Vector2(cx, y1), new Vector2(x0, cy),
                new Vector2(cx, cy),
            };
            for (int i = 0; i < pts.Length; i++)
                if (mask.Hit(pts[i], margin)) return true;
            return false;
        }

        // 把 3D 包围盒 8 角投影到指定视图，返回屏幕 AABB 并判断是否与镜片相交
        static bool ProjectBoxHitsScope(ProjView view, ScopeRegion mask, Vector3 bmin, Vector3 bmax,
                                        float canvasW, float canvasH, float margin, out bool anyFront)
        {
            anyFront = false;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int ci = 0; ci < 8; ci++)
            {
                Vector3 cw = new Vector3((ci & 1) == 0 ? bmin.x : bmax.x,
                                          (ci & 2) == 0 ? bmin.y : bmax.y,
                                          (ci & 4) == 0 ? bmin.z : bmax.z);
                Vector2 pv;
                if (!view.TryProject(cw, canvasW, canvasH, out pv)) continue;
                anyFront = true;
                if (pv.x < x0) x0 = pv.x;
                if (pv.x > x1) x1 = pv.x;
                if (pv.y < y0) y0 = pv.y;
                if (pv.y > y1) y1 = pv.y;
            }
            if (!anyFront) return false;
            return ScopeHitsRect(mask, x0, y0, x1, y1, margin);
        }

        /// <summary>按目标整体包围盒选视图：只要目标有一部分落在镜片内就用 opticView；
        /// 完全在镜片外才用主相机（但如果主相机投影本身被镜片盖住则说明两边都看不到，剔除）。</summary>
        static bool PickViewTarget(ProjView mainView, bool hasOptic, ProjView opticView, ScopeRegion mask,
                                   Vector3 probe, Vector3 feet, Vector3 headCenter,
                                   bool hasBounds, Vector3 bmin, Vector3 bmax,
                                   float canvasW, float canvasH, out ProjView view)
        {
            view = mainView;
            if (!hasOptic)
            {
                return mainView.TryProject(probe, canvasW, canvasH, out _) || mainView.InFront(probe);
            }

            // 1) 倍镜相机：包围盒与镜片椭圆相交 → 用 opticView
            if (opticView.Valid)
            {
                bool hits = false;
                if (hasBounds)
                {
                    bool anyFront;
                    hits = ProjectBoxHitsScope(opticView, mask, bmin, bmax, canvasW, canvasH, 1.10f, out anyFront);
                }
                if (!hits && opticView.InFront(probe))
                {
                    Vector2 p;
                    if (opticView.TryProject(probe, canvasW, canvasH, out p) && mask.Hit(p, 1.10f))
                        hits = true;
                    else if (opticView.TryProject(headCenter, canvasW, canvasH, out p) && mask.Hit(p, 1.16f))
                        hits = true;
                    else if (opticView.TryProject(feet, canvasW, canvasH, out p) && mask.Hit(p, 1.16f))
                        hits = true;
                    // 目标很大（近距离贴镜片边缘）：四点都在镜片外但镜片中心落在目标屏幕框内
                    if (!hits && hasBounds)
                    {
                        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                        int n = 0;
                        Vector3 mid = (bmin + bmax) * 0.5f;
                        Vector2 pm;
                        if (opticView.TryProject(mid, canvasW, canvasH, out pm))
                        { x0 = pm.x; x1 = pm.x; y0 = pm.y; y1 = pm.y; n = 1; }
                        for (int ci = 0; ci < 8; ci++)
                        {
                            Vector3 cw = new Vector3((ci & 1) == 0 ? bmin.x : bmax.x,
                                                      (ci & 2) == 0 ? bmin.y : bmax.y,
                                                      (ci & 4) == 0 ? bmin.z : bmax.z);
                            Vector2 pv;
                            if (!opticView.TryProject(cw, canvasW, canvasH, out pv)) continue;
                            if (pv.x < x0) x0 = pv.x; if (pv.x > x1) x1 = pv.x;
                            if (pv.y < y0) y0 = pv.y; if (pv.y > y1) y1 = pv.y;
                            n++;
                        }
                        if (n > 0 && mask.center.x >= x0 && mask.center.x <= x1 && mask.center.y >= y0 && mask.center.y <= y1)
                            hits = true;
                    }
                }
                if (hits) { view = opticView; return true; }
            }

            // 2) 不在镜片内：看主相机是否能看见；若主相机投影被镜片区域盖住，则目标在镜内但倍镜投影失败，直接剔除
            Vector2 mp;
            bool mainOk = mainView.TryProject(probe, canvasW, canvasH, out mp);
            if (!mainOk)
            {
                if (!mainView.InFront(probe)) return false;
                view = mainView;
                return true;
            }
            if (mask.Hit(mp, 1.06f)) return false;
            if (hasBounds)
            {
                // 主相机整个包围盒都落在镜片里也剔除
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                int n = 0;
                for (int ci = 0; ci < 8; ci++)
                {
                    Vector3 cw = new Vector3((ci & 1) == 0 ? bmin.x : bmax.x,
                                              (ci & 2) == 0 ? bmin.y : bmax.y,
                                              (ci & 4) == 0 ? bmin.z : bmax.z);
                    Vector2 pv;
                    if (!mainView.TryProject(cw, canvasW, canvasH, out pv)) continue;
                    if (pv.x < x0) x0 = pv.x; if (pv.x > x1) x1 = pv.x;
                    if (pv.y < y0) y0 = pv.y; if (pv.y > y1) y1 = pv.y;
                    n++;
                }
                if (n >= 4)
                {
                    Vector2[] corners =
                    {
                        new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1),
                        new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f)
                    };
                    bool allIn = true;
                    for (int i = 0; i < corners.Length; i++)
                        if (!mask.Hit(corners[i], 0.98f)) { allIn = false; break; }
                    if (allIn) return false;
                }
            }
            view = mainView;
            return true;
        }

        class Box
        {
            public RectTransform Root;
            public Image Fill;
            public Image Top, Bottom, Left, Right;
            public Image[] Seg = new Image[12];
            public Image[] Sk = new Image[20];
            public Image[] HR = new Image[12];
            public Image[] Dots = new Image[9];
            public TMP_Text Label, Sub, HpNum, Marks;
            public Image HpBg, HpFill;
            public Image AmmoBg, AmmoFill;
            public Image OutTop, OutBottom, OutLeft, OutRight;

            // 逐关节遮挡缓存：按全局每帧射线预算轮转刷新（避免一秒 10 次整屏爆射线卡顿）
            public bool[] JHid = new bool[SkelJoints];
            public bool HeadHid;
            public IntPtr VisOwner;
            public byte VisCursor;

            public string CurTop = "", CurSub = "", CurMarks = "";
            public string ShownTop = "", ShownSub = "", ShownMarks = "", ShownHpNum = "";
            public int LastLabelFlags = -1, LastSubFlags = -1, LastMarksKey = -1;
            public int LastDistInt = -1, LastHpInt = -1, LastAmmo = -1, LastAmmoMax = -1;
            public int LastArmorPct = -1, LastHelmetPct = -1, LastArmorCls = -1, LastHelmetCls = -1;
            public string LastWeapon = "";
            public EspKind LastKind = EspKind.Me;
            public string LastNick = "";
            public float LastLabelFont = -1f, LastSubFont = -1f, LastHpNumFont = -1f, LastMarksFont = -1f;
            public Color LastTopCol, LastSubCol, LastMarksCol, LastHpNumCol;
            public bool HasTopCol, HasSubCol, HasMarksCol, HasHpNumCol;
            public bool On;
        }

        class CorpseBox
        {
            public RectTransform Root;
            public Image Fill;
            public Image Top, Bottom, Left, Right;
            public TMP_Text Label, Sub;
            public string CurTop = "", CurSub = "";
            public string ShownTop = "", ShownSub = "";
            public float LastLabelFont = -1f, LastSubFont = -1f;
            public Color LastTopCol, LastSubCol;
            public bool HasTopCol, HasSubCol;
            public int LastDist = -1, LastRoleKey = -1, LastVis = -1;
            public bool On;
        }

        class LootBox
        {
            public RectTransform Root;
            public Image Dot;
            public TMP_Text Label;
            public long LastKey;
            public float LastFont = -1f;
        }

        static Canvas _cv;
        static RectTransform _root;
        static readonly List<Box> _pool = new List<Box>(PoolSize);
        static readonly List<CorpseBox> _corpsePool = new List<CorpseBox>(CorpsePoolSize);
        static readonly List<LootBox> _loot = new List<LootBox>(LootPoolSize);
        static readonly StringBuilder _sb = new StringBuilder(256);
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

            _cv = cv;
            _root = (RectTransform)go.transform;

            for (int i = 0; i < PoolSize; i++) _pool.Add(MakeBox(i));
            for (int i = 0; i < CorpsePoolSize; i++) _corpsePool.Add(MakeCorpseBox(i));
            for (int i = 0; i < LootPoolSize; i++) _loot.Add(MakeLootBox(i));

            _built = true;
            HideAll();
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
            rt.gameObject.SetActive(false);
            return img;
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

            var lbl = GsUI.Txt(root, "lbl", "", 11f, Color.white, TextAlignmentOptions.MidlineLeft);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(10f, -3.5f);
            lrt.sizeDelta = new Vector2(220f, 14f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            lbl.gameObject.SetActive(false);
            lb.Label = lbl;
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

            for (int i = 0; i < b.Seg.Length; i++) b.Seg[i] = MakeImage(root, "seg" + i);
            for (int i = 0; i < b.Sk.Length; i++) b.Sk[i] = MakeImage(root, "sk" + i);
            for (int i = 0; i < b.HR.Length; i++) b.HR[i] = MakeImage(root, "hr" + i);
            for (int i = 0; i < b.Dots.Length; i++) b.Dots[i] = MakeImage(root, "skd" + i);

            b.HpBg = MakeImage(root, "hpbg");
            b.HpFill = MakeImage(root, "hpfill");
            b.AmmoBg = MakeImage(root, "ammobg");
            b.AmmoFill = MakeImage(root, "ammofill");

            b.OutTop = MakeImage(root, "otop");
            b.OutBottom = MakeImage(root, "obot");
            b.OutLeft = MakeImage(root, "oleft");
            b.OutRight = MakeImage(root, "oright");

            var lbl = GsUI.Txt(root, "lbl", "", 12f, Color.white, TextAlignmentOptions.Center);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 2f);
            lrt.sizeDelta = new Vector2(360f, 16f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            b.Label = lbl;

            var sub = GsUI.Txt(root, "sub", "", 11f, Color.white, TextAlignmentOptions.Center);
            var srt = sub.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -8f);
            srt.sizeDelta = new Vector2(360f, 15f);
            sub.richText = false;
            sub.enableWordWrapping = false;
            b.Sub = sub;

            var hpnum = GsUI.Txt(root, "hpnum", "", 11f, Color.white, TextAlignmentOptions.Right);
            var hrt = hpnum.rectTransform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0f, 1f);
            hrt.pivot = new Vector2(1f, 1f);
            hrt.anchoredPosition = new Vector2(-11f, 0f);
            hrt.sizeDelta = new Vector2(30f, 16f);
            hpnum.richText = false;
            hpnum.enableWordWrapping = false;
            b.HpNum = hpnum;

            var marks = GsUI.Txt(root, "marks", "", 10.5f, Color.white, TextAlignmentOptions.TopLeft);
            var mrt = marks.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0f, 1f);
            mrt.pivot = new Vector2(0f, 1f);
            mrt.anchoredPosition = new Vector2(8f, -2f);
            mrt.sizeDelta = new Vector2(120f, 28f);
            marks.richText = false;
            marks.enableWordWrapping = false;
            marks.overflowMode = TextOverflowModes.Overflow;
            b.Marks = marks;

            return b;
        }

        static CorpseBox MakeCorpseBox(int idx)
        {
            var c = new CorpseBox();
            var root = GsUI.Rect(_root, "corpse" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(40f, 20f);
            root.gameObject.SetActive(false);
            c.Root = root;

            c.Fill = MakeImage(root, "fill");
            c.Top = MakeImage(root, "top");
            c.Bottom = MakeImage(root, "bottom");
            c.Left = MakeImage(root, "left");
            c.Right = MakeImage(root, "right");

            var lbl = GsUI.Txt(root, "lbl", "", 11f, Color.white, TextAlignmentOptions.Center);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 3f);
            lrt.sizeDelta = new Vector2(220f, 16f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            c.Label = lbl;

            var sub = GsUI.Txt(root, "sub", "", 10f, Color.white, TextAlignmentOptions.Center);
            var srt = sub.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -2f);
            srt.sizeDelta = new Vector2(160f, 14f);
            sub.richText = false;
            sub.enableWordWrapping = false;
            c.Sub = sub;
            return c;
        }

        static Camera Cam()
        {
            float now = Time.unscaledTime;
            if (_cam != null && now < _camNext) return _cam;
            _camNext = now + 0.5f;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }

        static void HideAll()
        {
            GsSkeletonWorld.HideAll();
            for (int i = 0; i < _pool.Count; i++) Hide(_pool[i]);
            for (int i = 0; i < _corpsePool.Count; i++) HideCorpse(_corpsePool[i]);
            for (int i = 0; i < _loot.Count; i++)
                if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                    _loot[i].Root.gameObject.SetActive(false);
        }

        static void Hide(Box b)
        {
            if (b == null) return;
            b.LastLabelFlags = -1; b.LastSubFlags = -1; b.LastMarksKey = -1;
            if (b.On || (b.Root != null && b.Root.gameObject.activeSelf))
            {
                b.On = false;
                if (b.Root != null && b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
            }
        }

        static void HideCorpse(CorpseBox c)
        {
            if (c == null) return;
            if (c.On || (c.Root != null && c.Root.gameObject.activeSelf))
            {
                c.On = false;
                c.LastDist = -1; c.LastRoleKey = -1; c.LastVis = -1;
                if (c.Root != null && c.Root.gameObject.activeSelf) c.Root.gameObject.SetActive(false);
            }
        }

        static Color Pick(string name)
        {
            switch (name)
            {
                case "Red":    return new Color(1f, 0.28f, 0.32f, 1f);
                case "Green":  return new Color(0.32f, 0.95f, 0.48f, 1f);
                case "Purple": return new Color(0.72f, 0.45f, 1f, 1f);
                case "Orange": return new Color(1f, 0.62f, 0.22f, 1f);
                default:       return new Color(0.36f, 0.72f, 1f, 1f);
            }
        }

        static Color ParseHex(string hex, Color def)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex))
                {
                    if (hex[0] != '#') hex = "#" + hex;
                    Color c;
                    if (ColorUtility.TryParseHtmlString(hex, out c)) return c;
                }
            }
            catch { }
            return def;
        }

        static Color KindColor(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear: return new Color(0.96f, 0.48f, 0.24f, 1f);
                case EspKind.PmcUsec: return new Color(0.34f, 0.68f, 1.00f, 1f);
                case EspKind.Scav:    return new Color(0.95f, 0.82f, 0.30f, 1f);
                case EspKind.Gifter:  return new Color(1.00f, 0.55f, 0.85f, 1f);
                case EspKind.Raider:  return new Color(1.00f, 0.58f, 0.20f, 1f);
                case EspKind.Rogue:   return new Color(0.24f, 0.86f, 0.80f, 1f);
                case EspKind.Boss:    return new Color(0.88f, 0.32f, 0.95f, 1f);
                case EspKind.Other:   return new Color(0.78f, 0.80f, 0.84f, 1f);
                default:              return Color.white;
            }
        }

        static string RoleTag(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear: return "BEAR";
                case EspKind.PmcUsec: return "USEC";
                case EspKind.Scav:    return "SCAV";
                case EspKind.Gifter:  return "SANTA";
                case EspKind.Raider:  return "RAIDER";
                case EspKind.Rogue:   return "ROGUE";
                case EspKind.Boss:    return "BOSS";
                case EspKind.Other:   return "AI";
                default:              return "";
            }
        }

        static string T(string zh, string en) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        static bool Pass(EspKind k)
        {
            var r = GsVars.Get("eFaction");
            if (r == null || r.Opts == null || r.Opts.Count == 0) return true;
            if (r.Checked == null || r.Checked.Count == 0) return true;
            if (r.Checked.Count > 0 && r.Checked[0]) return true;
            bool hit = false;
            for (int i = 1; i < r.Opts.Count && i < r.Checked.Count; i++)
            {
                if (!r.Checked[i]) continue;
                string o = r.Opts[i];
                if (string.Equals(o, "PMC", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.PmcBear || k == EspKind.PmcUsec)) hit = true;
                else if (string.Equals(o, "Scav", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.Scav || k == EspKind.Gifter)) hit = true;
                else if (string.Equals(o, "Boss", StringComparison.OrdinalIgnoreCase) && k == EspKind.Boss) hit = true;
                else if (string.Equals(o, "Raider", StringComparison.OrdinalIgnoreCase) && k == EspKind.Raider) hit = true;
                else if (string.Equals(o, "Rogue", StringComparison.OrdinalIgnoreCase) && k == EspKind.Rogue) hit = true;
            }
            return hit;
        }

        // ==================== 主绘制 ====================
        public static void Draw()
        {
            if (!_built) return;

            bool show = GsVars.B("pEsp", true) && GsWorld.InRaid;
            if (!show) { HideAll(); return; }

            var cam = Cam();
            if (cam == null) { HideAll(); return; }

            float s = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            float canvasW = _root.rect.width;
            float canvasH = _root.rect.height;
            float camW = cam.pixelWidth;
            float camH = cam.pixelHeight;
            if (camW < 1f || camH < 1f || canvasW < 1f || canvasH < 1f) { HideAll(); return; }

            if (!_logged)
            {
                _logged = true;
                Debug.Log("[Gamesense] ESP v3 环境 Screen=" + Screen.width + "x" + Screen.height
                          + " Cam=" + camW + "x" + camH
                          + " Canvas=" + Mathf.RoundToInt(canvasW) + "x" + Mathf.RoundToInt(canvasH)
                          + " UiScale=" + s.ToString("0.00"));
            }

            // 主相机视图：WorldToScreenPoint 的像素坐标与 cam.pixelWidth/Height 同一坐标系
            // （动态分辨率/画质缩放时相机像素可能不同于屏幕逻辑分辨率，不能混用 Screen 宽高）。
            ProjView mainView = default;
            mainView.cam = cam;
            mainView.srcW = camW;
            mainView.srcH = camH;
            mainView.map = 0;

            ProjView opticView = default;
            ScopeRegion scopeMask = default;
            bool hasOptic = BuildOpticView(mainView, canvasW, canvasH, out opticView, out scopeMask);
            if (!hasOptic)
            {
                GsScopeMask.OnIdle();   // 动作打断开镜/收镜：立即清空当前镜片遮罩，不在未开镜时残留计算
                if (_scopeWasActive)
                {
                    _scopeWasActive = false;
                    _scopeSig = "";
                    _scopeDiagCount = 0;
                    _scopeDiagAt = 0f;
                    try { Debug.Log("[Gamesense] ESP 倍镜视图: 关闭"); } catch { }
                }
            }

            Vector3 camPos = cam.transform.position;   // 仅用于距离显示，遮挡射线用所选视图相机位置

            // ---- 读取当前 ESP 配置（与预览共用同一套 key） ----
            string style = GsVars.Opt("eBoxStyle", "2D Box");
            int boxStyle = 1;
            if (string.Equals(style, "Off", StringComparison.OrdinalIgnoreCase)) boxStyle = 0;
            else if (style.IndexOf("3D", StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 2;
            else if (style.IndexOf("Corner", StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 3;
            bool boxOn = GsVars.B("eBox", true) && boxStyle != 0;
            bool fillOn = GsVars.B("eFill", false);
            float fillA = Mathf.Clamp01(GsVars.F("eFillOpacity", 18f) / 100f * 0.85f);
            float thick = Mathf.Max(1.1f, GsVars.F("eThick", 1f));
            bool nameOn = GsVars.B("pName", true);
            bool roleOn = GsVars.B("pRoleTag", true);
            bool distOn = GsVars.B("pDist", true);
            bool hpOn = GsVars.B("pHealth", true);
            bool hpNumOn = GsVars.B("pHealthNum", true);
            bool skelOn = GsVars.B("pSkeleton", true);
            bool headOn = GsVars.B("eHead", true);
            bool outlineOn = GsVars.B("pOutline", false);
            bool factionCol = GsVars.B("eFactionCol", false);
            bool visibleOnly = GsVars.B("eVisibleOnly", false);

            bool armorOn = GsVars.B("eArmor", true);
            bool helmetOn = GsVars.B("eHelmet", true);
            bool weaponOn = GsVars.B("eWeapon", true);
            bool ammoBarOn = GsVars.B("eAmmoBar", true);
            bool chamsOn = GsVars.B("eChams", true);

            bool lootOn = GsVars.B("lEsp", true);
            bool corpseOn = GsVars.B("eCorpse", false);
            float distMax = GsVars.F("pRender", 200f);
            float font = Mathf.Clamp(GsVars.F("eFontSize", 12f), 8f, 20f);

            Color baseCol = ParseHex(GsVars.Col("pColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            Color occlCol = ParseHex(GsVars.Col("pOcclColor", "#A78BFA"), new Color(0.65f, 0.55f, 0.98f, 1f));
            // 骨骼独立配色：可见/不可见分开调；关闭“可见色自定义”时可见部分回退到不可见色。
            // UI 骨骼、头圈与世界空间内部骨骼共用这一套颜色与粗细。
            float skelThick = Mathf.Clamp(GsVars.F("skelThick", 1.6f), 1f, 5f);
            bool skelVisCustom = GsVars.B("skelVisCustom", true);
            Color skelVisCol = ParseHex(GsVars.Col("skelVisColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            Color skelHidCol = ParseHex(GsVars.Col("skelHidColor", "#B14DFF"), new Color(0.69f, 0.30f, 1f, 1f));
            if (!skelVisCustom) skelVisCol = skelHidCol;

            // 世界空间内部骨骼：只有在 Chams 透明壳体真正生效时启用（Chams 3020 先画身体，骨骼 3030 后画在其上）。
            // 关闭 Chams、仅开隐藏通道或 Shader 还没加载好时自动回退 UI 骨骼，保证原有观感不丢。
            // 开倍镜时同样走世界空间骨骼：光学相机与主相机共享同一套场景，骨骼网格由游戏真实相机
            // 像 Chams 壳体一样渲染在模型内部（不再叠 UI 线段），因此开镜/切倍率都天然贴合。
            GsSkeletonWorld.Prepare();
            bool embedSkel = skelOn && chamsOn && GsChams.AliveTransparentShell && GsSkeletonWorld.Ready;
            if (embedSkel)
            {
                GsSkeletonWorld.SetStyle(skelVisCol, skelHidCol,
                    Mathf.Clamp(skelThick * s, 1f, 10f), !visibleOnly);
                GsSkeletonWorld.BeginFrame();
            }
            else
            {
                GsSkeletonWorld.HideAll();
            }

            // ==================== 活人 ====================
            int used = 0;
            var list = GsWorld.Entities;
            for (int i = 0; i < list.Count && used < _pool.Count; i++)
            {
                var e = list[i];
                if (e.Kind == EspKind.Me || !e.Alive) continue;
                if (!Pass(e.Kind)) continue;
                if (visibleOnly && !e.Visible) continue;

                Vector3 feet = e.Feet;
                Vector3 headCenter = e.HeadCenter;
                Vector3 rootRight = Vector3.right;
                Vector3 forward = Vector3.forward;
                var br = e.Bones;
                if (br != null)
                {
                    Vector3 v;
                    if (GsWorld.TryRoot(br.Root, out v)) feet = v;
                    if (GsWorld.TryHeadCenter(br, out v)) headCenter = v;
                    GsWorld.TryBoneAxes(br.Root, out rootRight, out forward);
                }
                float dist = Vector3.Distance(camPos, feet);
                if (dist <= 0.05f || dist > distMax) continue;

                BuildJoints(e, feet, headCenter, rootRight);
                Vector3 headTop = _jw[0];

                // 目标可能在镜片遮罩内（倍镜光学相机）或在镜外周边（主相机）：
                // 按整个身体包围盒与镜片椭圆求交来选视图，贴镜片边缘的目标不会再整只丢失/跳回主相机。
                Vector3 bmin = default(Vector3), bmax = default(Vector3);
                bool hasModelBounds = br != null && GsWorld.TryGetBodyBounds(br, out bmin, out bmax);
                ProjView view;
                Vector3 probe = Vector3.Lerp(feet, headCenter, 0.5f);
                if (!PickViewTarget(mainView, hasOptic, opticView, scopeMask, probe, feet, headCenter,
                                    hasModelBounds, bmin, bmax, canvasW, canvasH, out view))
                    continue;
                Vector3 viewPos = view.Position;

                // 先投影 20 关节（骨骼/头圈/旧方框兜底都用这套结果）
                float minX = 99999f, minY = 99999f, maxX = -99999f, maxY = -99999f;
                int pc = 0;
                for (int j = 0; j < SkelJoints; j++)
                {
                    Vector2 pv = Vector2.zero;
                    bool ok = _jok[j] && view.TryProject(_jw[j], canvasW, canvasH, out pv);
                    _jps[j] = ok;
                    if (ok)
                    {
                        _jp[j] = pv;
                        if (pv.x < minX) minX = pv.x;
                        if (pv.x > maxX) maxX = pv.x;
                        if (pv.y < minY) minY = pv.y;
                        if (pv.y > maxY) maxY = pv.y;
                        pc++;
                    }
                }
                if (pc < 4) continue;
                // 关节包围盒（后面用来约束蒙皮渲染器保守包围盒，避免方框被撑得比模型宽一截）
                float jx0 = minX, jy0 = minY, jx1 = maxX, jy1 = maxY;
                // 用躯干中点判断前后即可：贴镜片边缘时头顶/脚可能压到近裁剪面，不能因此把整只目标丢掉
                if (!view.InFront(probe)) continue;

                // 方框优先用身体模型渲染器的真实世界包围盒投影 8 个角点；
                // 模型包围盒拿不到（或角点投影异常）时才回退 20 关节包围盒。
                bool modelBox = false;
                if (hasModelBounds)
                {
                    float bx0 = 99999f, by0 = 99999f, bx1 = -99999f, by1 = -99999f;
                    int bc = 0;
                    for (int ci = 0; ci < 8; ci++)
                    {
                        Vector3 cw = new Vector3((ci & 1) == 0 ? bmin.x : bmax.x,
                                                  (ci & 2) == 0 ? bmin.y : bmax.y,
                                                  (ci & 4) == 0 ? bmin.z : bmax.z);
                        Vector2 pv;
                        if (!view.TryProject(cw, canvasW, canvasH, out pv)) continue;
                        if (pv.x < bx0) bx0 = pv.x;
                        if (pv.x > bx1) bx1 = pv.x;
                        if (pv.y < by0) by0 = pv.y;
                        if (pv.y > by1) by1 = pv.y;
                        bc++;
                    }
                    if (bc >= 4 && bx1 - bx0 > 0.5f && by1 - by0 > 0.5f)
                    {
                        minX = bx0; maxX = bx1; minY = by0; maxY = by1;
                        modelBox = true;
                    }
                }
                // SkinnedMeshRenderer.bounds 有时比当前姿势的实际身体宽很多（手臂/旧 AABB）；
                // 用已经绑定到可见蒙皮骨架的关节包围盒做上限约束，方框才能贴住当前模型。
                float jw = jx1 - jx0, jh = jy1 - jy0;
                if (modelBox && jw > 2f && jh > 2f)
                {
                    float maxW = jw * 1.36f + 4f;
                    float mw = maxX - minX;
                    if (mw > maxW)
                    {
                        float cx = (jx0 + jx1) * 0.5f;
                        float hw = maxW * 0.5f;
                        minX = cx - hw; maxX = cx + hw;
                    }
                    float topLim = jy0 - jh * 0.06f - 2f;
                    float botLim = jy1 + jh * 0.08f + 2f;
                    if (minY < topLim) minY = topLim;
                    if (maxY > botLim) maxY = botLim;
                    if (maxY - minY < jh * 0.9f)
                    {
                        float cy = (jy0 + jy1) * 0.5f;
                        minY = cy - jh * 0.52f;
                        maxY = cy + jh * 0.56f;
                    }
                }

                // 不做屏幕边缘夹取：完全在屏幕外就剔除，部分出屏就让框跟着人物一起移出去。
                // 模型框只需极小留白（贴住身体轮廓），关节兜底框保留原比例留白。
                float rawW = maxX - minX, rawH = maxY - minY;
                float padX = modelBox ? Mathf.Clamp(rawW * 0.02f + 1f, 1.5f, 6f)
                                      : Mathf.Clamp(rawW * 0.05f + 1.5f, 2.5f, 10f);
                float padTop = modelBox ? Mathf.Clamp(rawH * 0.012f + 1f, 1f, 5f)
                                        : Mathf.Clamp(rawH * 0.025f + 1.5f, 2f, 8f);
                float padBottom = modelBox ? Mathf.Clamp(rawH * 0.02f + 1f, 1.5f, 6f)
                                           : Mathf.Clamp(rawH * 0.035f + 2f, 2.5f, 10f);
                float left = minX - padX;
                float top = minY - padTop;
                float right = maxX + padX;
                float bottom = maxY + padBottom;
                if (right - left < 12f) right = left + 12f;
                if (bottom - top < 24f) bottom = top + 24f;
                if (right < -2f || left > canvasW + 2f || bottom < -2f || top > canvasH + 2f) continue;
                float boxW = right - left;
                float boxH = bottom - top;
                if (boxH < 6f) continue;

                if (hasOptic && scopeMask.active && view.map == 1 && Time.unscaledTime >= _scopeDiagAt && _scopeDiagCount < 10)
                {
                    _scopeDiagAt = Time.unscaledTime + 0.35f;
                    _scopeDiagCount++;
                    Vector2 mp, op2;
                    bool mok = mainView.TryProject(probe, canvasW, canvasH, out mp);
                    bool ook = opticView.TryProject(probe, canvasW, canvasH, out op2);
                    Debug.Log("ESP 倍镜目标: " + e.Kind + " dist=" + dist.ToString("F1")
                        + " modelBox=" + modelBox + " hasModel=" + hasModelBounds
                        + " joints=" + pc + " box=" + boxW.ToString("F0") + "x" + boxH.ToString("F0")
                        + " at=" + ((left + right) * 0.5f).ToString("F0") + "," + ((top + bottom) * 0.5f).ToString("F0")
                        + " main=" + (mok ? mp.x.ToString("F0") + "," + mp.y.ToString("F0") : "no")
                        + " optic=" + (ook ? op2.x.ToString("F0") + "," + op2.y.ToString("F0") : "no")
                        + " lens=" + scopeMask.center.x.ToString("F0") + "," + scopeMask.center.y.ToString("F0")
                        + " r=" + scopeMask.uAxis.magnitude.ToString("F0")
                        + " worldSize=" + (hasModelBounds ? (bmax - bmin).x.ToString("F2") + "," + (bmax - bmin).y.ToString("F2") + "," + (bmax - bmin).z.ToString("F2") : "-")
                        + " fov=" + view.cam.fieldOfView.ToString("F1"));
                }

                // 颜色语义与预览一致：方框/文字永远用主色；仅骨骼/头圈按关节遮挡分可见/不可见色。
                // 骨骼颜色为独立配置，不再跟随人物 Chams 颜色。
                Color boxCol = factionCol ? KindColor(e.Kind) : baseCol;
                Color hidCol = skelHidCol;
                Color visCol = skelVisCol;

                int boxIdx = used;
                var b = _pool[used++];
                b.On = true;
                if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
                b.Root.anchoredPosition = new Vector2(left, -top);
                b.Root.sizeDelta = new Vector2(boxW, boxH);
                Vector2 origin = new Vector2(left, top);

                // 换人时清空旧遮挡缓存；真正刷新交给本帧射线预算，避免全部人物同一帧一起打 Linecast
                IntPtr owner = IntPtr.Zero;
                try { if (e.Raw != null) owner = e.Raw.Pointer; } catch { }
                if (owner == IntPtr.Zero || b.VisOwner != owner)
                {
                    b.VisOwner = owner;
                    b.VisCursor = 0;
                    b.HeadHid = false;
                    for (int j = 0; j < SkelJoints; j++) b.JHid[j] = false;
                }

                int nVis = Mathf.Max(1, _visLastCount);
                int perBox = Mathf.Max(1, JointVisBudget / nVis);
                int window = Mathf.Max(1, JointVisBudget / perBox);
                int rel = (boxIdx - (_visStart % nVis) + nVis) % nVis;
                if (rel < window && rel < nVis)
                {
                    for (int st = 0; st < perBox; st++)
                    {
                        int c = b.VisCursor;
                        if (c < SkelJoints)
                            b.JHid[c] = _jok[c] && !GsWorld.IsPointVisible(viewPos, _jw[c]);
                        else
                        {
                            Vector3 hwc = Vector3.Lerp(_jw[1], _jw[0], 0.55f);
                            b.HeadHid = !GsWorld.IsPointVisible(viewPos, hwc);
                        }
                        b.VisCursor = (byte)((c + 1) % (SkelJoints + 1));
                    }
                }

                if (boxOn)
                    DrawBox(b, boxStyle, boxW, boxH, thick, boxCol, view, canvasW, canvasH,
                            origin, feet, headTop, rootRight, forward);
                else
                    HideEdgeSet(b);

                DrawFill(b, boxOn && fillOn, fillA, boxCol);
                DrawText(b, e, nameOn, roleOn, distOn, weaponOn, hpNumOn, hpOn, dist, font, boxCol, boxW, boxH);
                DrawHp(b, e, hpOn, boxH);
                DrawAmmo(b, e, ammoBarOn, boxW, boxH, boxCol);
                // 世界空间内部骨骼：嵌在 Chams 透明身体下方；提交失败/无模型骨骼时回退 UI 骨骼。
                // 头部圆环也改为同一世界网格绘制：之前头圈是 2D UI 投影，开镜/贴镜片边缘时会因镜片映射
                // 与真实光学相机有细微差别而相对世界骨骼/模型偏移；放进世界网格后与模型逐像素同源。
                bool worldSkel = false;
                bool worldRing = false;
                if (embedSkel && owner != IntPtr.Zero && e.Bones != null)
                {
                    Vector3 ringCenter = default(Vector3);
                    float ringRadius = 0f;
                    if (headOn && (_jok[1] || br != null))
                    {
                        bool hbOk = false;
                        Bounds hb = default(Bounds);
                        if (br != null) { try { hbOk = GsWorld.TryGetHeadBounds(br, out hb); } catch { hbOk = false; } }
                        if (hbOk)
                        {
                            // 头圈直接取当前头部蒙皮渲染器包围盒的中心/横向尺寸，跟着模型走，
                            // 不再用固定 0.16m 头顶偏移估半径（那样在 8 倍镜里会明显偏小/偏上）。
                            ringCenter = hb.center;
                            Vector3 he = hb.extents;
                            float hr = Mathf.Max(he.x, he.z);
                            if (hr < 0.045f) hr = he.y * 0.55f;
                            ringRadius = Mathf.Clamp(hr * 0.92f, 0.075f, 0.135f);
                            worldRing = ringRadius > 0.04f;
                        }
                        else if (_jok[1])
                        {
                            Vector3 headTopW = _jok[0] ? _jw[0] : _jw[1] + Vector3.up * 0.16f;
                            ringCenter = Vector3.Lerp(_jw[1], headTopW, 0.55f);
                            ringRadius = Mathf.Clamp(Vector3.Distance(ringCenter, headTopW) * 1.15f, 0.075f, 0.135f);
                            worldRing = ringRadius > 0.04f;
                        }
                    }
                    Vector3 ringRight = Vector3.right, ringUp = Vector3.up;
                    try
                    {
                        if (view.cam != null)
                        {
                            ringRight = view.cam.transform.right;
                            ringUp = view.cam.transform.up;
                        }
                    }
                    catch { }
                    int skLayer = br != null ? br.RenderLayer : 0;
                    worldSkel = GsSkeletonWorld.Submit(owner, skLayer, _jw, _jok,
                                                       SkelSegA, SkelSegB, SkelSegA.Length,
                                                       worldRing, ringCenter, ringRadius, ringRight, ringUp);
                }

                bool clipScope = hasOptic && view.map == 1 && scopeMask.active;
                DrawBones(b, e, view, canvasW, canvasH, origin,
                          skelOn && !worldSkel, headOn && !(worldSkel && worldRing), thick, skelThick, visCol, hidCol, visibleOnly,
                          clipScope, scopeMask);
                DrawOuter(b, boxOn && outlineOn, boxW, boxH, 1.15f,
                          new Color(boxCol.r, boxCol.g, boxCol.b, 0.40f));
                DrawGear(b, e, armorOn, helmetOn, left, boxW, top, canvasW, font, boxCol);
            }
            for (int i = used; i < _pool.Count; i++) Hide(_pool[i]);
            if (embedSkel) GsSkeletonWorld.EndFrame();
            if (used > 0)
            {
                int nVisNow = used;
                int perBoxNow = Mathf.Max(1, JointVisBudget / nVisNow);
                int windowNow = Mathf.Max(1, JointVisBudget / perBoxNow);
                _visStart = (_visStart + windowNow) % nVisNow;
                _visLastCount = nVisNow;
            }
            else
            {
                _visStart = 0;
                _visLastCount = 0;
            }

            // ==================== 尸体 2D ====================
            int cused = 0;
            if (corpseOn)
            {
                Color corpseVis = ParseHex(GsVars.Col("eCorpseColor", "#FF7A45"), new Color(1f, 0.48f, 0.27f, 1f));
                var cm = GsWorld.CorpseMarks;
                for (int i = 0; i < cm.Count && cused < _corpsePool.Count; i++)
                {
                    var m = cm[i];
                    if (m.Dist <= 0.05f || m.Dist > distMax) continue;
                    if (visibleOnly && !m.Visible) continue;
                    if (!Pass(m.Kind)) continue;
                    ProjView cview;
                    Vector3 cprobe = m.HasBounds ? (m.BMin + m.BMax) * 0.5f : m.Pos + Vector3.up * 0.25f;
                    if (!PickView(mainView, hasOptic, opticView, scopeMask, cprobe, canvasW, canvasH, out cview))
                        continue;
                    DrawCorpseBox(_corpsePool[cused], cview, m, canvasW, canvasH,
                                  m.Visible ? corpseVis : occlCol, fillOn, fillA, distOn, font, thick);
                    cused++;
                }
            }
            for (int i = cused; i < _corpsePool.Count; i++) HideCorpse(_corpsePool[i]);

            // ==================== 战利品 ====================
            if (lootOn)
            {
                float labelDist = Mathf.Clamp(GsVars.F("lLootLabelDist", 30f), 5f, 120f);
                bool lNames = GsVars.B("lLootNames", true);
                bool lPrice = GsVars.B("lLootPrice", false);
                bool lTierCol = GsVars.B("lLootTierColor", true);
                float lRange = Mathf.Clamp(GsVars.F("lLootDist", 60f), 5f, 200f);
                bool lOnlyVis = GsVars.B("lLootVisibleOnly", false);
                DrawLoot(mainView, hasOptic, opticView, scopeMask, canvasW, canvasH,
                         lNames, lPrice, lTierCol, labelDist, lRange, font, lOnlyVis);
            }
            else
            {
                for (int i = 0; i < _loot.Count; i++)
                    if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                        _loot[i].Root.gameObject.SetActive(false);
            }
        }

        // ==================== 基础几何 ====================
        // 20 关节精简内部骨架（0 头顶、1 头中心、2 颈、3 胸、4 胃、5 骨盆、6-8 左臂、9-11 右臂、
        // 12-14 左腿、15-17 右腿、18-19 左右肩）。
        // 不再合成脚底/手部末端：小腿终点取脚踝/脚骨，手腕取 RPalm/LPalm；模型骨骼缺失的部分用快照兜底。
        static void BuildJoints(EspEntity e, Vector3 feet, Vector3 headCenter, Vector3 rootRight)
        {
            for (int i = 0; i < SkelJoints; i++) { _jok[i] = false; _jw[i] = Vector3.zero; }

            var br = e.Bones;
            Vector3 wp;

            // 头部中心：优先实际蒙皮骨架 J[1]，其次 Bifacial.Original，再退回快照
            Vector3 hc = headCenter;
            if (br != null)
            {
                if (br.J != null && GsWorld.TryBone(br.J[1], out wp)) hc = wp;
                else if (GsWorld.TryBone(br.Head, out wp)) hc = wp;
            }
            _jok[1] = true; _jw[1] = hc;

            // 头顶：模型头部包围盒只用于轻微校正，且把偏移钳在真实头高范围，
            // 避免某些 LOD 的 SkinnedMeshRenderer.bounds 偏大把头顶/头圈拉得离谱。
            Vector3 top = hc + Vector3.up * 0.16f;
            if (br != null && GsWorld.TryGetHeadBounds(br, out Bounds hb))
            {
                float dy = hb.max.y - hc.y;
                if (dy > 0.12f && dy < 0.26f)
                    top = new Vector3(hc.x, hb.max.y, hc.z);
            }
            _jok[0] = true; _jw[0] = top;

            if (br != null)
            {
                // 全部关节来自 GsWorld 绑定的实际蒙皮骨架（Bifacial 用 .Original），
                // 不再读 PlayerBones 的 imitation 坐标，骨骼才会和模型当前姿势完全重合。
                if (br.J != null)
                {
                    for (int i = 2; i < SkelJoints && i < br.J.Length; i++)
                    {
                        if (br.J[i] != null && GsWorld.TryBone(br.J[i], out wp))
                        { _jok[i] = true; _jw[i] = wp; }
                    }
                }
                // 兼容兜底：J 未填到的位置再用旧字段（已统一走 Original）
                if (!_jok[2] && GsWorld.TryBone(br.Neck, out wp)) { _jok[2] = true; _jw[2] = wp; }
                if (!_jok[3] && GsWorld.TryBone(br.Spine3, out wp)) { _jok[3] = true; _jw[3] = wp; }
                if (!_jok[4] && GsWorld.TryBone(br.Spine1, out wp)) { _jok[4] = true; _jw[4] = wp; }
                if (!_jok[5])
                {
                    if (GsWorld.TryBone(br.Pelvis, out wp) || GsWorld.TryBone(br.RootJoint, out wp))
                    { _jok[5] = true; _jw[5] = wp; }
                }
                if (!_jok[6] && GsWorld.TryBone(br.LUpperArm, out wp)) { _jok[6] = true; _jw[6] = wp; }
                if (!_jok[7] && GsWorld.TryBone(br.LForearm, out wp)) { _jok[7] = true; _jw[7] = wp; }
                if (!_jok[8] && GsWorld.TryBone(br.LPalm, out wp)) { _jok[8] = true; _jw[8] = wp; }
                if (!_jok[9] && GsWorld.TryBone(br.RUpperArm, out wp)) { _jok[9] = true; _jw[9] = wp; }
                if (!_jok[10] && GsWorld.TryBone(br.RForearm, out wp)) { _jok[10] = true; _jw[10] = wp; }
                if (!_jok[11] && GsWorld.TryBone(br.RPalm, out wp)) { _jok[11] = true; _jw[11] = wp; }
                if (!_jok[18] && GsWorld.TryBone(br.LShoulder, out wp)) { _jok[18] = true; _jw[18] = wp; }
                if (!_jok[19] && GsWorld.TryBone(br.RShoulder, out wp)) { _jok[19] = true; _jw[19] = wp; }
                if (!_jok[12] && GsWorld.TryBone(br.LThigh1, out wp)) { _jok[12] = true; _jw[12] = wp; }
                if (!_jok[13] && GsWorld.TryBone(br.LThigh2, out wp)) { _jok[13] = true; _jw[13] = wp; }
                if (!_jok[15] && GsWorld.TryBone(br.RThigh1, out wp)) { _jok[15] = true; _jw[15] = wp; }
                if (!_jok[16] && GsWorld.TryBone(br.RThigh2, out wp)) { _jok[16] = true; _jw[16] = wp; }
                if (!_jok[14] && GsWorld.TryBone(br.LAnkle, out wp)) { _jok[14] = true; _jw[14] = wp; }
                if (!_jok[17] && GsWorld.TryBone(br.RAnkle, out wp)) { _jok[17] = true; _jw[17] = wp; }
            }

            // 骨骼引用缺失时的快照兜底
            if (!_jok[2] && e.Neck.sqrMagnitude > 0.01f) { _jok[2] = true; _jw[2] = e.Neck; }
            if (!_jok[4] && e.Spine.sqrMagnitude > 0.01f) { _jok[4] = true; _jw[4] = e.Spine; }
            if (!_jok[5] && e.Pelvis.sqrMagnitude > 0.01f) { _jok[5] = true; _jw[5] = e.Pelvis; }
            if (!_jok[8] && e.LPalm.sqrMagnitude > 0.01f) { _jok[8] = true; _jw[8] = e.LPalm; }
            if (!_jok[11] && e.RPalm.sqrMagnitude > 0.01f) { _jok[11] = true; _jw[11] = e.RPalm; }

            // 肩膀兜底：胸存在时按“胸→上臂”或胸侧固定偏移补齐，保证模型骨骼不完整时肩线仍连续
            if (_jok[3])
            {
                if (!_jok[18])
                {
                    _jok[18] = true;
                    _jw[18] = _jok[6] ? Vector3.Lerp(_jw[3], _jw[6], 0.55f)
                                      : _jw[3] - rootRight * 0.17f + Vector3.up * 0.02f;
                }
                if (!_jok[19])
                {
                    _jok[19] = true;
                    _jw[19] = _jok[9] ? Vector3.Lerp(_jw[3], _jw[9], 0.55f)
                                      : _jw[3] + rootRight * 0.17f + Vector3.up * 0.02f;
                }
            }

            // 脚踝兜底：从膝盖往靴底走 86% 处作为脚踝（靴底本身比角色根位置低 3cm）
            Vector3 footBase = feet + Vector3.down * 0.03f;
            if (!_jok[14])
            {
                Vector3 footL = footBase - rootRight * 0.10f;
                Vector3 kneeL = _jok[13] ? _jw[13] : footL + Vector3.up * 0.42f;
                _jok[14] = true;
                _jw[14] = Vector3.Lerp(kneeL, footL, 0.86f);
            }
            if (!_jok[17])
            {
                Vector3 footR = footBase + rootRight * 0.10f;
                Vector3 kneeR = _jok[16] ? _jw[16] : footR + Vector3.up * 0.42f;
                _jok[17] = true;
                _jw[17] = Vector3.Lerp(kneeR, footR, 0.86f);
            }
        }

        static bool W2S(Camera cam, Vector3 wp, float camW, float camH, float canvasW, float canvasH, out Vector2 v)
        {
            v = Vector2.zero;
            Vector3 s;
            try { s = cam.WorldToScreenPoint(wp); } catch { return false; }
            if (s.z <= 0.05f) return false;
            v = new Vector2(s.x / camW * canvasW, (1f - s.y / camH) * canvasH);
            return true;
        }

        static void Seg(Image img, Vector2 a, Vector2 b, float t, Color c)
        {
            if (img == null) return;
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f)
            {
                if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
                return;
            }
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            img.color = c;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(a.x, -a.y);
            rt.sizeDelta = new Vector2(len, t);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg);
        }

        static void HideSeg(Image img)
        {
            if (img != null && img.gameObject.activeSelf) img.gameObject.SetActive(false);
        }

        static void SetImg(Image img, bool on)
        {
            if (img != null && img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
        }

        static void HideEdgeSet(Box b)
        {
            SetImg(b.Top, false); SetImg(b.Bottom, false);
            SetImg(b.Left, false); SetImg(b.Right, false);
            for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
        }

        static void DrawBox(Box b, int style, float w, float h, float t, Color c,
                            ProjView view, float canvasW, float canvasH,
                            Vector2 origin, Vector3 feet, Vector3 headTop, Vector3 right, Vector3 forward)
        {
            if (style == 1)
            {
                for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
                Draw2DEdges(b, w, h, t, c);
                return;
            }
            if (style == 3)
            {
                SetImg(b.Top, false); SetImg(b.Bottom, false);
                SetImg(b.Left, false); SetImg(b.Right, false);
                DrawCorner(b, w, h, t, c);
                return;
            }
            if (style == 2)
            {
                SetImg(b.Top, false); SetImg(b.Bottom, false);
                SetImg(b.Left, false); SetImg(b.Right, false);
                if (Draw3DBox(b, view, canvasW, canvasH, origin, feet, headTop, right, forward, t, c))
                    return;
                for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
                Draw2DEdges(b, w, h, t, c);
                return;
            }
            HideEdgeSet(b);
        }

        static void Draw2DEdges(Box b, float w, float h, float t, Color c)
        {
            SetImg(b.Top, true); SetImg(b.Bottom, true);
            SetImg(b.Left, true); SetImg(b.Right, true);

            b.Top.color = c;
            b.Top.rectTransform.anchoredPosition = Vector2.zero;
            b.Top.rectTransform.sizeDelta = new Vector2(w, t);

            b.Bottom.color = c;
            b.Bottom.rectTransform.anchoredPosition = new Vector2(0f, -(h - t));
            b.Bottom.rectTransform.sizeDelta = new Vector2(w, t);

            b.Left.color = c;
            b.Left.rectTransform.anchoredPosition = Vector2.zero;
            b.Left.rectTransform.sizeDelta = new Vector2(t, h);

            b.Right.color = c;
            b.Right.rectTransform.anchoredPosition = new Vector2(w - t, 0f);
            b.Right.rectTransform.sizeDelta = new Vector2(t, h);
        }

        static void DrawCorner(Box b, float w, float h, float t, Color c)
        {
            float cx = Mathf.Min(20f, w * 0.30f);
            float cy = Mathf.Min(24f, h * 0.22f);
            float x0 = 0f, x1 = w, y0 = 0f, y1 = h;

            int i = 0;
            Seg(b.Seg[i++], new Vector2(x0, y0), new Vector2(x0 + cx, y0), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y0), new Vector2(x0, y0 + cy), t, c);
            Seg(b.Seg[i++], new Vector2(x1 - cx, y0), new Vector2(x1, y0), t, c);
            Seg(b.Seg[i++], new Vector2(x1, y0), new Vector2(x1, y0 + cy), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y1), new Vector2(x0 + cx, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y1 - cy), new Vector2(x0, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x1 - cx, y1), new Vector2(x1, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x1, y1 - cy), new Vector2(x1, y1), t, c);
            for (; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
        }

        static bool Draw3DBox(Box b, ProjView view, float canvasW, float canvasH,
                              Vector2 origin, Vector3 feet, Vector3 headTop, Vector3 right, Vector3 forward,
                              float t, Color c)
        {
            float worldH = Vector3.Distance(headTop, feet);
            if (worldH < 0.2f) worldH = 1.7f;
            float hw = Mathf.Max(0.22f, worldH * 0.225f);
            float hd = Mathf.Max(0.15f, worldH * 0.15f);
            Vector3 r = right * hw;
            Vector3 f = forward * hd;

            Vector3 b0 = feet - r - f, b1 = feet + r - f, b2 = feet + r + f, b3 = feet - r + f;
            Vector3 top = headTop - feet;
            Vector3 t0 = b0 + top, t1 = b1 + top, t2 = b2 + top, t3 = b3 + top;

            Vector2 p0, p1, p2, p3, p4, p5, p6, p7;
            if (!view.TryProject(b0, canvasW, canvasH, out p0)) return false;
            if (!view.TryProject(b1, canvasW, canvasH, out p1)) return false;
            if (!view.TryProject(b2, canvasW, canvasH, out p2)) return false;
            if (!view.TryProject(b3, canvasW, canvasH, out p3)) return false;
            if (!view.TryProject(t0, canvasW, canvasH, out p4)) return false;
            if (!view.TryProject(t1, canvasW, canvasH, out p5)) return false;
            if (!view.TryProject(t2, canvasW, canvasH, out p6)) return false;
            if (!view.TryProject(t3, canvasW, canvasH, out p7)) return false;

            p0 -= origin; p1 -= origin; p2 -= origin; p3 -= origin;
            p4 -= origin; p5 -= origin; p6 -= origin; p7 -= origin;

            int i = 0;
            Seg(b.Seg[i++], p0, p1, t, c); Seg(b.Seg[i++], p1, p2, t, c);
            Seg(b.Seg[i++], p2, p3, t, c); Seg(b.Seg[i++], p3, p0, t, c);
            Seg(b.Seg[i++], p4, p5, t, c); Seg(b.Seg[i++], p5, p6, t, c);
            Seg(b.Seg[i++], p6, p7, t, c); Seg(b.Seg[i++], p7, p4, t, c);
            Seg(b.Seg[i++], p0, p4, t, c); Seg(b.Seg[i++], p1, p5, t, c);
            Seg(b.Seg[i++], p2, p6, t, c); Seg(b.Seg[i++], p3, p7, t, c);
            for (; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
            return true;
        }

        // ==================== 填充 / 描边 ====================
        static void DrawFill(Box b, bool on, float a, Color c)
        {
            SetImg(b.Fill, on);
            if (!on) return;
            var rt = b.Fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            c.a = a;
            b.Fill.color = c;
        }

        static void DrawOuter(Box b, bool on, float w, float h, float t, Color c)
        {
            if (b == null || b.OutTop == null) return;
            if (!on)
            {
                SetImg(b.OutTop, false); SetImg(b.OutBottom, false);
                SetImg(b.OutLeft, false); SetImg(b.OutRight, false);
                return;
            }
            float o = 3f;
            SetImg(b.OutTop, true); SetImg(b.OutBottom, true);
            SetImg(b.OutLeft, true); SetImg(b.OutRight, true);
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

        // ==================== 文本 ====================
        static bool SameCol(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f
                && Mathf.Abs(a.b - b.b) < 0.002f && Mathf.Abs(a.a - b.a) < 0.002f;
        }

        static void ApplyTmp(TMP_Text lbl, bool show, string text, float font, Color c,
                             ref string shown, ref float lastFont, ref Color lastCol, ref bool hasCol)
        {
            if (lbl == null) return;
            if (lbl.gameObject.activeSelf != show) lbl.gameObject.SetActive(show);
            if (!show) return;
            if (shown != text)
            {
                lbl.text = text;
                shown = text;
            }
            if (Mathf.Abs(lastFont - font) > 0.05f)
            {
                lbl.fontSize = font;
                lastFont = font;
            }
            if (!hasCol || !SameCol(lastCol, c))
            {
                lbl.color = c;
                lastCol = c;
                hasCol = true;
            }
        }

        static void DrawText(Box b, EspEntity e, bool nameOn, bool roleOn, bool distOn, bool weaponOn,
                             bool hpNumOn, bool hpOn, float dist, float font, Color c, float boxW, float boxH)
        {
            int lf = (nameOn ? 1 : 0) | (roleOn ? 2 : 0);
            if (lf != b.LastLabelFlags || b.LastKind != e.Kind || b.LastNick != (e.Nick ?? ""))
            {
                _sb.Clear();
                if (roleOn)
                {
                    string tag = RoleTag(e.Kind);
                    if (tag.Length > 0) _sb.Append('[').Append(tag).Append(']');
                }
                if (nameOn && !string.IsNullOrEmpty(e.Nick))
                {
                    if (_sb.Length > 0) _sb.Append(' ');
                    _sb.Append(e.Nick);
                }
                b.CurTop = _sb.ToString();
                b.LastLabelFlags = lf;
                b.LastKind = e.Kind;
                b.LastNick = e.Nick ?? "";
            }

            int di = Mathf.RoundToInt(dist);
            string wn = (weaponOn && e.HasWeapon) ? (e.WeaponName ?? "") : "";
            int am = weaponOn && e.HasWeapon ? e.WeaponAmmo : -1;
            int amx = weaponOn && e.HasWeapon ? e.WeaponAmmoMax : -1;
            int sf = (distOn ? 1 : 0) | (weaponOn ? 2 : 0);
            if (sf != b.LastSubFlags || b.LastDistInt != di || b.LastWeapon != wn
                || b.LastAmmo != am || b.LastAmmoMax != amx)
            {
                _sb.Clear();
                if (distOn) _sb.Append(di.ToString(CultureInfo.InvariantCulture)).Append('m');
                if (weaponOn && e.HasWeapon && !string.IsNullOrEmpty(wn))
                {
                    if (_sb.Length > 0) _sb.Append(" · ");
                    _sb.Append(wn);
                }
                b.CurSub = _sb.ToString();
                b.LastSubFlags = sf;
                b.LastDistInt = di;
                b.LastWeapon = wn;
                b.LastAmmo = am;
                b.LastAmmoMax = amx;
            }

            var lrt = b.Label.rectTransform;
            lrt.sizeDelta = new Vector2(boxW + 92f, 16f);
            ApplyTmp(b.Label, b.CurTop.Length > 0, b.CurTop, Mathf.Clamp(font - 0.5f, 9f, 16f), c,
                     ref b.ShownTop, ref b.LastLabelFont, ref b.LastTopCol, ref b.HasTopCol);
            var srt = b.Sub.rectTransform;
            srt.sizeDelta = new Vector2(boxW + 100f, 15f);
            ApplyTmp(b.Sub, b.CurSub.Length > 0, b.CurSub, Mathf.Clamp(font - 1.5f, 8.5f, 15f), c,
                     ref b.ShownSub, ref b.LastSubFont, ref b.LastSubCol, ref b.HasSubCol);

            bool showHpNum = hpNumOn && e.Alive && e.HasHp;
            string hpTxt = showHpNum ? Mathf.RoundToInt(e.HpCur).ToString(CultureInfo.InvariantCulture) : "";
            if (showHpNum)
            {
                var hrt2 = b.HpNum.rectTransform;
                hrt2.anchoredPosition = new Vector2(-11f, -(boxH * 0.5f - 8f));
                ApplyTmp(b.HpNum, true, hpTxt, Mathf.Clamp(font - 1f, 8f, 16f), c,
                         ref b.ShownHpNum, ref b.LastHpNumFont, ref b.LastHpNumCol, ref b.HasHpNumCol);
            }
            else
            {
                if (b.HpNum.gameObject.activeSelf) b.HpNum.gameObject.SetActive(false);
            }
        }

        static void DrawHp(Box b, EspEntity e, bool on, float boxH)
        {
            bool show = on && e.Alive && e.HasHp;
            SetImg(b.HpBg, show); SetImg(b.HpFill, show);
            if (!show) return;

            float ratio = Mathf.Clamp01(e.HpRatio);
            Color hpCol;
            if (ratio <= 0.30f) hpCol = new Color(0.96f, 0.32f, 0.32f, 1f);
            else if (ratio <= 0.60f) hpCol = new Color(0.98f, 0.80f, 0.28f, 1f);
            else hpCol = new Color(0.34f, 0.92f, 0.50f, 1f);

            var bg = b.HpBg.rectTransform;
            bg.anchorMin = bg.anchorMax = new Vector2(0f, 1f);
            bg.pivot = new Vector2(0f, 1f);
            bg.anchoredPosition = new Vector2(-9f, 0f);
            bg.sizeDelta = new Vector2(2.8f, boxH);
            b.HpBg.color = new Color(0f, 0f, 0f, 0.62f);

            float fh = Mathf.Max(0f, boxH * ratio);
            var fr = b.HpFill.rectTransform;
            fr.anchorMin = fr.anchorMax = new Vector2(0f, 1f);
            fr.pivot = new Vector2(0f, 1f);
            fr.anchoredPosition = new Vector2(-9f, -(boxH - fh));
            fr.sizeDelta = new Vector2(2.8f, fh);
            b.HpFill.color = hpCol;
        }

        static void DrawAmmo(Box b, EspEntity e, bool on, float w, float h, Color col)
        {
            bool show = on && e.Alive && e.HasWeapon && e.WeaponAmmoMax > 0;
            SetImg(b.AmmoBg, show); SetImg(b.AmmoFill, show);
            if (!show) return;
            float ratio = Mathf.Clamp01((float)e.WeaponAmmo / e.WeaponAmmoMax);
            var bg = b.AmmoBg.rectTransform;
            bg.anchorMin = bg.anchorMax = new Vector2(0f, 1f);
            bg.pivot = new Vector2(0f, 1f);
            bg.anchoredPosition = new Vector2(0f, -(h + 3f));
            bg.sizeDelta = new Vector2(w, 2f);
            b.AmmoBg.color = new Color(1f, 1f, 1f, 0.16f);

            var fr = b.AmmoFill.rectTransform;
            fr.anchorMin = fr.anchorMax = new Vector2(0f, 1f);
            fr.pivot = new Vector2(0f, 1f);
            fr.anchoredPosition = new Vector2(0f, -(h + 3f));
            fr.sizeDelta = new Vector2(w * ratio, 2f);
            Color ac = col; ac.a = 0.82f;
            b.AmmoFill.color = ac;
        }

        // ==================== 骨骼（真实 PlayerBones 姿态） ====================
        static bool TryWorldLocal(Camera cam, Vector3 wp, float camW, float camH, float canvasW, float canvasH,
                                  Vector2 origin, out Vector2 local)
        {
            local = Vector2.zero;
            Vector2 v;
            if (!W2S(cam, wp, camW, camH, canvasW, canvasH, out v)) return false;
            local = v - origin;
            return true;
        }

        static void AddBoneSeg(Box b, ref int si, Vector2 a, Vector2 bb, float thick, Color c)
        {
            if (si < b.Sk.Length) Seg(b.Sk[si++], a, bb, thick, c);
        }

        static void DrawBones(Box b, EspEntity e, ProjView view,
                              float canvasW, float canvasH, Vector2 origin,
                              bool skelOn, bool headOn, float thick, float skelThick,
                              Color visCol, Color hidCol, bool visibleOnly,
                              bool clipScope, ScopeRegion clipMask)
        {
            // ---- 18 段骨骼（20 关节，含左右肩）+ 9 关节圆点（拓扑与预览 SkelSeg/SkelDotIdx 一致） ----
            if (!skelOn || e.Bones == null)
            {
                for (int i = 0; i < b.Sk.Length; i++) HideSeg(b.Sk[i]);
                for (int i = 0; i < b.Dots.Length; i++) HideSeg(b.Dots[i]);
            }
            else
            {
                float st = Mathf.Max(1.15f, skelThick);
                int si = 0;
                for (int i = 0; i < SkelSegA.Length; i++)
                {
                    if (si >= b.Sk.Length) break;
                    int ia = SkelSegA[i], ib = SkelSegB[i];
                    if (!_jps[ia] || !_jps[ib]) { HideSeg(b.Sk[si++]); continue; }
                    Vector2 ga = _jp[ia], gb = _jp[ib];
                    if (clipScope)
                    {
                        Vector2 ca, cb;
                        if (!clipMask.ClipSegment(ga, gb, out ca, out cb)) { HideSeg(b.Sk[si++]); continue; }
                        ga = ca; gb = cb;
                    }
                    Vector2 pa = ga - origin;
                    Vector2 pb = gb - origin;
                    bool hid = !visibleOnly && b.JHid[ia] && b.JHid[ib];
                    Color sc = hid ? hidCol : visCol;
                    sc.a = 0.94f;
                    Seg(b.Sk[si++], pa, pb, st, sc);
                }
                for (; si < b.Sk.Length; si++) HideSeg(b.Sk[si]);

                for (int d = 0; d < b.Dots.Length; d++)
                {
                    var img = b.Dots[d];
                    if (d >= SkelDotIdx.Length) { HideSeg(img); continue; }
                    int ji = SkelDotIdx[d];
                    if (!_jps[ji]) { HideSeg(img); continue; }
                    if (clipScope && !clipMask.Hit(_jp[ji], 1.0f)) { HideSeg(img); continue; }
                    Vector2 p = _jp[ji] - origin;
                    bool hid = !visibleOnly && b.JHid[ji];
                    Color dc = hid ? hidCol : visCol;
                    dc.a = 0.96f;
                    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                    img.color = dc;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(3.6f, 3.6f);
                    rt.anchoredPosition = new Vector2(p.x - 1.8f, -(p.y - 1.8f));
                }
            }

            // ---- 12 段头圈：与预览完全同一套公式（HeadCenter ↔ HeadTop 的 55% 处取圆心，
            // 半径 = 圆心到头顶投影距离 * 1.06），不再用可能虚胖的 SkinnedMeshRenderer 头部包围盒，
            // 避免头圈比真实头部大一圈。开镜时同样裁剪到镜片椭圆内。
            // 吸收 sailro trainer 的思路：头圈尺度必须有真实 Head↔Neck 骨段约束——
            // 正常情况下只当上限（防止头顶校正异常把圈撑大），头顶投影失败时才退化到骨段兜底。 ----
            if (!headOn || !_jps[1])
            {
                for (int i = 0; i < b.HR.Length; i++) HideSeg(b.HR[i]);
                return;
            }
            bool haveTop = _jps[0];
            bool haveNeck = _jps[2];
            if (!haveTop && !haveNeck)
            {
                for (int i = 0; i < b.HR.Length; i++) HideSeg(b.HR[i]);
                return;
            }
            Vector3 wc;
            Vector2 pg;
            float rad;
            if (haveTop)
            {
                wc = Vector3.Lerp(_jw[1], _jw[0], 0.55f);
                if (!view.TryProject(wc, canvasW, canvasH, out pg))
                {
                    for (int i = 0; i < b.HR.Length; i++) HideSeg(b.HR[i]);
                    return;
                }
                rad = Vector2.Distance(pg, _jp[0]) * 1.06f;
                if (haveNeck)
                {
                    float hn = Vector2.Distance(_jp[1], _jp[2]);
                    if (hn > 1.5f) rad = Mathf.Min(rad, hn * 0.95f);
                }
            }
            else
            {
                wc = _jw[1];
                pg = _jp[1];
                float hn = Vector2.Distance(_jp[1], _jp[2]);
                rad = hn * 0.88f;
            }
            rad = Mathf.Clamp(rad, 3.5f, 95f);
            bool hhid = !visibleOnly && b.HeadHid;
            Color hc = hhid ? hidCol : visCol;
            hc.a = 0.95f;
            float ht = Mathf.Max(1.1f, thick * 0.85f);
            const int sides = 12;
            float step = Mathf.PI * 2f / sides;
            for (int i = 0; i < sides && i < b.HR.Length; i++)
            {
                float a0 = i * step, a1 = (i + 1) * step;
                Vector2 g0 = new Vector2(pg.x + Mathf.Cos(a0) * rad, pg.y + Mathf.Sin(a0) * rad);
                Vector2 g1 = new Vector2(pg.x + Mathf.Cos(a1) * rad, pg.y + Mathf.Sin(a1) * rad);
                if (clipScope)
                {
                    Vector2 ca, cb;
                    if (!clipMask.ClipSegment(g0, g1, out ca, out cb)) { HideSeg(b.HR[i]); continue; }
                    g0 = ca; g1 = cb;
                }
                Seg(b.HR[i], g0 - origin, g1 - origin, ht, hc);
            }
        }

        // ==================== 护甲 / 头盔（紧凑，不堆砌状态文字） ====================
        static void DrawGear(Box b, EspEntity e, bool armorOn, bool helmetOn, float left, float boxW, float top, float canvasW, float font, Color c)
        {
            int ap = Mathf.RoundToInt(e.ArmorPct * 100f);
            int hp = Mathf.RoundToInt(e.HelmetPct * 100f);
            int key = (armorOn ? 1 : 0) | (helmetOn ? 2 : 0) | (e.HasArmor ? 4 : 0) | (e.HasHelmet ? 8 : 0);
            if (key != b.LastMarksKey || ap != b.LastArmorPct || hp != b.LastHelmetPct
                || e.ArmorClass != b.LastArmorCls || e.HelmetClass != b.LastHelmetCls)
            {
                _sb.Clear();
                bool zh = GsI18n.IsZh;
                if (armorOn && e.HasArmor)
                {
                    _sb.Append(zh ? "甲" : "A");
                    if (e.ArmorClass > 0) _sb.Append(e.ArmorClass);
                    _sb.Append(' ').Append(ap).Append('%');
                }
                if (helmetOn && e.HasHelmet)
                {
                    if (_sb.Length > 0) _sb.Append('\n');
                    _sb.Append(zh ? "盔" : "H");
                    if (e.HelmetClass > 0) _sb.Append(e.HelmetClass);
                    _sb.Append(' ').Append(hp).Append('%');
                }
                b.CurMarks = _sb.ToString();
                b.LastMarksKey = key;
                b.LastArmorPct = ap; b.LastHelmetPct = hp;
                b.LastArmorCls = e.ArmorClass; b.LastHelmetCls = e.HelmetClass;
            }

            bool fit = left + boxW + 40f <= canvasW;
            var mrt = b.Marks.rectTransform;
            mrt.anchoredPosition = new Vector2(boxW + 5f, -2f);
            mrt.sizeDelta = new Vector2(120f, 28f);
            ApplyTmp(b.Marks, fit && !string.IsNullOrEmpty(b.CurMarks), b.CurMarks, Mathf.Clamp(font - 2f, 8f, 12f),
                     c, ref b.ShownMarks, ref b.LastMarksFont, ref b.LastMarksCol, ref b.HasMarksCol);
        }

        // ==================== 尸体 2D ====================
        static void DrawCorpseBox(CorpseBox cb, ProjView view, CorpseMark m,
                                  float canvasW, float canvasH, Color c, bool fillOn, float fillA,
                                  bool distOn, float font, float thick)
        {
            Vector3 bmin = m.BMin, bmax = m.BMax;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            bool ok = true;
            for (int i = 0; i < 8 && ok; i++)
            {
                Vector3 wp = new Vector3((i & 1) == 0 ? bmin.x : bmax.x,
                                         (i & 2) == 0 ? bmin.y : bmax.y,
                                         (i & 4) == 0 ? bmin.z : bmax.z);
                Vector2 v;
                if (!view.TryProject(wp, canvasW, canvasH, out v)) { ok = false; break; }
                if (v.x < minX) minX = v.x;
                if (v.y < minY) minY = v.y;
                if (v.x > maxX) maxX = v.x;
                if (v.y > maxY) maxY = v.y;
            }
            if (!ok)
            {
                Vector2 cv;
                if (!view.TryProject(m.Pos + Vector3.up * 0.3f, canvasW, canvasH, out cv)) return;
                minX = cv.x - 30f; maxX = cv.x + 30f;
                minY = cv.y - 18f; maxY = cv.y + 18f;
            }

            // 不再按距离截断框尺寸：尸体模型在倍镜下也会同步放大，截断会导致框比模型小一圈
            float w = Mathf.Max(10f, maxX - minX);
            float h = Mathf.Max(10f, maxY - minY);
            float ct = Mathf.Max(1f, thick * 0.85f);
            cb.On = true;
            if (!cb.Root.gameObject.activeSelf) cb.Root.gameObject.SetActive(true);
            cb.Root.anchoredPosition = new Vector2(minX, -minY);
            cb.Root.sizeDelta = new Vector2(w, h);

            DrawSimpleEdges(cb.Top, cb.Bottom, cb.Left, cb.Right, w, h, ct, c);
            SetImg(cb.Fill, fillOn);
            if (fillOn)
            {
                var frt = cb.Fill.rectTransform;
                frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
                frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
                Color fc = c; fc.a = fillA * 0.5f;
                cb.Fill.color = fc;
            }

            int di = Mathf.RoundToInt(m.Dist);
            string role = m.Role ?? "";
            int roleKey = role.GetHashCode();
            int visKey = m.Visible ? 1 : 0;
            if (cb.LastDist != di || cb.LastRoleKey != roleKey || cb.LastVis != visKey)
            {
                _sb.Clear();
                _sb.Append(T("尸体", "CORPSE"));
                if (!string.IsNullOrEmpty(role)) _sb.Append(" [").Append(role).Append(']');
                cb.CurTop = _sb.ToString();
                _sb.Clear();
                if (distOn) _sb.Append(di.ToString(CultureInfo.InvariantCulture)).Append('m');
                cb.CurSub = _sb.ToString();
                cb.LastDist = di; cb.LastRoleKey = roleKey; cb.LastVis = visKey;
            }
            ApplyTmp(cb.Label, cb.CurTop.Length > 0, cb.CurTop, font, c,
                     ref cb.ShownTop, ref cb.LastLabelFont, ref cb.LastTopCol, ref cb.HasTopCol);
            ApplyTmp(cb.Sub, cb.CurSub.Length > 0, cb.CurSub, Mathf.Max(8f, font - 1.5f), c,
                     ref cb.ShownSub, ref cb.LastSubFont, ref cb.LastSubCol, ref cb.HasSubCol);
        }

        static void DrawSimpleEdges(Image top, Image bottom, Image left, Image right,
                                    float w, float h, float t, Color c)
        {
            SetImg(top, true); SetImg(bottom, true); SetImg(left, true); SetImg(right, true);
            top.color = c; top.rectTransform.anchoredPosition = Vector2.zero; top.rectTransform.sizeDelta = new Vector2(w, t);
            bottom.color = c; bottom.rectTransform.anchoredPosition = new Vector2(0f, -(h - t)); bottom.rectTransform.sizeDelta = new Vector2(w, t);
            left.color = c; left.rectTransform.anchoredPosition = Vector2.zero; left.rectTransform.sizeDelta = new Vector2(t, h);
            right.color = c; right.rectTransform.anchoredPosition = new Vector2(w - t, 0f); right.rectTransform.sizeDelta = new Vector2(t, h);
        }

        // ==================== 战利品 ====================
        static void DrawLoot(ProjView mainView, bool hasOptic, ProjView opticView, ScopeRegion scopeMask,
                             float canvasW, float canvasH,
                             bool namesOn, bool priceOn, bool tierColOn, float labelDist, float maxRange, float font,
                             bool onlyVisible)
        {
            int used = 0;
            int labelsUsed = 0;
            var list = GsWorld.Loot;
            bool canVis = onlyVisible && mainView.Valid;
            if (list != null)
            {
                for (int i = 0; i < list.Count && used < _loot.Count; i++)
                {
                    var lm = list[i];
                    if (lm.Dist <= 0.1f || lm.Dist > maxRange) continue;
                    ProjView view;
                    if (!PickView(mainView, hasOptic, opticView, scopeMask, lm.Pos, canvasW, canvasH, out view))
                        continue;
                    if (canVis)
                    {
                        int vkey = lm.Key;
                        if (vkey == 0) vkey = (int)(lm.Pos.x * 73f + lm.Pos.z * 131f + lm.Pos.y * 17f);
                        if (!GsWorld.IsLootMarkerVisible(vkey, lm.Target, view.Position, lm.Pos)) continue;
                    }
                    Vector2 v;
                    if (!view.TryProject(lm.Pos, canvasW, canvasH, out v)) continue;

                    var lb = _loot[used++];
                    if (!lb.Root.gameObject.activeSelf) lb.Root.gameObject.SetActive(true);
                    lb.Root.anchoredPosition = new Vector2(v.x - 3.5f, -v.y - 3.5f);

                    float k = Mathf.Clamp01(1f - lm.Dist / Mathf.Max(1f, maxRange));
                    Color dc;
                    if (lm.Kind == 2) dc = new Color(0.55f, 0.82f, 1f, 1f);
                    else if (lm.Kind == 1) dc = new Color(1f, 0.84f, 0.35f, 1f);
                    else if (lm.Banned) dc = new Color(1f, 0.30f, 0.30f, 1f);
                    else if (tierColOn) dc = GsItemTint.EspTierColor(lm.Tier);
                    else dc = new Color(1f, 0.86f, 0.30f, 1f);
                    dc.a = 0.35f + 0.62f * k;
                    lb.Dot.color = dc;

                    bool showLabel = namesOn && lm.Dist <= labelDist && labelsUsed < MaxLootLabels
                                     && !string.IsNullOrEmpty(lm.Name);
                    if (lb.Label.gameObject.activeSelf != showLabel) lb.Label.gameObject.SetActive(showLabel);
                    if (showLabel)
                    {
                        labelsUsed++;
                        long key = ((long)lm.Key << 32) ^ (uint)(lm.Count * 131 + (priceOn ? 7 : 0) + lm.Kind * 17)
                                   ^ ((long)(int)lm.Tier << 20) ^ (tierColOn ? 0x40000000L : 0L);
                        if (lb.LastKey != key)
                        {
                            string txt = (lm.Kind == 0 && lm.Count > 1) ? lm.Name + " x" + lm.Count : lm.Name;
                            if (lm.Kind == 0 && priceOn && lm.Price > 0.5) txt += "  " + FmtPrice(lm.Price);
                            lb.Label.text = txt;
                            Color lc = new Color(dc.r, dc.g, dc.b, 0.95f);
                            lb.Label.color = lc;
                            lb.LastKey = key;
                        }
                        float fs = Mathf.Clamp(font - 1f, 9f, 16f);
                        if (Mathf.Abs(lb.LastFont - fs) > 0.05f)
                        {
                            lb.Label.fontSize = fs;
                            lb.LastFont = fs;
                        }
                    }
                }
            }
            for (int i = used; i < _loot.Count; i++)
                if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                    _loot[i].Root.gameObject.SetActive(false);
        }

        static string FmtPrice(double p)
        {
            if (p >= 10000.0)
            {
                double w = p / 10000.0;
                return (w >= 100.0 ? w.ToString("F0", CultureInfo.InvariantCulture)
                                   : w.ToString("0.#", CultureInfo.InvariantCulture)) + "万";
            }
            return ((int)(p + 0.5)).ToString(CultureInfo.InvariantCulture);
        }
    }
}
#endif