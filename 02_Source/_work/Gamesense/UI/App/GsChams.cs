// GsChams.cs — 人物高亮（ESP 页）：给敌方角色渲染器套上游戏自带自发光 Emissive shader
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsChams
    {
        public static void Init() { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsChams
    {
        const string ShaderName = "p0/Reflective/Bumped Emissive Specular SMap";
        static Shader _shader;
        static bool _shaderChecked;
        static float _nextScan;
        static int _lastPowerKey = -1;
        static string _lastColorHex = "";

        class Entry
        {
            public Renderer Renderer;
            public Material[] Mats;
            public Shader[] OrigShaders;
            public bool[] HadKeyword;
            public Color[] OrigEmissive;
            public float[] OrigPower;
            public float[] OrigVis;
            public bool HasEmissive;
        }

        static readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        static readonly List<int> _deadTmp = new List<int>();
        static readonly HashSet<int> _seen = new HashSet<int>();

        static bool CfgOn => GsVars.B("eChams", false);

        public static void Init() { }

        static Shader GetShader()
        {
            if (_shaderChecked) return _shader;
            _shaderChecked = true;
            try { _shader = Shader.Find(ShaderName); } catch { }
            if (_shader == null)
            {
                try { _shader = Shader.Find("p0/Reflective/Bumped Emissive Specular"); } catch { }
            }
            if (_shader == null) Debug.LogWarning("[Gamesense] 人物高亮：找不到自发光 shader " + ShaderName);
            return _shader;
        }

        public static void Tick(float dt)
        {
            bool want = CfgOn && GsWorld.InRaid;
            if (!want)
            {
                if (_entries.Count > 0) RestoreAll();
                return;
            }
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 0.45f;
            ScanAndApply();
        }

        static void ScanAndApply()
        {
            var shader = GetShader();
            if (shader == null) return;
            Color col = GsCol("eChamsColor", new Color(1f, 0.30f, 0.55f, 1f));
            float power = Mathf.Clamp(GsVars.F("eChamsPow", 2.2f), 0.2f, 10f);
            string hex = ColorUtility.ToHtmlStringRGB(col) + "|" + power.ToString("0.00");
            bool updateProps = hex != _lastColorHex;

            _seen.Clear();
            var seen = _seen;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                var reg = gw != null ? gw.RegisteredPlayers : null;
                if (reg != null)
                {
                    foreach (var ip in reg)
                    {
                        Player p = ip as Player;
                        if (p == null || p.IsYourPlayer) continue;
                        bool alive = false;
                        try { alive = p.HealthController != null && p.HealthController.IsAlive; } catch { }
                        if (!alive) continue;
                        PlayerBody body = null;
                        try { body = p.PlayerBody; } catch { }
                        if (body == null) continue;
                        var gameObj = body.gameObject;
                        if (gameObj == null) continue;
                        SkinnedMeshRenderer[] smrs = null;
                        try { smrs = gameObj.GetComponentsInChildren<SkinnedMeshRenderer>(true); } catch { }
                        if (smrs != null)
                        {
                            for (int i = 0; i < smrs.Length; i++)
                            {
                                var r = smrs[i];
                                if (r == null) continue;
                                int id = r.GetInstanceID();
                                if (!seen.Add(id)) continue;
                                if (_entries.TryGetValue(id, out var old))
                                {
                                    if (old.Renderer != null)
                                    {
                                        if (updateProps) ApplyProps(old, col, power);
                                        continue;
                                    }
                                    _entries.Remove(id);
                                }
                                var e = Inject(r, shader, col, power);
                                if (e != null) _entries[id] = e;
                            }
                        }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 人物高亮扫描异常 " + e.Message); }

            // 清理已销毁或本帧未扫到（已死亡/离开）的对象
            _deadTmp.Clear();
            foreach (var kv in _entries)
            {
                if (kv.Value == null || kv.Value.Renderer == null || !seen.Contains(kv.Key)) _deadTmp.Add(kv.Key);
            }
            for (int i = 0; i < _deadTmp.Count; i++)
            {
                if (_entries.TryGetValue(_deadTmp[i], out var dead) && dead != null) RestoreEntry(dead);
                _entries.Remove(_deadTmp[i]);
            }

            if (updateProps)
            {
                _lastColorHex = hex;
                foreach (var kv in _entries) ApplyProps(kv.Value, col, power);
            }
        }

        static Color GsCol(string key, Color def)
        {
            try
            {
                string s = GsVars.Col(key, "#FF4D8C");
                Color c;
                if (!string.IsNullOrEmpty(s) && ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out c)) return c;
            }
            catch { }
            return def;
        }

        static Entry Inject(Renderer r, Shader shader, Color col, float power)
        {
            try
            {
                Material[] mats = r.materials;
                if (mats == null || mats.Length == 0) return null;
                var e = new Entry { Renderer = r, Mats = mats, OrigShaders = new Shader[mats.Length], HadKeyword = new bool[mats.Length], OrigEmissive = new Color[mats.Length], OrigPower = new float[mats.Length], OrigVis = new float[mats.Length] };
                int done = 0;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null) continue;
                    try
                    {
                        if (m.shader.name == "shadow") continue;
                        e.OrigShaders[i] = m.shader;
                        e.HadKeyword[i] = m.IsKeywordEnabled("_EMISSION");
                        if (m.HasProperty("_EmissiveColor")) e.OrigEmissive[i] = m.GetColor("_EmissiveColor");
                        if (m.HasProperty("_EmissionPower")) e.OrigPower[i] = m.GetFloat("_EmissionPower");
                        if (m.HasProperty("_EmissionVisibility")) e.OrigVis[i] = m.GetFloat("_EmissionVisibility");
                        if (m.shader.GetInstanceID() != shader.GetInstanceID()) m.shader = shader;
                        m.EnableKeyword("_EMISSION");
                        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", col);
                        if (m.HasProperty("_EmissionPower")) m.SetFloat("_EmissionPower", power);
                        if (m.HasProperty("_EmissionVisibility")) m.SetFloat("_EmissionVisibility", 1f);
                        done++;
                    }
                    catch { }
                }
                if (done == 0) return null;
                e.HasEmissive = true;
                try { r.materials = mats; } catch { }
                return e;
            }
            catch { return null; }
        }

        static void ApplyProps(Entry e, Color col, float power)
        {
            if (e == null || e.Renderer == null || e.Mats == null) return;
            for (int i = 0; i < e.Mats.Length; i++)
            {
                var m = e.Mats[i];
                if (m == null) continue;
                try
                {
                    if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", col);
                    if (m.HasProperty("_EmissionPower")) m.SetFloat("_EmissionPower", power);
                    if (m.HasProperty("_EmissionVisibility")) m.SetFloat("_EmissionVisibility", 1f);
                }
                catch { }
            }
        }

        static void RestoreAll()
        {
            foreach (var kv in _entries)
            {
                if (kv.Value != null) RestoreEntry(kv.Value);
            }
            _entries.Clear();
            _lastColorHex = "";
        }

        static void RestoreEntry(Entry e)
        {
            try
            {
                if (e.Renderer != null)
                {
                    Material[] cur = e.Renderer.materials;
                    if (cur != null)
                    {
                        int n = Mathf.Min(cur.Length, e.OrigShaders.Length);
                        for (int i = 0; i < n; i++)
                        {
                            var m = cur[i];
                            if (m == null) continue;
                            if (e.OrigShaders[i] != null) m.shader = e.OrigShaders[i];
                            if (!e.HadKeyword[i]) m.DisableKeyword("_EMISSION");
                            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", e.OrigEmissive[i]);
                            if (m.HasProperty("_EmissionPower")) m.SetFloat("_EmissionPower", e.OrigPower[i]);
                            if (m.HasProperty("_EmissionVisibility")) m.SetFloat("_EmissionVisibility", e.OrigVis[i]);
                        }
                        e.Renderer.materials = cur;
                    }
                }
            }
            catch { }
        }
    }
}
#endif