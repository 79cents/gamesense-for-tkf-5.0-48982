// GsScopeMask.cs — 倍镜镜片真实形状采样（读取游戏自己的 ScopeOverlayRenderer._maskTexture）
// 设计目标：
//   · 只在开镜时工作，按"倍镜身份 + 模式 + 当前倍率档 + 屏幕尺寸"缓存；换镜/切倍率/切模式才重新采样
//   · GPU 回读只在倍率稳定后由帧末探针执行一次，缩到 ≤128px 的小位图；每帧只做 CPU 位图查询
//   · 采样成功时，同时用遮罩包围盒反推镜片实际显示矩形（光学 RT 的映射目标），
//     修正 LensRenderer 网格投影比实际显示画面偏小约 10% 导致的镜内 ESP 径向偏移
//   · 采样失败或未稳定时回退 GsEsp 原有的椭圆范围，保证不会破坏现有 ESP
//   · 玩家动作打断开镜（光学相机停止渲染）时由 GsEsp 调 OnIdle() 立即清掉当前遮罩，不做残留计算
#if !UNITY_EDITOR

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using HarmonyLib;
using RenderStackStructure.ScopeMaskRenderingStructure;
using UnityEngine;

namespace Gamesense.UI
{
    /// <summary>挂在隐藏常驻节点上的帧末探针：等待 WaitForEndOfFrame 再回读镜片遮罩，避免读到已清空的纹理。</summary>
    public sealed class GsScopeMaskProbe : MonoBehaviour
    {
        bool _running;

        public void Request()
        {
            if (_running || !isActiveAndEnabled) return;
            _running = true;
            StartCoroutine(Late());
        }

        IEnumerator Late()
        {
            yield return new WaitForEndOfFrame();
            _running = false;
            try { GsScopeMask.OnEndOfFrame(); } catch { }
        }
    }

    public static class GsScopeMask
    {
        const int SampleMaxW = 128;
        const int SampleMaxH = 128;
        const int CacheCap = 16;
        const byte BrightCut = 110;
        const float CaptureDelay = 0.10f;       // 开镜/换镜后需持续稳定这么久才允许采样（避免截到开镜滑动中的镜片）
        const float RetryDelay = 0.16f;
        const float FailBackoff = 1.0f;
        const float FovBucket = 2.0f;          // 当前倍率分档（光学 FOV 每 2° 一档）
        const float GrabTimeout = 0.30f;       // 探针未触发时的兜底超时

        /// <summary>
        /// 镜片形状位图：bits 按采样帧整张画布归一化存储，同时记录采样帧镜片真实显示矩形 refMin..refMax
        /// 与画布尺寸 capW/capH。
        /// 运行时所有查询都以“当前帧镜片显示矩形”归一化后再映射回采样矩形，
        /// 因此开镜滑动/呼吸晃动/收镜后重开时形状都能跟着镜片走，不会停留在采样时的屏幕位置。
        /// </summary>
        public sealed class MaskBitmap
        {
            public int w, h;
            public byte[] bits;     // 1 = 镜片可见（采样帧整张画布坐标）
            public bool full;       // 整屏都是可见区（screenMode / 全屏倍镜）
            public float capW, capH;            // 采样帧画布尺寸
            public Vector2 refMin, refMax;      // 采样帧镜片真实显示矩形（画布坐标）

            // 镜片实际显示矩形相对 LensRenderer 网格投影的校准量（在采样帧测得）。
            // full=true 时不使用。调用方把 live 网格四边按 calSx/calSy 缩放、中心按 calDx/calDy 平移，
            // 得到当前帧真实显示矩形 dispMin..dispMax；形状查询再按 dispMin..dispMax 映射到 refMin..refMax。
            public bool hasRect;
            public float calSx = 1f, calSy = 1f;
            public float calDx, calDy;

            public bool Cell(float u, float v)
            {
                if (full) return true;
                if (u < 0f || u > 1f || v < 0f || v > 1f) return false;
                int ix = (int)(u * w);
                int iy = (int)(v * h);
                if (ix < 0) ix = 0; else if (ix >= w) ix = w - 1;
                if (iy < 0) iy = 0; else if (iy >= h) iy = h - 1;
                return bits[iy * w + ix] != 0;
            }

            // u/v 是相对“采样帧镜片显示矩形 refMin..refMax”的归一化坐标（0..1），映射回整画布位图采样。
            bool SampleRect(float u, float v)
            {
                if (full) return true;
                if (capW < 1f || capH < 1f) return false;
                if (!hasRect) return Cell(u, v);
                float rx = refMin.x + u * (refMax.x - refMin.x);
                float ry = refMin.y + v * (refMax.y - refMin.y);
                return Cell(rx / capW, ry / capH);
            }

            /// <summary>p/rmin/rmax 均为当前帧画布坐标；rmin..rmax 是当前帧镜片真实显示矩形。</summary>
            public bool Contains(Vector2 p, Vector2 rmin, Vector2 rmax, float margin)
            {
                if (full) return true;
                float rw = rmax.x - rmin.x, rh = rmax.y - rmin.y;
                if (rw < 1f || rh < 1f) return false;
                float u = (p.x - rmin.x) / rw, v = (p.y - rmin.y) / rh;
                if (u < -0.02f || u > 1.02f || v < -0.02f || v > 1.02f)
                {
                    // 允许 margin 像素级越界，越界太多直接拒绝，避免采样回绕到画布另一侧
                    float du0 = margin / rw, dv0 = margin / rh;
                    if (u < -du0 || u > 1f + du0 || v < -dv0 || v > 1f + dv0) return false;
                }
                if (SampleRect(u, v)) return true;
                if (margin <= 0.01f) return false;
                float du = margin / rw, dv = margin / rh;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        if (i == 0 && j == 0) continue;
                        if (SampleRect(u + i * du, v + j * dv)) return true;
                    }
                return false;
            }

            /// <summary>把当前帧画布坐标线段 a→b 裁剪到镜片遮罩内；返回 false 表示整段在镜片外。</summary>
            public bool ClipSegment(Vector2 a, Vector2 b, Vector2 rmin, Vector2 rmax, float margin,
                                    out Vector2 ca, out Vector2 cb)
            {
                ca = a; cb = b;
                if (full) return true;
                float rw = rmax.x - rmin.x, rh = rmax.y - rmin.y;
                if (rw < 1f || rh < 1f) return false;
                float len = Vector2.Distance(a, b);
                if (len < 0.01f) return Contains(a, rmin, rmax, margin);
                float cell = Mathf.Min(rw / Mathf.Max(1, w), rh / Mathf.Max(1, h));
                int steps = Mathf.Clamp(Mathf.CeilToInt(len / Mathf.Max(1f, cell * 0.6f)), 3, 80);
                float first = -1f, last = -1f;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Vector2 p = Vector2.Lerp(a, b, t);
                    if (Contains(p, rmin, rmax, 1.2f))
                    {
                        if (first < 0f) first = t;
                        last = t;
                    }
                }
                if (first < 0f) return false;
                ca = Vector2.Lerp(a, b, first);
                cb = Vector2.Lerp(a, b, last);
                return true;
            }
        }

        static bool _installed;
        static ScopeOverlayRenderer _rsRenderer;
        static ScopeMaskRenderer _legacyRenderer;
        static float _nextLegacyFind;

        static GameObject _probeGo;
        static GsScopeMaskProbe _probe;
        static RenderTexture _stageRT;
        static Texture2D _tmpTex;
        static int _stageW, _stageH;
        static int _stageMaskW, _stageMaskH;
        static readonly Dictionary<string, MaskBitmap> _cache = new Dictionary<string, MaskBitmap>(16);

        static bool _active;
        static string _key = "";
        static string _baseKey = "";
        static MaskBitmap _shape;          // 当前生效遮罩（null = 回退椭圆）
        static MaskBitmap _prevShape;      // 同镜同模式下、仅倍率档变化时的过渡遮罩
        static bool _pending;
        static float _captureAt;
        static float _retryAt;
        static int _failCount;
        static float _lastFov;
        static float _capturedFov;
        static Vector2 _stPrevCenter;
        static float _stPrevSize;
        static bool _stPrevValid;
        static string _loggedKey = "";
        static string _failLoggedKey = "";

        static IntPtr _infoSight;
        static OpticSight _lastSight;
        static ScopePrefabCache _scopeCache;
        static ScopeZoomHandler _zoomHandler;
        static string _scopeName = "";
        static int _scopeMode = -1;

        // 逐帧快速比较用的上一帧状态（只有变化时才拼字符串/重算）
        static IntPtr _kPtr;
        static int _kMode = int.MinValue, _kCw = -1, _kCh = -1, _kFov = int.MinValue;
        static bool _kScreen;

        // 异步帧末采样状态
        static bool _wantCapture;
        static bool _staged;
        static float _wantDeadline;
        static string _grabKey = "";
        static string _lastFailReason = "";
        static string _stageSrc = "";
        static string _stageInfo = "";
        static float _uFov;
        static bool _uScreenMode;
        static float _uCanvasW, _uCanvasH;
        static Vector2 _uLensCenter, _uLensMin, _uLensMax;
        static float _lastCanvasW, _lastCanvasH;

        public static void Install(object harmonyObj)
        {
            if (_installed) return;
            var h = harmonyObj as Harmony;
            if (h == null) return;
            _installed = true;
            TryPatch(h, "RecordScopeMask");
            TryPatch(h, "CreateMaskTexture");
            TryPatch(h, "Render");
            EnsureProbe();
        }

        static void EnsureProbe()
        {
            if (_probe != null) return;
            try
            {
                if (_probeGo == null)
                {
                    _probeGo = new GameObject("~GsScopeMaskProbe");
                    UnityEngine.Object.DontDestroyOnLoad(_probeGo);
                    _probeGo.hideFlags = HideFlags.HideAndDontSave;
                }
                _probe = _probeGo.GetComponent<GsScopeMaskProbe>();
                if (_probe == null) _probe = _probeGo.AddComponent<GsScopeMaskProbe>();
            }
            catch (Exception e)
            {
                _probe = null;
                try { Debug.LogWarning("[Gamesense] ESP 镜片遮罩：帧末探针创建失败 " + e.Message); } catch { }
            }
        }

        static void TryPatch(Harmony h, string method)
        {
            try
            {
                var m = AccessTools.Method(typeof(ScopeOverlayRenderer), method);
                if (m == null)
                {
                    Debug.LogWarning("[Gamesense] ESP 镜片遮罩：找不到挂钩 " + method);
                    return;
                }
                var post = new HarmonyMethod(typeof(GsScopeMask).GetMethod(nameof(OnScopeOverlayRendererPostfix),
                    BindingFlags.Static | BindingFlags.NonPublic));
                h.Patch(m, postfix: post);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] ESP 镜片遮罩：挂钩失败 " + method + " " + e.Message);
            }
        }

        static void OnScopeOverlayRendererPostfix(ScopeOverlayRenderer __instance)
        {
            OnRsRenderer(__instance);
        }

        public static void OnRsRenderer(ScopeOverlayRenderer r)
        {
            if (r == null) return;
            _rsRenderer = r;
        }

        /// <summary>每帧由 GsEsp 在光学相机未渲染时调用（开销仅一次 bool 检查）。</summary>
        public static void OnIdle()
        {
            if (!_active) return;
            _active = false;
            _key = "";
            _baseKey = "";
            _shape = null;
            _prevShape = null;
            _pending = false;
            _wantCapture = false;
            _staged = false;
            _grabKey = "";
            _lastFailReason = "";
            _failCount = 0;
            _loggedKey = "";
            _failLoggedKey = "";
        }

        /// <summary>退出战局/关闭 ESP 时释放本模块缓存。</summary>
        public static void ResetAll()
        {
            OnIdle();
            _cache.Clear();
            if (_tmpTex != null)
            {
                try { UnityEngine.Object.Destroy(_tmpTex); } catch { }
                _tmpTex = null;
            }
            if (_stageRT != null)
            {
                try { UnityEngine.Object.Destroy(_stageRT); } catch { }
                _stageRT = null;
            }
        }

        /// <summary>
        /// 由 GsEsp.BuildOpticView 在开镜状态下每帧调用。
        /// 返回当前应使用的镜片位图；返回 null 表示使用原有椭圆范围。
        /// 位图带 hasRect=true 时，调用方应当用 rx0..ry1 重算光学 RT 的映射四边形。
        /// </summary>
        public static MaskBitmap Update(OpticSight sight, Camera opticCam, bool screenMode,
                                        float canvasW, float canvasH,
                                        Vector2 lensCenter, Vector2 lensMin, Vector2 lensMax)
        {
            _active = true;
            _lastCanvasW = canvasW;
            _lastCanvasH = canvasH;

            IntPtr ptr = IntPtr.Zero;
            try { if (sight != null) ptr = sight.Pointer; } catch { }
            if (ptr != _infoSight)
            {
                _infoSight = ptr;
                _lastSight = sight;
                _scopeCache = null;
                _zoomHandler = null;
                _scopeName = "";
                _scopeMode = -1;
                try
                {
                    if (sight != null)
                    {
                        _scopeCache = sight.GetComponentInParent<ScopePrefabCache>();
                        _zoomHandler = sight.GetComponentInParent<ScopeZoomHandler>();
                    }
                }
                catch { }
            }

            int modeId = -1;
            try { if (_scopeCache != null) modeId = _scopeCache.CurrentModeId; } catch { }
            _scopeMode = modeId;

            float fov = 0f;
            try { if (opticCam != null) fov = opticCam.fieldOfView; } catch { }
            int fovBucket = Mathf.RoundToInt(fov / FovBucket);

            int cwI = Mathf.RoundToInt(canvasW), chI = Mathf.RoundToInt(canvasH);
            bool baseSame = _key.Length > 0 && ptr == _kPtr && modeId == _kMode
                            && screenMode == _kScreen && cwI == _kCw && chI == _kCh;
            float now = Time.unscaledTime;
            if (!baseSame || fovBucket != _kFov)
            {
                _kPtr = ptr; _kMode = modeId; _kScreen = screenMode;
                _kCw = cwI; _kCh = chI; _kFov = fovBucket;
                string newBase = (long)ptr + "|" + modeId + "|" + (screenMode ? "S" : "L")
                                 + "|" + cwI + "x" + chI;
                string newKey = newBase + "|f" + fovBucket;
                bool baseChanged = newBase != _baseKey || _key.Length == 0;
                _key = newKey;
                _baseKey = newBase;
                _failCount = 0;
                _retryAt = 0f;
                _pending = false;
                _wantCapture = false;
                _staged = false;
                _grabKey = "";

                MaskBitmap cached;
                if (_cache.TryGetValue(newKey, out cached) && cached != null)
                {
                    _shape = cached;
                    _prevShape = null;
                    _capturedFov = fov;
                    _lastFov = fov;
                    LogOnce(newBase, "使用缓存");
                    return _shape;
                }

                // 同镜同模式仅倍率档变化：等稳定前先沿用旧遮罩过渡；换镜/换模式/换分辨率则直接回退椭圆
                _prevShape = baseChanged ? null : (_shape != null ? _shape : _prevShape);
                _shape = null;
                _pending = true;
                _captureAt = now + CaptureDelay;
                _stPrevValid = false;
                _stPrevCenter = lensCenter;
                _stPrevSize = Mathf.Max(Mathf.Abs(lensMax.x - lensMin.x), Mathf.Abs(lensMax.y - lensMin.y));
                _lastFov = fov;
            }

            if (_shape != null)
            {
                // 同档位内 FOV 细微变化不需要重采；跨档已在 key 里触发
                return _shape;
            }

            if (!_pending)
            {
                if (_failCount > 0 && now >= _retryAt)
                {
                    _pending = true;
                    _captureAt = now + CaptureDelay;
                    _stPrevValid = false;
                }
                else
                {
                    return _prevShape;
                }
            }

            // 开镜/收镜/切倍率动画期间 LensRenderer 会整块滑动或缩放；必须等镜片连续稳定至少
            // CaptureDelay 后再采样，否则会把过渡中的偏移镜片位图缓存下来，后续镜内判定全部错位。
            {
                float sz = Mathf.Max(Mathf.Abs(lensMax.x - lensMin.x), Mathf.Abs(lensMax.y - lensMin.y));
                if (!_stPrevValid)
                {
                    _stPrevValid = true;
                    _stPrevCenter = lensCenter;
                    _stPrevSize = sz;
                    _captureAt = Mathf.Max(_captureAt, now + CaptureDelay);
                }
                else
                {
                    float move = Vector2.Distance(lensCenter, _stPrevCenter);
                    float dsz = Mathf.Abs(sz - _stPrevSize);
                    _stPrevCenter = lensCenter;
                    _stPrevSize = sz;
                    if (move > 0.8f || dsz > 1.2f)
                    {
                        _captureAt = now + CaptureDelay;
                        _wantCapture = false;
                        _staged = false;
                        _grabKey = "";
                    }
                }
            }

            if (now < _captureAt) return _prevShape;

            if (!_wantCapture)
            {
                _wantCapture = true;
                _staged = false;
                _grabKey = _key;
                _lastFailReason = "";
                _wantDeadline = now + GrabTimeout;
                _uFov = fov;
                _uScreenMode = screenMode;
                _uCanvasW = canvasW;
                _uCanvasH = canvasH;
                _uLensCenter = lensCenter;
                _uLensMin = lensMin;
                _uLensMax = lensMax;
                if (_probe != null) _probe.Request();
                else { if (TryStage()) ProcessStaged(); }
            }
            else if (now >= _wantDeadline)
            {
                // 探针缺失/异常时兜底，保证不会永远卡在待采样
                OnEndOfFrame();
            }

            return _shape != null ? _shape : _prevShape;
        }

        /// <summary>帧末探针回调：此时游戏本帧的光学叠加层已渲染完毕，再读取遮罩。</summary>
        public static void OnEndOfFrame()
        {
            if (!_active || !_wantCapture) return;
            if (_grabKey != _key) { _wantCapture = false; _staged = false; return; }
            if (!_staged && !TryStage())
            {
                _staged = false;
                _wantCapture = false;
                FinishFail(_lastFailReason.Length > 0 ? _lastFailReason : "遮罩未渲染");
                return;
            }
            ProcessStaged();
        }

        static void EnsureStageRT(int w, int h)
        {
            if (_stageRT != null && (_stageRT.width != w || _stageRT.height != h))
            {
                try { UnityEngine.Object.Destroy(_stageRT); } catch { }
                _stageRT = null;
            }
            if (_stageRT == null)
            {
                _stageRT = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                _stageRT.name = "GsScopeMaskStage";
                _stageRT.hideFlags = HideFlags.HideAndDontSave;
                _stageRT.filterMode = FilterMode.Bilinear;
                _stageRT.wrapMode = TextureWrapMode.Clamp;
                _stageRT.Create();
            }
        }

        static string DescribeTex(Texture tex)
        {
            try
            {
                var rt = tex as RenderTexture;
                if (rt != null)
                {
                    string f = "?";
                    try { f = rt.format.ToString(); } catch { }
                    string gf = "?";
                    try { gf = rt.graphicsFormat.ToString(); } catch { }
                    return "rt=" + rt.width + "x" + rt.height + " fmt=" + f + "/" + gf
                           + " aa=" + rt.antiAliasing + " mip=" + rt.useMipMap;
                }
                return "tex=" + tex.width + "x" + tex.height;
            }
            catch { return "?"; }
        }

        static bool TryStage()
        {
            string src;
            Texture maskTex = GetMaskTexture(out src);
            if (maskTex == null) { _lastFailReason = "无mask纹理"; return false; }

            int mw = 0, mh = 0;
            try { mw = maskTex.width; mh = maskTex.height; } catch { }
            if (mw < 4 || mh < 4) { _lastFailReason = "mask尺寸异常"; return false; }

            int bw = SampleMaxW;
            int bh = Mathf.Clamp(Mathf.RoundToInt(SampleMaxW * (float)mh / mw), 24, SampleMaxH);
            RenderTexture prev = RenderTexture.active;
            try
            {
                EnsureStageRT(bw, bh);
                if (_stageRT == null) { _lastFailReason = "暂存纹理创建失败"; return false; }
                Graphics.Blit(maskTex, _stageRT);
                _stageSrc = src;
                _stageInfo = src + " " + DescribeTex(maskTex);
                _stageMaskW = mw;
                _stageMaskH = mh;
                _stageW = bw;
                _stageH = bh;
                _staged = true;
                return true;
            }
            catch (Exception e)
            {
                _lastFailReason = "暂存异常:" + e.Message;
                return false;
            }
            finally
            {
                try { RenderTexture.active = prev; } catch { }
            }
        }

        static void ProcessStaged()
        {
            if (!_active || _grabKey != _key)
            {
                _staged = false;
                _wantCapture = false;
                return;
            }

            string reason = "";
            MaskBitmap bmp = null;
            RenderTexture prev = RenderTexture.active;
            try
            {
                if (_tmpTex == null || _tmpTex.width != _stageW || _tmpTex.height != _stageH)
                {
                    if (_tmpTex != null) { try { UnityEngine.Object.Destroy(_tmpTex); } catch { } }
                    _tmpTex = new Texture2D(_stageW, _stageH, TextureFormat.RGBA32, false, true);
                    _tmpTex.wrapMode = TextureWrapMode.Clamp;
                    _tmpTex.filterMode = FilterMode.Bilinear;
                }
                RenderTexture.active = _stageRT;
                _tmpTex.ReadPixels(new Rect(0, 0, _stageW, _stageH), 0, 0, false);
                _tmpTex.Apply(false, false);
            }
            catch (Exception e)
            {
                reason = "回读异常:" + e.Message;
            }
            finally
            {
                try { RenderTexture.active = prev; } catch { }
            }

            if (reason.Length == 0)
            {
                Color32[] px = null;
                try { px = _tmpTex.GetPixels32(); }
                catch (Exception e) { reason = "取像素异常:" + e.Message; }
                if (reason.Length == 0 && (px == null || px.Length < _stageW * _stageH))
                    reason = "像素为空";
                if (reason.Length == 0)
                {
                    bmp = BuildFromPixels(px, _stageW, _stageH, _uFov, _uScreenMode,
                                          _uCanvasW, _uCanvasH, _uLensCenter, _uLensMin, _uLensMax,
                                          out reason);
                }
            }

            _staged = false;
            _wantCapture = false;
            if (bmp != null) FinishSuccess(bmp);
            else FinishFail(reason.Length > 0 ? reason : "遮罩解析失败");
        }

        static void FinishSuccess(MaskBitmap bmp)
        {
            if (!_active || _grabKey != _key) return;
            _shape = bmp;
            _prevShape = null;
            _pending = false;
            _capturedFov = _uFov;
            _failCount = 0;
            if (_cache.Count >= CacheCap && !_cache.ContainsKey(_key))
            {
                var olds = new List<string>(_cache.Keys);
                for (int i = 0; i < olds.Count / 2; i++)
                    if (olds[i] != _key) _cache.Remove(olds[i]);
            }
            _cache[_key] = bmp;
        }

        static void FinishFail(string reason)
        {
            _failCount++;
            float now = Time.unscaledTime;
            if (_failCount <= 2)
            {
                _pending = true;
                _captureAt = now + RetryDelay;
            }
            else
            {
                _pending = false;
                _retryAt = now + FailBackoff;
                if (_failLoggedKey != _baseKey)
                {
                    _failLoggedKey = _baseKey;
                    try
                    {
                        Debug.Log("[Gamesense] ESP 镜片遮罩: 读取失败(" + reason + ") scope=" + ResolveScopeName(null)
                                  + " mode=" + _scopeMode + " fov=" + _uFov.ToString("0.0")
                                  + " canvas=" + Mathf.RoundToInt(_uCanvasW) + "x" + Mathf.RoundToInt(_uCanvasH)
                                  + " " + _stageInfo + "，回退椭圆");
                    }
                    catch { }
                }
            }
        }

        static string ResolveScopeName(OpticSight sight)
        {
            if (!string.IsNullOrEmpty(_scopeName)) return _scopeName;
            try
            {
                var pl = GsWorld.MainPlayer;
                var fc = pl != null ? pl.HandsController as Player.FirearmController : null;
                var w = fc != null ? fc.Weapon : null;
                if (w != null)
                {
                    // 武器本体没有 SightComponent（瞄准镜组件挂在镜身 Mod 上）；
                    // 先复核直接组件，再遍历武器全部配件找当前镜子，避免日志一直是 scope=?。
                    var sc = w.GetItemComponent<SightComponent>();
                    var item = sc != null ? sc.Item : null;
                    if (item == null)
                    {
                        try
                        {
                            var all = EFT.InventoryLogic.ItemExtensions.GetAllItems(w);
                            if (all != null)
                            {
                                foreach (var it in all)
                                {
                                    if (it == null) continue;
                                    var sc2 = it.GetItemComponent<SightComponent>();
                                    if (sc2 != null) { item = it; break; }
                                }
                            }
                        }
                        catch { }
                    }
                    if (item != null)
                    {
                        string n = item.Name;
                        if (!string.IsNullOrEmpty(n)) { _scopeName = n; return n; }
                    }
                }
            }
            catch { }
            try
            {
                if (sight == null) sight = _lastSight;
                if (sight != null)
                {
                    string gn = null;
                    try { if (sight.ScopeTransform != null) gn = sight.ScopeTransform.name; } catch { }
                    if (string.IsNullOrEmpty(gn) && sight.gameObject != null) gn = sight.gameObject.name;
                    if (!string.IsNullOrEmpty(gn)) _scopeName = gn;
                }
            }
            catch { }
            return string.IsNullOrEmpty(_scopeName) ? "?" : _scopeName;
        }

        static float ReadZoomNorm()
        {
            try
            {
                if (_zoomHandler != null) return _zoomHandler._normalizedZoom;
            }
            catch { }
            return -1f;
        }

        static void LogOnce(string baseKey, string head)
        {
            if (_loggedKey == baseKey) return;
            _loggedKey = baseKey;
            try
            {
                float fov = _capturedFov;
                Debug.Log("[Gamesense] ESP 镜片遮罩: " + head + " scope=" + ResolveScopeName(null)
                          + " mode=" + _scopeMode + " fov=" + fov.ToString("0.0")
                          + " zoom=" + ReadZoomNorm().ToString("0.00")
                          + " canvas=" + Mathf.RoundToInt(_lastCanvasW) + "x" + Mathf.RoundToInt(_lastCanvasH));
            }
            catch { }
        }

        static Texture GetMaskTexture(out string src)
        {
            src = "none";
            try
            {
                var r = _rsRenderer;
                if (r != null)
                {
                    var rt = r._maskTexture;
                    if (rt != null && rt.IsCreated() && rt.width > 1 && rt.height > 1)
                    { src = "RS"; return rt; }
                }
            }
            catch { }

            // 旧版遮罩组件兜底：只在没有 RS 遮罩时低频查找一次，避免每帧 FindObjectOfType
            float now = Time.unscaledTime;
            if (now >= _nextLegacyFind)
            {
                _nextLegacyFind = now + 1.5f;
                try { _legacyRenderer = UnityEngine.Object.FindObjectOfType<ScopeMaskRenderer>(); } catch { }
            }
            try
            {
                var l = _legacyRenderer;
                if (l != null)
                {
                    var rt = l._maskTexture;
                    if (rt != null && rt.IsCreated() && rt.width > 1 && rt.height > 1)
                    { src = "LEGACY"; return rt; }
                }
            }
            catch { }
            return null;
        }

        static MaskBitmap BuildFromPixels(Color32[] px, int bw, int bh,
                                          float fov, bool screenMode,
                                          float canvasW, float canvasH,
                                          Vector2 lensCenter, Vector2 lensMin, Vector2 lensMax,
                                          out string reason)
        {
            reason = "";
            if (px == null || px.Length < bw * bh) { reason = "像素为空"; return null; }

            // 采样前按镜片中心与屏幕角落判断极性与通道：
            // 正常遮罩 = 镜片内亮、四周黑；反相遮罩 = 镜片内黑、四周亮。
            // 注意不能把 alpha 混进亮度：ARGB32 纹理的 alpha 往往恒为 255，会把“RGB 全黑 + alpha=1”
            // 误判成全白（之前 极性不明(c=255,e=255) 就是这个原因）。逐通道比较，优先 RGB 最大通道，
            // 只有 RGB 区分不开时才考虑 alpha 通道。
            float uc = Mathf.Clamp01(lensCenter.x / canvasW);
            float vc = Mathf.Clamp01(lensCenter.y / canvasH);
            MaskStats cs = SamplePatchStats(px, bw, bh, uc, vc, true);
            MaskStats es = SampleCornersStats(px, bw, bh, true);
            int mode;
            float cVal, eVal;
            if (!PickChannel(cs, es, out mode, out cVal, out eVal))
            {
                reason = "极性不明(c=" + cs.Brief() + ",e=" + es.Brief() + ")";
                return null;
            }
            bool normal = cVal > eVal;
            float cut = Mathf.Clamp((cVal + eVal) * 0.5f, 20f, 235f);
            string chName = ChannelName(mode);

            if (screenMode && mode == 0 && cVal >= BrightCut && eVal >= BrightCut)
            {
                var fullBmp = new MaskBitmap { w = bw, h = bh, bits = new byte[bw * bh], full = true };
                for (int i = 0; i < fullBmp.bits.Length; i++) fullBmp.bits[i] = 1;
                LogSuccess(_stageSrc, _stageMaskW, _stageMaskH, bw, bh, true, false, 1f,
                           lensCenter, lensMin, lensMax, canvasW, canvasH,
                           "full ch=" + chName + " c=" + Mathf.RoundToInt(cVal) + " e=" + Mathf.RoundToInt(eVal));
                return fullBmp;
            }

            // 同时尝试两种 Y 方向，用“占用包围盒 vs 当前镜片投影框”的接近程度选正确的翻转方向
            MaskBitmap bestBmp = null;
            float bestScore = float.MaxValue;
            bool bestFlip = false;
            float bestCov = 0f;
            Vector2 bestBMin = Vector2.zero, bestBMax = Vector2.zero;

            for (int flip = 0; flip <= 1; flip++)
            {
                var bmp = BuildBitmap(px, bw, bh, flip == 1, normal, mode, cut);
                float cov;
                Vector2 bmin, bmax;
                if (!BitmapBounds(bmp, canvasW, canvasH, out bmin, out bmax, out cov)) continue;
                if (cov < 0.02f) continue;

                float lensW = Mathf.Max(4f, lensMax.x - lensMin.x);
                float lensH = Mathf.Max(4f, lensMax.y - lensMin.y);
                float bwid = Mathf.Max(4f, bmax.x - bmin.x);
                float bhei = Mathf.Max(4f, bmax.y - bmin.y);
                Vector2 bc = (bmin + bmax) * 0.5f;
                float centerDist = Vector2.Distance(bc, lensCenter) / Mathf.Max(lensW, lensH);
                float sizeDiff = Mathf.Abs(bwid - lensW) / lensW + Mathf.Abs(bhei - lensH) / lensH;
                float score = centerDist * 4f + sizeDiff;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestBmp = bmp;
                    bestFlip = flip == 1;
                    bestCov = cov;
                    bestBMin = bmin;
                    bestBMax = bmax;
                }
            }

            if (bestBmp == null) { reason = "遮罩空缺 ch=" + chName + " c=" + Mathf.RoundToInt(cVal) + " e=" + Mathf.RoundToInt(eVal); return null; }

            if (bestCov > 0.90f)
            {
                // 几乎整屏可见：按全屏处理，不做裁剪
                bestBmp.full = true;
                for (int i = 0; i < bestBmp.bits.Length; i++) bestBmp.bits[i] = 1;
                LogSuccess(_stageSrc, _stageMaskW, _stageMaskH, bw, bh, true, bestFlip, bestCov,
                           lensCenter, lensMin, lensMax, canvasW, canvasH,
                           "full ch=" + chName + " c=" + Mathf.RoundToInt(cVal) + " e=" + Mathf.RoundToInt(eVal));
                return bestBmp;
            }

            // 与镜片投影框偏差太离谱时怀疑读到了无关纹理，回退椭圆更安全
            float lensMaxDim = Mathf.Max(4f, Mathf.Max(lensMax.x - lensMin.x, lensMax.y - lensMin.y));
            Vector2 bCenter = (bestBMin + bestBMax) * 0.5f;
            float bDist = Vector2.Distance(bCenter, lensCenter);
            if (bDist > lensMaxDim * 0.65f)
            {
                reason = "遮罩与镜片位置偏差过大 ch=" + chName + " bbox=" + Mathf.RoundToInt(bestBMin.x) + "," + Mathf.RoundToInt(bestBMin.y)
                         + "-" + Mathf.RoundToInt(bestBMax.x) + "," + Mathf.RoundToInt(bestBMax.y);
                return null;
            }

            // 记录真实镜片显示矩形与网格投影的校准关系（比例 + 中心偏移，后面每帧套到最新网格投影上，
            // 保留镜片随晃动移动的跟踪，而不是用静止的屏幕坐标）。
            float capW = Mathf.Max(4f, lensMax.x - lensMin.x);
            float capH = Mathf.Max(4f, lensMax.y - lensMin.y);
            float rectW = bestBMax.x - bestBMin.x;
            float rectH = bestBMax.y - bestBMin.y;
            // 透镜模式用采样帧镜片矩形做相对映射；screenMode 非全屏遮罩仍按整张画布相对坐标查询
            bestBmp.hasRect = !screenMode;
            bestBmp.capW = canvasW;
            bestBmp.capH = canvasH;
            bestBmp.refMin = bestBMin;
            bestBmp.refMax = bestBMax;
            bestBmp.calSx = Mathf.Clamp(rectW / capW, 0.75f, 1.35f);
            bestBmp.calSy = Mathf.Clamp(rectH / capH, 0.75f, 1.35f);
            bestBmp.calDx = (bestBMin.x + bestBMax.x) * 0.5f - lensCenter.x;
            bestBmp.calDy = (bestBMin.y + bestBMax.y) * 0.5f - lensCenter.y;

            LogSuccess(_stageSrc, _stageMaskW, _stageMaskH, bw, bh, inverted: !normal, bestFlip, bestCov,
                lensCenter, lensMin, lensMax, canvasW, canvasH,
                "ch=" + chName + " cut=" + Mathf.RoundToInt(cut)
                + " bbox=" + Mathf.RoundToInt(bestBMin.x) + "," + Mathf.RoundToInt(bestBMin.y)
                + "-" + Mathf.RoundToInt(bestBMax.x) + "," + Mathf.RoundToInt(bestBMax.y)
                + " cal=" + bestBmp.calSx.ToString("0.000") + "x" + bestBmp.calSy.ToString("0.000")
                + " off=" + bestBmp.calDx.ToString("0.0") + "," + bestBmp.calDy.ToString("0.0"));
            return bestBmp;
        }

        struct MaskStats
        {
            public float r, g, b, a, m; // m = max(r,g,b)，不含 alpha
            public string Brief()
            {
                return "m=" + Mathf.RoundToInt(m) + ",r=" + Mathf.RoundToInt(r) + ",g=" + Mathf.RoundToInt(g)
                       + ",b=" + Mathf.RoundToInt(b) + ",a=" + Mathf.RoundToInt(a);
            }
        }

        static string ChannelName(int mode)
        {
            switch (mode)
            {
                case 1: return "R";
                case 2: return "G";
                case 3: return "B";
                case 4: return "A";
                default: return "RGBmax";
            }
        }

        static int Intensity(Color32 c, int mode)
        {
            switch (mode)
            {
                case 1: return c.r;
                case 2: return c.g;
                case 3: return c.b;
                case 4: return c.a;
                default:
                    int m = c.r;
                    if (c.g > m) m = c.g;
                    if (c.b > m) m = c.b;
                    return m;
            }
        }

        static bool PickChannel(MaskStats cs, MaskStats es, out int mode, out float cVal, out float eVal)
        {
            float[] c = { cs.m, cs.r, cs.g, cs.b, cs.a };
            float[] e = { es.m, es.r, es.g, es.b, es.a };
            // 先看 RGBmax（黑白遮罩最常用）：分离度够大就直接用
            if (Mathf.Abs(c[0] - e[0]) >= 24f)
            {
                mode = 0; cVal = c[0]; eVal = e[0];
                return true;
            }
            // RGBmax 分离不开时逐通道找（R/G/B 优先，alpha 放最后）
            int best = -1;
            float bestSep = 24f;
            for (int i = 1; i < 5; i++)
            {
                float sep = Mathf.Abs(c[i] - e[i]);
                if (sep > bestSep) { bestSep = sep; best = i; }
            }
            if (best < 0)
            {
                mode = 0; cVal = c[0]; eVal = e[0];
                return false;
            }
            mode = best; cVal = c[best]; eVal = e[best];
            return true;
        }

        static void LogSuccess(string src, int mw, int mh, int bw, int bh, bool inverted, bool flip,
                               float cov, Vector2 lensCenter, Vector2 lensMin, Vector2 lensMax,
                               float cw, float ch, string note)
        {
            LogOnce(_baseKey, "采样成功 scope=" + ResolveScopeName(null) + " src=" + src
                + " mode=" + _scopeMode + " tex=" + mw + "x" + mh + " sample=" + bw + "x" + bh
                + " fov=" + _capturedFov.ToString("0.0") + " zoom=" + ReadZoomNorm().ToString("0.00")
                + " inv=" + inverted + " flipY=" + flip
                + " cov=" + (cov * 100f).ToString("0.0") + "% " + note
                + " lens=" + Mathf.RoundToInt(lensMin.x) + "," + Mathf.RoundToInt(lensMin.y)
                + "-" + Mathf.RoundToInt(lensMax.x) + "," + Mathf.RoundToInt(lensMax.y)
                + " canvas=" + Mathf.RoundToInt(cw) + "x" + Mathf.RoundToInt(ch)
                + " " + _stageInfo);
        }

        static Color32 SampleRaw(Color32[] px, int w, int h, float u, float v, bool rawYUp)
        {
            int x = Mathf.Clamp((int)(u * w), 0, w - 1);
            int y = rawYUp ? Mathf.Clamp((int)((1f - v) * h), 0, h - 1)
                           : Mathf.Clamp((int)(v * h), 0, h - 1);
            return px[y * w + x];
        }

        static void Accum(ref MaskStats s, Color32 c)
        {
            s.r += c.r; s.g += c.g; s.b += c.b; s.a += c.a;
            int m = c.r;
            if (c.g > m) m = c.g;
            if (c.b > m) m = c.b;
            s.m += m;
        }

        static MaskStats Finish(MaskStats s, int n)
        {
            if (n > 0)
            {
                float inv = 1f / n;
                s.r *= inv; s.g *= inv; s.b *= inv; s.a *= inv; s.m *= inv;
            }
            return s;
        }

        static MaskStats SamplePatchStats(Color32[] px, int w, int h, float u, float v, bool rawYUp)
        {
            var s = new MaskStats();
            int n = 0;
            float du = 0.03f, dv = 0.03f;
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    var c = SampleRaw(px, w, h, Mathf.Clamp01(u + i * du * 0.5f), Mathf.Clamp01(v + j * dv * 0.5f), rawYUp);
                    Accum(ref s, c); n++;
                }
            return Finish(s, n);
        }

        static MaskStats SampleCornersStats(Color32[] px, int w, int h, bool rawYUp)
        {
            var s = new MaskStats();
            int n = 0;
            float[] us = { 0.015f, 0.985f };
            float[] vs = { 0.02f, 0.98f };
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    var c = SampleRaw(px, w, h, us[i], vs[j], rawYUp);
                    Accum(ref s, c); n++;
                }
            return Finish(s, n);
        }

        static MaskBitmap BuildBitmap(Color32[] px, int bw, int bh, bool flipY, bool normal, int mode, float cut)
        {
            var bmp = new MaskBitmap { w = bw, h = bh, bits = new byte[bw * bh] };
            for (int iy = 0; iy < bh; iy++)
            {
                float v = (iy + 0.5f) / bh;      // 画布 y 向下
                for (int ix = 0; ix < bw; ix++)
                {
                    float u = (ix + 0.5f) / bw;
                    int rx = Mathf.Clamp((int)(u * bw), 0, bw - 1);
                    int ry = flipY ? Mathf.Clamp((int)((1f - v) * bh), 0, bh - 1)
                                   : Mathf.Clamp((int)(v * bh), 0, bh - 1);
                    int lum = Intensity(px[ry * bw + rx], mode);   // px 已缩采样到 bw×bh
                    bool inside = normal ? lum >= cut : lum < cut;
                    bmp.bits[iy * bw + ix] = inside ? (byte)1 : (byte)0;
                }
            }
            return bmp;
        }

        static bool BitmapBounds(MaskBitmap bmp, float cw, float ch, out Vector2 bmin, out Vector2 bmax, out float cov)
        {
            bmin = new Vector2(float.MaxValue, float.MaxValue);
            bmax = new Vector2(float.MinValue, float.MinValue);
            int inside = 0;
            float sx = cw / bmp.w, sy = ch / bmp.h;
            for (int iy = 0; iy < bmp.h; iy++)
            {
                for (int ix = 0; ix < bmp.w; ix++)
                {
                    if (bmp.bits[iy * bmp.w + ix] == 0) continue;
                    inside++;
                    // 按采样格子的外沿取包围盒，避免内沿用整格导致实际矩形少一圈（约 8~16px）
                    float x0 = ix * sx, x1 = (ix + 1) * sx;
                    float y0 = iy * sy, y1 = (iy + 1) * sy;
                    if (x0 < bmin.x) bmin.x = x0;
                    if (x1 > bmax.x) bmax.x = x1;
                    if (y0 < bmin.y) bmin.y = y0;
                    if (y1 > bmax.y) bmax.y = y1;
                }
            }
            cov = inside / (float)(bmp.w * bmp.h);
            return inside > 0;
        }
    }
}
#endif