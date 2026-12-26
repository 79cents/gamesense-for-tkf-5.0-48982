// GsSkeletonWorld.cs — ESP 世界空间内部骨骼（嵌在 Chams 透明身体层下面）
// 设计目标：
//   · 20 个模型内部关节（含左右肩）→ 18 段骨骼，用世界空间动态 Mesh 绘制；
//   · Shader 在裁剪空间扩宽，普通视野与倍镜光学相机都是稳定屏幕像素宽度；
//   · 可见层 ZTest LEqual、隔墙层 ZTest Greater；渲染队列 3030 排在 Chams(3020) 后面，
//     骨骼线画在 Chams 透明身体之上，不会被高不透明度身体盖住看不见；
//   · Chams 关闭/只开隐藏通道时由 GsEsp 自动回退到 UI 骨骼，不影响原有可读性。
#if UNITY_EDITOR
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsSkeletonWorld
    {
        public static bool Ready => false;
        public static void Prepare() { }
        public static void BeginFrame() { }
        public static void SetStyle(Color vis, Color hid, float widthPx, bool showHidden) { }
        public static bool Submit(System.IntPtr owner, int layer, Vector3[] jw, bool[] jok,
                                  int[] segA, int[] segB, int segCount) { return false; }
        public static void EndFrame() { }
        public static void HideAll() { }
        public static void Shutdown() { }
    }
}
#else
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gamesense.UI
{
    public static class GsSkeletonWorld
    {
        const int PoolSize = 48;
        const int SkeletonQueue = 3030;

        sealed class Entry
        {
            public IntPtr Owner;
            public GameObject Go;
            public MeshFilter Mf;
            public MeshRenderer Mr;
            public Mesh Mesh;
            public int Stamp;
        }

        static Transform _root;
        static Material _mat;
        static readonly List<Entry> _pool = new List<Entry>(PoolSize);
        static readonly List<Entry> _free = new List<Entry>(PoolSize);
        static readonly Dictionary<IntPtr, Entry> _byOwner = new Dictionary<IntPtr, Entry>(PoolSize);
        static readonly List<IntPtr> _deadOwners = new List<IntPtr>(16);
        static bool _built;
        static int _frame;
        static bool _submitDiag;
        static bool _submitFailLogged;

        // 动态网格缓冲（IL2CPP 的 Mesh 接口接收 Il2CppSystem List，不能用 System List 直接传）
        static readonly Il2CppSystem.Collections.Generic.List<Vector3> _verts =
            new Il2CppSystem.Collections.Generic.List<Vector3>();
        static readonly Il2CppSystem.Collections.Generic.List<Vector4> _uv0 =
            new Il2CppSystem.Collections.Generic.List<Vector4>();
        static readonly Il2CppSystem.Collections.Generic.List<Vector2> _uv1 =
            new Il2CppSystem.Collections.Generic.List<Vector2>();
        static readonly Il2CppSystem.Collections.Generic.List<int> _tris =
            new Il2CppSystem.Collections.Generic.List<int>();

        // 不能把 _built 放进 Ready：_built 只在 Submit 里的 EnsureBuilt 才置位，
        // 而 Submit 开头又先用 Ready 拦截，会形成死锁导致世界骨骼永远不提交、一直回退 UI 骨骼。
        public static bool Ready => _mat != null;

        /// <summary>异步从 gamesense_chams.bundle 取 Gamesense/Skeleton Shader；未加载完时返回，调用方回退 UI 骨骼。</summary>
        public static void Prepare()
        {
            if (_mat != null) return;
            Shader sh = GsChams.GetBundleShader("Gamesense/Skeleton");
            if (sh == null) return;
            try
            {
                var m = new Material(sh);
                m.hideFlags = HideFlags.HideAndDontSave;
                // 必须排在 Chams 透明身体（3020）之后：Chams 是半透明 Alpha 混合，先画骨骼会被身体颜色覆盖；
                // 排在 3030 才能保证骨骼在模型表面上清晰可见，位置仍由同一套世界骨架驱动。
                m.renderQueue = SkeletonQueue;
                m.SetColor("_VisibleColor", new Color(0.30f, 0.64f, 1f, 1f));
                m.SetColor("_HiddenColor", new Color(0.70f, 0.30f, 1f, 1f));
                m.SetFloat("_Width", 2f);
                m.SetFloat("_Alpha", 0.95f);
                m.SetFloat("_ShowHidden", 1f);
                _mat = m;
                Debug.Log("[Gamesense] ESP 世界骨骼 Shader 已加载（队列 " + SkeletonQueue + "）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] ESP 世界骨骼 Shader 创建失败：" + e.Message);
            }
        }

        static void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            try
            {
                var go = new GameObject("~GsSkeletonWorld");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _root = go.transform;
                _root.position = Vector3.zero;
                _root.rotation = Quaternion.identity;
                _root.localScale = Vector3.one;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] ESP 世界骨骼根节点创建失败：" + e.Message);
                _root = null;
            }
        }

        static Entry CreateEntry()
        {
            if (_root == null || _mat == null) return null;
            try
            {
                var e = new Entry();
                var go = new GameObject("GsSkel" + _pool.Count);
                go.transform.SetParent(_root, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                e.Go = go;

                var mf = go.AddComponent<MeshFilter>();
                var mesh = new Mesh();
                mesh.name = "GsSkelMesh" + _pool.Count;
                try { mesh.MarkDynamic(); } catch { }
                mf.sharedMesh = mesh;
                e.Mf = mf;
                e.Mesh = mesh;

                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mat;
                try { mr.shadowCastingMode = ShadowCastingMode.Off; } catch { }
                try { mr.receiveShadows = false; } catch { }
                try { mr.lightProbeUsage = LightProbeUsage.Off; } catch { }
                try { mr.reflectionProbeUsage = ReflectionProbeUsage.Off; } catch { }
                try { mr.allowOcclusionWhenDynamic = false; } catch { }
                mr.enabled = false;
                e.Mr = mr;
                _pool.Add(e);
                return e;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Gamesense] ESP 世界骨骼渲染件创建失败：" + ex.Message);
                return null;
            }
        }

        static Entry GetEntry(IntPtr owner)
        {
            Entry e;
            if (_byOwner.TryGetValue(owner, out e) && e != null && e.Go != null) return e;

            // 优先复用 HideAll/EndFrame 归还的渲染件，避免开关 Chams 时不断新建对象把池耗光
            while (_free.Count > 0)
            {
                e = _free[_free.Count - 1];
                _free.RemoveAt(_free.Count - 1);
                if (e != null && e.Go != null)
                {
                    e.Owner = owner;
                    e.Stamp = 0;
                    _byOwner[owner] = e;
                    return e;
                }
            }

            if (_pool.Count < PoolSize)
            {
                e = CreateEntry();
                if (e == null) return null;
                e.Owner = owner;
                e.Stamp = 0;
                _byOwner[owner] = e;
                return e;
            }

            Entry victim = null;
            int oldest = int.MaxValue;
            foreach (var kv in _byOwner)
            {
                var c = kv.Value;
                if (c == null) continue;
                if (c.Stamp < oldest) { oldest = c.Stamp; victim = c; }
            }
            if (victim == null) return null;
            _byOwner.Remove(victim.Owner);
            victim.Owner = owner;
            victim.Stamp = 0;
            _byOwner[owner] = victim;
            return victim;
        }

        public static void SetStyle(Color vis, Color hid, float widthPx, bool showHidden)
        {
            if (_mat == null) return;
            try
            {
                _mat.SetColor("_VisibleColor", vis);
                _mat.SetColor("_HiddenColor", hid);
                _mat.SetFloat("_Width", Mathf.Clamp(widthPx, 1.0f, 10.0f));
                _mat.SetFloat("_Alpha", 0.96f);
                _mat.SetFloat("_ShowHidden", showHidden ? 1f : 0f);
                if (_mat.renderQueue != SkeletonQueue) _mat.renderQueue = SkeletonQueue;
            }
            catch { }
        }

        public static void BeginFrame()
        {
            _frame++;
            if (_frame == int.MaxValue)
            {
                _frame = 1;
                for (int i = 0; i < _pool.Count; i++)
                    if (_pool[i] != null) _pool[i].Stamp = 0;
            }
        }

        static void AddVert(Vector3 a, Vector3 b, float t, float side)
        {
            _verts.Add(a);
            _uv0.Add(new Vector4(b.x, b.y, b.z, t));
            _uv1.Add(new Vector2(side, 0f));
        }

        static void AddSegment(Vector3 a, Vector3 b)
        {
            if ((a - b).sqrMagnitude < 0.000001f) return;
            int v0 = _verts.Count;
            AddVert(a, b, 0f, -1f);
            AddVert(a, b, 0f, 1f);
            AddVert(a, b, 1f, -1f);
            AddVert(a, b, 1f, 1f);
            _tris.Add(v0); _tris.Add(v0 + 1); _tris.Add(v0 + 2);
            _tris.Add(v0 + 2); _tris.Add(v0 + 1); _tris.Add(v0 + 3);
        }

        /// <summary>提交一名玩家的世界空间骨骼（每帧调用；未在本帧提交的渲染件会在 EndFrame 隐藏）。
        /// ring 参数用于把头部圆环也放进同一世界网格：由光学/主相机原生投影，开镜与切倍率时不会和模型错位。</summary>
        public static bool Submit(IntPtr owner, int layer, Vector3[] jw, bool[] jok,
                                  int[] segA, int[] segB, int segCount,
                                  bool ring, Vector3 ringCenter, float ringRadius,
                                  Vector3 ringRight, Vector3 ringUp)
        {
            if (!Ready || owner == IntPtr.Zero || jw == null || jok == null || segA == null || segB == null)
                return false;
            EnsureBuilt();
            if (_root == null) return false;
            Entry e = GetEntry(owner);
            if (e == null) return false;
            e.Stamp = _frame;
            try
            {
                if (e.Go.layer != layer) e.Go.layer = layer;
            }
            catch { }

            _verts.Clear();
            _uv0.Clear();
            _uv1.Clear();
            _tris.Clear();

            int n = segCount;
            if (n > segA.Length) n = segA.Length;
            if (n > segB.Length) n = segB.Length;
            for (int i = 0; i < n; i++)
            {
                int ia = segA[i], ib = segB[i];
                if (ia < 0 || ib < 0 || ia >= jw.Length || ib >= jw.Length || ia >= jok.Length || ib >= jok.Length) continue;
                if (!jok[ia] || !jok[ib]) continue;
                AddSegment(jw[ia], jw[ib]);
            }

            if (ring && ringRadius > 0.005f)
            {
                const int sides = 16;
                float step = Mathf.PI * 2f / sides;
                Vector3 prev = ringCenter + ringRight * ringRadius;
                for (int i = 1; i <= sides; i++)
                {
                    float ang = i * step;
                    Vector3 cur = ringCenter + (ringRight * Mathf.Cos(ang) + ringUp * Mathf.Sin(ang)) * ringRadius;
                    AddSegment(prev, cur);
                    prev = cur;
                }
            }

            if (_verts.Count == 0)
            {
                // 没有可画的段：返回 false 让 GsEsp 回退 UI 骨骼（至少保留头/关节圆点）
                if (e.Mr.enabled) e.Mr.enabled = false;
                return false;
            }

            try
            {
                e.Mesh.Clear();
                e.Mesh.SetVertices(_verts);
                e.Mesh.SetUVs(0, _uv0);
                e.Mesh.SetUVs(1, _uv1);
                e.Mesh.SetTriangles(_tris, 0);
                e.Mesh.RecalculateBounds();
                if (!e.Mr.enabled) e.Mr.enabled = true;
                if (!_submitDiag)
                {
                    _submitDiag = true;
                    try { Debug.Log("[Gamesense] ESP 世界骨骼提交成功: layer=" + layer + " verts=" + _verts.Count + " segments=" + n + " ring=" + ring); } catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                if (e.Mr.enabled) e.Mr.enabled = false;
                if (!_submitFailLogged)
                {
                    _submitFailLogged = true;
                    Debug.LogWarning("[Gamesense] ESP 世界骨骼网格提交失败：" + ex.Message);
                }
                return false;
            }
        }

        public static void EndFrame()
        {
            if (_byOwner.Count == 0) return;
            _deadOwners.Clear();
            foreach (var kv in _byOwner)
            {
                var e = kv.Value;
                if (e == null || e.Stamp != _frame) _deadOwners.Add(kv.Key);
            }
            for (int i = 0; i < _deadOwners.Count; i++)
            {
                Entry e;
                if (_byOwner.TryGetValue(_deadOwners[i], out e) && e != null)
                {
                    if (e.Mr != null && e.Mr.enabled) e.Mr.enabled = false;
                    _free.Add(e);
                }
                _byOwner.Remove(_deadOwners[i]);
            }
            _deadOwners.Clear();
        }

        public static void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                var e = _pool[i];
                if (e != null && e.Mr != null && e.Mr.enabled) e.Mr.enabled = false;
            }
            _byOwner.Clear();
            _free.Clear();
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i] != null) _free.Add(_pool[i]);
        }

        public static void Shutdown()
        {
            HideAll();
            try { if (_root != null) UnityEngine.Object.Destroy(_root.gameObject); } catch { }
            try { if (_mat != null) UnityEngine.Object.Destroy(_mat); } catch { }
            _root = null;
            _mat = null;
            _pool.Clear();
            _free.Clear();
            _byOwner.Clear();
            _built = false;
        }
    }
}
#endif