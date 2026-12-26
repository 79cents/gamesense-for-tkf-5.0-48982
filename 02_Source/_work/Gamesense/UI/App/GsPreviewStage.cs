// GsPreviewStage.cs — 交互式 ESP 预览的实时 3D 舞台
// 不克隆角色：优先借用游戏里现成的带蒙皮人物；没有时调用游戏自带的 PlayerModelView.Show(Profile)
// 让 PlayerModelLoader 按本地 Profile 加载真实角色本体（原骨架、原服装、原动画控制器），
// 再挂到独立离屏场景（Layer 30，远离地图坐标）由独立 Camera 渲染到 RenderTexture：
//   · 有可采样的真实 AnimationClip 时按片段驱动待机 / 行走 / 冲刺 / 瞄准 / 蹲姿 / 趴下；
//     没有时保留 MenuPlayerPoser / Animator 原生的待机动作
//   · 模型、骨骼、动作全部来自游戏本体，不是程序化假人
//   · 套用 Gamesense/Chams 材质，左侧一堵 3D 砖墙写深度：
//       墙后走 _HiddenColor（ZTest Always 透视），墙外走 _VisibleColor
//   · 关闭人物上色时恢复游戏原始材质（补独立舞台灯光）
//   · 对外提供所有骨骼世界坐标与屏幕投影，供 GsEspPreview 实时绘制 2D 框/骨骼/头圈/血条
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace Gamesense.UI
{
    public sealed class GsPreviewStage
    {
        public const int Layer = 30;
        public const float StageW = 300f, StageH = 476f;
        const float OriginY = -8000f;
        // 墙的右边缘平面（世界 X）：X 小于此值视为在墙后。
        // 0.09 时墙内占约 69%（偏多），改到 0.06：屏幕投影切在人物轮廓约 54% 处，左半墙内、右半墙外更接近对半
        public const float WallEdgeX = 0.06f;

        // 透视预览与自瞄预览共用同一个离屏舞台：两页不会同时显示，共用可避免争抢游戏模型
        static GsPreviewStage _shared;
        public static GsPreviewStage Shared
        {
            get
            {
                if (_shared == null) _shared = new GsPreviewStage();
                return _shared;
            }
        }
        public static void DisposeShared()
        {
            if (_shared == null) return;
            var s = _shared;
            _shared = null;
            try { s.Dispose(); } catch { }
        }

        public RenderTexture Texture { get; private set; }
        public bool HasModel => _modelAttached && Head != null;
        public Transform Pelvis, Spine1, Spine3, Neck, Head;
        public Transform LShoulder, RShoulder;
        public Transform LUpperArm, LForearm, LPalm;
        public Transform RUpperArm, RForearm, RPalm;
        public Transform LThigh, LShin, LFoot;
        public Transform RThigh, RShin, RFoot;
        public Transform HeadTop;

        readonly List<Renderer> _modelRenderers = new List<Renderer>();
        readonly List<Material[]> _origMats = new List<Material[]>();
        readonly List<SkinnedMeshRenderer> _chamsOverlays = new List<SkinnedMeshRenderer>();
        GameObject _rootGo, _holderGo, _modelGo, _camGo, _wallGo, _headTopGo;
        Transform _root, _holder, _model;
        Camera _cam;
        Animator _animator;

        Material _chamMat, _solidMat, _wallMat;
        Shader _chamShader, _solidShader, _fallbackShader;
        Renderer _wallRenderer;
        Texture2D _brickTex;
        bool _wantValid, _wantOn, _wantNoOccl, _wantShowVis, _wantShowHid;
        int _chamsMode = -1; // -1 未初始化 0 关闭 1 换材质 2 仅隐藏通道(叠加层)
        Color _wantVis, _wantHid;
        int _wantStyle;
        float _wantBright, _wantFill, _wantOutline, _wantPulse;
        float _t, _nextAttach, _animT;
        int _attachTries;
        bool _built, _modelAttached, _framed, _scaledOnce;
        int _frameWait;
        string _owner;
        bool _wallOn = true;
        GameObject _fallbackGo;
        bool _usingFallback;
        // 战局内没有 PlayerModelView 对象池时，直接调用游戏原生 PlayerModelLoader 加载真实人物模型
        EFT.UI.PlayerModelLoader _directLoader;
        GameObject _directLoaderRoot;
        bool _directLoadPending, _directLoadLogged;
        float _directLoadT0, _nextDirectTry;

        bool _boneLogged;
        bool _clipMode, _clipErrLogged;
        readonly Dictionary<string, AnimationClip> _clipMap = new Dictionary<string, AnimationClip>();
        readonly Dictionary<string, AnimationClip> _clipMapLower = new Dictionary<string, AnimationClip>();
        AnimationClip _clipIdle, _clipWalk, _clipWalkAlt, _clipSprint, _clipCrouch, _clipProne;
        GameObject _clipRootGo;
        Vector3 _clipRootPos0, _clipRootScale0;
        Quaternion _clipRootRot0;
        // 用 Unity 原生 PlayableGraph 播放真实 AnimationClip（SampleAnimation 在本版本缺 ICall，不能调用）
        Animator _clipAnim;
        PlayableGraph _clipGraph;
        bool _hasClipGraph;
        AnimationClip _clipActive;
        float _clipActiveTime = -1f;
        readonly List<Transform> _poseTs = new List<Transform>();
        readonly List<Vector3> _basePos = new List<Vector3>();
        readonly List<Quaternion> _baseRot = new List<Quaternion>();
        // 原生模型（不克隆，直接借游戏自己的对象渲染）
        GameObject _nativeGo;
        Transform _nativeOrigParent;
        Vector3 _nativeOrigPos, _nativeOrigScale, _modelStageScale;
        Quaternion _nativeOrigRot;
        bool _nativeOrigActive;
        readonly List<Transform> _nativeLayerTs = new List<Transform>();
        readonly List<int> _nativeLayerVals = new List<int>();
        readonly List<Renderer> _nativeTouchedR = new List<Renderer>();
        readonly List<bool> _nativeTouchedEn = new List<bool>();
        readonly List<Material[]> _nativeTouchedMats = new List<Material[]>();
        // 原生 Profile 加载（PlayerModelView.Show -> PlayerModelLoader 自己加载真实角色）
        bool _profileLoadPending, _nativeFromLoader, _loaderPickLogged, _loaderStartLogged, _loaderProfileWarned;
        float _profileLoadT0, _nextLoaderTry;
        EFT.UI.PlayerModelView _loaderView;
        GameObject _loaderViewGo;
        Transform _loaderOrigParent;
        Vector3 _loaderOrigPos, _loaderOrigScale;
        Quaternion _loaderOrigRot;
        bool _loaderOrigActive, _loaderOrigEnabled;
        // 片段驱动时暂时停掉会覆盖骨骼姿态的原生行为组件，恢复时还原
        readonly List<Behaviour> _clipOffBehaviours = new List<Behaviour>();
        readonly List<bool> _clipOffEnabled = new List<bool>();

        public GsPreviewStage()
        {
            Build();
        }

        // ---------- 构建 ----------
        void Build()
        {
            if (_built) return;
            _built = true;
            _fallbackShader = Shader.Find("Standard");
            if (_fallbackShader == null) _fallbackShader = Shader.Find("Unlit/Color");
            if (_fallbackShader == null) _fallbackShader = Shader.Find("Sprites/Default");
            _solidMat = MakeSolidMaterial();
            _brickTex = MakeBrickTexture();
            _wallMat = MakeWallMaterial();

            _rootGo = new GameObject("~GsEspPreviewStage");
            UnityEngine.Object.DontDestroyOnLoad(_rootGo);
            _rootGo.layer = Layer;
            _root = _rootGo.transform;
            _root.position = new Vector3(0f, OriginY, 0f);

            // 墙体：左侧竖墙，右边缘在 x = WallEdgeX，位于相机与模型之间
            _wallGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _wallGo.layer = Layer;
            var wc = _wallGo.GetComponent<Collider>();
            if (wc != null) UnityEngine.Object.Destroy(wc);
            _wallGo.transform.SetParent(_root, false);
            _wallGo.transform.localPosition = new Vector3(WallEdgeX - 0.48f, 1.08f, -0.42f);
            _wallGo.transform.localScale = new Vector3(0.96f, 2.30f, 0.12f);
            _wallRenderer = _wallGo.GetComponent<Renderer>();
            if (_wallRenderer != null) _wallRenderer.sharedMaterial = _wallMat;

            // 模型挂载点：面朝相机（-Z），模型由 AttachRealModel 克隆游戏内真实 Player
            _holderGo = new GameObject("ModelHolder");
            _holderGo.layer = Layer;
            _holder = _holderGo.transform;
            _holder.SetParent(_root, false);
            _holder.localPosition = Vector3.zero;
            _holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _holder.localScale = Vector3.one;

            // 只给 Layer 30 打光的舞台灯（不影响游戏主画面）
            MakeStageLight("PreviewKey", new Vector3(32f, 24f, 0f), 1.35f, new Color(1f, 0.97f, 0.93f));
            MakeStageLight("PreviewFill", new Vector3(18f, -48f, 0f), 0.62f, new Color(0.72f, 0.82f, 1f));
            MakeStageLight("PreviewRim", new Vector3(12f, 168f, 0f), 0.55f, new Color(0.65f, 0.78f, 1f));

            // 离屏相机
            Texture = new RenderTexture(600, 952, 24, RenderTextureFormat.ARGB32);
            Texture.name = "GsPreviewRT";
            Texture.antiAliasing = 2;
            Texture.filterMode = FilterMode.Bilinear;
            Texture.wrapMode = TextureWrapMode.Clamp;
            try { Texture.Create(); } catch { }

            _camGo = new GameObject("~GsEspPreviewCam");
            UnityEngine.Object.DontDestroyOnLoad(_camGo);
            _cam = _camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.045f, 0.055f, 0.075f, 1f);
            _cam.cullingMask = 1 << Layer;
            _cam.targetTexture = Texture;
            _cam.depth = -100;
            _cam.fieldOfView = 30f;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 12f;
            _cam.allowHDR = false;
            _cam.allowMSAA = true;
            _camGo.transform.position = new Vector3(0f, OriginY + 1.02f, -4.7f);
            _camGo.transform.LookAt(new Vector3(0f, OriginY + 0.92f, 0f));
        }

        void MakeStageLight(string name, Vector3 euler, float intensity, Color color)
        {
            var go = new GameObject(name);
            go.layer = Layer;
            go.transform.SetParent(_root, false);
            go.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            go.transform.localEulerAngles = euler;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.cullingMask = 1 << Layer;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
        }

        Material MakeSolidMaterial()
        {
            Shader s = ResolveSolidShader();
            var m = new Material(s != null ? s : _fallbackShader);
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.60f, 0.66f, 0.72f, 1f));
            if (m.HasProperty("_Shade")) m.SetFloat("_Shade", 0.75f);
            if (m.HasProperty("_Ambient")) m.SetFloat("_Ambient", 0.45f);
            return m;
        }

        Material MakeWallMaterial()
        {
            Shader s = ResolveSolidShader();
            var m = new Material(s != null ? s : _fallbackShader);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Shade")) m.SetFloat("_Shade", 0.15f);
            if (m.HasProperty("_MainTex") && _brickTex != null) m.mainTexture = _brickTex;
            m.mainTextureScale = new Vector2(4.0f, 8.6f);
            return m;
        }

        Shader ResolveSolidShader()
        {
            if (_solidShader != null) return _solidShader;
            Shader s = null;
            try { s = GsChams.GetBundleShader("Gamesense/PreviewSolid"); } catch { }
            if (s != null)
            {
                _solidShader = s;
                return _solidShader;
            }
            return null;
        }

        static Texture2D MakeBrickTexture()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color32[N * N];
            Color32 mortar = new Color32(10, 13, 19, 255);
            for (int y = 0; y < N; y++)
            {
                int row = y / 16;
                int off = (row & 1) * 16;
                for (int x = 0; x < N; x++)
                {
                    int bx = (x + off) % 32;
                    int by = y % 16;
                    Color32 c;
                    if (by < 2 || bx < 2)
                    {
                        c = mortar;
                    }
                    else
                    {
                        int id = row * 2 + (x + off) / 32;
                        int n = (id * 37) % 17;
                        byte rgb = (byte)(30 + n);
                        c = new Color32((byte)(rgb - 8), (byte)(rgb - 3), (byte)(rgb + 12), 255);
                    }
                    px[y * N + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.Apply();
            return tex;
        }

// ---------- 克隆游戏内真实人物模型 ----------
        static string RelPath(Transform root, Transform t)
        {
            if (root == null || t == null) return null;
            if (t == root) return "";
            var parts = new List<string>(8);
            Transform cur = t;
            int guard = 0;
            while (cur != null && cur != root && guard++ < 64)
            {
                parts.Add(cur.name);
                cur = cur.parent;
            }
            if (cur != root) return null;
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string PathLower(Transform root, Transform t)
        {
            string p = RelPath(root, t);
            return p == null ? "" : p.ToLowerInvariant();
        }

        /// <summary>找到控制全身骨架的 Animator，避开武器/手持物自带的 Hands Animator。</summary>
        static Animator PickBodyAnimator(GameObject root, EFT.PlayerBody body)
        {
            if (root == null) return null;
            Animator poserAnim = null;
            try
            {
                var poser = root.GetComponentInChildren<MenuPlayerPoser>(true);
                if (poser != null) poserAnim = poser.PlayerAnimatorController;
            }
            catch { }
            Animator best = null;
            int bestScore = int.MinValue;
            Animator[] anims = null;
            try { anims = root.GetComponentsInChildren<Animator>(true); } catch { }
            if (anims != null)
            {
                for (int i = 0; i < anims.Length; i++)
                {
                    var a = anims[i];
                    if (a == null || a.runtimeAnimatorController == null) continue;
                    int score = 0;
                    string an = (a.name ?? "").ToLowerInvariant();
                    string path = PathLower(root.transform, a.transform);
                    if (an.Contains("weapon") || path.Contains("weapon") || an.Contains("dmm") || an.Contains("generated"))
                        score -= 90;
                    try { if (a.avatar != null) score += 25; } catch { }
                    int layers = 0;
                    try { layers = a.layerCount; } catch { }
                    score += Math.Min(layers, 6) * 8;
                    for (int li = 0; li < Math.Min(layers, 8); li++)
                    {
                        try
                        {
                            string ln = (a.GetLayerName(li) ?? "").ToLowerInvariant();
                            if (ln.Contains("base")) score += 25;
                            if (ln == "hands" || ln.Contains("weapon")) score -= 40;
                        }
                        catch { }
                    }
                    if (body != null)
                    {
                        try
                        {
                            var bt = body.transform;
                            if (a.transform == bt || a.transform.IsChildOf(bt) || bt.IsChildOf(a.transform)) score += 30;
                        }
                        catch { }
                    }
                    if (a.transform == root.transform) score += 10;
                    // 菜单手部/武器控制器只作为兜底：如果有真正的全身控制器（多图层/有 Avatar/带 Base 层）优先它
                    if (a == poserAnim) score += 12;
                    if (score > bestScore) { bestScore = score; best = a; }
                }
            }
            return best != null ? best : poserAnim;
        }

        static void BonePathsRecursive(Transform srcRoot, EFT.PlayerBody body, Renderer r, List<string> paths, List<Renderer> origs, HashSet<string> seen)
        {
            if (r == null || srcRoot == null) return;
            string p = RelPath(srcRoot, r.transform);
            if (p == null) return;
            if (seen.Add(p)) { paths.Add(p); if (origs != null) origs.Add(r); }
        }

        /// <summary>只取 PlayerBody 的 BodySkins 真实皮肤渲染器（身体/头/脚/手），排除地面阴影/手持武器。</summary>
        static List<string> CollectBodyRenderers(Transform srcRoot, EFT.PlayerBody body, List<Renderer> origs)
        {
            var paths = new List<string>();
            if (srcRoot == null || body == null) return paths;
            var seen = new HashSet<string>();
            try
            {
                var skins = body.BodySkins;
                if (skins != null)
                {
                    foreach (var kv in skins)
                    {
                        var s = kv.Value;
                        if (s == null) continue;
                        try { s.UseFirstLodAtEveryDistance(); } catch { }
                        // 每个部位只取 LOD0 的蒙皮渲染器；GetRenderers 会把 LOD0/LOD1 全拿出来，叠加会闪烁
                        Renderer lod0 = null;
                        try
                        {
                            var lods = s._lods;
                            if (lods != null && lods.Length > 0 && lods[0] != null)
                                lod0 = lods[0].SkinnedMeshRenderer;
                        }
                        catch { }
                        if (lod0 != null)
                        {
                            BonePathsRecursive(srcRoot, body, lod0, paths, origs, seen);
                            continue;
                        }
                        try
                        {
                            var enu = s.GetRenderers();
                            if (enu != null)
                            {
                                foreach (var r in enu)
                                {
                                    if (r == null) continue;
                                    BonePathsRecursive(srcRoot, body, r, paths, origs, seen);
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            if (paths.Count == 0)
            {
                try
                {
                    var arr = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++) BonePathsRecursive(srcRoot, body, arr[i], paths, origs, seen);
                    }
                }
                catch { }
            }
            if (paths.Count == 0)
            {
                // 菜单里的模型可能不是蒙皮网格：退回到普通 MeshRenderer，但要排除地面阴影板/粒子/武器/UI
                try
                {
                    var arr = body.GetComponentsInChildren<Renderer>(true);
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var r = arr[i];
                            if (r == null) continue;
                            string nm = (r.name ?? "").ToLowerInvariant();
                            string pp = PathLower(srcRoot, r.transform);
                            if (nm.Contains("shadow") || pp.Contains("shadow") || nm.Contains("ground") || pp.Contains("ground") ||
                                nm.Contains("decal") || pp.Contains("decal") || nm.Contains("particle") || pp.Contains("particle") ||
                                nm.Contains("weapon") || pp.Contains("weapon") || nm.Contains("trail") || pp.Contains("trail") ||
                                pp.Contains("canvas") || pp.Contains("ui")) continue;
                            try
                            {
                                var bs = r.bounds.size;
                                if (bs.x > 2.6f || bs.y > 2.6f || bs.z > 2.6f) continue;      // 地面阴影板/远景片
                                if (bs.x < 0.005f && bs.y < 0.005f && bs.z < 0.005f) continue;
                            }
                            catch { }
                            BonePathsRecursive(srcRoot, body, r, paths, origs, seen);
                        }
                    }
                }
                catch { }
            }
            if (paths.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < Mathf.Min(paths.Count, 12); i++) names.Add(paths[i]);
                Debug.Log("[Gamesense] 预览皮肤收集：" + paths.Count + " 个 [" + string.Join(",", names.ToArray()) + "]");
            }
            return paths;
        }


        // =====================================================================
        // 原生预览：不再 Instantiate / 拆组件，直接借用游戏自己已加载的人物对象
        // （MenuPlayerPoser / PlayerModelView 下的 PlayerBody），重新挂到预览舞台的
        // holder 下，由独立 Camera + RenderTexture 用引擎直接渲染；模型身上的
        // Animator / MenuPlayerPoser 保持原样继续跑。
        // =====================================================================
        static string GoPath(Transform t)
        {
            if (t == null) return "null";
            var parts = new List<string>();
            int guard = 0;
            while (t != null && guard++ < 10)
            {
                parts.Add(t.name);
                if (t.parent == null) break;
                t = t.parent;
            }
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        // ---------- 原生 Profile 加载：让游戏自己的 PlayerModelView 加载真实角色 ----------
        static EFT.Profile GetLocalProfile()
        {
            try
            {
                var app = Singleton<ClientApplication<IEftSession>>.Instance;
                var session = app != null ? app.Session : null;
                return session != null ? session.Profile : null;
            }
            catch { return null; }
        }

        EFT.UI.PlayerModelView PickPooledModelView(out int total, out int free, out int withLoader)
        {
            total = free = withLoader = 0;
            EFT.UI.PlayerModelView best = null, fallback = null;
            try
            {
                var views = Resources.FindObjectsOfTypeAll<EFT.UI.PlayerModelView>();
                if (views == null) return null;
                for (int i = 0; i < views.Length; i++)
                {
                    var v = views[i];
                    if (v == null || v.gameObject == null) continue;
                    var go = v.gameObject;
                    bool scene = false;
                    try { scene = go.scene.IsValid(); } catch { }
                    if (!scene) continue;
                    total++;
                    if (go.activeInHierarchy) continue;
                    if (go == _loaderViewGo) continue;
                    free++;
                    bool hasLoader = false, hasBody = false, done = false;
                    try { hasLoader = v._playerModelLoader != null; } catch { }
                    try { hasBody = v.PlayerBody != null; } catch { }
                    try { done = v.LoadingComplete; } catch { }
                    if (hasLoader) withLoader++;
                    if (hasLoader && !hasBody && !done && best == null) best = v;
                    if (!hasBody && fallback == null) fallback = v;
                }
            }
            catch { }
            if (fallback == null) fallback = best;
            return best ?? fallback;
        }

        bool TryStartProfileLoad()
        {
            if (_profileLoadPending) return true;
            if (_t < _nextLoaderTry) return false;
            _nextLoaderTry = _t + 2.0f;

            var profile = GetLocalProfile();
            if (profile == null)
            {
                if (!_loaderProfileWarned)
                {
                    _loaderProfileWarned = true;
                    Debug.LogWarning("[Gamesense] 预览原生加载：本地 Profile 尚未就绪，稍后重试");
                }
                _nextLoaderTry = _t + 0.5f;
                return false;
            }

            int total, free, withLoader;
            var view = PickPooledModelView(out total, out free, out withLoader);
            if (!_loaderPickLogged)
            {
                _loaderPickLogged = true;
                Debug.Log("[Gamesense] 预览原生加载：PlayerModelView 总数=" + total + " 空闲=" + free + " 带加载器=" + withLoader +
                          " 选用=" + (view != null ? view.name : "无"));
            }
            if (view == null) { _nextLoaderTry = _t + 0.5f; return false; }

            var go = view.gameObject;
            _loaderView = view;
            _loaderViewGo = go;
            _loaderOrigParent = go.transform.parent;
            _loaderOrigPos = go.transform.localPosition;
            _loaderOrigRot = go.transform.localRotation;
            _loaderOrigScale = go.transform.localScale;
            _loaderOrigActive = go.activeSelf;
            _loaderOrigEnabled = view.enabled;
            try
            {
                go.transform.SetParent(_root, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                if (!go.activeSelf) go.SetActive(true);
                if (!view.enabled) view.enabled = true;

                // 真实签名：Show(EFT.Profile, InventoryController, Action, Single, Vector3?, Boolean)
                view.Show(profile, null, (Il2CppSystem.Action)null, 0.02f, default(Il2CppSystem.Nullable<UnityEngine.Vector3>), true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 预览原生加载启动失败：" + e.Message);
                _nextLoaderTry = _t + 4.0f;
                try { view.Close(); } catch { }
                CleanupLoaderView();
                return false;
            }
            _profileLoadPending = true;
            _profileLoadT0 = _t;
            if (!_loaderStartLogged)
            {
                _loaderStartLogged = true;
                Debug.Log("[Gamesense] 预览原生加载已启动：view=" + view.name + " path=" + GoPath(go.transform) +
                          " profile=" + (profile.Nickname ?? "?") + " side=" + profile.Side);
            }
            return true;
        }

        void AttachProfileLoadedModel(EFT.UI.PlayerModelView view, EFT.PlayerBody body, MenuPlayerPoser poser)
        {
            _profileLoadPending = false;
            if (body == null || body.gameObject == null)
            {
                AbortProfileLoad("PlayerBody 为空");
                return;
            }
            var bodyGo = body.gameObject;
            if (poser == null)
            {
                try { poser = view != null ? view.ModelPlayerPoser : null; } catch { }
            }
            if (poser == null)
            {
                try { poser = bodyGo.GetComponentInParent<MenuPlayerPoser>(true); } catch { }
            }
            GameObject modelRoot = bodyGo;
            bool poserWithBody = false;
            if (poser != null && poser.gameObject != null)
            {
                try { poserWithBody = bodyGo.transform.IsChildOf(poser.transform); } catch { }
                var pg = poser.gameObject;
                // 绝不能把 PlayerModelView 的宿主对象（或其祖先）当成模型根搬走/销毁
                bool poserIsLoaderHost = _loaderViewGo != null &&
                                         (pg == _loaderViewGo || _loaderViewGo.transform.IsChildOf(pg.transform));
                if (poserWithBody && !poserIsLoaderHost) modelRoot = pg;
            }
            Debug.Log("[Gamesense] 预览原生加载完成：body=" + GoPath(bodyGo.transform) + " sk=" +
                      bodyGo.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length +
                      " poser=" + (poser != null ? GoPath(poser.gameObject.transform) : "无") +
                      " poserWithBody=" + poserWithBody + " 挂载根=" + GoPath(modelRoot.transform));
            if (view != null)
            {
                try { view.enabled = false; } catch { }
            }
            _nativeFromLoader = true;
            AttachNative(modelRoot, body, "PlayerModelView.Show");
            if (!_modelAttached)
            {
                _nextLoaderTry = _t + 3.0f;
            }
        }

        void CleanupLoaderView()
        {
            var view = _loaderView;
            var go = _loaderViewGo;
            _loaderView = null;
            _loaderViewGo = null;
            if (view != null)
            {
                try { view.Close(); } catch { }
                try { view.enabled = _loaderOrigEnabled; } catch { }
            }
            if (go != null)
            {
                try
                {
                    go.transform.SetParent(_loaderOrigParent, false);
                    go.transform.localPosition = _loaderOrigPos;
                    go.transform.localRotation = _loaderOrigRot;
                    go.transform.localScale = _loaderOrigScale;
                }
                catch { }
                try { go.SetActive(_loaderOrigActive); } catch { }
            }
        }

        void AbortProfileLoad(string reason)
        {
            _profileLoadPending = false;
            _nextLoaderTry = _t + 3.0f;
            Debug.LogWarning("[Gamesense] 预览原生加载中止：" + reason);
            CleanupLoaderView();
        }

        void AttachNative(GameObject root, EFT.PlayerBody body, string kind)
        {
            var rt = root.transform;
            _nativeGo = root;
            _nativeOrigParent = rt.parent;
            _nativeOrigPos = rt.localPosition;
            _nativeOrigRot = rt.localRotation;
            _nativeOrigScale = rt.localScale;
            _nativeOrigActive = root.activeSelf;

            string compList = "";
            try
            {
                var cs = root.GetComponentsInChildren<Component>(true);
                var cn = new List<string>();
                for (int i = 0; i < cs.Length && cn.Count < 26; i++)
                {
                    if (cs[i] == null) continue;
                    string tn = cs[i].GetType().Name;
                    if (tn == "Transform" || tn == "RectTransform") continue;
                    if (!cn.Contains(tn)) cn.Add(tn);
                }
                compList = string.Join(",", cn.ToArray());
            }
            catch { }
            Debug.Log("[Gamesense] 预览原生模型：kind=" + kind + " name=" + root.name + " path=" + GoPath(rt) +
                      " activeSelf=" + root.activeSelf + " activeInHierarchy=" + root.activeInHierarchy +
                      " sk=" + root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length +
                      " comps=[" + compList + "]");

            // 保存并修改层级 layer，只给预览相机看
            _nativeLayerTs.Clear(); _nativeLayerVals.Clear();
            var allTs = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTs.Length; i++)
            {
                var t = allTs[i];
                if (t == null) continue;
                _nativeLayerTs.Add(t);
                _nativeLayerVals.Add(t.gameObject.layer);
                try { t.gameObject.layer = Layer; } catch { }
            }

            if (body == null) { try { body = root.GetComponentInChildren<EFT.PlayerBody>(true); } catch { } }
            _modelRenderers.Clear(); _origMats.Clear();
            _nativeTouchedR.Clear(); _nativeTouchedEn.Clear(); _nativeTouchedMats.Clear();
            var origRends = new List<Renderer>();
            try { CollectBodyRenderers(rt, body, origRends); } catch { }
            if (origRends.Count == 0)
            {
                try
                {
                    var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    for (int i = 0; i < smrs.Length; i++)
                    {
                        var r = smrs[i];
                        if (r == null) continue;
                        string nm = (r.name ?? "").ToLowerInvariant();
                        string pp = PathLower(rt, r.transform);
                        if (nm.Contains("shadow") || pp.Contains("shadow") || pp.Contains("weapon")) continue;
                        origRends.Add(r);
                    }
                }
                catch { }
            }
            var useIds = new HashSet<int>();
            for (int i = 0; i < origRends.Count; i++)
            {
                var r = origRends[i];
                if (r == null) continue;
                if (!useIds.Add(r.GetInstanceID())) continue;
                try
                {
                    _nativeTouchedR.Add(r);
                    _nativeTouchedEn.Add(r.enabled);
                    // CollectBodyRenderers 只收每个部位的 LOD0（_lods[0]），这里统一打开，
                    // 不会出现 LOD0/LOD1 两套蒙皮叠加闪烁。
                    if (!r.enabled) { try { r.enabled = true; } catch { } }
                    if (r is SkinnedMeshRenderer smr)
                    {
                        // 只更新包围盒，不碰 smr.quality（该 ICall 在 48982 上未解析）
                        try { smr.updateWhenOffscreen = true; } catch { }
                    }
                    Material[] mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                        mats = r.sharedMaterial != null ? new[] { r.sharedMaterial } : new Material[0];
                    var copy = new Material[mats.Length];
                    for (int k = 0; k < mats.Length; k++) copy[k] = mats[k];
                    _nativeTouchedMats.Add(copy);
                    _modelRenderers.Add(r);
                    _origMats.Add(copy);
                }
                catch { }
            }
            // 防漏色：同一模型下其余没被收集的 Renderer（LOD1/LOD2、阴影板等）还挂着原始材质，
            // 层级 layer 已经统一改成 30，会被预览相机照画，透过半透明 chams 叠出“模型原色”。
            // 一律临时禁用，恢复时按 _nativeTouchedR/_nativeTouchedEn 还原。
            int extraHidden = 0;
            try
            {
                var extra = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < extra.Length; i++)
                {
                    var er = extra[i];
                    if (er == null) continue;
                    if (!useIds.Add(er.GetInstanceID())) continue;
                    _nativeTouchedR.Add(er);
                    _nativeTouchedEn.Add(er.enabled);
                    if (er.enabled) { try { er.enabled = false; } catch { } }
                    extraHidden++;
                    if (extraHidden <= 8)
                        Debug.Log("[Gamesense] 预览隐藏多余渲染器：" + er.name + " (" + er.GetType().Name + ")");
                }
            }
            catch { }
            if (extraHidden > 0)
                Debug.Log("[Gamesense] 预览共禁用多余渲染器 " + extraHidden + " 个（防止原材质漏出）");

            if (_modelRenderers.Count == 0)
            {
                Debug.LogWarning("[Gamesense] 预览原生模型没有可用皮肤渲染器，放弃本次挂载：" + root.name);
                RestoreNativeModel();
                return;
            }

            // 保持原生组件全开；重新挂到舞台 holder
            if (!root.activeSelf) { try { root.SetActive(true); } catch { } }
            try { rt.SetParent(_holder, false); } catch (Exception e) { Debug.LogWarning("[Gamesense] 预览原生模型重新挂接失败：" + e.Message); RestoreNativeModel(); return; }
            rt.localPosition = Vector3.zero;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            // 预览是纯展示：冻住物理，避免角色本体上的 Rigidbody 在舞台 -8000 高度下坠
            try
            {
                var rbs = root.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < rbs.Length; i++)
                {
                    var rb = rbs[i];
                    if (rb == null) continue;
                    rb.useGravity = false;
                    rb.isKinematic = true;
                }
            }
            catch { }
            _modelStageScale = Vector3.one;
            _modelGo = root;
            _model = rt;

            // 保留游戏自己的 Animator / MenuPlayerPoser，不做任何禁用
            _animator = null;
            try { _animator = PickBodyAnimator(root, body); } catch { }
            if (_animator == null)
            {
                try
                {
                    var ans = root.GetComponentsInChildren<Animator>(true);
                    for (int i = 0; i < ans.Length; i++)
                        if (ans[i] != null && ans[i].enabled && ans[i].runtimeAnimatorController != null) { _animator = ans[i]; break; }
                }
                catch { }
            }
            BindBones(root);
            _modelAttached = true;
            _framed = false;
            _scaledOnce = false;
            _frameWait = 3;
            _animT = 0f;
            _chamsMode = -1;
            DestroyClipGraph();
            _clipAnim = null;
            _clipRootGo = null;

            // 预览只保留游戏原生的站姿 / 待机动作，不再用 AnimationClip 做 20 秒演示循环。
            // 之前片段循环会依次切到行走、冲刺、蹲姿、趴下，看起来像人物在跑跳；
            // 保持 _clipMode=false，也不停用 MenuPlayerPoser，让原生 Animator 按菜单待机姿态驱动。
            _clipMode = false;
            ApplyChamsNow();
            Debug.Log("[Gamesense] 预览已直接挂载游戏原生人物模型：kind=" + kind + " root=" + root.name +
                      " 皮肤渲染器=" + _modelRenderers.Count + " Animator=" + (_animator != null ? _animator.name : "无") +
                      " 片段驱动=" + (_clipMode ? "开(" + (ClipName(_clipIdle) ?? "-") + ")" : "关") +
                      " 骨骼=" + (Head != null ? "已绑定" : "未找到"));
        }

        static string ClipName(AnimationClip c) => c != null ? c.name : null;

        // 真实 AnimationClip 播放时，停掉 MenuPlayerPoser / IK 这些会在 LateUpdate
        // 改写骨骼的原生组件，保证 PlayableGraph 输出的真实动作就是最终姿态。
        // 注意：Animator 必须保持启用，它是 PlayableGraph 的输出目标。
        void ApplyClipPoseAuthority()
        {
            _clipOffBehaviours.Clear(); _clipOffEnabled.Clear();
            if (!_clipMode || _modelGo == null) return;
            try
            {
                var seen = new HashSet<int>();
                // poser / IK 有时挂在 PlayerModelView 容器上而不是模型根下，两边都要停
                var roots = new List<GameObject> { _modelGo };
                if (_loaderViewGo != null && _loaderViewGo != _modelGo) roots.Add(_loaderViewGo);
                for (int ri = 0; ri < roots.Count; ri++)
                {
                    var bs = roots[ri].GetComponentsInChildren<Behaviour>(true);
                    for (int i = 0; i < bs.Length; i++)
                    {
                        var b = bs[i];
                        if (b == null || !b.enabled) continue;
                        if (!seen.Add(b.GetInstanceID())) continue;
                        string tn = b.GetType().Name;
                        if (tn != "MenuPlayerPoser" && tn != "LimbIK" && tn != "TwistRelax" &&
                            tn != "HandPoser" && tn != "GrounderFBBIK") continue;
                        _clipOffBehaviours.Add(b);
                        _clipOffEnabled.Add(true);
                        try { b.enabled = false; } catch { }
                    }
                }
                if (_clipOffBehaviours.Count > 0)
                    Debug.Log("[Gamesense] 预览片段驱动：已暂停 " + _clipOffBehaviours.Count + " 个原生姿态组件");
            }
            catch { }
        }

        void RestoreClipPoseAuthority()
        {
            DestroyClipGraph();
            for (int i = 0; i < _clipOffBehaviours.Count && i < _clipOffEnabled.Count; i++)
                try { if (_clipOffBehaviours[i] != null) _clipOffBehaviours[i].enabled = _clipOffEnabled[i]; } catch { }
            _clipOffBehaviours.Clear(); _clipOffEnabled.Clear();
        }

        void RestoreNativeModel()
        {
            bool fromLoader = _nativeFromLoader;
            _nativeFromLoader = false;
            RestoreClipPoseAuthority();
            DestroyPreviewOverlays();
            if (_nativeGo != null)
            {
                try
                {
                    // 先恢复材质（如果被 chams 换过）
                    for (int i = 0; i < _modelRenderers.Count; i++)
                    {
                        var r = _modelRenderers[i];
                        if (r == null) continue;
                        var orig = i < _origMats.Count ? _origMats[i] : null;
                        if (orig != null)
                        {
                            var arr = new Material[orig.Length];
                            for (int k = 0; k < orig.Length; k++) arr[k] = orig[k];
                            r.sharedMaterials = arr;
                        }
                    }
                }
                catch { }
                if (fromLoader)
                {
                    // 加载器创建的角色实例归本次预览所有：直接销毁，不还给对象池
                    bool wasDirect = (_directLoader != null) || ReferenceEquals(_nativeGo, _directLoaderRoot);
                    try { UnityEngine.Object.Destroy(_nativeGo); } catch { }
                    if (wasDirect)
                    {
                        try { if (_directLoader != null) _directLoader.Clear(); } catch { }
                        _directLoader = null;
                        _directLoaderRoot = null;
                        _directLoadPending = false;
                    }
                }
                else
                {
                    try
                    {
                        var t = _nativeGo.transform;
                        t.SetParent(_nativeOrigParent, false);
                        t.localPosition = _nativeOrigPos;
                        t.localRotation = _nativeOrigRot;
                        t.localScale = _nativeOrigScale;
                    }
                    catch { }
                    for (int i = 0; i < _nativeTouchedR.Count && i < _nativeTouchedEn.Count; i++)
                        try { if (_nativeTouchedR[i] != null) _nativeTouchedR[i].enabled = _nativeTouchedEn[i]; } catch { }
                    for (int i = 0; i < _nativeLayerTs.Count && i < _nativeLayerVals.Count; i++)
                        try { if (_nativeLayerTs[i] != null) _nativeLayerTs[i].gameObject.layer = _nativeLayerVals[i]; } catch { }
                    try { _nativeGo.SetActive(_nativeOrigActive); } catch { }
                }
                _nativeGo = null;
            }
            _modelRenderers.Clear(); _origMats.Clear();
            _nativeTouchedR.Clear(); _nativeTouchedEn.Clear(); _nativeTouchedMats.Clear();
            _nativeLayerTs.Clear(); _nativeLayerVals.Clear();
            _modelAttached = false; _modelGo = null; _model = null;
            _chamsMode = -1;
            DestroyClipGraph();
            _poseTs.Clear(); _basePos.Clear(); _baseRot.Clear();
            _clipMode = false; _clipAnim = null; _clipRootGo = null;
            if (_profileLoadPending) { _profileLoadPending = false; _nextLoaderTry = _t + 2.0f; }
            if (fromLoader || _loaderView != null || _loaderViewGo != null)
                CleanupLoaderView();
        }

        // ---------- 真实游戏 AnimationClip 驱动 ----------
        AnimationClip FindClip(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                AnimationClip c;
                if (_clipMap.TryGetValue(names[i], out c) && c != null) return c;
                if (_clipMapLower.TryGetValue((names[i] ?? "").ToLowerInvariant(), out c) && c != null) return c;
            }
            return null;
        }

        AnimationClip FindClipContains(string sub, AnimationClip notThis = null)
        {
            AnimationClip any = null;
            foreach (var kv in _clipMap)
            {
                var c = kv.Value;
                if (c == null || c == notThis) continue;
                string n = (c.name ?? "").ToLowerInvariant();
                if (!n.Contains(sub)) continue;
                if (any == null) any = c;
                // 优先短名字/idle 基础姿态
                if (n.StartsWith(sub) && any != null && (any.name ?? "").ToLowerInvariant().StartsWith("idle") == false) return c;
            }
            return any;
        }

        void ResetPose()
        {
            for (int i = 0; i < _poseTs.Count; i++)
            {
                var t = _poseTs[i];
                if (t == null) continue;
                try { t.localPosition = _basePos[i]; t.localRotation = _baseRot[i]; } catch { }
            }
            if (_clipRootGo != null)
            {
                // 采样根（可能是 PlayerBody 或模型根）自身不吃片段曲线，防止根运动把角色拖出画框
                try
                {
                    var ct = _clipRootGo.transform;
                    ct.localPosition = _clipRootPos0;
                    ct.localRotation = _clipRootRot0;
                    ct.localScale = _clipRootScale0;
                }
                catch { }
            }
            if (_model != null)
            {
                try { _model.localPosition = Vector3.zero; _model.localRotation = Quaternion.identity; } catch { }
            }
        }

        void RestoreClipRootTransform()
        {
            if (_clipRootGo != null)
            {
                try
                {
                    var ct = _clipRootGo.transform;
                    ct.localPosition = _clipRootPos0;
                    ct.localRotation = _clipRootRot0;
                    ct.localScale = _clipRootScale0;
                }
                catch { }
            }
            if (_model != null)
            {
                try { _model.localPosition = Vector3.zero; _model.localRotation = Quaternion.identity; _model.localScale = _modelStageScale; } catch { }
            }
        }

        bool EnsureClipAnimator(GameObject root, EFT.PlayerBody body)
        {
            _clipAnim = null;
            try
            {
                if (_animator != null && _animator.gameObject != null && _animator.enabled)
                {
                    string an = (_animator.name ?? "").ToLowerInvariant();
                    if (!an.Contains("weapon") && !an.Contains("dmm") && !an.Contains("hands"))
                        _clipAnim = _animator;
                }
            }
            catch { }
            if (_clipAnim == null && root != null)
            {
                try
                {
                    var ans = root.GetComponentsInChildren<Animator>(true);
                    int bestScore = int.MinValue;
                    for (int i = 0; i < ans.Length; i++)
                    {
                        var a = ans[i];
                        if (a == null || !a.enabled) continue;
                        string an = (a.name ?? "").ToLowerInvariant();
                        string ap = PathLower(root.transform, a.transform);
                        if (an.Contains("weapon") || an.Contains("dmm") || an.Contains("hands") ||
                            ap.Contains("weapon") || ap.Contains("dmm")) continue;
                        int score = 0;
                        try { if (a.avatar != null) score += 20; } catch { }
                        try { if (a.runtimeAnimatorController != null) score += 10; } catch { }
                        try
                        {
                            if (body != null && body.transform != null &&
                                (a.transform == body.transform || a.transform.IsChildOf(body.transform))) score += 20;
                        }
                        catch { }
                        if (score > bestScore) { bestScore = score; _clipAnim = a; }
                    }
                }
                catch { }
            }
            return _clipAnim != null;
        }

        void DestroyClipGraph()
        {
            if (_hasClipGraph)
            {
                try { _clipGraph.Stop(); } catch { }
                try { _clipGraph.Destroy(); } catch { }
            }
            _hasClipGraph = false;
            _clipActive = null;
            _clipActiveTime = -1f;
            if (_clipAnim != null)
            {
                try { _clipAnim.Rebind(); } catch { }
            }
        }

        bool StartClipGraph(AnimationClip clip)
        {
            DestroyClipGraph();
            if (clip == null || _clipAnim == null) return false;
            try
            {
                AnimationPlayableUtilities.PlayClip(_clipAnim, clip, out _clipGraph);
                _hasClipGraph = true;
                _clipActive = clip;
                _clipActiveTime = -1f;
                try { _clipGraph.GetRootPlayable(0).SetSpeed(0.0); } catch { }
                return true;
            }
            catch (Exception e)
            {
                if (!_clipErrLogged)
                {
                    _clipErrLogged = true;
                    Debug.LogWarning("[Gamesense] 预览片段图创建失败(" + clip.name + ")：" + e.Message);
                }
                _hasClipGraph = false;
                _clipActive = null;
                return false;
            }
        }

        bool EvaluateClip(AnimationClip clip, float time)
        {
            if (clip == null || _clipAnim == null) return false;
            if (!_hasClipGraph || _clipActive != clip)
            {
                if (!StartClipGraph(clip)) return false;
            }
            try
            {
                var rootP = _clipGraph.GetRootPlayable(0);
                rootP.SetTime((double)time);
                _clipGraph.Evaluate(0f);
                RestoreClipRootTransform();
                _clipActiveTime = time;
                return true;
            }
            catch (Exception e)
            {
                if (!_clipErrLogged)
                {
                    _clipErrLogged = true;
                    Debug.LogWarning("[Gamesense] 预览片段图求值失败(" + clip.name + ")：" + e.Message);
                }
                DestroyClipGraph();
                return false;
            }
        }

        void InitClipAnimation(GameObject root, EFT.PlayerBody body)
        {
            // 片段曲线路径相对 Animator 所在对象（通常是 PlayerBody/Player 根），PlayableGraph 也输出到它
            _clipRootGo = null;
            _clipErrLogged = false;
            EnsureClipAnimator(root, body);
            if (_clipAnim != null) _clipRootGo = _clipAnim.gameObject;
            if (_clipRootGo == null && body != null && body.gameObject != null)
                _clipRootGo = body.gameObject;
            if (_clipRootGo == null) _clipRootGo = root;
            _clipRootPos0 = _clipRootGo.transform.localPosition;
            _clipRootRot0 = _clipRootGo.transform.localRotation;
            _clipRootScale0 = _clipRootGo.transform.localScale;
            _clipMap.Clear(); _clipMapLower.Clear();
            AnimationClip[] all = null;
            try { all = Resources.FindObjectsOfTypeAll<AnimationClip>(); } catch { }
            int total = 0, nonZero = 0;
            var longest = new List<string>();
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i];
                    if (c == null) continue;
                    total++;
                    string n = c.name ?? "";
                    if (n.Length == 0) continue;
                    if (!_clipMap.ContainsKey(n)) _clipMap[n] = c;
                    string ln = n.ToLowerInvariant();
                    if (!_clipMapLower.ContainsKey(ln)) _clipMapLower[ln] = c;
                    float len = 0f;
                    try { len = c.length; } catch { }
                    if (len > 0.08f)
                    {
                        nonZero++;
                        if (longest.Count < 10 && (ln.Contains("walk") || ln.Contains("sprint") || ln.Contains("run") ||
                            ln.Contains("idle") || ln.Contains("crouch") || ln.Contains("prone")))
                            longest.Add(n + "(" + len.ToString("0.00") + "s)");
                    }
                }
            }
            _clipIdle = FindClip("idle_aim", "idle_low_aim") ?? FindClipContains("idle");
            _clipWalk = FindClip("walk_aim_slow_0", "walk_aim_slow_270", "walk_aim_slow_90") ?? FindClipContains("walk_aim");
            if (_clipWalk == null) _clipWalk = FindClipContains("walk");
            _clipWalkAlt = FindClip("walk_aim_slow_180", "walk_aim_slow_90", "walk_aim_slow_270");
            if (_clipWalkAlt == _clipWalk) _clipWalkAlt = FindClipContains("walk_aim", _clipWalk);
            _clipSprint = FindClip("sprint_slow_0", "sprint_slow_20") ?? FindClipContains("sprint_slow");
            if (_clipSprint == null) _clipSprint = FindClipContains("sprint");
            _clipCrouch = FindClip("crouch_aim_slow_0", "crouch_aim_0") ?? FindClipContains("crouch_aim");
            if (_clipCrouch == null) _clipCrouch = FindClipContains("crouch");
            _clipProne = FindClip("Prone_Turn_Right", "prone_turn_right") ?? FindClipContains("prone");
            Debug.Log("[Gamesense] 预览片段库：总数=" + total + " 有时长=" + nonZero + " 选 idle=" + ClipName(_clipIdle) +
                      " walk=" + ClipName(_clipWalk) + "/" + ClipName(_clipWalkAlt) + " sprint=" + ClipName(_clipSprint) +
                      " crouch=" + ClipName(_clipCrouch) + " prone=" + ClipName(_clipProne) + " 长片段=[" + string.Join(",", longest.ToArray()) + "]");

            // 采样骨骼列表（以片段采样根为基准，不含采样根自身，防止片段根运动把模型拖走）
            _poseTs.Clear();
            var ts = _clipRootGo.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < ts.Length; i++)
            {
                var t = ts[i];
                if (t == null || t == _clipRootGo.transform) continue;
                _poseTs.Add(t);
            }
            int n2 = _poseTs.Count;
            _basePos.Clear(); _baseRot.Clear();
            for (int i = 0; i < n2; i++)
            {
                var t = _poseTs[i];
                Vector3 p = Vector3.zero; Quaternion q = Quaternion.identity;
                try { p = t.localPosition; q = t.localRotation; } catch { }
                _basePos.Add(p); _baseRot.Add(q);
            }
            _clipMode = false;
            if (n2 > 0 && _clipAnim != null)
            {
                var probes = new AnimationClip[] { _clipIdle, _clipWalk, _clipWalkAlt, _clipSprint, _clipCrouch, _clipProne };
                var tested = new HashSet<int>();
                var probeLog = new List<string>();
                for (int c = 0; c < probes.Length; c++)
                {
                    var test = probes[c];
                    if (test == null || !tested.Add(test.GetInstanceID())) continue;
                    float len = 0f; bool empty = false;
                    try { len = test.length; empty = test.empty; } catch { }
                    ResetPose();
                    bool evaluated = EvaluateClip(test, 0.25f);
                    float maxRot = 0f; int moved = 0;
                    if (evaluated)
                    {
                        for (int i = 0; i < n2; i++)
                        {
                            var t = _poseTs[i];
                            if (t == null) continue;
                            float d = Quaternion.Angle(_baseRot[i], t.localRotation);
                            if (d > maxRot) maxRot = d;
                            if (d > 0.5f) moved++;
                        }
                    }
                    if (maxRot > 0.8f && moved > 0) _clipMode = true;
                    probeLog.Add(test.name + "(len=" + len.ToString("0.00") + ",最大=" + maxRot.ToString("0") + "°,动=" + moved + (evaluated ? "" : ",图失败") + ")");
                }
                DestroyClipGraph();
                ResetPose();
                if (probeLog.Count > 0)
                    Debug.Log("[Gamesense] 预览片段图探测：" + string.Join(" | ", probeLog.ToArray()) + " => 片段驱动=" + (_clipMode ? "开" : "关") +
                              " 目标Animator=" + (_clipAnim != null ? _clipAnim.name : "无"));
            }
        }

        void DriveClipAnimation(float dt, float t)
        {
            AnimationClip a = null;
            float cyc = t % 20f;
            if (cyc < 4f) { a = _clipIdle ?? _clipWalk ?? _clipCrouch; }
            else if (cyc < 8f) { a = _clipWalk ?? _clipIdle; }
            else if (cyc < 10.5f) { a = _clipSprint ?? _clipWalk ?? _clipIdle; }
            else if (cyc < 13.5f) { a = _clipIdle ?? _clipWalk; }
            else if (cyc < 17f) { a = _clipCrouch ?? _clipIdle ?? _clipWalk; }
            else { a = _clipProne ?? _clipCrouch ?? _clipIdle; }
            if (a == null) return;
            float len = 0f;
            try { len = a.length; } catch { }
            float ta = len > 0.08f ? (t % len) : 0f;
            EvaluateClip(a, ta);
        }

        void TryAttachRealModel()
        {
            if (_modelAttached) return;

            // 1) 已启动游戏自带 PlayerModelView.Show：轮询加载结果
            if (_profileLoadPending)
            {
                var view = _loaderView;
                if (view == null)
                {
                    _profileLoadPending = false;
                }
                else
                {
                    EFT.PlayerBody body = null;
                    MenuPlayerPoser poser = null;
                    bool done = false;
                    try { body = view.PlayerBody; } catch { }
                    try { poser = view.ModelPlayerPoser; } catch { }
                    try { done = view.LoadingComplete; } catch { }
                    int sk = 0;
                    if (body != null && body.gameObject != null)
                    {
                        try { sk = body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length; } catch { }
                    }
                    if (done && body != null && body.gameObject != null && sk > 0)
                    {
                        AttachProfileLoadedModel(view, body, poser);
                        return;
                    }
                    if (_t - _profileLoadT0 > 8f)
                    {
                        AbortProfileLoad("等待加载超时 done=" + done + " body=" + (body != null) + " sk=" + sk);
                    }
                    return;
                }
            }

            // 2) 战局内没有 PlayerModelView 池时，直接用游戏自己的 PlayerModelLoader 加载本地 Profile 的真实人物模型
            if (_directLoadPending) { PollDirectLoad(); return; }
            if (TryStartDirectLoad()) return;

            // 3) 只使用游戏自己的 PlayerModelView.Show 加载独立实例；
            //    绝不搬走/借用在用的界面模型（角色选择界面会每帧刷新它，搬走会闪一下就消失）
            if (TryStartProfileLoad()) return;
            if (_directLoadPending) { PollDirectLoad(); return; }

            _attachTries++;
            if (_attachTries == 1 || _attachTries % 40 == 0)
                Debug.Log("[Gamesense] 预览原生加载等待中：tries=" + _attachTries);

            // 不再使用内置假人兜底：大厅 / 藏身处 / 战局都只显示游戏原生人物模型。
        }

        /// <summary>战局内：直接用游戏原生 PlayerModelLoader + 本地 Profile 装备数据加载真实人物模型（与大厅同款模型/材质/动画）。</summary>
        bool TryStartDirectLoad()
        {
            if (_directLoadPending) { PollDirectLoad(); return true; }
            if (_t < _nextDirectTry) return false;
            _nextDirectTry = _t + 1.0f;

            bool inRaid = false;
            try { inRaid = GsWorld.InRaid; } catch { }
            if (!inRaid) return false;

            EFT.Profile profile = null;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                var mp = gw != null ? gw.MainPlayer : null;
                if (mp != null) profile = mp.Profile;
            }
            catch { }
            if (profile == null) profile = GetLocalProfile();
            if (profile == null) return false;

            GameObject root = null;
            try
            {
                var vis = profile.GetVisualEquipmentState();
                if (vis == null) return false;

                root = new GameObject("GsDirectModelRoot");
                root.layer = Layer;
                root.transform.SetParent(_holder, false);
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                var loader = new EFT.UI.PlayerModelLoader();
                loader.Load(vis, null, 0.02f, null, null,
                    default(Il2CppSystem.Threading.CancellationToken), Vector3.zero,
                    root.transform, Layer, true, null, false, true);
                _directLoader = loader;
                _directLoaderRoot = root;
                _directLoadPending = true;
                _directLoadT0 = _t;
                if (!_directLoadLogged)
                {
                    _directLoadLogged = true;
                    Debug.Log("[Gamesense] 预览原生加载：战局内未找到 PlayerModelView，已启动 PlayerModelLoader 直接加载真实人物模型");
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 预览原生加载（PlayerModelLoader）启动失败：" + e);
                if (root != null) { try { UnityEngine.Object.Destroy(root); } catch { } }
                CleanupDirectLoader();
                return false;
            }
        }

        void PollDirectLoad()
        {
            if (!_directLoadPending) return;
            var loader = _directLoader;
            EFT.PlayerBody body = null;
            MenuPlayerPoser poser = null;
            try { if (loader != null) { body = loader.PlayerBody; poser = loader.ModelPlayerPoser; } } catch { }
            int sk = 0;
            if (body != null && body.gameObject != null)
            {
                try { sk = body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length; } catch { }
            }
            if (body != null && body.gameObject != null && sk > 0)
            {
                _directLoadPending = false;
                var root = _directLoaderRoot != null ? _directLoaderRoot : body.gameObject;
                Debug.Log("[Gamesense] 预览原生加载（PlayerModelLoader）完成：body=" + GoPath(body.gameObject.transform) +
                          " sk=" + sk + " poser=" + (poser != null ? GoPath(poser.gameObject.transform) : "无"));
                _nativeFromLoader = true;
                AttachNative(root, body, "PlayerModelLoader");
                if (!_modelAttached) _nextDirectTry = _t + 3.0f;
                return;
            }
            if (_t - _directLoadT0 > 10f)
            {
                Debug.LogWarning("[Gamesense] 预览原生加载（PlayerModelLoader）超时：body=" + (body != null) + " sk=" + sk);
                CleanupDirectLoader();
                _nextDirectTry = _t + 2.0f;
            }
        }

        void CleanupDirectLoader()
        {
            _directLoadPending = false;
            var loader = _directLoader;
            _directLoader = null;
            if (loader != null) { try { loader.Clear(); } catch { } }
            if (_directLoaderRoot != null)
            {
                try { UnityEngine.Object.Destroy(_directLoaderRoot); } catch { }
                _directLoaderRoot = null;
            }
        }

        /// <summary>退出战局回到大厅/藏身处时清掉兜底假人，恢复等待游戏原生人物模型。</summary>
        void ClearFallbackMannequin()
        {
            if (!_usingFallback) return;
            _usingFallback = false;
            if (_fallbackGo != null)
            {
                try { UnityEngine.Object.Destroy(_fallbackGo); } catch { }
                _fallbackGo = null;
            }
            _modelGo = null;
            _model = null;
            _modelRenderers.Clear();
            _origMats.Clear();
            _chamsOverlays.Clear();
            Head = HeadTop = Neck = Spine3 = Spine1 = Pelvis = null;
            LShoulder = RShoulder = null;
            LUpperArm = LForearm = LPalm = RUpperArm = RForearm = RPalm = null;
            LThigh = LShin = LFoot = RThigh = RShin = RFoot = null;
            if (_holder != null)
            {
                _holder.localPosition = Vector3.zero;
                _holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
                _holder.localScale = Vector3.one;
            }
            _modelAttached = false;
            _framed = false;
            _scaledOnce = false;
            _frameWait = 0;
            _clipMode = false;
            _chamsMode = -1;
            _attachTries = 0;
            _nextAttach = _t + 0.05f;
            _nextLoaderTry = 0f;
            _loaderProfileWarned = false;
            Debug.Log("[Gamesense] 预览：已退出战局，清除内置兜底，恢复加载游戏原生模型");
        }

        /// <summary>内置灰模人体（胶囊/球体拼装）：仅在没有游戏原生 PlayerModelView 时兜底。</summary>
        void AttachFallbackMannequin()
        {
            if (_modelAttached) return;
            var rootGo = new GameObject("FallbackMannequin");
            rootGo.layer = Layer;
            rootGo.transform.SetParent(_holder, false);
            _fallbackGo = rootGo;
            _modelGo = rootGo;
            _model = rootGo.transform;
            _modelRenderers.Clear();
            _origMats.Clear();

            Transform Part(string name, PrimitiveType type, Vector3 pos, Vector3 scale)
            {
                var go = GameObject.CreatePrimitive(type);
                go.name = name;
                go.layer = Layer;
                var col = go.GetComponent<Collider>();
                if (col != null) { col.enabled = false; UnityEngine.Object.Destroy(col); }
                go.transform.SetParent(rootGo.transform, false);
                go.transform.localPosition = pos;
                go.transform.localScale = scale;
                var r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = _solidMat;
                    try
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }
                    catch { }
                    _modelRenderers.Add(r);
                    _origMats.Add(new[] { _solidMat });
                }
                return go.transform;
            }

            Transform Empty(string name, Vector3 pos)
            {
                var go = new GameObject(name);
                go.layer = Layer;
                go.transform.SetParent(rootGo.transform, false);
                go.transform.localPosition = pos;
                return go.transform;
            }

            // 本地 +X = 角色左侧；_holder 旋转 180° 后正对相机
            Head = Part("fb_head", PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), new Vector3(0.21f, 0.25f, 0.22f));
            Part("fb_neck", PrimitiveType.Capsule, new Vector3(0f, 1.46f, 0f), new Vector3(0.11f, 0.07f, 0.11f));
            Part("fb_torso", PrimitiveType.Capsule, new Vector3(0f, 1.18f, 0f), new Vector3(0.43f, 0.31f, 0.25f));
            Part("fb_pelvis", PrimitiveType.Capsule, new Vector3(0f, 0.88f, 0f), new Vector3(0.35f, 0.17f, 0.24f));

            Part("fb_luarm", PrimitiveType.Capsule, new Vector3(0.27f, 1.27f, 0f), new Vector3(0.11f, 0.17f, 0.11f));
            Part("fb_ruarm", PrimitiveType.Capsule, new Vector3(-0.27f, 1.27f, 0f), new Vector3(0.11f, 0.17f, 0.11f));
            Part("fb_lfarm", PrimitiveType.Capsule, new Vector3(0.27f, 0.98f, 0f), new Vector3(0.09f, 0.16f, 0.09f));
            Part("fb_rfarm", PrimitiveType.Capsule, new Vector3(-0.27f, 0.98f, 0f), new Vector3(0.09f, 0.16f, 0.09f));
            Part("fb_lpalm", PrimitiveType.Sphere, new Vector3(0.27f, 0.79f, 0f), new Vector3(0.10f, 0.10f, 0.10f));
            Part("fb_rpalm", PrimitiveType.Sphere, new Vector3(-0.27f, 0.79f, 0f), new Vector3(0.10f, 0.10f, 0.10f));

            Part("fb_lthigh", PrimitiveType.Capsule, new Vector3(0.11f, 0.69f, 0f), new Vector3(0.15f, 0.22f, 0.15f));
            Part("fb_rthigh", PrimitiveType.Capsule, new Vector3(-0.11f, 0.69f, 0f), new Vector3(0.15f, 0.22f, 0.15f));
            Part("fb_lshin", PrimitiveType.Capsule, new Vector3(0.11f, 0.29f, 0f), new Vector3(0.12f, 0.22f, 0.12f));
            Part("fb_rshin", PrimitiveType.Capsule, new Vector3(-0.11f, 0.29f, 0f), new Vector3(0.12f, 0.22f, 0.12f));
            Part("fb_lfoot", PrimitiveType.Cube, new Vector3(0.11f, 0.035f, 0.05f), new Vector3(0.12f, 0.07f, 0.26f));
            Part("fb_rfoot", PrimitiveType.Cube, new Vector3(-0.11f, 0.035f, 0.05f), new Vector3(0.12f, 0.07f, 0.26f));

            Spine3 = Empty("fb_sp3", new Vector3(0f, 1.34f, 0f));
            Spine1 = Empty("fb_sp1", new Vector3(0f, 1.08f, 0f));
            Neck = Empty("fb_neckj", new Vector3(0f, 1.47f, 0f));
            Pelvis = Empty("fb_pelvisj", new Vector3(0f, 0.88f, 0f));
            LShoulder = Empty("fb_lshj", new Vector3(0.17f, 1.43f, 0f));
            RShoulder = Empty("fb_rshj", new Vector3(-0.17f, 1.43f, 0f));

            LUpperArm = Empty("fb_luaj", new Vector3(0.27f, 1.44f, 0f));
            LForearm = Empty("fb_lfaj", new Vector3(0.27f, 1.11f, 0f));
            LPalm = Empty("fb_lpj", new Vector3(0.27f, 0.79f, 0f));
            RUpperArm = Empty("fb_ruaj", new Vector3(-0.27f, 1.44f, 0f));
            RForearm = Empty("fb_rfaj", new Vector3(-0.27f, 1.11f, 0f));
            RPalm = Empty("fb_rpj", new Vector3(-0.27f, 0.79f, 0f));

            LThigh = Empty("fb_ltj", new Vector3(0.11f, 0.87f, 0f));
            LShin = Empty("fb_lsj", new Vector3(0.11f, 0.48f, 0f));
            LFoot = Empty("fb_lfj", new Vector3(0.11f, 0.04f, 0.05f));
            RThigh = Empty("fb_rtj", new Vector3(-0.11f, 0.87f, 0f));
            RShin = Empty("fb_rsj", new Vector3(-0.11f, 0.48f, 0f));
            RFoot = Empty("fb_rfj", new Vector3(-0.11f, 0.04f, 0.05f));

            HeadTop = Empty("fb_headtop", new Vector3(0f, 1.78f, 0f));
            _usingFallback = true;
            _modelAttached = true;
            _framed = false;
            _scaledOnce = false;
            _frameWait = 0;
            _clipMode = false;
            try { ApplyChamsNow(); } catch { }
            Debug.Log("[Gamesense] 预览：未找到 PlayerModelView，已使用内置 3D 人体兜底");
        }

        static string NormName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_' || c == ' ' || c == '-' || c == '.') continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        void BindBones(GameObject modelRoot)
        {
            // 先从 PlayerBody 的 PlayerBones 上拿现成引用，失败再按骨骼名扫描
            PlayerBones pb = null;
            try { pb = modelRoot.GetComponentInChildren<PlayerBones>(true); } catch { }

            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            var map = new Dictionary<string, Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                string n = NormName(t.name);
                if (n.Length == 0) continue;
                if (!map.ContainsKey(n)) map[n] = t;
            }

            Transform Find(params string[] keys)
            {
                for (int k = 0; k < keys.Length; k++)
                {
                    string key = NormName(keys[k]);
                    if (map.TryGetValue(key, out var t) && t != null) return t;
                }
                // 模糊查找时排除 IK 目标 / Twist 辅助骨，否则会画到 IK_S_LForearm 之类的手柄上
                for (int k = 0; k < keys.Length; k++)
                {
                    string key = NormName(keys[k]);
                    foreach (var kv in map)
                    {
                        if (kv.Value == null) continue;
                        string kn = kv.Key;
                        if (kn.StartsWith("ik") || kn.Contains("ik_s_") || kn.Contains("iktarget") || kn.Contains("twist")) continue;
                        if (kn.Contains(key)) return kv.Value;
                    }
                }
                return null;
            }

            Transform pbT(EFT.BifacialTransform bt)
            {
                try { return bt != null ? bt.Original : null; } catch { return null; }
            }

            // PlayerBones 的原生引用最可靠；按名字搜索只作兜底。
            // 尤其不能用 "usec_head_1" / "bear_head_1" 这类蒙皮渲染器节点名当头部骨骼（它们挂在脚下网格根）
            Transform fallbackHead = (pb != null ? pbT(pb.Head) : null) ?? Find("basehumanhead", "head");
            if (fallbackHead != null && !string.IsNullOrEmpty(fallbackHead.name) &&
                (NormName(fallbackHead.name).Contains("usec_head") || NormName(fallbackHead.name).Contains("bear_head")))
                fallbackHead = null;
            Head = fallbackHead;
            Pelvis = (pb != null ? pbT(pb.Pelvis) : null) ?? Find("basehumanpelvis", "pelvis", "hips", "hip");
            Spine1 = (pb != null ? pb.Spine1 : null) ?? Find("basehumanspine1", "spine1", "spine_1", "spine01", "spine");
            Spine3 = (pb != null ? pbT(pb.Spine3) : null) ?? Find("basehumanspine3", "spine3", "spine_3", "spine03", "spine2", "spine_2");
            Neck = (pb != null ? pb.Neck : null) ?? Find("basehumanneck", "neck");
            LShoulder = (pb != null ? pbT(pb.LeftShoulder) : null) ?? Find("basehumanlshoulder", "leftshoulder", "lshoulder", "leftclavicle");
            RShoulder = (pb != null ? pbT(pb.RightShoulder) : null) ?? Find("basehumanrshoulder", "rightshoulder", "rshoulder", "rightclavicle");

            LUpperArm = Find("basehumanlupperarm", "lupperarm", "leftupperarm", "leftarm", "upperarml");
            RUpperArm = Find("basehumanrupperarm", "rupperarm", "rightupperarm", "rightarm", "upperarmr");
            LForearm = Find("basehumanlforearm1", "basehumanlforearm", "lforearm1", "leftforearm1", "leftforearm", "lforearm", "leftlowerarm");
            RForearm = Find("basehumanrforearm1", "basehumanrforearm", "rforearm1", "rightforearm1", "rightforearm", "rforearm", "rightlowerarm");
            LPalm = Find("basehumanlhand", "basehumanlpalm", "lefthand", "leftpalm", "lpalm");
            RPalm = Find("basehumanrhand", "basehumanrpalm", "righthand", "rightpalm", "rpalm");

            LThigh = Find("basehumanlthigh1", "leftthigh1", "leftthigh", "lthigh1", "lthigh", "leftupleg") ?? (pb != null ? pbT(pb.LeftThigh1) : null);
            RThigh = Find("basehumanrthigh1", "rightthigh1", "rightthigh", "rthigh1", "rthigh", "rightupleg") ?? (pb != null ? pbT(pb.RightThigh1) : null);
            LShin = Find("basehumanlcalf", "leftcalf", "leftshin", "leftthigh2", "lcalf", "lshin") ?? FindUnder(LThigh, "calf", "shin", "thigh2");
            RShin = Find("basehumanrcalf", "rightcalf", "rightshin", "rightthigh2", "rcalf", "rshin") ?? FindUnder(RThigh, "calf", "shin", "thigh2");
            LFoot = Find("basehumanlfoot", "leftfoot", "leftankle", "lfoot") ?? FindUnder(LShin, "foot", "ankle");
            RFoot = Find("basehumanrfoot", "rightfoot", "rightankle", "rfoot") ?? FindUnder(RShin, "foot", "ankle");

            if (_headTopGo == null)
            {
                _headTopGo = new GameObject("HeadTop");
                _headTopGo.layer = Layer;
            }
            _headTopGo.transform.SetParent(_root, true);
            HeadTop = _headTopGo.transform;
            UpdateHeadTop();

            if (!_boneLogged)
            {
                _boneLogged = true;
                Debug.Log("[Gamesense] 预览骨骼绑定：Head=" + N(Head) + " Neck=" + N(Neck) + " Pelvis=" + N(Pelvis) +
                          " Spine1=" + N(Spine1) + " Spine3=" + N(Spine3) +
                          " LSh=" + N(LShoulder) + " RSh=" + N(RShoulder) +
                          " LArm=" + N(LUpperArm) + "/" + N(LForearm) + "/" + N(LPalm) +
                          " RArm=" + N(RUpperArm) + "/" + N(RForearm) + "/" + N(RPalm) +
                          " LLeg=" + N(LThigh) + "/" + N(LShin) + "/" + N(LFoot) +
                          " RLeg=" + N(RThigh) + "/" + N(RShin) + "/" + N(RFoot));
            }
        }

        static string N(Transform t) => t != null ? t.name : "-";

        static Transform FindUnder(Transform root, params string[] keys)
        {
            if (root == null) return null;
            var list = root.GetComponentsInChildren<Transform>(true);
            Transform best = null;
            for (int i = 0; i < list.Length; i++)
            {
                var t = list[i];
                if (t == null || t == root) continue;
                string n = NormName(t.name);
                for (int k = 0; k < keys.Length; k++)
                {
                    if (n.Contains(NormName(keys[k])))
                    {
                        if (best == null || t.position.y < best.position.y) best = t;
                    }
                }
            }
            return best;
        }

        void UpdateHeadTop()
        {
            if (HeadTop == null || Head == null) return;
            Vector3 p = Head.position + Vector3.up * 0.16f;
            HeadTop.position = p;
        }

        // ---------- 材质与上色 ----------
        public void ApplyChams(bool on, Color vis, Color hid, int style, float brightPct, float fillPct,
                               float outlinePct, float pulse, bool noOccl, bool showVis, bool showHid)
        {
            _wantValid = true;
            _wantOn = on; _wantVis = vis; _wantHid = hid; _wantStyle = style;
            _wantBright = brightPct; _wantFill = fillPct; _wantOutline = outlinePct;
            _wantPulse = pulse; _wantNoOccl = noOccl;
            _wantShowVis = showVis; _wantShowHid = showHid;
            EnsureChamMaterial();
            ApplyChamsNow();
        }

        void DestroyPreviewOverlays()
        {
            for (int i = 0; i < _chamsOverlays.Count; i++)
            {
                var o = _chamsOverlays[i];
                if (o != null) { try { UnityEngine.Object.Destroy(o.gameObject); } catch { } }
            }
            _chamsOverlays.Clear();
        }

        void BuildPreviewOverlays()
        {
            DestroyPreviewOverlays();
            if (_chamMat == null) return;
            for (int i = 0; i < _modelRenderers.Count; i++)
            {
                GameObject go = null;
                try
                {
                    var smr = _modelRenderers[i].TryCast<SkinnedMeshRenderer>();
                    if (smr == null || smr.sharedMesh == null) continue;
                    go = new GameObject("GsChamsOverlay");
                    go.layer = smr.gameObject.layer;
                    go.transform.SetParent(smr.transform, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    var o = go.AddComponent<SkinnedMeshRenderer>();
                    o.sharedMesh = smr.sharedMesh;
                    try { o.bones = smr.bones; } catch { }
                    try { o.rootBone = smr.rootBone; } catch { }
                    try { o.localBounds = smr.localBounds; } catch { }
                    o.updateWhenOffscreen = true;
                    try { o.quality = smr.quality; } catch { }
                    int n = 1;
                    try { var om = smr.sharedMaterials; if (om != null && om.Length > 0) n = om.Length; } catch { }
                    var arr = new Material[n];
                    for (int k = 0; k < n; k++) arr[k] = _chamMat;
                    o.sharedMaterials = arr;
                    try
                    {
                        o.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        o.receiveShadows = false;
                        o.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                        o.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    }
                    catch { }
                    _chamsOverlays.Add(o);
                }
                catch
                {
                    if (go != null) { try { UnityEngine.Object.Destroy(go); } catch { } }
                }
            }
        }

        void ApplyChamsNow()
        {
            if (!_wantValid || !_modelAttached) return;
            if (_chamMat != null)
            {
                Color h = _wantNoOccl ? _wantVis : _wantHid;
                if (_chamMat.HasProperty("_VisibleColor")) _chamMat.SetColor("_VisibleColor", _wantVis);
                if (_chamMat.HasProperty("_HiddenColor")) _chamMat.SetColor("_HiddenColor", h);
                if (_chamMat.HasProperty("_Style")) _chamMat.SetFloat("_Style", _wantStyle);
                if (_chamMat.HasProperty("_Brightness")) _chamMat.SetFloat("_Brightness", Mathf.Clamp(_wantBright / 100f, 0.05f, 3f));
                if (_chamMat.HasProperty("_Fill")) _chamMat.SetFloat("_Fill", Mathf.Clamp01(_wantFill / 100f));
                if (_chamMat.HasProperty("_Outline")) _chamMat.SetFloat("_Outline", Mathf.Clamp01(_wantOutline / 100f) * 0.016f);
                if (_chamMat.HasProperty("_PulseSpeed")) _chamMat.SetFloat("_PulseSpeed", Mathf.Clamp(_wantPulse, 0.5f, 10f));
                if (_chamMat.HasProperty("_RimPower")) _chamMat.SetFloat("_RimPower", 2.0f);
                // 预览专属：按世界 X 平面把隐藏通道（x < WallEdgeX）和可见通道（x >= WallEdgeX）硬切开，
                // 不依赖深度缓冲的 ZTest 行为，保证一半墙内、一半墙外且两色绝不重叠
                if (_chamMat.HasProperty("_CutOn")) _chamMat.SetFloat("_CutOn", 1f);
                if (_chamMat.HasProperty("_CutX")) _chamMat.SetFloat("_CutX", WallEdgeX);
                if (_chamMat.HasProperty("_ShowVis")) _chamMat.SetFloat("_ShowVis", _wantShowVis ? 1f : 0f);
                if (_chamMat.HasProperty("_ShowHid")) _chamMat.SetFloat("_ShowHid", _wantShowHid ? 1f : 0f);
            }

            // 0=关闭 1=可见通道开（整模型换 Chams 材质） 2=只开隐藏通道（保留原模型 + 叠加层）
            int mode = 0;
            if (_wantOn && _chamMat != null && (_wantShowVis || _wantShowHid))
                mode = _wantShowVis ? 1 : 2;
            if (mode == _chamsMode) return;
            _chamsMode = mode;

            DestroyPreviewOverlays();
            for (int i = 0; i < _modelRenderers.Count; i++)
            {
                var r = _modelRenderers[i];
                if (r == null) continue;
                try
                {
                    Material[] orig = i < _origMats.Count ? _origMats[i] : null;
                    if (mode == 1)
                    {
                        int n = (orig != null && orig.Length > 0) ? orig.Length : 1;
                        var arr = new Material[n];
                        for (int k = 0; k < n; k++) arr[k] = _chamMat;
                        r.sharedMaterials = arr;
                        r.SetPropertyBlock(null);
                    }
                    else if (orig != null)
                    {
                        var arr = new Material[orig.Length];
                        for (int k = 0; k < orig.Length; k++) arr[k] = orig[k];
                        r.sharedMaterials = arr;
                    }
                }
                catch { }
            }
            if (mode == 2) BuildPreviewOverlays();
        }

        bool EnsureChamMaterial()
        {
            if (_chamMat != null) return false;
            Shader s = null;
            try { s = GsChams.GetShader(); } catch { }
            if (s == null) return false;
            _chamShader = s;
            _chamMat = new Material(s);
            _chamsMode = -1;
            return true;
        }

        void EnsureSolidMaterials()
        {
            if (ResolveSolidShader() == null) return;
            if (_solidMat == null || _solidMat.shader == null || _solidMat.shader.name != "Gamesense/PreviewSolid")
            {
                _solidMat = MakeSolidMaterial();
                _wallMat = MakeWallMaterial();
                if (_wallRenderer != null) _wallRenderer.sharedMaterial = _wallMat;
            }
        }

        // ---------- 帧更新：真实 Animator 驱动 + 动画循环 ----------
        public void Tick(float dt)
        {
            if (dt > 0.05f) dt = 0.05f;
            _t += dt;
            if (EnsureChamMaterial()) ApplyChamsNow();
            EnsureSolidMaterials();

            // 战局内才允许兜底假人；一旦回到大厅/藏身处就清除假人并重新加载游戏原生模型
            if (_usingFallback)
            {
                bool inRaid = false;
                try { inRaid = GsWorld.InRaid; } catch { }
                if (!inRaid) { ClearFallbackMannequin(); return; }
            }

            // 模型对象如果被战局切换/场景卸载销毁，重置挂载状态并重新加载，不留空白预览
            if (_modelAttached && _modelGo == null)
            {
                _modelAttached = false;
                _model = null;
                _modelRenderers.Clear();
                _origMats.Clear();
                _framed = false;
                _scaledOnce = false;
                _frameWait = 0;
                _chamsMode = -1;
                _attachTries = 0;
                _nextAttach = _t;
                _nextLoaderTry = 0f;
                _nextDirectTry = 0f;
            }

            if (!_modelAttached)
            {
                if (_t >= _nextAttach)
                {
                    _nextAttach = _t + 0.35f;
                    TryAttachRealModel();
                }
                return;
            }

            // 等待骨骼/Aanimator 把包围盒更新出来，再对齐大小与脚底位置
            if (!_framed)
            {
                if (_frameWait > 0) { _frameWait--; return; }
                try
                {
                    if (!_scaledOnce) FrameScale();
                    else if (FrameAlign()) _framed = true;
                }
                catch { }
                return;
            }

            UpdateHeadTop();

            _animT += dt;
            if (_clipMode)
                DriveClipAnimation(dt, _animT);
            // 非片段驱动时完全交给游戏原生 MenuPlayerPoser / Animator，不再叠加任何程序化姿态
        }

        void FrameScale()
        {
            if (_model == null || _modelRenderers.Count == 0) return;
            Bounds b;
            if (!ComputeBounds(out b) || b.size.y < 0.2f || b.size.y > 8f) { _frameWait = 2; return; }
            float scale = 1.78f / b.size.y;
            if (scale > 0.02f && scale < 20f) _holder.localScale = Vector3.one * scale;
            _scaledOnce = true;
            _frameWait = 3;
            Debug.Log("[Gamesense] 预览模型包围盒高=" + b.size.y.ToString("0.00") + "m -> 1.78m（缩放 " + scale.ToString("0.00") + "）");
        }

        bool FrameAlign()
        {
            if (_model == null || _modelRenderers.Count == 0) return false;
            Bounds b;
            if (!ComputeBounds(out b) || b.size.y < 0.2f || b.size.y > 8f) { _frameWait = 2; return false; }
            // x=0.04 居中（左半身落进墙后）、脚底贴地 y=OriginY、z=0
            Vector3 delta = new Vector3(0.04f - b.center.x, OriginY - b.min.y, -b.center.z);
            _holder.position += delta;
            UpdateHeadTop();
            _frameWait = 2;
            // 下一帧再确认一次（动画第一帧姿态可能会让包围盒轻微变化，只对齐一次）
            Debug.Log("[Gamesense] 预览模型已对齐：高=" + b.size.y.ToString("0.00") + "m 宽=" + b.size.x.ToString("0.00") + "m");
            return true;
        }

        bool ComputeBounds(out Bounds b)
        {
            b = new Bounds();
            bool has = false;
            for (int i = 0; i < _modelRenderers.Count; i++)
            {
                var r = _modelRenderers[i];
                if (r == null || !r.enabled) continue;
                Bounds rb;
                try { rb = r.bounds; } catch { continue; }
                if (rb.size.sqrMagnitude < 1e-6f) continue;
                if (!has) { b = rb; has = true; }
                else b.Encapsulate(rb);
            }
            return has;
        }

        // ---------- 投影 / 显隐 ----------
        public bool Project(Transform tr, out Vector2 px)
        {
            return ProjectPos(tr != null ? tr.position : Vector3.zero, out px);
        }

        public bool ProjectPos(Vector3 world, out Vector2 px)
        {
            if (_cam == null) { px = Vector2.zero; return false; }
            Vector3 vp = _cam.WorldToViewportPoint(world);
            px = new Vector2(vp.x * StageW, (1f - vp.y) * StageH);
            return vp.z > 0f;
        }

        public static bool IsBehindWall(Vector3 world)
        {
            return world.x < WallEdgeX;
        }

        public void SetVisible(bool v)
        {
            if (_cam != null && _cam.enabled != v) _cam.enabled = v;
            if (_rootGo != null && _rootGo.activeSelf != v) _rootGo.SetActive(v);
        }

        /// <summary>由某个侧窗（"esp" / "aim"）接管显示：只有当前接管者能隐藏舞台，避免切换页面时互相误关。</summary>
        public void ShowFor(string owner)
        {
            _owner = owner;
            SetVisible(true);
        }

        public void HideFor(string owner)
        {
            if (_owner == owner) SetVisible(false);
        }

        /// <summary>左侧 3D 砖墙显示开关；自瞄预览不需要墙。</summary>
        public void SetWall(bool on)
        {
            _wallOn = on;
            if (_wallGo != null && _wallGo.activeSelf != on) _wallGo.SetActive(on);
        }

        public void Dispose()
        {
            try
            {
                CleanupDirectLoader();
                RestoreNativeModel();
                if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
                if (_camGo != null) UnityEngine.Object.Destroy(_camGo);
                if (Texture != null) { Texture.Release(); UnityEngine.Object.Destroy(Texture); }
                if (_chamMat != null) UnityEngine.Object.Destroy(_chamMat);
                if (_solidMat != null) UnityEngine.Object.Destroy(_solidMat);
                if (_wallMat != null) UnityEngine.Object.Destroy(_wallMat);
                if (_brickTex != null) UnityEngine.Object.Destroy(_brickTex);
            }
            catch { }
        }
    }
}
