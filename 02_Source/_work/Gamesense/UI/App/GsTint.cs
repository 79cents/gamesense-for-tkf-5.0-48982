// GsTint.cs — 夜间模式 / 静态物体上色的「不染色」遮罩
// 两个上色本身在 GsVisualFX 全屏后处理里完成（极低开销，不再重画场景物体）；
// 本文件只负责把不该被染色的人物、尸体、物品、武器（含本地玩家手持武器/手）画进一张遮罩 RT。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsTint
    {
        public static UnityEngine.RenderTexture MaskTex { get { return null; } }
        public static void Init() { }
        public static void Tick(bool wantMask) { }
        public static void ResetAll() { }
    }
}
#else
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gamesense.UI
{
    public static class GsTint
    {
        const float CharScanInterval = 0.5f;
        const float LootMaskDist = 90f;

        struct Rec
        {
            public Renderer R;
            public int Sub;
        }

        public static RenderTexture MaskTex { get; private set; }

        static Shader _shader;
        static bool _shaderWarned;
        static Material _matMask;
        static CommandBuffer _cb;
        static Camera _cbCam;
        static bool _attached;
        static bool _dirty;
        static int _rtW, _rtH;
        static float _nextScan;
        static float _nextLog;

        static readonly List<Rec> _chars = new List<Rec>(64);
        static readonly HashSet<int> _seen = new HashSet<int>();

        public static void Init() { }

        public static void ResetAll()
        {
            Detach();
            ReleaseRT();
            if (_cb != null) { try { _cb.Clear(); } catch { } }
            _chars.Clear();
            _seen.Clear();
            _nextScan = 0f;
        }

        static bool EnsureAssets()
        {
            if (_shader == null)
            {
                try { _shader = GsChams.GetBundleShader("Gamesense/TintMask"); } catch { _shader = null; }
                if (_shader == null && !_shaderWarned)
                {
                    _shaderWarned = true;
                    Debug.LogWarning("[Gamesense] 静态物体上色：bundle 里没有 Gamesense/TintMask Shader，人物遮罩不可用");
                }
            }
            if (_shader == null) return false;
            if (_matMask == null)
            {
                try
                {
                    _matMask = new Material(_shader);
                    _matMask.hideFlags = HideFlags.HideAndDontSave;
                }
                catch { _matMask = null; }
            }
            return _matMask != null;
        }

        static Camera Cam()
        {
            try { return Camera.main; } catch { return null; }
        }

        static void ReleaseRT()
        {
            if (MaskTex != null)
            {
                try { MaskTex.Release(); } catch { }
                try { UnityEngine.Object.Destroy(MaskTex); } catch { }
            }
            MaskTex = null;
            _rtW = _rtH = 0;
        }

        static bool EnsureRT(Camera cam)
        {
            int w = Mathf.Max(1, cam.pixelWidth);
            int h = Mathf.Max(1, cam.pixelHeight);
            if (MaskTex != null && _rtW == w && _rtH == h) return true;
            ReleaseRT();
            try
            {
                var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Gamesense.TintMask",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                rt.Create();
                MaskTex = rt;
                _rtW = w;
                _rtH = h;
                _dirty = true;
                return true;
            }
            catch (Exception e)
            {
                if (Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 10f;
                    Debug.LogWarning("[Gamesense] 静态物体上色：创建人物遮罩 RT 失败 " + e.Message);
                }
                return false;
            }
        }

        static void Detach()
        {
            if (_attached && _cb != null && _cbCam != null)
            {
                try { _cbCam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _cb); } catch { }
            }
            _attached = false;
            _cbCam = null;
        }

        static void EnsureAttached(Camera cam)
        {
            if (_cb == null)
            {
                try { _cb = new CommandBuffer { name = "Gamesense.TintMask" }; } catch { _cb = null; }
            }
            if (_cb == null) return;
            if (_cbCam == cam && _attached) return;
            Detach();
            try
            {
                cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _cb);
                _cbCam = cam;
                _attached = true;
                _dirty = true;
            }
            catch (Exception e)
            {
                if (Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 10f;
                    Debug.LogWarning("[Gamesense] 静态物体上色：人物遮罩 CommandBuffer 挂接失败 " + e.Message);
                }
            }
        }

        // ---------------------------------------------------------------- 每帧驱动（由 GsEnv.ApplyPostFx 调用）

        public static void Tick(bool wantMask)
        {
            if (!wantMask)
            {
                if (_attached || MaskTex != null)
                {
                    Detach();
                    ReleaseRT();
                }
                return;
            }

            var cam = Cam();
            if (cam == null) return;
            if (!EnsureAssets()) return;
            if (!EnsureRT(cam)) return;
            EnsureAttached(cam);
            if (!_attached) return;

            float now = Time.unscaledTime;
            if (now >= _nextScan)
            {
                _nextScan = now + CharScanInterval;
                RefreshCharacters();
                _dirty = true;
            }
            if (_dirty)
            {
                _dirty = false;
                Rebuild();
            }
        }

        static void Rebuild()
        {
            if (_cb == null || !_attached || MaskTex == null || _matMask == null) return;
            try
            {
                _cb.Clear();
                _cb.SetRenderTarget(MaskTex);
                _cb.ClearRenderTarget(false, true, Color.clear);
                var list = _chars;
                for (int i = 0; i < list.Count; i++)
                {
                    var rec = list[i];
                    var r = rec.R;
                    if (r == null) continue;
                    try
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    }
                    catch { continue; }
                    for (int s = 0; s < rec.Sub; s++)
                    {
                        try { _cb.DrawRenderer(r, _matMask, s, 0); } catch { }
                    }
                }
                _cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            }
            catch (Exception e)
            {
                if (Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 10f;
                    Debug.LogWarning("[Gamesense] 静态物体上色：重建人物遮罩失败 " + e.Message);
                }
            }
        }

        // ---------------------------------------------------------------- 不染色对象：人物 / 尸体 / 物品 / 武器

        static void RefreshCharacters()
        {
            _chars.Clear();
            _seen.Clear();
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null) return;

                // 所有玩家（含本地玩家：遮住自己的手/手持武器/模型，避免被染色）
                var reg = gw.RegisteredPlayers;
                if (reg != null)
                {
                    int n = reg.Count;
                    for (int i = 0; i < n; i++)
                    {
                        Player p = null;
                        try { p = reg[i].TryCast<Player>(); } catch { }
                        if (p == null) continue;
                        AddHierarchy(p.gameObject);
                        try
                        {
                            var hands = p.HandsController;
                            if (hands != null) AddHierarchy(hands.gameObject);
                        }
                        catch { }
                    }
                }

                // 尸体（含尸体上穿戴模型）
                var cm = GsWorld.CorpseMarks;
                for (int i = 0; i < cm.Count; i++)
                {
                    try
                    {
                        var body = cm[i].Body;
                        if (body != null) AddHierarchy(body.gameObject);
                    }
                    catch { }
                }

                // 地上的战利品 / 掉落武器（只遮附近会出现在画面里的）
                Vector3 origin = Vector3.zero;
                bool hasOrigin = false;
                try
                {
                    var cam = Camera.main;
                    if (cam != null) { origin = cam.transform.position; hasOrigin = true; }
                }
                catch { }
                float maxSq = LootMaskDist * LootMaskDist;
                try
                {
                    var items = gw.LootItems;
                    if (items != null)
                    {
                        int n = items.Count;
                        for (int i = 0; i < n; i++)
                        {
                            try
                            {
                                var li = items.GetByIndex(i);
                                if (li == null) continue;
                                var t = li.transform;
                                if (t == null) continue;
                                if (hasOrigin)
                                {
                                    Vector3 d = t.position - origin;
                                    if (d.sqrMagnitude > maxSq) continue;
                                }
                                AddHierarchy(t.gameObject);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        static void AddHierarchy(GameObject root)
        {
            if (root == null) return;
            Renderer[] rs = null;
            try { rs = root.GetComponentsInChildren<Renderer>(true); } catch { }
            if (rs == null) return;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null) continue;
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                try { if (r.gameObject.name == "GsChamsOverlay") continue; } catch { }
                int id = r.GetInstanceID();
                if (!_seen.Add(id)) continue;
                int sub = 1;
                try
                {
                    int meshSub = 1;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        var m = smr.sharedMesh;
                        if (m != null) meshSub = Mathf.Max(1, m.subMeshCount);
                    }
                    else
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) meshSub = Mathf.Max(1, mf.sharedMesh.subMeshCount);
                    }
                    int matCount = 1;
                    try
                    {
                        var mats = r.sharedMaterials;
                        if (mats != null) matCount = Mathf.Max(1, mats.Length);
                    }
                    catch { matCount = 1; }
                    // CommandBuffer.DrawRenderer 要求 submeshIndex < renderer.sharedMaterials.Length，否则会跳过并刷警告
                    sub = Mathf.Min(meshSub, matCount);
                }
                catch { sub = 1; }
                _chars.Add(new Rec { R = r, Sub = sub });
            }
        }
    }
}
#endif