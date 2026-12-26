// GsEnv.cs — 视觉页：客户端环境与画面调节
// 已做性能优化：
//   · 所有写入都做「值变化/漂移检查」，不再每帧无脑写 RenderSettings / 天气 / 天空亮度 / 灯光
//   · 删掉了每帧遍历全部 Light 的静态光源增强（vLightOn 现在归 GsTint 的静态物体上色用）
//   · 夜间模式不再是全屏调色/压暗环境光（vNight 归 GsTint 的模型上色用），后处理只在 vPostOn 时挂一次 Blit
//   · Tick 只做战局进出状态切换，实际应用集中在 LateTick；天气控制器每帧重写用 postfix 只补写漂移项
// 所有改动在关闭开关、离开战局（GsWorld.InRaid=false）或 ResetAll() 时还原；离开战局自动清缓存。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsEnv
    {
        public static void Init() { }
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
        public static void LateTick() { }
        public static void ResetAll() { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Weather;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UObject = UnityEngine.Object;

namespace Gamesense.UI
{
    public static class GsEnv
    {
        // ---------------------------------------------------------------- 菜单值
        static bool PostOn { get { try { return GsVars.B("vPostOn", false); } catch { return false; } } }
        static float BrightVal { get { try { return Mathf.Clamp(GsVars.F("vBright", 100f), 50f, 200f); } catch { return 100f; } } }
        static float ContrastVal { get { try { return Mathf.Clamp(GsVars.F("vContrast", 100f), 50f, 200f); } catch { return 100f; } } }
        static float SatVal { get { try { return Mathf.Clamp(GsVars.F("vSat", 100f), 0f, 200f); } catch { return 100f; } } }
        static float LiftVal { get { try { return Mathf.Clamp(GsVars.F("vLift", 0f), 0f, 100f); } catch { return 0f; } } }

        static bool TimeOn { get { try { return GsVars.B("vTimeOn", false); } catch { return false; } } }
        static float TimeVal { get { try { return Mathf.Clamp(GsVars.F("vTime", 12f), 0f, 23.999f); } catch { return 12f; } } }

        static bool FogOn { get { try { return GsVars.B("vFogOn", false); } catch { return false; } } }
        static float FogVal { get { try { return Mathf.Clamp(GsVars.F("vFog", 50f), 0f, 100f); } catch { return 50f; } } }
        static float FogFactor => Mathf.Clamp(FogVal / 50f, 0f, 2.5f);
        static bool CloudOn { get { try { return GsVars.B("vCloudOn", false); } catch { return false; } } }
        static float CloudVal { get { try { return Mathf.Clamp(GsVars.F("vCloud", 50f), 0f, 100f); } catch { return 50f; } } }
        static bool RainOn { get { try { return GsVars.B("vRainOn", false); } catch { return false; } } }
        static float RainVal { get { try { return Mathf.Clamp(GsVars.F("vRain", 0f), 0f, 100f); } catch { return 0f; } } }

        static bool AmbOn { get { try { return GsVars.B("vAmbOn", false); } catch { return false; } } }
        static float AmbPow { get { try { return Mathf.Clamp(GsVars.F("vAmbPow", 130f), 50f, 300f); } catch { return 130f; } } }

        // 夜间模式：全画面（所有模型/场景）统一染色；静态物体上色：只染静态场景几何体
        static bool NightOn { get { try { return GsVars.B("vNight", false); } catch { return false; } } }
        static float NightStr { get { try { return Mathf.Clamp(GsVars.F("vNightPow", 60f) / 100f, 0f, 1f); } catch { return 0.6f; } } }
        static bool StaticOn { get { try { return GsVars.B("vLightOn", false); } catch { return false; } } }
        static float StaticStr { get { try { return Mathf.Clamp(GsVars.F("vLightPow", 60f) / 100f, 0f, 1f); } catch { return 0.6f; } } }

        // 更明亮的室内（BrighterInteriors）：缩放室内假阴影（StencilShadow.Ambient）的不透明度
        static bool IndoorOn { get { try { return GsVars.B("vIndoorOn", false); } catch { return false; } } }
        static float IndoorStr { get { try { return Mathf.Clamp(GsVars.F("vIndoor", 75f) / 100f, 0f, 1f); } catch { return 0.75f; } } }
        static float IndoorFactor { get { return IndoorOn ? IndoorStr : 1f; } }

        static Color ParseCol(string key, string defHex)
        {
            try
            {
                string s = GsVars.Col(key, defHex);
                if (!string.IsNullOrEmpty(s))
                {
                    if (s[0] != '#') s = "#" + s;
                    Color c;
                    if (ColorUtility.TryParseHtmlString(s, out c)) return c;
                }
            }
            catch { }
            Color d;
            if (ColorUtility.TryParseHtmlString(defHex, out d)) return d;
            return Color.white;
        }
        static Color NightCol { get { return ParseCol("vNightColor", "#3D8BFF"); } }
        static Color StaticCol { get { return ParseCol("vLightColor", "#FF7A45"); } }

        // ---------------------------------------------------------------- 公共
        static int _frame = -1;
        static Camera _cam;
        static bool _inRaid;
        static float _nextLog;
        static bool _logTimeErr, _logPostErr, _logPatchErr, _logIndoorErr;

        static void LogWarnOnce(ref bool flag, string msg)
        {
            if (flag) return;
            flag = true;
            Debug.LogWarning("[Gamesense] 视觉环境：" + msg);
        }

        static Camera Cam()
        {
            if (_frame == Time.frameCount && _cam != null) return _cam;
            _frame = Time.frameCount;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }

        public static void Init() { }

        public static void Install(object harmonyObj)
        {
            var harmony = harmonyObj as Harmony;
            if (harmony == null || _patched) return;
            _patched = true;
            var postTod = typeof(GsEnv).GetMethod(nameof(TodFixedPostfix), BindingFlags.Static | BindingFlags.NonPublic);
            var postWeather = typeof(GsEnv).GetMethod(nameof(WeatherLatePostfix), BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                var m = AccessTools.Method(typeof(TOD_Time), "FixedUpdate");
                if (m != null && postTod != null)
                {
                    harmony.Patch(m, postfix: new HarmonyMethod(postTod));
                    Debug.Log("[Gamesense] 视觉环境：TOD_Time.FixedUpdate 补丁已挂");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "TOD 补丁失败 " + e.Message); }
            try
            {
                var m = AccessTools.Method(typeof(WeatherControllerMono), "LateUpdate");
                if (m != null && postWeather != null)
                {
                    harmony.Patch(m, postfix: new HarmonyMethod(postWeather));
                    Debug.Log("[Gamesense] 视觉环境：WeatherControllerMono.LateUpdate 补丁已挂");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "天气补丁失败 " + e.Message); }
            try
            {
                var m = AccessTools.Method(typeof(WeatherControllerRs), "LateUpdate");
                if (m != null && postWeather != null) harmony.Patch(m, postfix: new HarmonyMethod(postWeather));
            }
            catch { }
            try
            {
                var m = AccessTools.Method(typeof(EFT.Weather.TODSkySimple), "Update");
                var pre = typeof(GsEnv).GetMethod(nameof(SkySimpleUpdatePrefix), BindingFlags.Static | BindingFlags.NonPublic);
                if (m != null && pre != null)
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(pre));
                    Debug.Log("[Gamesense] 视觉环境：TODSkySimple.Update 补丁已挂");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "天空时间补丁失败 " + e.Message); }
            try
            {
                var m = AccessTools.Method(typeof(FogRemapDataV2), "RemapFogValue");
                var pre = typeof(GsEnv).GetMethod(nameof(FogRemapPrefix), BindingFlags.Static | BindingFlags.NonPublic);
                if (m != null && pre != null)
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(pre));
                    Debug.Log("[Gamesense] 视觉环境：FogRemapDataV2.RemapFogValue 补丁已挂");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "雾效补丁失败 " + e.Message); }
            try
            {
                var mAdd = AccessTools.Method(typeof(global::AmbientLight), "AddStencilShadow");
                var postAdd = typeof(GsEnv).GetMethod(nameof(IndoorAddPostfix), BindingFlags.Static | BindingFlags.NonPublic);
                if (mAdd != null && postAdd != null)
                {
                    harmony.Patch(mAdd, postfix: new HarmonyMethod(postAdd));
                    Debug.Log("[Gamesense] 视觉环境：AmbientLight.AddStencilShadow 补丁已挂（更明亮的室内）");
                }
                else
                {
                    LogWarnOnce(ref _logPatchErr, "未找到 AmbientLight.AddStencilShadow，室内阴影功能不可用");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "室内阴影添加补丁失败 " + e.Message); }
            try
            {
                var mRemove = AccessTools.Method(typeof(global::AmbientLight), "RemoveStencilShadow");
                var postRemove = typeof(GsEnv).GetMethod(nameof(IndoorRemovePostfix), BindingFlags.Static | BindingFlags.NonPublic);
                if (mRemove != null && postRemove != null)
                {
                    harmony.Patch(mRemove, postfix: new HarmonyMethod(postRemove));
                    Debug.Log("[Gamesense] 视觉环境：AmbientLight.RemoveStencilShadow 补丁已挂（更明亮的室内）");
                }
                else
                {
                    LogWarnOnce(ref _logPatchErr, "未找到 AmbientLight.RemoveStencilShadow，室内阴影功能不可用");
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logPatchErr, "室内阴影移除补丁失败 " + e.Message); }
        }

        static bool _patched;
        static float _nextTodEnforce;

        // ---- 更明亮的室内（BrighterInteriors 移植）：跟踪 StencilShadow 原始 Ambient ----
        static readonly Dictionary<global::StencilShadow, Color> _indoorOrig = new Dictionary<global::StencilShadow, Color>();
        static float _indoorLastFactor = -1f;

        // 原 mod 是 shadow.Ambient *= ShadowOpacity，RGBA 四个通道都要一起缩放
        static Color ScaleShadowColor(Color c, float m)
        {
            return new Color(c.r * m, c.g * m, c.b * m, c.a * m);
        }

        static void IndoorAddPostfix(global::StencilShadow shadow)
        {
            try
            {
                if (shadow == null) return;
                Color orig;
                if (!_indoorOrig.TryGetValue(shadow, out orig))
                {
                    orig = shadow.Ambient;
                    _indoorOrig[shadow] = orig;
                }
                if (_inRaid)
                {
                    float factor = IndoorFactor;
                    if (factor < 0.9995f) shadow.Ambient = ScaleShadowColor(orig, factor);
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logIndoorErr, "记录室内阴影失败 " + e.Message); }
        }

        static void IndoorRemovePostfix(global::StencilShadow shadow)
        {
            try
            {
                if (shadow == null) return;
                Color orig;
                if (_indoorOrig.TryGetValue(shadow, out orig))
                {
                    try { shadow.Ambient = orig; } catch { }
                    _indoorOrig.Remove(shadow);
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logIndoorErr, "还原室内阴影失败 " + e.Message); }
        }

        static void ApplyIndoor()
        {
            float factor = IndoorFactor;
            if (Mathf.Abs(factor - _indoorLastFactor) < 0.0005f) return;
            _indoorLastFactor = factor;
            if (_indoorOrig.Count == 0) return;
            try
            {
                foreach (var kv in _indoorOrig)
                {
                    try
                    {
                        var sh = kv.Key;
                        if (sh != null) sh.Ambient = ScaleShadowColor(kv.Value, factor);
                    }
                    catch { }
                }
            }
            catch (Exception e) { LogWarnOnce(ref _logIndoorErr, "应用室内阴影失败 " + e.Message); }
        }

        static void RestoreIndoor()
        {
            try
            {
                foreach (var kv in _indoorOrig)
                {
                    try
                    {
                        var sh = kv.Key;
                        if (sh != null) sh.Ambient = kv.Value;
                    }
                    catch { }
                }
            }
            catch { }
            _indoorOrig.Clear();
            _indoorLastFactor = -1f;
        }

        static void TodFixedPostfix()
        {
            if (!_inRaid || !TimeOn || !_timeCaptured) return;
            float now = Time.unscaledTime;
            if (now < _nextTodEnforce) return;
            _nextTodEnforce = now + 0.5f;
            try { EnforceTime(); } catch { }
        }

        static void WeatherLatePostfix()
        {
            try
            {
                if (!_inRaid) return;
                if (TimeOn) PushSkyCycle(TimeVal);
                // EFT 的天气控制器可能会在 LateUpdate 重写环境光/天空亮度，这里只补写被它改掉的部分
                if (_ambApplied) ApplyAmbientNow();
                if (_skyBrightApplied) ApplySkyBrightNow();
            }
            catch { }
        }

        static void SkySimpleUpdatePrefix()
        {
            try
            {
                if (!_inRaid || !TimeOn) return;
                PushSkyCycle(TimeVal);
            }
            catch { }
        }

        static float _nextSkyLog;
        static void PushSkyCycle(float hour)
        {
            var sky = TODSkyProvider.Instance;
            if (sky == null) return;
            var cyc = sky.Cycle;
            if (cyc == null) return;
            if (Mathf.Abs(cyc.Hour - hour) > 0.0005f) cyc.Hour = hour;
            if (Time.unscaledTime >= _nextSkyLog)
            {
                _nextSkyLog = Time.unscaledTime + 5f;
                Vector3 sd = Vector3.zero; bool day = false;
                try { sd = sky.SunDirection; } catch { }
                try { day = sky.IsDay; } catch { }
                Debug.Log("[Gamesense] 视觉环境：TODSky Cycle.Hour=" + cyc.Hour.ToString("0.0")
                          + " SunDir=" + sd.ToString("0.00") + " IsDay=" + day);
            }
        }

        static bool FogRemapPrefix(ref float fog)
        {
            try
            {
                if (_inRaid && FogOn) fog *= FogFactor;
            }
            catch { }
            return true;
        }

        // ---------------------------------------------------------------- 主循环

        static bool InWorld { get { try { return GsWorld.InRaid || GsWorld.InHideout; } catch { return false; } } }

        public static void Tick(float dt)
        {
            // 只做状态切换，避免 Update/LateUpdate 重复应用
            bool inRaid = InWorld;
            if (!inRaid)
            {
                if (_inRaid) ResetAll();
                return;
            }
            if (!_inRaid) _inRaid = true;
        }

        public static void LateTick()
        {
            bool inRaid = InWorld;
            if (!inRaid) { if (_inRaid) ResetAll(); return; }
            if (!_inRaid) _inRaid = true;

            ApplyTime();
            ApplyWeather();
            ApplyWorld();
            ApplyIndoor();
            ApplyPostFx();
        }

        public static void ResetAll()
        {
            _inRaid = false;
            RestoreTime();
            RestoreWeather();
            RestoreAmbient();
            RestoreSkyBright();
            RestoreIndoor();
            DisablePostFx();
            _cam = null;
            _wc = null;
            _tod = null;
            _todCtl = null;
            _todCtlCaptured = false;
            _timeCaptured = false;
            _timeGdt = null;
            _rsCaptured = false;
            _nextTodEnforce = 0f;
            try { GsTint.ResetAll(); } catch { }
        }

        // ---------------------------------------------------------------- 自定义后处理 Shader
        // 后处理 / 夜间模式 / 静态物体上色都走同一个轻量全屏 Blit（GsVisualFX），不再重画场景物体。

        static Material _postMat;
        static bool _postShaderTried, _fxLogOnce;
        static float _lastBright = -1f, _lastContrast = -1f, _lastSat = -1f, _lastLift = -1f;
        static float _lastNightStr = -1f, _lastStaticStr = -1f, _lastMaskOn = -1f;
        static Color _lastNightCol, _lastStaticCol;
        static Texture _lastMaskTex;
        static Camera _fxCam;
        static CommandBuffer _fxBuf;
        static int _fxTmpId;
        static int _fxW, _fxH;

        static void DisablePostFx()
        {
            if (_fxCam != null && _fxBuf != null)
            {
                try { _fxCam.RemoveCommandBuffer(CameraEvent.AfterEverything, _fxBuf); } catch { }
            }
            _fxBuf = null;
            _fxCam = null;
            _fxW = _fxH = 0;
            _lastBright = _lastContrast = _lastSat = _lastLift = -1f;
            _lastNightStr = _lastStaticStr = _lastMaskOn = -1f;
            _lastMaskTex = null;
        }

        /// <summary>
        /// 48982 使用 RenderStack 自定义渲染，挂 MonoBehaviour.OnRenderImage 不会被调用；
        /// 改成往主相机 AfterEverything 挂 CommandBuffer：最终画面 → 临时 RT（跑 VisualFX）→ 写回。
        /// </summary>
        static void EnsureFxBuffer(Camera cam)
        {
            if (cam == null || _postMat == null) return;
            int w = Mathf.Max(1, cam.pixelWidth);
            int h = Mathf.Max(1, cam.pixelHeight);
            bool same = false;
            try { same = _fxCam == cam && _fxBuf != null && _fxW == w && _fxH == h; } catch { }
            if (same) return;
            if (_fxCam != null && _fxBuf != null)
            {
                try { _fxCam.RemoveCommandBuffer(CameraEvent.AfterEverything, _fxBuf); } catch { }
            }
            try
            {
                if (_fxTmpId == 0) _fxTmpId = Shader.PropertyToID("_GsFxTemp");
                var buf = new CommandBuffer { name = "Gamesense.VisualFX" };
                // 48982 的 RenderStack 相机目标是 HDR 线性色；临时 RT 必须也是 HDR（RGBAHalf），
                // 用 ARGB32 会把 >1 的高光截断，后面经过游戏色调映射就变成整屏灰白。
                buf.GetTemporaryRT(_fxTmpId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                buf.Blit(BuiltinRenderTextureType.CameraTarget, _fxTmpId, _postMat, 0);
                buf.Blit(_fxTmpId, BuiltinRenderTextureType.CameraTarget);
                buf.ReleaseTemporaryRT(_fxTmpId);
                cam.AddCommandBuffer(CameraEvent.AfterEverything, buf);
                _fxCam = cam;
                _fxBuf = buf;
                _fxW = w; _fxH = h;
                if (!_fxLogOnce)
                {
                    _fxLogOnce = true;
                    Debug.Log("[Gamesense] 视觉环境：全屏后处理命令缓冲已挂到相机 " + cam.name
                              + "（" + cam.pixelWidth + "x" + cam.pixelHeight + "）");
                }
            }
            catch (Exception e)
            {
                _fxCam = null; _fxBuf = null; _fxW = _fxH = 0;
                LogWarnOnce(ref _logPostErr, "挂全屏后处理命令缓冲失败 " + e.Message);
            }
        }

        static void ApplyPostFx()
        {
            bool post = PostOn;
            bool night = NightOn && NightStr > 0.003f;
            bool stat = StaticOn && StaticStr > 0.003f;
            if (!post && !night && !stat)
            {
                try { GsTint.Tick(false); } catch { }
                DisablePostFx();
                return;
            }

            var cam = Cam();
            if (cam == null) return;

            if (_postMat == null && !_postShaderTried)
            {
                try
                {
                    var sh = GsChams.GetBundleShader("Gamesense/VisualFX");
                    if (sh != null) { _postMat = new Material(sh); _postShaderTried = true; }
                }
                catch (Exception e) { LogWarnOnce(ref _logPostErr, "创建后处理材质失败 " + e.Message); }
            }
            if (_postMat == null) return;

            float bright = post ? BrightVal / 100f : 1f;
            float contrast = post ? ContrastVal / 100f : 1f;
            float sat = post ? SatVal / 100f : 1f;
            float lift = post ? LiftVal / 100f : 0f;
            float nightStr = night ? NightStr : 0f;
            float statStr = stat ? StaticStr : 0f;
            Color nightCol = NightCol;
            Color statCol = StaticCol;
            if (Mathf.Abs(bright - _lastBright) > 0.0005f || Mathf.Abs(contrast - _lastContrast) > 0.0005f
                || Mathf.Abs(sat - _lastSat) > 0.0005f || Mathf.Abs(lift - _lastLift) > 0.0005f)
            {
                try
                {
                    _postMat.SetFloat("_Brightness", bright);
                    _postMat.SetFloat("_Contrast", contrast);
                    _postMat.SetFloat("_Saturation", sat);
                    _postMat.SetFloat("_Lift", lift * 0.35f);
                    _lastBright = bright; _lastContrast = contrast; _lastSat = sat; _lastLift = lift;
                }
                catch (Exception e) { LogWarnOnce(ref _logPostErr, "更新后处理参数失败 " + e.Message); }
            }
            if (Mathf.Abs(nightStr - _lastNightStr) > 0.0005f || nightCol != _lastNightCol)
            {
                try
                {
                    _postMat.SetColor("_NightColor", new Color(nightCol.r, nightCol.g, nightCol.b, 1f));
                    _postMat.SetFloat("_NightStrength", nightStr);
                    _lastNightCol = nightCol; _lastNightStr = nightStr;
                }
                catch (Exception e) { LogWarnOnce(ref _logPostErr, "更新夜间模式参数失败 " + e.Message); }
            }

            // 夜间模式与静态物体上色都用动态对象遮罩排除人物/尸体/物品/武器
            bool needMask = night || stat;
            try { GsTint.Tick(needMask); } catch { }
            Texture maskTex = needMask && GsTint.MaskTex != null ? (Texture)GsTint.MaskTex : Texture2D.blackTexture;
            float maskOn = needMask && GsTint.MaskTex != null ? 1f : 0f;
            if (Mathf.Abs(statStr - _lastStaticStr) > 0.0005f || statCol != _lastStaticCol
                || maskTex != _lastMaskTex || Mathf.Abs(maskOn - _lastMaskOn) > 0.5f)
            {
                try
                {
                    _postMat.SetColor("_StaticColor", new Color(statCol.r, statCol.g, statCol.b, 1f));
                    _postMat.SetFloat("_StaticStrength", statStr);
                    _postMat.SetTexture("_MaskTex", maskTex);
                    _postMat.SetFloat("_MaskOn", maskOn);
                    _lastStaticCol = statCol; _lastStaticStr = statStr;
                    _lastMaskTex = maskTex; _lastMaskOn = maskOn;
                }
                catch (Exception e) { LogWarnOnce(ref _logPostErr, "更新静态物体上色参数失败 " + e.Message); }
            }

            EnsureFxBuffer(cam);
        }

        // ---------------------------------------------------------------- 客户端时间（TOD_Time / GameDateTime）

        static TOD_Time _tod;
        static float _nextTodFind;
        static bool _timeCaptured;
        static GameDateTime _timeGdt;
        static DateTime _origStatedGame;
        static DateTime _origStatedReal;
        static float _origFactor = 1f;
        static bool _origLocked;
        static bool _origLockCurrent;
        static DateTime _baseDate;
        static float _appliedHour = -999f;

        static DateTime ToSys(Il2CppSystem.DateTime d) { return new DateTime(d.Ticks); }
        static Il2CppSystem.DateTime ToIl(DateTime d) { return new Il2CppSystem.DateTime(d.Ticks); }

        static GameDateTime GetGameDateTime()
        {
            if (_tod == null && Time.unscaledTime >= _nextTodFind)
            {
                _nextTodFind = Time.unscaledTime + 2f;
                try { _tod = UObject.FindObjectOfType<TOD_Time>(); } catch { _tod = null; }
            }
            if (_tod != null)
            {
                try { var g = _tod.GameDateTime; if (g != null) return g; } catch { }
            }
            try
            {
                var sky = TODSkyProvider.Instance;
                if (sky != null)
                {
                    var ct = sky.CurrentTime;
                    if (ct != null) return ct.GameDateTime;
                }
            }
            catch { }
            return null;
        }

        static void ApplyTime()
        {
            if (!TimeOn)
            {
                if (_timeCaptured) RestoreTime();
                return;
            }
            if (!_timeCaptured)
            {
                var gdt = GetGameDateTime();
                if (gdt == null) return;
                try
                {
                    _baseDate = ToSys(gdt.StatedGameDateTime);
                    _origStatedGame = _baseDate;
                    _origStatedReal = ToSys(gdt.StatedRealDateTime);
                    _origFactor = gdt.TimeFactor > 0f ? gdt.TimeFactor : 1f;
                    _origLocked = gdt.Locked;
                    _origLockCurrent = _tod != null && _tod.LockCurrentTime;
                    _timeGdt = gdt;
                    _timeCaptured = true;
                    _appliedHour = -999f;
                    _nextTodEnforce = 0f;
                }
                catch (Exception e)
                {
                    LogWarnOnce(ref _logTimeErr, "初始化客户端时间失败 " + e.Message);
                    return;
                }
            }

            float hour = TimeVal;
            if (Mathf.Abs(hour - _appliedHour) < 0.001f) return;
            ApplyTimeHour(hour);
        }

        static void ApplyTimeHour(float hour)
        {
            var gdt = GetGameDateTime();
            if (gdt == null) return;
            try
            {
                if (_tod != null) _tod.LockCurrentTime = true;
                var baseDt = _baseDate == default(DateTime) ? ToSys(gdt.StatedGameDateTime) : _baseDate;
                var target = baseDt.Date.AddHours(hour);
                gdt.ResetForce(ToIl(target));
                gdt.Lock();
                _timeGdt = gdt;
                _appliedHour = hour;
                PushSkyCycle(hour);
                if (_timeCaptured && Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 10f;
                    Debug.Log("[Gamesense] 视觉环境：客户端时间已设为 " + hour.ToString("0.0") + "h（仅本机）");
                }
            }
            catch (Exception e)
            {
                LogWarnOnce(ref _logTimeErr, "设置客户端时间失败 " + e.Message);
            }
        }

        /// <summary>FixedUpdate 后兜底：防止游戏把时间锚点写回去</summary>
        static void EnforceTime()
        {
            if (!_timeCaptured || !TimeOn) return;
            var gdt = GetGameDateTime();
            if (gdt == null) return;
            try
            {
                float hour = TimeVal;
                var baseDt = _baseDate == default(DateTime) ? ToSys(gdt.StatedGameDateTime) : _baseDate;
                var target = baseDt.Date.AddHours(hour);
                DateTime cur = ToSys(gdt.StatedGameDateTime);
                bool drift = Math.Abs((cur - target).TotalMinutes) > 0.5;
                if (!gdt.Locked || drift)
                {
                    if (_tod != null) _tod.LockCurrentTime = true;
                    gdt.ResetForce(ToIl(target));
                    gdt.Lock();
                }
            }
            catch { }
        }

        static void RestoreTime()
        {
            if (!_timeCaptured) { _appliedHour = -999f; return; }
            _timeCaptured = false;
            try
            {
                if (_tod != null) _tod.LockCurrentTime = _origLockCurrent;
            }
            catch { }
            try
            {
                var gdt = GetGameDateTime();
                if (gdt == null) gdt = _timeGdt;
                if (gdt != null)
                {
                    gdt.Unlock();
                    double elapsed = Math.Max(0.0, (DateTime.UtcNow - _origStatedReal).TotalSeconds);
                    var nowGame = _origStatedGame.AddSeconds(elapsed * Math.Max(0.01f, _origFactor));
                    try { gdt.Reset(ToIl(nowGame), ToIl(DateTime.UtcNow), Math.Max(0.01f, _origFactor)); }
                    catch { try { gdt.ResetForce(ToIl(nowGame)); } catch { } }
                    if (_origLocked) { try { gdt.Lock(); } catch { } }
                }
            }
            catch { }
            _timeGdt = null;
            _appliedHour = -999f;
            try
            {
                var sky = TODSkyProvider.Instance;
                if (sky != null && sky.Cycle != null)
                {
                    float h = (float)DateTime.Now.TimeOfDay.TotalHours;
                    try { var g = GetGameDateTime(); if (g != null) h = (float)ToSys(g.StatedGameDateTime).TimeOfDay.TotalHours; } catch { }
                    sky.Cycle.Hour = h;
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- 天气 / 云雨控制
        // 不碰 WeatherDebug / 不替换 backendWeatherCurve（旧版那样会把天气系统拖进调试路径导致异常掉帧且不生效）。
        // 直接改当前后端天气曲线 WeatherCurveBase 的 cloudinessCurve / rainCurve 为常量曲线，天气控制器每帧自然采样。

        class CurveState
        {
            public WeatherCurveBase Curve;
            public AnimationCurve OrigCloud;
            public AnimationCurve OrigRain;
            public AnimationCurve ConstCloud;
            public AnimationCurve ConstRain;
            public float AppliedCloud = -1f;
            public float AppliedRain = -1f;
        }

        static readonly List<CurveState> _curveStates = new List<CurveState>();
        static WeatherControllerMono _wc;
        static float _nextWdCheck;
        static float _lastWantCloud = -1f, _lastWantRain = -1f;
        static bool _logWxErr;
        static float _nextWxLog;

        static void ResolveWeather()
        {
            if (_wc == null)
            {
                try { _wc = UObject.FindObjectOfType<WeatherControllerMono>(); } catch { _wc = null; }
            }
        }

        static AnimationCurve MakeConstCurve(float v)
        {
            v = Mathf.Clamp01(v);
            try { return new AnimationCurve(new Keyframe(0f, v, 0f, 0f), new Keyframe(1f, v, 0f, 0f)); }
            catch { return null; }
        }

        static void AddCurve(List<WeatherCurveBase> found, WeatherCurveBase c)
        {
            if (c == null) return;
            for (int i = 0; i < found.Count; i++) if (found[i] == c) return;
            found.Add(c);
        }

        static void ResolveWeatherCurves(List<WeatherCurveBase> found)
        {
            found.Clear();
            try
            {
                var mono = UObject.FindObjectOfType<WeatherControllerMono>();
                if (mono != null)
                {
                    try { AddCurve(found, mono.backendWeatherCurve as WeatherCurveBase); } catch { }
                }
            }
            catch { }
            try
            {
                var rs = UObject.FindObjectOfType<WeatherControllerRs>();
                if (rs != null)
                {
                    try { AddCurve(found, rs._backendWeatherCurve as WeatherCurveBase); } catch { }
                }
            }
            catch { }
        }

        static readonly List<WeatherCurveBase> _foundCurves = new List<WeatherCurveBase>(4);

        static bool EnsureWeatherCurves()
        {
            ResolveWeatherCurves(_foundCurves);
            if (_foundCurves.Count == 0)
            {
                if (_curveStates.Count > 0) RestoreWeather();
                return false;
            }

            // 控制器/曲线换对象时：把新的曲线加进来，清掉已经失效的
            bool changed = false;
            for (int i = 0; i < _foundCurves.Count; i++)
            {
                var c = _foundCurves[i];
                bool has = false;
                for (int j = 0; j < _curveStates.Count; j++)
                {
                    if (_curveStates[j].Curve == c) { has = true; break; }
                }
                if (has) continue;
                try
                {
                    var st = new CurveState
                    {
                        Curve = c,
                        OrigCloud = c.cloudinessCurve,
                        OrigRain = c.rainCurve,
                    };
                    _curveStates.Add(st);
                    changed = true;
                }
                catch (Exception e) { LogWarnOnce(ref _logWxErr, "读取天气曲线失败 " + e.Message); }
            }
            for (int i = _curveStates.Count - 1; i >= 0; i--)
            {
                var st = _curveStates[i];
                bool alive = false;
                for (int j = 0; j < _foundCurves.Count; j++)
                {
                    if (_foundCurves[j] == st.Curve) { alive = true; break; }
                }
                if (!alive)
                {
                    RestoreCurveState(st);
                    _curveStates.RemoveAt(i);
                }
            }
            return changed || _curveStates.Count > 0;
        }

        static void RestoreCurveState(CurveState st)
        {
            if (st == null || st.Curve == null) return;
            try
            {
                if (st.AppliedCloud >= 0f && st.OrigCloud != null) st.Curve.cloudinessCurve = st.OrigCloud;
            }
            catch { }
            try
            {
                if (st.AppliedRain >= 0f && st.OrigRain != null) st.Curve.rainCurve = st.OrigRain;
            }
            catch { }
            st.AppliedCloud = st.AppliedRain = -1f;
        }

        static void ApplyWeather()
        {
            bool cloudOn = CloudOn, rainOn = RainOn;
            if (!cloudOn && !rainOn)
            {
                if (_curveStates.Count > 0) RestoreWeather();
                return;
            }
            float wantCloud = cloudOn ? Mathf.Clamp01(CloudVal / 100f) : -1f;
            float wantRain = rainOn ? Mathf.Clamp01(RainVal / 100f) : -1f;
            float now = Time.unscaledTime;
            bool changed = Mathf.Abs(wantCloud - _lastWantCloud) > 0.0005f || Mathf.Abs(wantRain - _lastWantRain) > 0.0005f;
            if (!changed && now < _nextWdCheck) return;
            _nextWdCheck = now + 1f;

            if (!EnsureWeatherCurves())
            {
                // 战局加载阶段天气控制器还没出来：记下本帧目标值，交给 1s 周期检查继续补挂，避免每帧 FindObjectOfType
                _lastWantCloud = wantCloud; _lastWantRain = wantRain;
                return;
            }

            for (int i = 0; i < _curveStates.Count; i++)
            {
                var st = _curveStates[i];
                if (st.Curve == null) continue;
                try
                {
                    if (cloudOn)
                    {
                        if (st.AppliedCloud < 0f || Mathf.Abs(st.AppliedCloud - wantCloud) > 0.0005f || st.Curve.cloudinessCurve != st.ConstCloud)
                        {
                            if (st.ConstCloud == null || Mathf.Abs(st.AppliedCloud - wantCloud) > 0.0005f)
                            {
                                st.ConstCloud = MakeConstCurve(wantCloud);
                                st.AppliedCloud = wantCloud;
                            }
                            if (st.ConstCloud != null) st.Curve.cloudinessCurve = st.ConstCloud;
                        }
                    }
                    else if (st.AppliedCloud >= 0f)
                    {
                        if (st.OrigCloud != null) st.Curve.cloudinessCurve = st.OrigCloud;
                        st.AppliedCloud = -1f;
                    }

                    if (rainOn)
                    {
                        if (st.AppliedRain < 0f || Mathf.Abs(st.AppliedRain - wantRain) > 0.0005f || st.Curve.rainCurve != st.ConstRain)
                        {
                            if (st.ConstRain == null || Mathf.Abs(st.AppliedRain - wantRain) > 0.0005f)
                            {
                                st.ConstRain = MakeConstCurve(wantRain);
                                st.AppliedRain = wantRain;
                            }
                            if (st.ConstRain != null) st.Curve.rainCurve = st.ConstRain;
                        }
                    }
                    else if (st.AppliedRain >= 0f)
                    {
                        if (st.OrigRain != null) st.Curve.rainCurve = st.OrigRain;
                        st.AppliedRain = -1f;
                    }
                }
                catch (Exception e) { LogWarnOnce(ref _logWxErr, "写入天气曲线失败 " + e.Message); }
            }

            _lastWantCloud = wantCloud;
            _lastWantRain = wantRain;
            if (Time.unscaledTime >= _nextWxLog)
            {
                _nextWxLog = Time.unscaledTime + 10f;
                if (cloudOn || rainOn)
                {
                    string extra = "";
                    try
                    {
                        if (rainOn) extra = " 雨中=" + RainController.IsCameraUnderRain + " 雨强=" + RainController.Intensity.ToString("0.00");
                    }
                    catch { }
                    Debug.Log("[Gamesense] 视觉环境：云=" + (cloudOn ? wantCloud.ToString("0.00") : "原样") + " 雨=" + (rainOn ? wantRain.ToString("0.00") : "原样") + "（曲线 " + _curveStates.Count + " 条）" + extra);
                }
            }
        }

        static void RestoreWeather()
        {
            for (int i = 0; i < _curveStates.Count; i++) RestoreCurveState(_curveStates[i]);
            _curveStates.Clear();
            _lastWantCloud = -1f; _lastWantRain = -1f;
            _nextWdCheck = 0f;
        }

        // ---------------------------------------------------------------- 环境光 / 天空亮度（RenderSettings + ToDController）

        static bool _rsCaptured;
        static AmbientMode _rsMode;
        static Color _rsSky, _rsEq, _rsGround, _rsAmbient;
        static float _rsIntensity;
        static bool _ambApplied;
        static Color _wantSky, _wantEq, _wantGround, _wantAmbient;

        static void CaptureRender()
        {
            if (_rsCaptured) return;
            _rsCaptured = true;
            _rsMode = RenderSettings.ambientMode;
            _rsSky = RenderSettings.ambientSkyColor;
            _rsEq = RenderSettings.ambientEquatorColor;
            _rsGround = RenderSettings.ambientGroundColor;
            _rsAmbient = RenderSettings.ambientLight;
            _rsIntensity = RenderSettings.ambientIntensity;
        }

        static Color ScaleCol(Color c, float m)
        {
            return new Color(c.r * m, c.g * m, c.b * m, c.a);
        }

        static bool ColNear(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.0008f && Mathf.Abs(a.g - b.g) < 0.0008f
                && Mathf.Abs(a.b - b.b) < 0.0008f && Mathf.Abs(a.a - b.a) < 0.0008f;
        }

        static void RestoreAmbient()
        {
            if (!_ambApplied) return;
            _ambApplied = false;
            try
            {
                RenderSettings.ambientMode = _rsMode;
                RenderSettings.ambientSkyColor = _rsSky;
                RenderSettings.ambientEquatorColor = _rsEq;
                RenderSettings.ambientGroundColor = _rsGround;
                RenderSettings.ambientLight = _rsAmbient;
                RenderSettings.ambientIntensity = _rsIntensity;
            }
            catch { }
        }

        static void ApplyAmbientNow()
        {
            if (!_ambApplied) return;
            try
            {
                if (RenderSettings.ambientMode != AmbientMode.Trilight) RenderSettings.ambientMode = AmbientMode.Trilight;
                if (!ColNear(RenderSettings.ambientSkyColor, _wantSky)) RenderSettings.ambientSkyColor = _wantSky;
                if (!ColNear(RenderSettings.ambientEquatorColor, _wantEq)) RenderSettings.ambientEquatorColor = _wantEq;
                if (!ColNear(RenderSettings.ambientGroundColor, _wantGround)) RenderSettings.ambientGroundColor = _wantGround;
                if (!ColNear(RenderSettings.ambientLight, _wantAmbient)) RenderSettings.ambientLight = _wantAmbient;
                if (Mathf.Abs(RenderSettings.ambientIntensity - _rsIntensity) > 0.0005f)
                    RenderSettings.ambientIntensity = _rsIntensity;
            }
            catch { }
        }

        // ---- 天空/散射亮度（ToDController.ScatteringBrightnessMultiplier）----
        static ToDController _todCtl;
        static bool _todCtlCaptured;
        static float _baseSkyBright = 1f;
        static float _wantSkyBright = 1f;
        static bool _skyBrightApplied;

        static void ApplySkyBright(bool on, float factor)
        {
            if (!on)
            {
                if (_skyBrightApplied) RestoreSkyBright();
                return;
            }
            if (_wc == null) ResolveWeather();
            if (_wc != null && _todCtl == null)
            {
                try { _todCtl = _wc._timeOfDayController; } catch { _todCtl = null; }
            }
            if (_todCtl == null) return;
            try
            {
                if (!_todCtlCaptured)
                {
                    _baseSkyBright = _todCtl.ScatteringBrightnessMultiplier;
                    _todCtlCaptured = true;
                }
                _wantSkyBright = _baseSkyBright * Mathf.Lerp(1f, factor, 0.7f);
                _skyBrightApplied = true;
                ApplySkyBrightNow();
            }
            catch { }
        }

        static void ApplySkyBrightNow()
        {
            if (!_skyBrightApplied || _todCtl == null) return;
            try
            {
                if (Mathf.Abs(_todCtl.ScatteringBrightnessMultiplier - _wantSkyBright) > 0.0002f)
                    _todCtl.ScatteringBrightnessMultiplier = _wantSkyBright;
            }
            catch { }
        }

        static void RestoreSkyBright()
        {
            if (!_skyBrightApplied) return;
            _skyBrightApplied = false;
            try
            {
                if (_todCtl != null) _todCtl.ScatteringBrightnessMultiplier = _baseSkyBright;
            }
            catch { }
            _todCtlCaptured = false;
        }

        // ---------------------------------------------------------------- 每帧世界覆盖

        static void ApplyWorld()
        {
            bool ambOn = AmbOn;
            if (ambOn)
            {
                CaptureRender();
                float m = Mathf.Clamp(AmbPow / 100f, 0.5f, 3f);
                _wantSky = ScaleCol(_rsSky, m);
                _wantEq = ScaleCol(_rsEq, m);
                _wantGround = ScaleCol(_rsGround, m);
                _wantAmbient = ScaleCol(_rsAmbient, m);
                _ambApplied = true;
                ApplyAmbientNow();
                ApplySkyBright(true, m);
            }
            else
            {
                RestoreAmbient();
                ApplySkyBright(false, 1f);
                _rsCaptured = false;
            }
        }
    }

    /// <summary>挂在主相机上的轻量后处理：读取 GsEnv 设置好的 Material 做一次 Blit。</summary>
    public class GsPostFxBehaviour : MonoBehaviour
    {
        public static Material Mat;

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (Mat == null)
            {
                Graphics.Blit(src, dst);
                return;
            }
            try { Graphics.Blit(src, dst, Mat); }
            catch { Graphics.Blit(src, dst); }
        }
    }
}
#endif