// GsMap.cs — 地图与小地图（按 SPT-DynamicMaps 源码重构，2026-12-17）
//
// 坐标模型与源码一致：
//   Q(world) = Rot(CoordinateRotation) * (world.x - MidX, world.z - MidY)   // 相对包围盒中心的平面坐标（米）
//   屏幕位置 = Q * pxPerM。图标保持正放；玩家/敌人箭头屏幕旋转 = Rot - yaw。
//
// 资源（全部放 <插件目录>\maps\，运行时相对 dll 读取）：
//   <key>.raw / <key>__<layer>.raw  底图（RGBA 顶行序，运行时翻转成 Texture2D）
//   markers\*.raw + markers.txt     源码自带的 19 个标记图标
//   mapdata.txt                     各图 StaticMarkers / Labels（由源码 JSONC 生成）
//   layers.txt                      楼层包围盒
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.Vehicle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsMap
    {
        // ==================== 数据模型 ====================

        enum MkCat { Extract, Secret, Transit, Quest, LockedDoor, Switch, Btr, Corpse, Airdrop, Backpack, Stash, Loot, Other }

        enum LayerStatus { Hidden, Underneath, OnTop, FullReveal }

        sealed class Def
        {
            public string Key;
            public string Name;
            public string[] Ids;
            public float MinX, MinY, MaxX, MaxY;
            public float Rot;
            public int W, H;

            public float MidX, MidY;
            public float SpanW, SpanH;
            public float Rw, Rh;     // 旋转后屏幕空间的宽高（米）
            public int DefaultLevel;

            public List<LayerDef> Layers;
            public MapData Data;

            public void Init()
            {
                MidX = (MinX + MaxX) * 0.5f;
                MidY = (MinY + MaxY) * 0.5f;
                SpanW = MaxX - MinX;
                SpanH = MaxY - MinY;
                float rad = Rot * Mathf.Deg2Rad;
                float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
                Rw = Mathf.Abs(SpanW * c) + Mathf.Abs(SpanH * s);
                Rh = Mathf.Abs(SpanW * s) + Mathf.Abs(SpanH * c);
            }
        }

        sealed class LayerDef
        {
            public int Level;
            public string Raw;
            public readonly List<Box> Boxes = new List<Box>();
            public float MidZ;
        }

        struct Box
        {
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

            // 源码游戏坐标：x=世界x，y=世界z（平面南北），z=世界y（高度）
            // layers.txt 的列顺序也是 minx|miny|minz|maxx|maxy|maxz
            public bool Has(Vector3 p)
            {
                return p.x > MinX && p.x < MaxX
                    && p.z > MinY && p.z < MaxY
                    && p.y > MinZ && p.y < MaxZ;
            }

            public float Volume
            {
                get { return (MaxX - MinX) * (MaxY - MinY) * (MaxZ - MinZ); }
            }
        }

        sealed class MarkerDef
        {
            public MkCat Cat;
            public string Icon;
            public Color Color;
            public bool ShowInRaid;
            public Vector3 Pos;      // Unity 坐标 (x, 高度, 平面z)
            public string Text;
            public string KeyId;     // 锁门标记对应钥匙 TemplateId（mapdata 第 11 列，可空）
        }

        sealed class LabelDef
        {
            public Vector3 Pos;
            public float FontSize;
            public float Deg;
            public Color Color;
            public string Text;
        }

        sealed class QuestPointDef
        {
            public Vector3 Pos;
            public string Zh;
            public string En;
            public string Qid;
        }

        sealed class MapData
        {
            public readonly List<MarkerDef> Markers = new List<MarkerDef>();
            public readonly List<LabelDef> Labels = new List<LabelDef>();
            public readonly List<QuestPointDef> QuestPoints = new List<QuestPointDef>();
        }

        sealed class DynMarker
        {
            public MkCat Cat;
            public string Icon;
            public Color Color;
            public Vector3 Pos;
            public string Text;
            public int LayerIdx;
        }

        // ==================== 表加载 ====================

        static readonly Dictionary<string, List<LayerDef>> _layerTable =
            new Dictionary<string, List<LayerDef>>(StringComparer.OrdinalIgnoreCase);
        static bool _layerTableTried;

        static readonly Dictionary<string, MapData> _mapData =
            new Dictionary<string, MapData>(StringComparer.OrdinalIgnoreCase);
        static bool _mapDataTried;

        static readonly Dictionary<string, Vector2Int> _iconDims =
            new Dictionary<string, Vector2Int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Sprite> _iconSprites =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static bool _iconTableTried;
        static string _mapsDir = "";

        static float Num(string s)
        {
            float v;
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            return v;
        }

        static Color ParseHex(string s, Color def)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 8) return def;
            try
            {
                byte r = byte.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte a = byte.Parse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return new Color32(r, g, b, a);
            }
            catch { return def; }
        }

        static MkCat ParseCat(string s)
        {
            if (string.IsNullOrEmpty(s)) return MkCat.Other;
            switch (s.Trim())
            {
                case "Extract": return MkCat.Extract;
                case "Secret": return MkCat.Secret;
                case "Transit": return MkCat.Transit;
                case "Quest": return MkCat.Quest;
                case "LockedDoor":
                case "Locked Door": return MkCat.LockedDoor;
                case "Switch": return MkCat.Switch;
                default: return MkCat.Other;
            }
        }

        static void LoadLayerTable(string dir)
        {
            if (_layerTableTried) return;
            _layerTableTried = true;
            try
            {
                var path = Path.Combine(dir, "layers.txt");
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[Gamesense] 缺 maps\\layers.txt，地图只有单层，无法自动切楼层");
                    return;
                }
                var lines = File.ReadAllLines(path);
                int n = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    var p = line.Split('|');
                    if (p.Length < 9) continue;

                    string key = p[0];
                    int level;
                    if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out level)) continue;
                    string rawName = p[2];

                    List<LayerDef> list;
                    if (!_layerTable.TryGetValue(key, out list))
                    {
                        list = new List<LayerDef>();
                        _layerTable[key] = list;
                    }

                    LayerDef ld = null;
                    for (int k = 0; k < list.Count; k++)
                        if (string.Equals(list[k].Raw, rawName, StringComparison.OrdinalIgnoreCase)) { ld = list[k]; break; }
                    if (ld == null)
                    {
                        ld = new LayerDef { Level = level, Raw = rawName };
                        list.Add(ld);
                    }
                    ld.Boxes.Add(new Box
                    {
                        MinX = Num(p[3]), MinY = Num(p[4]), MinZ = Num(p[5]),
                        MaxX = Num(p[6]), MaxY = Num(p[7]), MaxZ = Num(p[8])
                    });
                    n++;
                }

                foreach (var kv in _layerTable)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        var L = kv.Value[i];
                        float sum = 0f;
                        for (int k = 0; k < L.Boxes.Count; k++)
                            sum += (L.Boxes[k].MinZ + L.Boxes[k].MaxZ) * 0.5f;
                        L.MidZ = L.Boxes.Count > 0 ? sum / L.Boxes.Count : 0f;
                    }
                    kv.Value.Sort((a, b) => a.Level.CompareTo(b.Level));
                }
                Debug.Log("[Gamesense] 楼层表已载入：" + _layerTable.Count + " 张图 / " + n + " 个判定盒子");
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] layers.txt 解析失败：" + e.GetType().Name + " - " + e.Message);
            }
        }

        static void LoadDynTables(string dir)
        {
            _mapsDir = dir;
            if (_mapDataTried) return;
            _mapDataTried = true;
            try
            {
                var path = Path.Combine(dir, "mapdata.txt");
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[Gamesense] 缺 maps\\mapdata.txt，地图无静态标记/地名");
                    return;
                }
                var lines = File.ReadAllLines(path);
                int nm = 0, nl = 0, nq = 0;
                string qpPath = Path.Combine(dir, "questpoints.txt");
                if (File.Exists(qpPath))
                {
                    var qlines = File.ReadAllLines(qpPath);
                    for (int i = 0; i < qlines.Length; i++)
                    {
                        var line = qlines[i];
                        if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                        var p = line.Split('|');
                        if (p[0] != "P" || p.Length < 9) continue;
                        string key = p[1];
                        MapData md;
                        if (!_mapData.TryGetValue(key, out md)) { md = new MapData(); _mapData[key] = md; }
                        md.QuestPoints.Add(new QuestPointDef
                        {
                            Pos = new Vector3(Num(p[2]), Num(p[3]), Num(p[4])),
                            Zh = p[5],
                            En = p[6],
                            Qid = p[7]
                        });
                        nq++;
                    }
                }
                else
                {
                    Debug.LogWarning("[Gamesense] 缺 maps\\questpoints.txt，地图不显示全任务地点");
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    var p = line.Split('|');
                    if (p[0] == "M" && p.Length >= 10)
                    {
                        string key = p[1];
                        MapData md;
                        if (!_mapData.TryGetValue(key, out md)) { md = new MapData(); _mapData[key] = md; }
                        md.Markers.Add(new MarkerDef
                        {
                            Cat = ParseCat(p[2]),
                            Icon = p[3],
                            Color = ParseHex(p[4], Color.white),
                            ShowInRaid = p[5] == "1",
                            Pos = new Vector3(Num(p[6]), Num(p[7]), Num(p[8])),
                            Text = p[9],
                            KeyId = p.Length >= 11 ? p[10].Trim() : ""
                        });
                        nm++;
                    }
                    else if (p[0] == "L" && p.Length >= 10)
                    {
                        string key = p[1];
                        MapData md;
                        if (!_mapData.TryGetValue(key, out md)) { md = new MapData(); _mapData[key] = md; }
                        md.Labels.Add(new LabelDef
                        {
                            Pos = new Vector3(Num(p[3]), Num(p[4]), Num(p[5])),
                            FontSize = Num(p[6]),
                            Deg = Num(p[7]),
                            Color = ParseHex(p[8], Color.white),
                            Text = p[9]
                        });
                        nl++;
                    }
                }
                Debug.Log("[Gamesense] 地图标记表已载入：" + _mapData.Count + " 张图 / " + nm + " 个静态标记 / "
                          + nl + " 个地名标签 / " + nq + " 个任务地点");
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] mapdata.txt 解析失败：" + e.GetType().Name + " - " + e.Message);
            }
        }

        static void EnsureIconTable()
        {
            if (_iconTableTried) return;
            _iconTableTried = true;
            try
            {
                var dir = MapDir();
                if (string.IsNullOrEmpty(dir)) return;
                var path = Path.Combine(dir, "markers", "markers.txt");
                if (!File.Exists(path)) return;
                var lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    var p = lines[i].Split('|');
                    if (p.Length < 3) continue;
                    int w, h;
                    if (!int.TryParse(p[1], out w) || !int.TryParse(p[2], out h)) continue;
                    _iconDims[p[0]] = new Vector2Int(w, h);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] markers.txt 解析失败：" + e.Message);
            }
        }

        static Sprite Icon(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Sprite sp;
            if (_iconSprites.TryGetValue(name, out sp)) return sp;

            EnsureIconTable();
            Vector2Int dim;
            if (!_iconDims.TryGetValue(name, out dim))
            {
                _iconSprites[name] = null;
                return null;
            }
            try
            {
                var dir = !string.IsNullOrEmpty(_mapsDir) ? _mapsDir : MapDir();
                var path = Path.Combine(dir, "markers", name + ".raw");
                if (!File.Exists(path)) { _iconSprites[name] = null; return null; }
                var bytes = File.ReadAllBytes(path);
                int w = dim.x, h = dim.y;
                int need = w * h * 4;
                if (bytes.Length != need)
                {
                    Debug.LogError("[Gamesense] 标记图标 " + name + " 尺寸不符：" + bytes.Length + " / " + need);
                    _iconSprites[name] = null;
                    return null;
                }
                var px = new Color32[need / 4];
                int stride = w * 4;
                for (int y = 0; y < h; y++)
                {
                    int src = y * stride;
                    int dst = (h - 1 - y) * w;
                    for (int x = 0; x < w; x++)
                    {
                        int o = src + x * 4;
                        px[dst + x] = new Color32(bytes[o + 2], bytes[o + 1], bytes[o + 0], bytes[o + 3]);
                    }
                }
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixels32(px);
                tex.Apply(false, false);
                tex.name = "gs_mk_" + name;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _iconSprites[name] = sp;
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 标记图标 " + name + " 载入失败：" + e.Message);
                _iconSprites[name] = null;
                return null;
            }
        }

        // ==================== 地图定义 ====================

        static Def Mk(string key, string name, string[] ids,
                      float minx, float miny, float maxx, float maxy,
                      float rot, int w, int h)
        {
            var d = new Def
            {
                Key = key, Name = name, Ids = ids,
                MinX = minx, MinY = miny, MaxX = maxx, MaxY = maxy,
                Rot = rot, W = w, H = h, DefaultLevel = 0
            };
            d.Init();
            return d;
        }

        static readonly Def[] Defs = new Def[]
        {
            Mk("Customs_TarkovDev",       "海关",     new[]{"bigmap"},                        -372,   -306,    698,  235, 180f, 1400,  708),
            Mk("Factory_TarkovDev",       "工厂",     new[]{"factory4_day","factory4_night"},  -65,   -64.5f,  77.6f, 67.2f, 90f,  512,  554),
            Mk("GroundZero_TarkovDev",    "中心区",   new[]{"Sandbox","Sandbox_high"},          -99,   -124,    249,  364, 180f,  557,  781),
            Mk("Interchange_TarkovDev",   "立交桥",   new[]{"Interchange"},                    -364,   -443,    534,  452, 180f, 1400, 1395),
            Mk("Labs_TarkovDev",          "实验室",   new[]{"laboratory"},                     -292,   -441,    -96, -223, 270f,  569,  512),
            Mk("Labyrinth",               "迷宫",     new[]{"Labyrinth"},                       -52.5f, -36.5f,   50.7f, 75.3f, 90f,  555,  512),
            Mk("Lighthouse_TarkovData",   "灯塔",     new[]{"Lighthouse"},                     -545,   -998,    512,  721, 180f,  861, 1400),
            Mk("Reserve_TarkovData",      "储备站",   new[]{"RezervBase"},                     -303.5f, -275,    292,  271.5f, 180f, 953,  874),
            Mk("Shoreline_TarkovData",    "海岸线",   new[]{"Shoreline"},                     -1060,   -415,    508,  622, 180f, 1400,  926),
            Mk("Streets_TarkovData",      "街区",     new[]{"TarkovStreets"},                  -279,   -299,    324,  533, 180f,  965, 1331),
            Mk("Woods_TarkovData",        "森林",     new[]{"Woods"},                          -756,   -915,    647,  443, 180f, 1400, 1355),
        };

        // ==================== 运行时状态 ====================

        static Def _cur;
        static string _curId = "";

        static Texture2D[] _layerTex;
        static string[] _layerTexName;
        static int _layerIdx;
        static bool _layerManual;

        static float _probeNext;

        public static bool HasDef { get { return _cur != null; } }

        static int LayerCount
        {
            get
            {
                var d = _cur;
                if (d == null) return 0;
                return (d.Layers != null && d.Layers.Count > 0) ? d.Layers.Count : 1;
            }
        }

        static Texture2D CurTex
        {
            get
            {
                if (_layerTex == null) return null;
                int i = _layerIdx;
                if (i < 0 || i >= _layerTex.Length) i = 0;
                return _layerTex[i];
            }
        }

        public static bool HasTex { get { return CurTex != null; } }
        public static string MapName { get { return _cur != null ? _cur.Name : ""; } }

        // ==================== 坐标换算 ====================

        static Vector2 RotVec(float x, float y, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(x * c - y * s, x * s + y * c);
        }

        /// <summary>世界坐标 → 相对地图中心的屏幕平面坐标（米，y 向上）。</summary>
        static Vector2 Q(Def d, Vector3 world)
        {
            return RotVec(world.x - d.MidX, world.z - d.MidY, d.Rot);
        }

        public static bool WorldToUV(Vector3 world, out Vector2 uv)
        {
            uv = default(Vector2);
            var d = _cur;
            if (d == null) return false;
            Vector2 q = Q(d, world);
            uv = new Vector2(0.5f + q.x / Mathf.Max(0.01f, d.Rw),
                             0.5f + q.y / Mathf.Max(0.01f, d.Rh));
            return true;
        }

        public static float PixelsPerMeter()
        {
            var d = _cur;
            if (d == null) return 1f;
            return Mathf.Max(d.W / Mathf.Max(0.01f, d.Rw), d.H / Mathf.Max(0.01f, d.Rh));
        }

        public static Vector3 MyPos { get { return GsWorld.MyPos; } }
        public static float MyYaw { get { return GsWorld.MyYaw; } }

        // ==================== 楼层判定（按源码：严格包含 + 最小体积） ====================

        static int PickLayerStrict(Def d, Vector3 p)
        {
            var ls = d != null ? d.Layers : null;
            if (ls == null || ls.Count == 0) return -1;
            int best = -1;
            float bestVol = float.MaxValue;
            for (int i = 0; i < ls.Count; i++)
            {
                var L = ls[i];
                for (int k = 0; k < L.Boxes.Count; k++)
                {
                    if (!L.Boxes[k].Has(p)) continue;
                    float vol = L.Boxes[k].Volume;
                    if (vol < bestVol) { bestVol = vol; best = i; }
                }
            }
            return best;
        }

        /// <summary>玩家自动切层用：严格命中优先，否则保持当前层。</summary>
        static int PickLayer(Def d, Vector3 p, int fallbackIdx)
        {
            int idx = PickLayerStrict(d, p);
            if (idx >= 0) return idx;
            if (d == null || d.Layers == null || d.Layers.Count == 0) return 0;
            if (fallbackIdx >= 0 && fallbackIdx < d.Layers.Count) return fallbackIdx;
            return 0;
        }

        static LayerDef CurLayer
        {
            get
            {
                var d = _cur;
                if (d == null || d.Layers == null || d.Layers.Count == 0) return null;
                int i = _layerIdx;
                if (i < 0 || i >= d.Layers.Count) i = 0;
                return d.Layers[i];
            }
        }

        static int SelectedLevel
        {
            get
            {
                var L = CurLayer;
                return L != null ? L.Level : (_cur != null ? _cur.DefaultLevel : 0);
            }
        }

        static string CurLayerLabel
        {
            get
            {
                var L = CurLayer;
                if (L == null) return "";
                return LayerLabelOf(L.Level);
            }
        }

        static string LayerLabelOf(int level)
        {
            if (level == 0) return "1F";
            return level > 0 ? (level + 1) + "F" : (-level) + "B";
        }

        // ==================== 纹理加载 ====================

        static string MapDir()
        {
            try
            {
                var asm = typeof(GsMap).Assembly;
                var loc = asm != null ? asm.Location : null;
                if (!string.IsNullOrEmpty(loc))
                {
                    var dir = Path.Combine(Path.GetDirectoryName(loc) ?? "", "maps");
                    if (Directory.Exists(dir)) return dir;
                }
            }
            catch { }

            try
            {
                return Path.Combine(GsConfigIO.Root, "maps");
            }
            catch { }
            return "";
        }

        static Texture2D LoadRaw(string dir, string rawName, int w, int h)
        {
            try
            {
                var path = Path.Combine(dir, rawName + ".raw");
                if (!File.Exists(path)) return null;

                var bytes = File.ReadAllBytes(path);
                int need = w * h * 4;
                if (bytes.Length != need)
                {
                    Debug.LogError("[Gamesense] 地图 " + rawName + " 尺寸不符：期望 " + need + " 实际 " + bytes.Length);
                    return null;
                }

                var px = new Color32[need / 4];
                int stride = w * 4;
                for (int y = 0; y < h; y++)
                {
                    int src = y * stride;
                    int dst = (h - 1 - y) * w;
                    for (int x = 0; x < w; x++)
                    {
                        int o = src + x * 4;
                        px[dst + x] = new Color32(bytes[o + 2], bytes[o + 1], bytes[o + 0], bytes[o + 3]);
                    }
                }

                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                t.hideFlags = HideFlags.HideAndDontSave;
                t.SetPixels32(px);
                t.Apply(false, false);
                t.name = "gs_map_" + rawName;
                t.wrapMode = TextureWrapMode.Clamp;
                t.filterMode = FilterMode.Bilinear;
                return t;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 地图 " + rawName + " 载入失败：" + e.Message);
                return null;
            }
        }

        static void ReleaseLayers()
        {
            if (_layerTex != null)
            {
                for (int i = 0; i < _layerTex.Length; i++)
                {
                    if (_layerTex[i] != null)
                    {
                        try { UnityEngine.Object.Destroy(_layerTex[i]); } catch { }
                    }
                }
            }
            _layerTex = null;
            _layerTexName = null;
            _layerIdx = 0;
            _layerManual = false;
        }

        static bool EnsureLayerAt(int idx)
        {
            var d = _cur;
            if (d == null) return false;
            var ls = d.Layers;
            int count = (ls != null && ls.Count > 0) ? ls.Count : 1;
            if (_layerTex == null || _layerTex.Length != count)
            {
                // 换地图/重建数组时保留当前层下标和手动切层状态（旧实现会在这里被清回 0 层）
                int keepIdx = _layerIdx;
                bool keepManual = _layerManual;
                ReleaseLayers();
                _layerIdx = keepIdx;
                _layerManual = keepManual;
                _layerTex = new Texture2D[count];
                _layerTexName = new string[count];
            }
            if (idx < 0 || idx >= count) idx = 0;
            if (_layerTex[idx] != null) return true;

            var dir = MapDir();
            LoadLayerTable(dir);
            LoadDynTables(dir);

            string rawName = (ls != null && ls.Count > 0) ? ls[idx].Raw : d.Key;
            if (_layerTexName[idx] != null && _layerTexName[idx] != rawName) return false;

            var t = LoadRaw(dir, rawName, d.W, d.H);
            if (t != null)
            {
                _layerTex[idx] = t;
                _layerTexName[idx] = rawName;
                Debug.Log("[Gamesense] 地图底图已载入：" + d.Name
                          + (ls != null && ls.Count > 0 ? (" " + LayerLabelOf(ls[idx].Level) + " / " + rawName) : "")
                          + " " + d.W + "x" + d.H);
                return true;
            }

            Debug.LogWarning("[Gamesense] 地图底图缺失：" + rawName + ".raw（目录 " + dir + "），小地图退化为纯雷达");
            _layerTexName[idx] = rawName;
            return false;
        }

        static bool EnsureLayer()
        {
            var d = _cur;
            if (d == null) return false;
            int count = LayerCount;
            if (_layerIdx < 0 || _layerIdx >= count) _layerIdx = 0;
            return EnsureLayerAt(_layerIdx);
        }

        static void EnsureAllLayers()
        {
            int count = LayerCount;
            for (int i = 0; i < count; i++) EnsureLayerAt(i);
        }

        static Def FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Defs.Length; i++)
            {
                var ids = Defs[i].Ids;
                for (int k = 0; k < ids.Length; k++)
                    if (string.Equals(ids[k], id, StringComparison.OrdinalIgnoreCase))
                        return Defs[i];
            }
            return null;
        }

        static void Probe()
        {
            string id = GsWorld.InRaid ? GsWorld.LocationId : "";
            if (id == _curId) return;
            _curId = id;

            // 每进一局/换图都重置一次本局缓存（隐藏藏身处场景对象、钥匙集合、尸体缓存等）
            ResetRaidCaches();

            var d = FindById(id);
            if (d != _cur)
            {
                _cur = d;
                ReleaseLayers();
                _bigContentMap = null;
                _miniStaticMap = null;
                _zones = null;
                _questItems = null;
                _dyn.Clear();
                _dynNext = 0f;
            }

            if (d != null)
            {
                var dir = MapDir();
                LoadLayerTable(dir);
                LoadDynTables(dir);
                MapData md;
                d.Data = _mapData.TryGetValue(d.Key, out md) ? md : null;

                List<LayerDef> ls;
                if (_layerTable.TryGetValue(d.Key, out ls) && ls.Count > 0)
                {
                    d.Layers = ls;
                    _layerIdx = PickLayer(d, MyPos, d.DefaultLevel);
                    EnsureLayer();
                }
                else
                {
                    d.Layers = null;
                    _layerIdx = 0;
                    EnsureLayer();
                }

                Debug.Log("[Gamesense] 地图识别：LocationId=\"" + id + "\" -> " + d.Name
                          + "（" + d.Key + "，屏幕 " + d.Rw.ToString("F0") + "x" + d.Rh.ToString("F0") + " 米，rot=" + d.Rot + "）"
                          + (d.Layers != null ? "，共 " + d.Layers.Count + " 层，当前 " + CurLayerLabel : ""));
            }
            else if (!string.IsNullOrEmpty(id))
                Debug.LogWarning("[Gamesense] 地图未匹配：LocationId=\"" + id + "\"，小地图与大地图都不显示");
        }

        // ==================== 配置 ====================

        static bool CfgOn { get { return GsVars.B("mmOn", true); } }
        static int CfgShape { get { return GsVars.I("mmShape", 0); } }
        static int CfgPos { get { return GsVars.I("mmPos", 1); } }
        static float CfgSize { get { return GsVars.F("mmSize", 200f); } }
        static float CfgZoom { get { return GsVars.F("mmZoom", 100f); } }
        static float CfgOpacity { get { return GsVars.F("mmOpacity", 85f); } }
        static bool CfgRotate { get { return GsVars.B("mmRotate", true); } }
        static int CfgSource { get { return GsVars.I("mvSource", 1); } }
        static bool CfgAutoFloor { get { return GsVars.B("mmAutoFloor", true); } }
        static float CfgMargin { get { return 18f; } }

        // 地图实体标记总开关（默认全开，与原版 DynamicMaps 一样）
        static bool CfgExtractOn { get { return GsVars.B("mmExtractState", true); } }
        static bool CfgTransitOn { get { return GsVars.B("mmTransit", true); } }
        static bool CfgSecretOn { get { return GsVars.B("mmSecret", true); } }
        static bool CfgAirdropOn { get { return GsVars.B("mmAirdrop", true); } }
        static bool CfgBackpackOn { get { return GsVars.B("mmBackpack", true); } }
        static bool CfgStashOn { get { return GsVars.B("mmStash", true); } }
        static bool CfgLootOn { get { return GsVars.B("mmLoot", true); } }
        static bool CfgPlayersOn { get { return GsVars.B("mmPlayers", true); } }
        static bool CfgCorpseOn { get { return GsVars.B("mmCorpses", true); } }
        static bool CfgDoorState { get { return GsVars.B("mmDoorState", true); } }

        static Color EvHex(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            if (hex[0] == '#') hex = hex.Substring(1);
            if (hex.Length == 6) hex += "FF";
            return ParseHex(hex, fallback);
        }

        static Color CfgCol(string key, string defHex, Color fallback)
        {
            string hx = null;
            try { hx = GsVars.Col(key, defHex); } catch { }
            Color c = EvHex(hx, fallback);
            return new Color(c.r, c.g, c.b, 1f);
        }

        // ==================== 朝向箭头 ====================

        static Sprite _arrowSprite;

        /// <summary>兜底的代码三角箭头，只在源码 arrow.png 缺失时使用。</summary>
        static Sprite ArrowSprite()
        {
            if (_arrowSprite != null) return _arrowSprite;

            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float fx = (x + 0.5f) / S;
                    float fy = (y + 0.5f) / S;
                    float t = Mathf.Clamp01((0.90f - fy) / 0.76f);
                    float halfW = t * 0.42f;
                    float d = Mathf.Abs(fx - 0.5f);
                    float a = Mathf.Clamp01((halfW - d) * S * 0.55f);
                    if (fy < 0.26f)
                    {
                        float notch = 0.26f - fy;
                        if (d < notch * 0.50f) a = 0f;
                    }
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);

            _arrowSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _arrowSprite.hideFlags = HideFlags.HideAndDontSave;
            return _arrowSprite;
        }

        static Sprite ArrowIcon()
        {
            var sp = Icon("arrow");
            return sp != null ? sp : ArrowSprite();
        }

        static Sprite MarkerIcon(string name)
        {
            var sp = Icon(name);
            if (sp == null) sp = GsSprites.Circle(24);
            return sp;
        }

        /// <summary>敌人朝向（Unity yaw）。优先用视线方向，拿不到再退回身体朝向。</summary>
        static float EnemyYaw(EspEntity e)
        {
            try
            {
                var p = e.Raw;
                if (p == null) return 0f;
                var pl = p.TryCast<Player>();
                if (pl != null)
                {
                    var look = pl.LookDirection;
                    if (look.sqrMagnitude > 0.0001f)
                        return Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                }
                var t = p.Transform;
                if (t != null) return t.eulerAngles.y;
            }
            catch { }
            return 0f;
        }

        static bool SameFloor(EspEntity e)
        {
            var d = _cur;
            if (d == null || d.Layers == null || d.Layers.Count <= 1) return true;
            int li = PickLayerStrict(d, e.Feet);
            return li < 0 || li == _layerIdx;
        }

        // ==================== 标记/标签图层状态 ====================

        static bool IsDynamicCat(MkCat c)
        {
            return c != MkCat.LockedDoor && c != MkCat.Switch && c != MkCat.Other;
        }

        static LayerStatus StatusOf(Def d, int markerLayerIdx, int selLevel)
        {
            if (d == null || d.Layers == null || d.Layers.Count <= 1) return LayerStatus.OnTop;
            if (markerLayerIdx < 0 || markerLayerIdx >= d.Layers.Count) return LayerStatus.OnTop;
            int lv = d.Layers[markerLayerIdx].Level;
            if (lv == selLevel) return LayerStatus.OnTop;
            if (lv < selLevel) return LayerStatus.Underneath;
            return LayerStatus.Hidden;
        }

        static float ImgAlpha(MkCat c, LayerStatus s)
        {
            if (IsDynamicCat(c))
            {
                if (s == LayerStatus.Hidden) return 0.5f;
                if (s == LayerStatus.Underneath) return 0.75f;
                return 1f;
            }
            return (s == LayerStatus.OnTop || s == LayerStatus.FullReveal) ? 1f : 0f;
        }

        static float LabelAlpha(MkCat c, LayerStatus s)
        {
            if (!IsDynamicCat(c)) return 0f;
            return (s == LayerStatus.OnTop || s == LayerStatus.FullReveal) ? 1f : 0f;
        }

        static Color WithA(Color c, float a)
        {
            return new Color(c.r, c.g, c.b, a);
        }

        // ==================== 动态标记（撤离点 + 任务标点） ====================

        static readonly List<DynMarker> _dyn = new List<DynMarker>(64);
        static float _dynNext;

        static Dictionary<string, List<Vector3>> _zones;
        static List<KeyValuePair<string, Vector3>> _questItems;

        static string Loc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return s.Localized(); } catch { return s; }
        }

        static void EnsureQuestSceneCache()
        {
            if (_zones == null)
            {
                _zones = new Dictionary<string, List<Vector3>>(StringComparer.Ordinal);
                try
                {
                    var triggers = UnityEngine.Object.FindObjectsOfType<TriggerWithId>();
                    if (triggers != null)
                    {
                        for (int i = 0; i < triggers.Length; i++)
                        {
                            var t = triggers[i];
                            if (t == null) continue;
                            string id = null;
                            try { id = t.Id; } catch { }
                            if (string.IsNullOrEmpty(id)) continue;
                            List<Vector3> list;
                            if (!_zones.TryGetValue(id, out list))
                            {
                                list = new List<Vector3>(2);
                                _zones[id] = list;
                            }
                            try { list.Add(t.transform.position); } catch { }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Gamesense] 任务 TriggerWithId 扫描失败：" + e.Message);
                }
            }

            if (_questItems == null)
            {
                _questItems = new List<KeyValuePair<string, Vector3>>(16);
                try
                {
                    // GameWorld.QuestItemsList 是 Il2Cpp 的 HashSet<LootItem>，直接引用需要
                    // Il2CppSystem.Core 程序集；这里用反射枚举，避免多带一个编译/运行依赖。
                    GameWorld w = Singleton<GameWorld>.Instance;
                    if (w != null)
                    {
                        var prop = typeof(GameWorld).GetProperty("QuestItemsList");
                        object setObj = prop != null ? prop.GetValue(w, null) : null;
                        if (setObj != null)
                        {
                            var t = setObj.GetType();
                            var getEnum = t.GetMethod("GetEnumerator");
                            var en = getEnum != null ? getEnum.Invoke(setObj, null) : null;
                            if (en != null)
                            {
                                var et = en.GetType();
                                var moveNext = et.GetMethod("MoveNext");
                                var current = et.GetProperty("Current");
                                int guard = 0;
                                while (guard++ < 4096 && moveNext != null && current != null
                                       && (bool)moveNext.Invoke(en, null))
                                {
                                    var it = current.GetValue(en, null) as LootItem;
                                    if (it == null) continue;
                                    try
                                    {
                                        if (it.Item == null || !it.Item.QuestItem) continue;
                                        string tid = it.TemplateId;
                                        if (string.IsNullOrEmpty(tid)) continue;
                                        _questItems.Add(new KeyValuePair<string, Vector3>(tid, it.transform.position));
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Gamesense] 任务物品扫描失败：" + e.Message);
                }
            }
        }

        static void AddDyn(MkCat cat, string icon, Color color, Vector3 pos, string text)
        {
            text = string.IsNullOrEmpty(text) ? "" : text;
            // 同种同位置去重（触发器/条件可能重叠）。重叠的任务标点要把任务名合到一起，
            // 不能因为先到的标点没名字就把后面带名字的任务丢掉。
            for (int i = 0; i < _dyn.Count; i++)
            {
                var o = _dyn[i];
                if (o.Cat == cat && (o.Pos - pos).sqrMagnitude < 0.25f)
                {
                    if (text.Length == 0) return;
                    if (string.IsNullOrEmpty(o.Text)) o.Text = text;
                    else if (!HasDynText(o.Text, text)) o.Text = o.Text + "\n" + text;
                    return;
                }
            }
            _dyn.Add(new DynMarker
            {
                Cat = cat, Icon = icon, Color = color, Pos = pos,
                Text = text,
                LayerIdx = _cur != null ? PickLayerStrict(_cur, pos) : -1
            });
        }

        static bool HasDynText(string all, string name)
        {
            if (string.IsNullOrEmpty(all) || string.IsNullOrEmpty(name)) return false;
            if (all == name) return true;
            var parts = all.Split('\n');
            for (int i = 0; i < parts.Length; i++)
                if (string.Equals(parts[i], name, StringComparison.Ordinal)) return true;
            return false;
        }

        static void AddZoneDyn(string zoneId, Vector3 fallback, float fallbackDist, string questName)
        {
            if (_zones != null && !string.IsNullOrEmpty(zoneId))
            {
                List<Vector3> list;
                if (_zones.TryGetValue(zoneId, out list) && list.Count > 0)
                {
                    for (int i = 0; i < list.Count; i++) AddDyn(MkCat.Quest, "quest", Color.green, list[i], questName);
                    return;
                }
            }
            if (fallbackDist > 0.0001f) AddDyn(MkCat.Quest, "quest", Color.green, fallback, questName);
        }

        // 只显示角色任务簿中已解锁的任务（未解锁任务不会出现在 Quests 里）。
        static readonly Dictionary<string, byte> _questBook = new Dictionary<string, byte>(StringComparer.Ordinal);

        static void RebuildQuestBook(Player me)
        {
            _questBook.Clear();
            if (me == null) return;
            var qc = me.QuestController;
            if (qc == null) return;
            var book = qc.Quests;
            if (book == null) return;
            for (int i = 0; i < book.Count; i++)
            {
                Quest q = null;
                try { q = book[i]; } catch { continue; }
                if (q == null) continue;
                try
                {
                    if (q.QuestStatus == EQuestStatus.Locked) continue;
                    var tpl = q.Template;
                    string qid = tpl != null ? tpl.Id : null;
                    if (!string.IsNullOrEmpty(qid)) _questBook[qid] = 1;
                }
                catch { }
            }
        }

        static bool IsQuestUnlocked(string qid)
        {
            return !string.IsNullOrEmpty(qid) && _questBook.ContainsKey(qid);
        }

        // 已解锁任务的固定地点（离线从 SPT 5.0 场景触发器提取，含中英文名）。
        // 与进行中任务的动态点一起合并：固定地点常显，动态点只补充 FindItem/具体撤离等运行时位置。
        static void CollectStaticQuests()
        {
            var d = _cur;
            if (d == null || d.Data == null) return;
            var list = d.Data.QuestPoints;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (!IsQuestUnlocked(p.Qid)) continue;
                string zh = p.Zh ?? "";
                string en = p.En ?? "";
                string text;
                if (string.IsNullOrEmpty(en) || en == zh) text = zh;
                else if (string.IsNullOrEmpty(zh)) text = en;
                else text = zh + "\n" + en;
                AddDyn(MkCat.Quest, "quest", Color.green, p.Pos, text);
            }
        }

        static bool TryStaticQuestText(string qid, out string zh, out string en)
        {
            zh = null; en = null;
            var d = _cur;
            if (d == null || d.Data == null || string.IsNullOrEmpty(qid)) return false;
            var list = d.Data.QuestPoints;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p.Qid == qid)
                {
                    zh = p.Zh; en = p.En;
                    return true;
                }
            }
            return false;
        }

        static void CollectCondition(Condition cond, Quest q, string questName, int depth, bool staticCovered)
        {
            if (cond == null || depth > 4) return;

            // 已完成条件跳过（与源码 QuestUtils.IsConditionCompleted 一致）
            try
            {
                bool done;
                if (cond.IsNecessary && !q.CompletedConditions.Contains(cond)) done = false;
                else done = q.IsConditionDone(cond);
                if (done) return;
            }
            catch { }

            try
            {
                var cz = cond.TryCast<ConditionZone>();
                if (cz != null)
                {
                    if (staticCovered) return;
                    if (cz.zoneIds != null)
                        for (int i = 0; i < cz.zoneIds.Length; i++)
                            AddZoneDyn(cz.zoneIds[i], default(Vector3), 0f, questName);
                    if (cz.target != null)
                        for (int i = 0; i < cz.target.Length; i++)
                            AddZoneDyn(cz.target[i], default(Vector3), 0f, questName);
                    return;
                }

                var cl = cond.TryCast<ConditionLaunchFlare>();
                if (cl != null)
                {
                    if (staticCovered) return;
                    AddZoneDyn(cl.zoneID, default(Vector3), 0f, questName);
                    return;
                }

                var cv = cond.TryCast<ConditionVisitPlace>();
                if (cv != null)
                {
                    if (staticCovered) return;
                    AddZoneDyn(cv.target, default(Vector3), 0f, questName);
                    return;
                }

                var ci = cond.TryCast<ConditionInZone>();
                if (ci != null)
                {
                    if (staticCovered) return;
                    if (ci.zoneIds != null)
                        for (int i = 0; i < ci.zoneIds.Length; i++)
                            AddZoneDyn(ci.zoneIds[i], default(Vector3), 0f, questName);
                    return;
                }

                var cf = cond.TryCast<ConditionFindItem>();
                if (cf != null)
                {
                    if (cf.TargetIsCategory) return;
                    if (_questItems != null && cf.target != null)
                    {
                        for (int i = 0; i < cf.target.Length; i++)
                        {
                            string tid = cf.target[i];
                            for (int k = 0; k < _questItems.Count; k++)
                                if (string.Equals(_questItems[k].Key, tid, StringComparison.Ordinal))
                                    AddDyn(MkCat.Quest, "quest", Color.green, _questItems[k].Value, questName);
                        }
                    }
                    return;
                }

                var ce = cond.TryCast<ConditionExitName>();
                if (ce != null)
                {
                    try
                    {
                        GameWorld w = Singleton<GameWorld>.Instance;
                        var ec = w != null ? w.ExfiltrationController : null;
                        var arr = ec != null ? ec.ExfiltrationPoints : null;
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                var ep = arr[i];
                                if (ep == null) continue;
                                string nm = null;
                                try { nm = ep.Settings != null ? ep.Settings.Name : null; } catch { }
                                if (nm == ce.exitName)
                                {
                                    Vector3 pos = ep.transform.position;
                                    AddDyn(MkCat.Quest, "quest", Color.green, pos, questName);
                                }
                            }
                        }
                    }
                    catch { }
                    return;
                }

                var cc = cond.TryCast<ConditionCounterCreator>();
                if (cc != null)
                {
                    var coll = cc.Conditions;
                    if (coll != null)
                    {
                        for (int i = 0; i < coll.Count; i++)
                            CollectCondition(coll[i], q, questName, depth + 1, staticCovered);
                    }
                    return;
                }
            }
            catch (Exception e)
            {
                if (_dynErrCount < 3)
                {
                    _dynErrCount++;
                    Debug.LogWarning("[Gamesense] 任务条件解析异常：" + e.GetType().Name + " - " + e.Message);
                }
            }
        }

        static int _dynErrCount;

        static void CollectQuests(Player me)
        {
            try
            {
                var qc = me.QuestController;
                if (qc == null) return;
                var book = qc.Quests;
                if (book == null) return;
                for (int i = 0; i < book.Count; i++)
                {
                    Quest q = null;
                    try { q = book[i]; } catch { continue; }
                    if (q == null) continue;
                    try
                    {
                        if (q.QuestStatus != EQuestStatus.Started) continue;
                        var tpl = q.Template;
                        if (tpl == null || tpl.Conditions == null) continue;
                        ConditionCollection conds;
                        if (!tpl.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out conds) || conds == null) continue;
                        string qid = tpl.Id;
                        string szh, sen;
                        bool staticCovered = TryStaticQuestText(qid, out szh, out sen);
                        string questName;
                        if (staticCovered)
                        {
                            if (string.IsNullOrEmpty(sen) || sen == szh) questName = szh ?? "";
                            else if (string.IsNullOrEmpty(szh)) questName = sen;
                            else questName = szh + "\n" + sen;
                        }
                        else
                        {
                            string nameKey = tpl.NameLocaleKey;
                            questName = Loc(nameKey);
                            // SPT 5.0 有一部分隐藏/剧情任务（VisitPlace 等探索点）在 ch/en 里名字是空串，
                            // Loc 会退回成原始语言键（一串 MongoID + " name"）。这种任务仍要画任务标点，
                            // 只是不能把原始键当文字显示，统一用可读的兜底名。
                            if (string.IsNullOrWhiteSpace(questName)
                                || (!string.IsNullOrEmpty(nameKey) && questName == nameKey)
                                || (!string.IsNullOrEmpty(qid) && questName.StartsWith(qid, StringComparison.Ordinal)))
                                questName = "隐藏任务\nHidden Quest";
                        }
                        for (int k = 0; k < conds.Count; k++)
                        {
                            Condition cond = null;
                            try { cond = conds[k]; } catch { continue; }
                            CollectCondition(cond, q, questName, 0, staticCovered);
                        }
                    }
                    catch { }
                }
            }
            catch (Exception e)
            {
                if (_dynErrCount < 3)
                {
                    _dynErrCount++;
                    Debug.LogWarning("[Gamesense] 任务列表读取异常：" + e.GetType().Name + " - " + e.Message);
                }
            }
        }

        static void CollectExtracts(Player me)
        {
            try
            {
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w == null) return;
                var ec = w.ExfiltrationController;
                if (ec == null) return;

                bool scav = false;
                try { scav = me.Profile != null && me.Profile.Side == EPlayerSide.Savage; } catch { }

                if (scav)
                {
                    var arr = ec.ScavExfiltrationPoints;
                    if (arr == null) return;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var ep = arr[i];
                        if (ep == null) continue;
                        TryAddExtract(ep, me);
                    }
                }
                else
                {
                    var arr = ec.ExfiltrationPoints;
                    if (arr == null) return;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var ep = arr[i];
                        if (ep == null) continue;
                        TryAddExtract(ep, me);
                    }
                }
            }
            catch (Exception e)
            {
                if (_dynErrCount < 3)
                {
                    _dynErrCount++;
                    Debug.LogWarning("[Gamesense] 撤离点读取异常：" + e.GetType().Name + " - " + e.Message);
                }
            }
        }

        static void TryAddExtract(ExfiltrationPoint ep, Player me)
        {
            try
            {
                if (!ep.isActiveAndEnabled) return;
                if (!ep.InfiltrationMatch(me)) return;
                string nm = "";
                try { nm = ep.Settings != null ? Loc(ep.Settings.Name) : ""; } catch { }
                Color openC = CfgCol("mcExtract", "#3DE08A", new Color(0f, 1f, 0f, 1f));
                Color c;
                var st = ep.Status;
                if (st == EExfiltrationStatus.NotPresent) c = new Color(1f, 0f, 0f, 1f);
                else if (st == EExfiltrationStatus.UncompleteRequirements) c = new Color(1f, 0.92f, 0.01f, 1f);
                else c = openC;
                Vector3 pos = ep.transform.position;
                AddDyn(MkCat.Extract, "exit", c, pos, nm);
            }
            catch { }
        }

        // 尸体标记来自 GsWorld.CorpseMarks（GameWorld.LootList 里的 Corpse）；
        // 原版 DynamicMaps 用 skull 图标 + 分类颜色，这里支持 mcCorpse / mcBoss / mcFriendly。
        static void CollectCorpses()
        {
            try
            {
                if (!GsWorld.MapCorpsesWanted) return;
                GsWorld.EnsureCorpseScan();
                var list = GsWorld.CorpseMarks;
                int n = list.Count;
                if (n <= 0) return;

                Color cCorpse = CfgCol("mcCorpse", "#8A8A96", new Color(0.54f, 0.54f, 0.59f, 1f));
                Color cBoss = CfgCol("mcBoss", "#C86BFF", new Color(0.78f, 0.42f, 1f, 1f));
                Color cFriend = CfgCol("mcFriendly", "#4A9EFF", new Color(0.29f, 0.62f, 1f, 1f));
                string label = GsI18n.IsZh ? "尸体" : "Corpse";
                string labelBoss = GsI18n.IsZh ? "Boss 尸体" : "Boss Corpse";
                for (int i = 0; i < n; i++)
                {
                    CorpseMark cm = list[i];
                    if (cm.Pos.sqrMagnitude < 0.01f) continue;
                    Color c = cCorpse;
                    string lb = label;
                    if (cm.Kind == EspKind.Boss) { c = cBoss; lb = labelBoss; }
                    else if (cm.Kind == EspKind.Gifter) c = cFriend;
                    AddDyn(MkCat.Corpse, "skull", c, cm.Pos, lb);
                }
            }
            catch { }
        }

        // BTR 装甲车是移动载具，不是地图底图里的静态标记；每秒取一次当前位置画动态图标。
        static float _btrFallbackNext;
        static void CollectBtr()
        {
            try
            {
                Vector3 pos = default;
                bool ok = false;
                var ctl = BtrController.Instance;
                if (ctl != null)
                {
                    var view = ctl.BtrView;
                    if (view != null) { pos = view.transform.position; ok = true; }
                    if (!ok)
                    {
                        var veh = ctl.BtrVehicle;
                        if (veh != null) { pos = veh.transform.position; ok = true; }
                    }
                }
                // 没有 BtrController 的地图（中心区/海岸线等）千万别每秒 FindObjectOfType 扫全场景：
                // 每 10 秒兜底找一次即可，避免固定 1 秒一次的全场景卡顿尖刺。
                if (!ok && Time.unscaledTime >= _btrFallbackNext)
                {
                    _btrFallbackNext = Time.unscaledTime + 10f;
                    var view = UnityEngine.Object.FindObjectOfType<BTRView>();
                    if (view != null) { pos = view.transform.position; ok = true; }
                    if (!ok)
                    {
                        var veh = UnityEngine.Object.FindObjectOfType<BTRVehicle>();
                        if (veh != null) { pos = veh.transform.position; ok = true; }
                    }
                }
                if (!ok) return;

                string hx = GsVars.Col("mcBtr", "#4ADEDE");
                if (!string.IsNullOrEmpty(hx))
                {
                    if (hx.StartsWith("#")) hx = hx.Substring(1);
                    if (hx.Length == 6) hx += "FF";
                }
                Color c = ParseHex(hx, new Color(0.29f, 0.87f, 0.87f, 1f));
                AddDyn(MkCat.Btr, "btr", c, pos, GsI18n.IsZh ? "BTR 装甲车" : "BTR");
            }
            catch { }
        }

        // ==================== 动态标记：转移点 / 隐藏撤离 / 藏身处 / 掉落背包 / 愿望单 / 钥匙状态 ====================

        static int CountDyn(MkCat cat)
        {
            int n = 0;
            for (int i = 0; i < _dyn.Count; i++) if (_dyn[i].Cat == cat) n++;
            return n;
        }

        static void LogDynErr(string what, Exception e)
        {
            if (_dynErrCount >= 6) return;
            _dynErrCount++;
            Debug.LogWarning("[Gamesense] 地图" + what + "读取异常：" + e.GetType().Name + " - " + e.Message);
        }

        // 转移点（Transit）：和原版 TransitMarkerProvider 一样从战局里的 TransitController 动态取，
        // 不依赖 mapdata 里 ShowInRaid=0 的静态记录。
        static void CollectTransit()
        {
            try
            {
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w == null) return;
                var tc = w.TransitController;
                if (tc == null) return;
                var dict = tc.pointsById;
                if (dict == null) return;

                Color c = CfgCol("mcTransit", "#FF7A2A", new Color(1f, 0.48f, 0.16f, 1f));
                string fallback = GsI18n.IsZh ? "转移点" : "Transit";
                foreach (var kv in dict)
                {
                    var point = kv.Value;
                    if (point == null) continue;
                    Vector3 pos;
                    try
                    {
                        var tr = point.transform;
                        if (tr == null) continue;
                        pos = tr.position;
                    }
                    catch { continue; }
                    string nm = "";
                    try
                    {
                        var par = point.parameters;
                        if (par != null) nm = Loc(par.description);
                    }
                    catch { }
                    if (string.IsNullOrEmpty(nm)) nm = fallback;
                    AddDyn(MkCat.Transit, "transit", c, pos, nm);
                }
            }
            catch (Exception e) { LogDynErr("转移点", e); }
        }

        // 隐藏撤离点（Secret）：原版 SecretMarkerProvider 从 SecretExfiltrationPoints 动态取，
        // 按 Hidden / UncompleteRequirements / Countdown 状态着色。
        static void CollectSecret(Player me)
        {
            try
            {
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w == null) return;
                var ec = w.ExfiltrationController;
                if (ec == null) return;
                var arr = ec.SecretExfiltrationPoints;
                if (arr == null) return;

                Color baseC = CfgCol("mcExtract", "#3DE08A", new Color(0f, 1f, 0f, 1f));
                Color yellow = new Color(1f, 0.92f, 0.01f, 1f);
                for (int i = 0; i < arr.Length; i++)
                {
                    ExfiltrationPoint ep = null;
                    try { ep = arr[i] as ExfiltrationPoint; } catch { }
                    if (ep == null) continue;
                    string nm = "";
                    try { nm = ep.Settings != null ? Loc(ep.Settings.Name) : ""; } catch { }
                    Color c = baseC;
                    try
                    {
                        var st = ep.Status;
                        if (st == EExfiltrationStatus.UncompleteRequirements) c = yellow;
                    }
                    catch { }
                    Vector3 pos;
                    try { pos = ep.transform.position; } catch { continue; }
                    AddDyn(MkCat.Secret, "exit", c, pos, nm);
                }
            }
            catch (Exception e) { LogDynErr("隐藏撤离点", e); }
        }

        // 隐藏藏身处：原版在 GameStarted 时扫一次场景里名字以 scontainer_wood_CAP / scontainer_Blue_Barrel_Base_Cap
        // 开头的 LootableContainer；这里改为本局第一次打开地图时扫一次并缓存（不每秒 FindObjects）。
        static readonly List<Vector3> _stashPos = new List<Vector3>(64);
        static bool _stashScanned;

        static void CollectStash()
        {
            if (!_stashScanned)
            {
                _stashScanned = true;
                _stashPos.Clear();
                try
                {
                    var arr = UnityEngine.Object.FindObjectsOfType<LootableContainer>();
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var lc = arr[i];
                            if (lc == null) continue;
                            string nm = lc.name ?? "";
                            if (!nm.StartsWith("scontainer_wood_CAP", StringComparison.Ordinal)
                                && !nm.StartsWith("scontainer_Blue_Barrel_Base_Cap", StringComparison.Ordinal)) continue;
                            try
                            {
                                Vector3 p = lc.transform.position;
                                if (p.sqrMagnitude > 0.01f) _stashPos.Add(p);
                            }
                            catch { }
                        }
                    }
                    Debug.Log("[Gamesense] 地图隐藏藏身处扫描：" + _stashPos.Count + " 个（" + (_cur != null ? _cur.Key : "") + "）");
                }
                catch (Exception e) { LogDynErr("藏身处扫描", e); }
            }

            if (_stashPos.Count == 0) return;
            Color c = CfgCol("mcStash", "#C58B4A", new Color(0.77f, 0.55f, 0.29f, 1f));
            string label = GsI18n.IsZh ? "隐藏藏身处" : "Hidden Stash";
            for (int i = 0; i < _stashPos.Count; i++)
                AddDyn(MkCat.Stash, "barrel", c, _stashPos[i], label);
        }

        // 玩家丢在地上的背包（LootItems 里根物品为 Backpack 的已观测掉落物）。
        static void CollectBackpacks()
        {
            try
            {
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w == null) return;
                var items = w.LootItems;
                if (items == null) return;
                Color c = CfgCol("mcBackpack", "#C9A46B", new Color(0.79f, 0.64f, 0.42f, 1f));
                string fallback = GsI18n.IsZh ? "丢弃背包" : "Dropped Backpack";
                int n = items.Count;
                int added = 0;
                for (int i = 0; i < n && added < 24; i++)
                {
                    LootItem li = null;
                    try { li = items.GetByIndex(i); } catch { continue; }
                    if (li == null) continue;
                    Item item = null;
                    Vector3 pos;
                    try
                    {
                        item = li.Item;
                        if (!(item is Backpack)) continue;
                        if (!li.gameObject.activeInHierarchy) continue;
                        pos = li.transform.position;
                    }
                    catch { continue; }
                    if (pos.sqrMagnitude < 0.01f) continue;
                    string nm = "";
                    try { nm = Loc(item.ShortName); } catch { }
                    if (string.IsNullOrEmpty(nm) || nm == item.ShortName && nm.Length > 30) nm = fallback;
                    AddDyn(MkCat.Backpack, "backpack", c, pos, string.IsNullOrEmpty(nm) ? fallback : nm);
                    added++;
                }
            }
            catch (Exception e) { LogDynErr("掉落背包", e); }
        }

        // 愿望单物品：地面散落物 + 容器内物品（对应原版 LooseLootMarkerProvider / ContainerLootMarkerProvider）。
        // 只在玩家有愿望单物品且地图打开时扫，最多各 40 个，避免地图被文字淹没。
        static void CollectWishlist(Player me)
        {
            try
            {
                if (me == null) return;
                var prof = me.Profile;
                var wm = prof != null ? prof.WishlistManager : null;
                if (wm == null) return;
                var wish = wm.GetWishlist();
                if (wish == null) return;
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w == null) return;

                Color cLoot = CfgCol("mcLoot", "#FFC857", new Color(1f, 0.78f, 0.34f, 1f));
                string fallback = GsI18n.IsZh ? "愿望单物品" : "Wishlist Item";
                var list = w.LootList;
                if (list == null) return;

                // 1) 地面散落物（含未拾取的可互动战利品）
                int ground = 0;
                for (int i = 0; i < list.Count && ground < 40; i++)
                {
                    try
                    {
                        var loot = list[i];
                        var li = loot != null ? loot.TryCast<LootItem>() : null;
                        if (li == null) continue;
                        var item = li.Item;
                        if (item == null) continue;
                        string tid = null;
                        try { tid = item.StringTemplateId; } catch { }
                        if (string.IsNullOrEmpty(tid)) continue;
                        if (!wish.ContainsKey(new MongoID(tid))) continue;
                        Vector3 pos = li.transform.position;
                        if (pos.sqrMagnitude < 0.01f) continue;
                        string nm = "";
                        try { nm = Loc(item.ShortName); } catch { }
                        if (string.IsNullOrEmpty(nm)) nm = fallback;
                        AddDyn(MkCat.Loot, "star", cLoot, pos, nm);
                        ground++;
                    }
                    catch { }
                }

                // 2) 容器内有愿望单物品：只标出容器本身（container 图标）
                int cont = 0;
                for (int i = 0; i < list.Count && cont < 20; i++)
                {
                    try
                    {
                        var loot = list[i];
                        var lc = loot != null ? loot.TryCast<LootableContainer>() : null;
                        if (lc == null) continue;
                        var owner = lc.ItemOwner;
                        var root = owner != null ? owner.RootItem : null;
                        if (root == null) continue;
                        bool hit = false;
                        foreach (var child in ItemExtensions.GetAllItems(root))
                        {
                            if (child == null || ReferenceEquals(child, root)) continue;
                            string tid = null;
                            try { tid = child.StringTemplateId; } catch { }
                            if (string.IsNullOrEmpty(tid)) continue;
                            if (wish.ContainsKey(new MongoID(tid))) { hit = true; break; }
                        }
                        if (!hit) continue;
                        Vector3 pos = lc.transform.position;
                        if (pos.sqrMagnitude < 0.01f) continue;
                        string nm = "";
                        try { nm = Loc(root.ShortName); } catch { }
                        if (string.IsNullOrEmpty(nm)) nm = fallback;
                        AddDyn(MkCat.Loot, "container", cLoot, pos, nm);
                        cont++;
                    }
                    catch { }
                }
            }
            catch (Exception e) { LogDynErr("愿望单物品", e); }
        }

        // ---- 锁门钥匙状态（战局内：装备/背包/胸挂/安全箱里带钥匙=绿+带钥匙图标，没带=红+锁图标）----
        static readonly HashSet<string> _myKeyIds = new HashSet<string>(StringComparer.Ordinal);

        static void RefreshKeyState(Player me)
        {
            _myKeyIds.Clear();
            if (me == null) return;
            try
            {
                var inv = me.Inventory;
                var eq = inv != null ? inv.Equipment : null;
                if (eq == null) return;
                foreach (var it in ItemExtensions.GetAllItems(eq))
                {
                    if (it == null) continue;
                    try
                    {
                        string tid = it.StringTemplateId;
                        if (!string.IsNullOrEmpty(tid)) _myKeyIds.Add(tid);
                    }
                    catch { }
                }
            }
            catch { }
        }

        static void RefreshDoorVisuals()
        {
            ApplyDoorVisual(_bigStatic);
            ApplyDoorVisual(_miniStatic);
        }

        static void ApplyDoorVisual(List<StaticUi> list)
        {
            if (list == null) return;
            bool on = CfgDoorState;
            Color green = new Color(0.16f, 0.9f, 0.36f, 1f);
            Color red = new Color(1f, 0.22f, 0.22f, 1f);
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s == null) continue;
                if (on && s.cat == MkCat.LockedDoor && !string.IsNullOrEmpty(s.keyId))
                {
                    bool has = _myKeyIds.Contains(s.keyId);
                    s.icon = has ? "door_with_key" : "door_with_lock";
                    s.curColor = has ? green : red;
                }
                else
                {
                    s.icon = s.baseIcon;
                    s.curColor = s.baseColor;
                }
            }
        }

        static void ResetRaidCaches()
        {
            _myKeyIds.Clear();
            _stashPos.Clear();
            _stashScanned = false;
            _airdropTransforms.Clear();
        }

        // ---- 空投：Harmony 后置监听 ClientAirDrop.CloseParachute（与原版 AirdropBoxOnBoxLandPatch 同一入口），
        // 只有伞收掉落地后才加入地图；离开战局/换图时 ResetRaidCaches 清空。----
        static readonly List<Transform> _airdropTransforms = new List<Transform>(4);

        public static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                if (harmony == null) return;
                var target = HarmonyLib.AccessTools.Method(typeof(EFT.Airdrop.ClientAirDrop), "CloseParachute");
                if (target == null)
                {
                    Debug.LogWarning("[Gamesense] 地图空投监听未挂载：找不到 ClientAirDrop.CloseParachute");
                    return;
                }
                var post = new HarmonyLib.HarmonyMethod(typeof(GsMap).GetMethod(
                    nameof(OnAirDropLanded), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic));
                if (post == null) return;
                harmony.Patch(target, postfix: post);
                Debug.Log("[Gamesense] 地图空投落地监听完毕");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 地图空投监听挂载异常：" + e.GetType().Name + " - " + e.Message);
            }
        }

        static void OnAirDropLanded(EFT.Airdrop.ClientAirDrop __instance)
        {
            try
            {
                if (__instance == null) return;
                var sync = __instance._syncObject;
                if (sync == null) return;
                var tr = sync.transform;
                if (tr == null) return;
                for (int i = 0; i < _airdropTransforms.Count; i++)
                    if (ReferenceEquals(_airdropTransforms[i], tr)) return;
                _airdropTransforms.Add(tr);
                Debug.Log("[Gamesense] 地图空投已落地，加入标记");
            }
            catch { }
        }

        static void CollectAirdrops()
        {
            if (!CfgAirdropOn || _airdropTransforms.Count == 0) return;
            try
            {
                Color c = CfgCol("mcAirdrop", "#FFD24A", new Color(1f, 0.82f, 0.29f, 1f));
                string label = GsI18n.IsZh ? "空投" : "Airdrop";
                for (int i = _airdropTransforms.Count - 1; i >= 0; i--)
                {
                    var tr = _airdropTransforms[i];
                    if (tr == null) { _airdropTransforms.RemoveAt(i); continue; }
                    Vector3 pos;
                    try { pos = tr.position; } catch { continue; }
                    if (pos.sqrMagnitude < 0.01f) continue;
                    AddDyn(MkCat.Airdrop, "airdrop", c, pos, label);
                }
            }
            catch { }
        }

        static void RefreshDyn(float now, bool force)
        {
            if (!force && now < _dynNext) return;
            _dynNext = now + 1f;
            // 地图完全没打开（小地图关且没按大地图键）时不做每秒动态收集，避免白耗性能；
            // 打开地图那一刻 Draw() 会传 force=true 立即全量刷新。
            if (!GsWorld.MapCorpsesWanted && !force) return;
            _dyn.Clear();
            if (_cur == null || !GsWorld.InRaid) return;
            Player me = GsWorld.MainPlayer;
            if (me == null) return;
            RefreshKeyState(me);
            EnsureQuestSceneCache();
            RebuildQuestBook(me);
            CollectStaticQuests();
            if (CfgExtractOn) CollectExtracts(me);
            CollectQuests(me);
            if (CfgTransitOn) CollectTransit();
            if (CfgSecretOn) CollectSecret(me);
            if (CfgCorpseOn) CollectCorpses();
            CollectBtr();
            if (CfgStashOn) CollectStash();
            if (CfgBackpackOn) CollectBackpacks();
            if (CfgLootOn) CollectWishlist(me);
            CollectAirdrops();
            RefreshDoorVisuals();
        }

        // ==================== UI 通用 ====================

        const int OrderMini = 8850;
        const int OrderBig = 9550;
        const int DotPool = 48;
        const float BigIcon = 28f;

        sealed class MarkerUi
        {
            public RectTransform rt;
            public Image img;
            public TextMeshProUGUI label;
            public string text;
        }

        sealed class LabelUi
        {
            public RectTransform rt;
            public TextMeshProUGUI txt;
            public Vector2 q;
            public int layerIdx;
            public Color baseColor;
            public string text;
        }

        sealed class StaticUi
        {
            public RectTransform rt;
            public Image img;
            public Vector2 q;
            public int layerIdx;
            public Color baseColor;   // 地图数据里的原始颜色
            public Color curColor;    // 当前实际颜色（锁门会按钥匙状态变）
            public MkCat cat;
            public string keyId;      // 锁门钥匙 TemplateId
            public string baseIcon;   // 地图数据里的原始图标
            public string icon;       // 当前图标名（带钥匙/锁图标会切换）
        }

        sealed class LayerUi
        {
            public RawImage img;
            public LayerDef def;
            public int level;
        }

        static Canvas NewCanvas(string name, int order)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            UnityEngine.Object.DontDestroyOnLoad(go);
            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = order;
            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = UiScale > 0.0001f ? UiScale : 1f;
            sc.referencePixelsPerUnit = 100f;
            return cv;
        }

        static float UiScale
        {
            get { return GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f; }
        }

        static void DestroyChildren(RectTransform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var c = parent.GetChild(i);
                if (c == null) continue;
                c.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(c.gameObject);
            }
        }

        static MarkerUi NewMarkerUi(RectTransform parent, bool questPivot, float size, bool withLabel, float labelFont, string text)
        {
            var go = GsUI.Rect(parent, "mk");
            go.anchorMin = go.anchorMax = new Vector2(0.5f, 0.5f);
            go.pivot = questPivot ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            go.sizeDelta = new Vector2(size, size);
            var img = go.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.sprite = GsSprites.Circle(24);
            img.color = Color.white;
            var m = new MarkerUi { rt = go, img = img };

            if (withLabel)
            {
                var lrt = GsUI.Rect(go, "lb");
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0f);
                lrt.pivot = new Vector2(0.5f, 1f);
                lrt.sizeDelta = new Vector2(Mathf.Max(150f, size * 6.5f), 34f);
                lrt.anchoredPosition = new Vector2(0f, -2f);
                var t = GsUI.TxtIn(lrt, "t", text ?? "", labelFont, Color.white,
                    TextAlignmentOptions.Top, 0f, 0f, 0f, 0f);
                t.raycastTarget = false;
                t.enableWordWrapping = true;
                t.overflowMode = TextOverflowModes.Overflow;
                m.label = t;
                m.text = text ?? "";
            }
            return m;
        }

        static void SetMarkerText(MarkerUi m, string text)
        {
            if (m == null || m.label == null) return;
            text = text ?? "";
            if (m.text == text) return;
            m.text = text;
            m.label.text = text;
        }

        static MarkerUi EnsureDynPool(List<MarkerUi> pool, int idx, RectTransform parent,
            bool questPivot, float size, bool withLabel, float labelFont, string text)
        {
            MarkerUi m;
            if (idx < pool.Count) m = pool[idx];
            else
            {
                m = NewMarkerUi(parent, questPivot, size, withLabel, labelFont, text);
                pool.Add(m);
            }
            SetMarkerText(m, text);
            return m;
        }

        // ==================== 小地图 ====================

        static Canvas _cv;
        static RectTransform _root;
        static RectTransform _mini;
        static Image _miniMaskImg;
        static Image _miniFrame;
        static bool _dragActive;
        static Vector2 _dragGrab;
        static Vector2 _dragStart;
        static float _customX = float.NaN;
        static float _customY = float.NaN;
        static RectTransform _spin;
        static RawImage _miniTex;
        static RectTransform _miniStaticRoot;
        static RectTransform _miniDynRoot;
        static RectTransform _miniQuestRoot;
        static RectTransform _miniEnemyRoot;
        static Def _miniStaticMap;
        static readonly List<StaticUi> _miniStatic = new List<StaticUi>(64);
        static RectTransform _arrow;
        static Image _arrowImg;
        static TMPro.TextMeshProUGUI _miniLayer;
        static readonly List<Image> _dots = new List<Image>(DotPool);
        static readonly List<RectTransform> _dotRt = new List<RectTransform>(DotPool);
        static readonly List<MarkerUi> _miniDynPool = new List<MarkerUi>(64);
        static readonly List<MarkerUi> _miniQuestPool = new List<MarkerUi>(32);
        static int _dotUsed;
        static bool _built;
        static bool _shapeRound;
        static float _lastLayoutSize = -1f;
        static float _lastDiag;

        static void Build()
        {
            _cv = NewCanvas("GsMapCanvas", OrderMini);
            _cv.gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)_cv.transform;

            _mini = GsUI.Rect(_root, "minimap");
            _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 1f);
            _mini.pivot = new Vector2(1f, 1f);
            _mini.sizeDelta = new Vector2(200f, 200f);
            _mini.anchoredPosition = new Vector2(-CfgMargin, -CfgMargin);
            _mini.gameObject.SetActive(false);

            var frame = _mini.gameObject.AddComponent<Image>();
            frame.sprite = GsSprites.RoundRect(10);
            frame.type = Image.Type.Sliced;
            frame.color = new Color(0.02f, 0.03f, 0.04f, 0.92f);
            frame.raycastTarget = false;
            _miniFrame = frame;

            var maskGo = GsUI.Rect(_mini, "mask");
            maskGo.anchorMin = Vector2.zero;
            maskGo.anchorMax = Vector2.one;
            maskGo.offsetMin = new Vector2(1f, 1f);
            maskGo.offsetMax = new Vector2(-1f, -1f);

            _miniMaskImg = maskGo.gameObject.AddComponent<Image>();
            _miniMaskImg.sprite = GsSprites.RoundRect(9);
            _miniMaskImg.type = Image.Type.Sliced;
            _miniMaskImg.color = Color.white;
            _miniMaskImg.raycastTarget = false;

            var mask = maskGo.gameObject.AddComponent<UnityEngine.UI.Mask>();
            mask.showMaskGraphic = false;

            _spin = GsUI.Rect(maskGo, "spin");
            _spin.anchorMin = _spin.anchorMax = new Vector2(0.5f, 0.5f);
            _spin.pivot = new Vector2(0.5f, 0.5f);
            _spin.sizeDelta = new Vector2(200f, 200f);
            _spin.anchoredPosition = Vector2.zero;

            var texGo = GsUI.Rect(_spin, "tex");
            _miniTex = texGo.gameObject.AddComponent<RawImage>();
            _miniTex.raycastTarget = false;
            _miniTex.color = new Color(1f, 1f, 1f, 0.85f);
            _miniTex.uvRect = new Rect(0f, 0f, 1f, 1f);
            texGo.anchorMin = texGo.anchorMax = new Vector2(0.5f, 0.5f);
            texGo.pivot = new Vector2(0.5f, 0.5f);

            _miniStaticRoot = GsUI.Rect(_spin, "static");
            _miniStaticRoot.anchorMin = _miniStaticRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _miniStaticRoot.pivot = new Vector2(0.5f, 0.5f);
            _miniStaticRoot.sizeDelta = Vector2.zero;

            _miniDynRoot = GsUI.Rect(_spin, "dyn");
            _miniDynRoot.anchorMin = _miniDynRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _miniDynRoot.pivot = new Vector2(0.5f, 0.5f);
            _miniDynRoot.sizeDelta = Vector2.zero;

            _miniEnemyRoot = GsUI.Rect(_spin, "enemy");
            _miniEnemyRoot.anchorMin = _miniEnemyRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _miniEnemyRoot.pivot = new Vector2(0.5f, 0.5f);
            _miniEnemyRoot.sizeDelta = Vector2.zero;

            // 任务标点（图标 + 任务名文字）放在敌人箭头之上，避免小地图只显示图标。
            _miniQuestRoot = GsUI.Rect(_spin, "quest");
            _miniQuestRoot.anchorMin = _miniQuestRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _miniQuestRoot.pivot = new Vector2(0.5f, 0.5f);
            _miniQuestRoot.sizeDelta = Vector2.zero;

            _dots.Clear();
            _dotRt.Clear();
            _miniDynPool.Clear();
            _miniQuestPool.Clear();
            _miniStatic.Clear();
            _miniStaticMap = null;

            var arrowSprite = ArrowIcon();
            for (int i = 0; i < DotPool; i++)
            {
                var d = GsUI.Rect(_miniEnemyRoot, "dot" + i);
                d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
                d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(12f, 12f);
                var img = d.gameObject.AddComponent<Image>();
                img.sprite = arrowSprite;
                img.raycastTarget = false;
                img.color = Color.white;
                d.gameObject.SetActive(false);
                _dots.Add(img);
                _dotRt.Add(d);
            }

            var ar = GsUI.Rect(maskGo, "me");
            ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
            ar.pivot = new Vector2(0.5f, 0.5f);
            ar.sizeDelta = new Vector2(16f, 16f);
            ar.anchoredPosition = Vector2.zero;
            _arrowImg = ar.gameObject.AddComponent<Image>();
            _arrowImg.sprite = arrowSprite;
            _arrowImg.raycastTarget = false;
            _arrowImg.color = new Color(0.40f, 1f, 0.55f, 1f);
            _arrow = ar;

            var lg = GsUI.Rect(_mini, "floor");
            lg.anchorMin = lg.anchorMax = new Vector2(0f, 0f);
            lg.pivot = new Vector2(0f, 0f);
            lg.sizeDelta = new Vector2(86f, 18f);
            lg.anchoredPosition = new Vector2(7f, 6f);
            _miniLayer = GsUI.TxtIn(lg, "t", "", 12f, new Color(0.55f, 1f, 0.68f, 0.95f),
                TextAlignmentOptions.Left, 0f, 0f, 0f, 0f);
            _miniLayer.fontStyle = FontStyles.Bold;
            _miniLayer.raycastTarget = false;

            _built = true;
        }

        static void LayoutMini(float size)
        {
            _mini.sizeDelta = new Vector2(size, size);
            bool custom = CfgPos == 4;
            if (_miniFrame != null) _miniFrame.raycastTarget = custom;

            bool round = CfgShape == 1;
            if (round != _shapeRound || _lastLayoutSize <= 0f)
            {
                _shapeRound = round;
                _miniMaskImg.sprite = round ? GsSprites.Circle(128) : GsSprites.RoundRect(9);
                _miniMaskImg.type = round ? Image.Type.Simple : Image.Type.Sliced;
            }
            _lastLayoutSize = size;

            float m = CfgMargin;
            if (custom)
            {
                // 自定义：左下角锚点 + 归一化坐标，换分辨率也能保持在屏幕里的相对位置
                _mini.anchorMin = _mini.anchorMax = new Vector2(0f, 0f);
                _mini.pivot = new Vector2(0f, 0f);
                EnsureCustomPosLoaded();
                float w = _root != null ? _root.rect.width : Screen.width / UiScale;
                float h = _root != null ? _root.rect.height : Screen.height / UiScale;
                if (w <= 0f) w = Screen.width / UiScale;
                if (h <= 0f) h = Screen.height / UiScale;
                float maxX = Mathf.Max(0f, w - size);
                float maxY = Mathf.Max(0f, h - size);
                _mini.anchoredPosition = new Vector2(Mathf.Clamp01(_customX) * maxX, Mathf.Clamp01(_customY) * maxY);
                return;
            }

            switch (CfgPos)
            {
                case 0:
                    _mini.anchorMin = _mini.anchorMax = new Vector2(0f, 1f);
                    _mini.pivot = new Vector2(0f, 1f);
                    _mini.anchoredPosition = new Vector2(m, -m);
                    break;
                case 2:
                    _mini.anchorMin = _mini.anchorMax = new Vector2(0f, 0f);
                    _mini.pivot = new Vector2(0f, 0f);
                    _mini.anchoredPosition = new Vector2(m, m);
                    break;
                case 3:
                    _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 0f);
                    _mini.pivot = new Vector2(1f, 0f);
                    _mini.anchoredPosition = new Vector2(-m, m);
                    break;
                default:
                    _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 1f);
                    _mini.pivot = new Vector2(1f, 1f);
                    _mini.anchoredPosition = new Vector2(-m, -m);
                    break;
            }
        }

        static string CustomPosFile { get { return Path.Combine(GsConfigIO.Dir, "map_minimap.txt"); } }

        static void EnsureCustomPosLoaded()
        {
            if (!float.IsNaN(_customX) && !float.IsNaN(_customY)) return;
            _customX = 1f;
            _customY = 1f;
            try
            {
                if (!File.Exists(CustomPosFile)) return;
                string[] lines = File.ReadAllLines(CustomPosFile);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq).Trim();
                    float v;
                    if (!float.TryParse(ln.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                    if (k == "x") _customX = Mathf.Clamp01(v);
                    else if (k == "y") _customY = Mathf.Clamp01(v);
                }
            }
            catch { }
        }

        static void SaveCustomPos()
        {
            try
            {
                Directory.CreateDirectory(GsConfigIO.Dir);
                File.WriteAllText(CustomPosFile,
                    "x=" + _customX.ToString("R", CultureInfo.InvariantCulture) + "\n"
                    + "y=" + _customY.ToString("R", CultureInfo.InvariantCulture) + "\n");
            }
            catch { }
        }

        static void EndCustomDrag()
        {
            if (!_dragActive) return;
            _dragActive = false;
            SaveCustomPos();
        }

        static void HandleCustomDrag(float size)
        {
            if (CfgPos != 4)
            {
                if (_dragActive) EndCustomDrag();
                return;
            }

            // 只有鼠标可用时（菜单打开且鼠标显示）才允许拖动，关卡战斗中锁定准星时不会误拖
            bool allow = false;
            try
            {
                var win = GsWindow.Instance;
                bool menuVisible = win != null && win.Visible;
                bool modalOpen = GsSettings.IsOpen || GsKeybinds.IsOpen || GsCtxMenu.IsOpen || GsItemBrowser.IsOpen
                                 || GsGearPop.IsOpen || GsAxisPop.IsOpen || GsPopup.IsOpen;
                allow = (menuVisible && !modalOpen)
                        || (!menuVisible && Cursor.visible && Cursor.lockState != CursorLockMode.Locked);
            }
            catch { }

            if (!allow)
            {
                if (_dragActive) EndCustomDrag();
                return;
            }

            if (!_dragActive)
            {
                if (Input.GetMouseButtonDown(0)
                    && RectTransformUtility.RectangleContainsScreenPoint(_mini, Input.mousePosition, null))
                {
                    _dragActive = true;
                    _dragGrab = Input.mousePosition;
                    _dragStart = _mini.anchoredPosition;
                }
                return;
            }

            if (!Input.GetMouseButton(0))
            {
                EndCustomDrag();
                return;
            }

            float scale = UiScale;
            if (scale <= 0.0001f) scale = 1f;
            Vector2 delta = ((Vector2)Input.mousePosition - _dragGrab) / scale;
            float w = _root != null ? _root.rect.width : Screen.width / scale;
            float h = _root != null ? _root.rect.height : Screen.height / scale;
            if (w <= 0f) w = Screen.width / scale;
            if (h <= 0f) h = Screen.height / scale;
            float maxX = Mathf.Max(0f, w - size);
            float maxY = Mathf.Max(0f, h - size);
            float x = Mathf.Clamp(_dragStart.x + delta.x, 0f, maxX);
            float y = Mathf.Clamp(_dragStart.y + delta.y, 0f, maxY);
            _mini.anchoredPosition = new Vector2(x, y);
            _customX = maxX > 0.001f ? x / maxX : 0f;
            _customY = maxY > 0.001f ? y / maxY : 0f;
        }

        // ==================== 主循环 ====================

        public static void Tick(float now)
        {
            if (now < _probeNext) return;
            _probeNext = now + 0.25f;
            Probe();
            UpdateFloor(now);
        }

        static float _manualUntil;
        static int _pendingIdx = -1;
        static int _pendingCount;

        static void UpdateFloor(float now)
        {
            var d = _cur;
            if (d == null || !GsWorld.InRaid) return;
            if (d.Layers == null || d.Layers.Count <= 1) return;

            if (Input.GetKeyDown(KeyCode.PageUp)) StepLayer(1, now);
            else if (Input.GetKeyDown(KeyCode.PageDown)) StepLayer(-1, now);

            if (_layerManual)
            {
                if (now < _manualUntil) return;
                _layerManual = false;
            }

            if (!CfgAutoFloor) return;

            int idx = PickLayerStrict(d, MyPos);
            if (idx < 0)
            {
                _pendingIdx = -1;
                _pendingCount = 0;
                return;
            }
            if (idx == _layerIdx)
            {
                _pendingIdx = -1;
                _pendingCount = 0;
                return;
            }

            if (idx == _pendingIdx) _pendingCount++;
            else { _pendingIdx = idx; _pendingCount = 1; }
            if (_pendingCount < 3) return;

            _pendingIdx = -1;
            _pendingCount = 0;
            _layerIdx = idx;
            EnsureLayer();
            Debug.Log("[Gamesense] 楼层切换 -> " + CurLayerLabel
                      + "（玩家高度 y=" + MyPos.y.ToString("F1") + "）");
        }

        static void StepLayer(int delta, float now)
        {
            var d = _cur;
            if (d == null || d.Layers == null || d.Layers.Count <= 1) return;
            int n = d.Layers.Count;
            int idx = Mathf.Clamp(_layerIdx + delta, 0, n - 1);
            _manualUntil = now + 8f;
            _layerManual = true;
            _pendingIdx = -1;
            _pendingCount = 0;
            if (idx == _layerIdx) return;
            _layerIdx = idx;
            EnsureLayer();
            Debug.Log("[Gamesense] 手动切层 -> " + CurLayerLabel);
        }

        public static void Draw()
        {
            try
            {
                EnsureMini();

                bool gameUiOpen = IsGameInventoryOpen();
                if (!GsWorld.InRaid || _cur == null || gameUiOpen)
                {
                    GsWorld.MapCorpsesWanted = false;
                    if (_mini != null && _mini.gameObject.activeSelf) _mini.gameObject.SetActive(false);
                    if (_bigBuilt && _big != null && _big.gameObject.activeSelf) _big.gameObject.SetActive(false);
                    return;
                }

                EnsureLayer();

                // 小地图开着或按住大地图时，需要尸体标记；视野刚打开时立刻强制刷新一次动态标记，
                // 否则要等到下一个 1 秒周期才出现在地图上。
                var win = GsWindow.Instance;
                bool menuOpen = win != null && win.Visible;
                bool mapWanted = (CfgOn && CfgSource != 0)
                                 || (!menuOpen && Input.GetKey(BigKey));
                bool wasWanted = GsWorld.MapCorpsesWanted;
                GsWorld.MapCorpsesWanted = mapWanted;
                RefreshDyn(Time.unscaledTime, mapWanted && !wasWanted);
                DrawMini();
                DrawBig();
            }
            catch (Exception e)
            {
                if (_errCount < 5)
                {
                    _errCount++;
                    Debug.LogError("[Gamesense] GsMap.Draw 异常(" + _errCount + ")："
                                   + e.GetType().Name + " - " + e.Message);
                }
            }
        }

        static int _errCount;

        // 游戏原生背包/装备/拾取界面打开时，地图（小地图和大地图）不参与显示，避免盖住界面
        static bool IsGameInventoryOpen()
        {
            try
            {
                Player me = GsWorld.MainPlayer;
                return me != null && me.IsInventoryOpened;
            }
            catch { return false; }
        }

        static void EnsureMini()
        {
            if (_built && _cv != null && _mini != null && _spin != null
                && _miniTex != null && _arrow != null && _miniMaskImg != null && _miniLayer != null
                && _miniStaticRoot != null && _miniDynRoot != null && _miniQuestRoot != null
                && _miniEnemyRoot != null && _arrowImg != null) return;
            if (_cv != null) { try { UnityEngine.Object.Destroy(_cv.gameObject); } catch { } }
            _cv = null; _root = null; _mini = null; _miniMaskImg = null; _miniFrame = null;
            _spin = null; _miniTex = null; _arrow = null; _arrowImg = null; _miniLayer = null;
            _miniStaticRoot = null; _miniDynRoot = null; _miniQuestRoot = null; _miniEnemyRoot = null;
            _dots.Clear(); _dotRt.Clear(); _miniDynPool.Clear(); _miniQuestPool.Clear();
            _miniStatic.Clear(); _miniStaticMap = null; _dotUsed = 0;
            _lastLayoutSize = -1f;
            _built = false;
            Build();
        }

        static void EnsureMiniStaticContent()
        {
            var d = _cur;
            if (_miniStaticRoot == null) return;
            if (d == null || d.Data == null)
            {
                if (_miniStaticMap != null || _miniStatic.Count > 0)
                {
                    DestroyChildren(_miniStaticRoot);
                    _miniStatic.Clear();
                    _miniStaticMap = null;
                }
                return;
            }
            if (_miniStaticMap == d && _miniStaticRoot.childCount == _miniStatic.Count) return;

            _miniStaticMap = d;
            DestroyChildren(_miniStaticRoot);
            _miniStatic.Clear();
            var md = d.Data;
            for (int i = 0; i < md.Markers.Count; i++)
            {
                var def = md.Markers[i];
                if (!def.ShowInRaid) continue;
                var go = GsUI.Rect(_miniStaticRoot, "ms" + i);
                go.anchorMin = go.anchorMax = new Vector2(0.5f, 0.5f);
                go.pivot = new Vector2(0.5f, 0.5f);
                go.sizeDelta = new Vector2(14f, 14f);
                var img = go.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.sprite = MarkerIcon(def.Icon);
                img.color = def.Color;
                _miniStatic.Add(new StaticUi
                {
                    rt = go, img = img, q = Q(d, def.Pos),
                    layerIdx = PickLayerStrict(d, def.Pos),
                    baseColor = def.Color, curColor = def.Color,
                    cat = def.Cat, keyId = def.KeyId ?? "",
                    baseIcon = def.Icon, icon = def.Icon
                });
            }
            ApplyDoorVisual(_miniStatic);
        }

        static void DrawMini()
        {
            bool want = CfgOn && CfgSource != 0;
            if (!want)
            {
                if (_mini.gameObject.activeSelf) _mini.gameObject.SetActive(false);
                return;
            }
            if (!_mini.gameObject.activeSelf) _mini.gameObject.SetActive(true);

            var d = _cur;
            float size = Mathf.Clamp(CfgSize, 120f, 360f);
            LayoutMini(size);
            HandleCustomDrag(size);

            float zoom = Mathf.Clamp(CfgZoom, 50f, 200f);
            float diameter = 300f * (100f / zoom);
            float pxPerM = size / diameter;

            Vector2 qMe = Q(d, MyPos);
            bool rot = CfgRotate;
            float alpha = rot ? (MyYaw - d.Rot) : 0f;
            _spin.localRotation = Quaternion.Euler(0f, 0f, alpha);

            // 底图：以玩家为中心平移
            var texRt = (RectTransform)_miniTex.transform;
            texRt.sizeDelta = new Vector2(d.Rw * pxPerM, d.Rh * pxPerM);
            texRt.anchoredPosition = new Vector2(-qMe.x * pxPerM, -qMe.y * pxPerM);
            var tex = CurTex;
            _miniTex.texture = tex;
            if (_miniTex.enabled != (tex != null)) _miniTex.enabled = tex != null;
            _miniTex.color = new Color(1f, 1f, 1f, Mathf.Clamp01(CfgOpacity / 100f));

            int selLevel = SelectedLevel;
            var upQ = Quaternion.Euler(0f, 0f, -alpha);

            // 静态标记（锁门/开关）：原版小地图与全图共用同一标记层，这里补上当前层显示；
            // 锁门图标/颜色随钥匙状态切换（ApplyDoorVisual 在 RefreshDyn 里刷新）。
            EnsureMiniStaticContent();
            for (int i = 0; i < _miniStatic.Count; i++)
            {
                var S = _miniStatic[i];
                LayerStatus sst = StatusOf(d, S.layerIdx, selLevel);
                float sal = ImgAlpha(S.cat, sst);
                Vector2 soff = (S.q - qMe) * pxPerM;
                bool sshow = sal > 0f && Mathf.Abs(soff.x) <= size * 0.55f && Mathf.Abs(soff.y) <= size * 0.55f;
                if (S.rt.gameObject.activeSelf != sshow) S.rt.gameObject.SetActive(sshow);
                if (!sshow) continue;
                S.rt.anchoredPosition = soff;
                S.rt.sizeDelta = new Vector2(14f, 14f);
                S.rt.localRotation = upQ;
                var ssp = MarkerIcon(S.icon);
                if (S.img.sprite != ssp) S.img.sprite = ssp;
                S.img.color = WithA(S.curColor, sal);
            }

            // 动态标记（撤离点/转移点/藏身处/愿望单等只显示图标；任务标点显示图标 + 任务名文字）
            int used = 0;
            int usedQ = 0;
            for (int i = 0; i < _dyn.Count; i++)
            {
                var dm = _dyn[i];
                Vector2 q = Q(d, dm.Pos);
                Vector2 off = (q - qMe) * pxPerM;
                if (Mathf.Abs(off.x) > size * 0.55f || Mathf.Abs(off.y) > size * 0.55f) continue;

                bool isQuest = dm.Cat == MkCat.Quest;
                MarkerUi m = isQuest
                    ? EnsureDynPool(_miniQuestPool, usedQ++, _miniQuestRoot, false, 15f, true, 10f, dm.Text)
                    : EnsureDynPool(_miniDynPool, used, _miniDynRoot, false, 16f, false, 11f, null);
                if (!isQuest) used++;
                m.rt.anchoredPosition = off;
                m.rt.sizeDelta = isQuest ? new Vector2(15f, 15f) : new Vector2(16f, 16f);
                m.rt.localRotation = upQ;
                m.rt.gameObject.SetActive(true);
                m.img.sprite = MarkerIcon(dm.Icon);
                LayerStatus st = StatusOf(d, dm.LayerIdx, selLevel);
                m.img.color = WithA(dm.Color, ImgAlpha(dm.Cat, st));
                if (isQuest && m.label != null)
                {
                    // 小地图上每个任务标点都带任务名（异层也显示，仅略微降低不透明度）。
                    bool labOn = !string.IsNullOrEmpty(dm.Text);
                    float la = st == LayerStatus.OnTop ? 1f : 0.75f;
                    Color lc = WithA(dm.Color, la);
                    if (m.label.color != lc) m.label.color = lc;
                    if (m.label.enabled != labOn) m.label.enabled = labOn;
                }
            }
            for (int i = used; i < _miniDynPool.Count; i++)
                if (_miniDynPool[i].rt.gameObject.activeSelf) _miniDynPool[i].rt.gameObject.SetActive(false);
            for (int i = usedQ; i < _miniQuestPool.Count; i++)
                if (_miniQuestPool[i].rt.gameObject.activeSelf) _miniQuestPool[i].rt.gameObject.SetActive(false);

            // 敌人箭头
            _dotUsed = 0;
            if (CfgPlayersOn)
            {
                var ents = GsWorld.Entities;
                for (int i = 0; i < ents.Count && _dotUsed < DotPool; i++)
                {
                    var e = ents[i];
                    if (!e.Alive || e.Kind == EspKind.Me) continue;
                    if (!SameFloor(e)) continue;

                    Vector3 p = e.Feet;
                    if (p.sqrMagnitude < 0.01f) p = e.Head;
                    if (p.sqrMagnitude < 0.01f) continue;

                    Vector2 off = (Q(d, p) - qMe) * pxPerM;
                    if (Mathf.Abs(off.x) > size * 0.5f || Mathf.Abs(off.y) > size * 0.5f) continue;

                    var rt = _dotRt[_dotUsed];
                    var img = _dots[_dotUsed];
                    _dotUsed++;
                    rt.anchoredPosition = off;
                    rt.sizeDelta = new Vector2(12f, 12f);
                    img.color = DotColor(e.Kind);
                    rt.localRotation = Quaternion.Euler(0f, 0f, d.Rot - EnemyYaw(e));
                    rt.gameObject.SetActive(true);
                }
            }
            for (int i = _dotUsed; i < DotPool; i++)
                if (_dotRt[i].gameObject.activeSelf) _dotRt[i].gameObject.SetActive(false);

            // 玩家箭头（在 mask 下，不随 _spin 旋转；随图旋转时朝上）
            _arrow.sizeDelta = new Vector2(size * 0.105f, size * 0.105f);
            _arrow.localRotation = rot ? Quaternion.identity : Quaternion.Euler(0f, 0f, d.Rot - MyYaw);

            if (_miniLayer != null)
            {
                var L = CurLayer;
                string s = L != null ? ("层 " + CurLayerLabel) : "";
                if (_miniLayer.text != s) _miniLayer.text = s;
            }

            if (Time.unscaledTime - _lastDiag > 6f)
            {
                _lastDiag = Time.unscaledTime;
                Debug.Log(string.Format(
                    "[Gamesense] 地图诊断：{0} 层{1} 玩家({2:F1}, {3:F1}, {4:F1}) Q({5:F1}, {6:F1}) rot={7} 屏幕({8:F0}x{9:F0}米) 纹理{10}x{11} 动态{12}",
                    d.Name, CurLayerLabel, MyPos.x, MyPos.y, MyPos.z,
                    qMe.x, qMe.y, d.Rot, d.Rw, d.Rh, d.W, d.H, _dyn.Count) + EnemyLayerDiag());
            }
        }

        static string EnemyLayerDiag()
        {
            var d = _cur;
            if (d == null || d.Layers == null || d.Layers.Count <= 1) return "";
            var ents = GsWorld.Entities;
            var sb = new System.Text.StringBuilder();
            int same = 0, diff = 0;
            for (int i = 0; i < ents.Count; i++)
            {
                var e = ents[i];
                if (!e.Alive || e.Kind == EspKind.Me) continue;
                if (e.Feet.sqrMagnitude < 0.01f) continue;
                int li = PickLayerStrict(d, e.Feet);
                bool sf = li < 0 || li == _layerIdx;
                if (sf) same++; else diff++;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(sf ? "同" : "异");
                sb.Append(li >= 0 ? LayerLabelOf(d.Layers[li].Level) : "-");
                sb.Append("(y=").Append(e.Feet.y.ToString("F1")).Append(",d=").Append(e.Dist.ToString("F0")).Append(")");
            }
            return " 敌[" + same + "同/" + diff + "异] " + (sb.Length > 0 ? sb.ToString() : "无");
        }

        static Color DotColor(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear:
                case EspKind.PmcUsec: return CfgCol("mcEnemy", "#FF4D4D", new Color(1f, 0.30f, 0.30f, 1f));
                case EspKind.Scav:
                case EspKind.Raider:
                case EspKind.Rogue: return CfgCol("mcScav", "#E0A23D", new Color(0.88f, 0.64f, 0.24f, 1f));
                case EspKind.Gifter: return CfgCol("mcFriendly", "#4A9EFF", new Color(0.29f, 0.62f, 1f, 1f));
                case EspKind.Boss: return CfgCol("mcBoss", "#C86BFF", new Color(0.78f, 0.42f, 1f, 1f));
                default: return new Color(0.85f, 0.85f, 0.85f, 0.9f);
            }
        }

        // ==================== 大地图 ====================

        static RectTransform _big;
        static RectTransform _bigPan;
        static RectTransform _bigSpin;
        static RectTransform _bigLayersRoot;
        static RectTransform _bigLabelsRoot;
        static RectTransform _bigStaticRoot;
        static RectTransform _bigDynRoot;
        static RectTransform _bigQuestRoot;
        static RectTransform _bigEnemyRoot;
        static RectTransform _bigMe;
        static Image _bigMeImg;
        static RectTransform _bigTitleRt;
        static TMPro.TextMeshProUGUI _bigTitle;

        static readonly List<LayerUi> _bigLayers = new List<LayerUi>(8);
        static readonly List<StaticUi> _bigStatic = new List<StaticUi>(256);
        static readonly List<LabelUi> _bigLabels = new List<LabelUi>(128);
        static readonly List<MarkerUi> _bigDynPool = new List<MarkerUi>(32);
        static readonly List<MarkerUi> _bigQuestPool = new List<MarkerUi>(48);
        static readonly List<Image> _bigDots = new List<Image>(DotPool);
        static readonly List<RectTransform> _bigDotRt = new List<RectTransform>(DotPool);

        static Def _bigContentMap;
        static float _bigZoom = 1f;
        static bool _bigBuilt;
        static int _bigDotUsed;

        static KeyCode BigKey { get { return KeyCode.M; } }

        static void BuildBig()
        {
            var cv = NewCanvas("GsMapBigCanvas", OrderBig);
            _big = (RectTransform)cv.transform;

            var bgGo = GsUI.Rect(_big, "dim");
            bgGo.anchorMin = Vector2.zero;
            bgGo.anchorMax = Vector2.one;
            bgGo.offsetMin = Vector2.zero;
            bgGo.offsetMax = Vector2.zero;
            var bg = bgGo.gameObject.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.03f, 0.05f, 0.94f);
            bg.raycastTarget = false;

            _bigPan = GsUI.Rect(_big, "pan");
            _bigPan.anchorMin = _bigPan.anchorMax = new Vector2(0.5f, 0.5f);
            _bigPan.pivot = new Vector2(0.5f, 0.5f);
            _bigPan.sizeDelta = Vector2.zero;
            _bigPan.anchoredPosition = Vector2.zero;

            _bigSpin = GsUI.Rect(_bigPan, "spin");
            _bigSpin.anchorMin = _bigSpin.anchorMax = new Vector2(0.5f, 0.5f);
            _bigSpin.pivot = new Vector2(0.5f, 0.5f);
            _bigSpin.sizeDelta = Vector2.zero;

            _bigLayersRoot = GsUI.Rect(_bigSpin, "layers");
            _bigLayersRoot.anchorMin = _bigLayersRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigLayersRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigLayersRoot.sizeDelta = Vector2.zero;

            _bigLabelsRoot = GsUI.Rect(_bigSpin, "labels");
            _bigLabelsRoot.anchorMin = _bigLabelsRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigLabelsRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigLabelsRoot.sizeDelta = Vector2.zero;

            _bigStaticRoot = GsUI.Rect(_bigSpin, "static");
            _bigStaticRoot.anchorMin = _bigStaticRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigStaticRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigStaticRoot.sizeDelta = Vector2.zero;

            _bigDynRoot = GsUI.Rect(_bigSpin, "dyn");
            _bigDynRoot.anchorMin = _bigDynRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigDynRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigDynRoot.sizeDelta = Vector2.zero;

            _bigQuestRoot = GsUI.Rect(_bigSpin, "quest");
            _bigQuestRoot.anchorMin = _bigQuestRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigQuestRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigQuestRoot.sizeDelta = Vector2.zero;

            _bigEnemyRoot = GsUI.Rect(_bigSpin, "enemy");
            _bigEnemyRoot.anchorMin = _bigEnemyRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _bigEnemyRoot.pivot = new Vector2(0.5f, 0.5f);
            _bigEnemyRoot.sizeDelta = Vector2.zero;

            _bigDots.Clear();
            _bigDotRt.Clear();
            var arrowSprite = ArrowIcon();
            for (int i = 0; i < DotPool; i++)
            {
                var d = GsUI.Rect(_bigEnemyRoot, "bd" + i);
                d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
                d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(22f, 22f);
                var img = d.gameObject.AddComponent<Image>();
                img.sprite = arrowSprite;
                img.raycastTarget = false;
                d.gameObject.SetActive(false);
                _bigDots.Add(img);
                _bigDotRt.Add(d);
            }

            var me = GsUI.Rect(_bigSpin, "bme");
            me.anchorMin = me.anchorMax = new Vector2(0.5f, 0.5f);
            me.pivot = new Vector2(0.5f, 0.5f);
            me.sizeDelta = new Vector2(26f, 26f);
            _bigMeImg = me.gameObject.AddComponent<Image>();
            _bigMeImg.sprite = arrowSprite;
            _bigMeImg.raycastTarget = false;
            _bigMeImg.color = new Color(0.40f, 1f, 0.55f, 1f);
            _bigMe = me;

            _bigTitleRt = GsUI.Rect(_big, "title");
            _bigTitleRt.anchorMin = _bigTitleRt.anchorMax = new Vector2(0.5f, 1f);
            _bigTitleRt.pivot = new Vector2(0.5f, 1f);
            _bigTitleRt.sizeDelta = new Vector2(600f, 40f);
            _bigTitleRt.anchoredPosition = new Vector2(0f, -18f);
            _bigTitle = GsUI.TxtIn(_bigTitleRt, "t", "", 20f, new Color(0.92f, 0.94f, 0.97f, 1f),
                TextAlignmentOptions.Center, 0f, 0f, 0f, 0f);

            _big.gameObject.SetActive(false);
            _bigBuilt = true;
        }

        static void EnsureBig()
        {
            if (_bigBuilt && _big != null && _bigSpin != null && _bigMe != null
                && _bigLayersRoot != null && _bigMeImg != null && _bigTitle != null) return;
            if (_big != null) { try { UnityEngine.Object.Destroy(_big.gameObject); } catch { } }
            _big = null; _bigPan = null; _bigSpin = null;
            _bigLayersRoot = null; _bigLabelsRoot = null; _bigStaticRoot = null;
            _bigDynRoot = null; _bigQuestRoot = null; _bigEnemyRoot = null;
            _bigMe = null; _bigMeImg = null; _bigTitle = null; _bigTitleRt = null;
            _bigDots.Clear(); _bigDotRt.Clear();
            _bigLayers.Clear(); _bigStatic.Clear(); _bigLabels.Clear();
            _bigDynPool.Clear(); _bigQuestPool.Clear();
            _bigContentMap = null;
            _bigBuilt = false;
            BuildBig();
        }

        static void BuildBigContent()
        {
            var d = _cur;
            _bigContentMap = d;
            DestroyChildren(_bigLayersRoot);
            DestroyChildren(_bigLabelsRoot);
            DestroyChildren(_bigStaticRoot);
            DestroyChildren(_bigDynRoot);
            DestroyChildren(_bigQuestRoot);
            _bigLayers.Clear(); _bigStatic.Clear(); _bigLabels.Clear();
            _bigDynPool.Clear(); _bigQuestPool.Clear();

            int count = LayerCount;
            for (int i = 0; i < count; i++)
            {
                var go = GsUI.Rect(_bigLayersRoot, "layer" + i);
                go.anchorMin = go.anchorMax = new Vector2(0.5f, 0.5f);
                go.pivot = new Vector2(0.5f, 0.5f);
                go.sizeDelta = Vector2.zero;
                var ri = go.gameObject.AddComponent<RawImage>();
                ri.raycastTarget = false;
                ri.color = Color.white;
                _bigLayers.Add(new LayerUi
                {
                    img = ri,
                    def = (d.Layers != null && i < d.Layers.Count) ? d.Layers[i] : null,
                    level = (d.Layers != null && i < d.Layers.Count) ? d.Layers[i].Level : d.DefaultLevel
                });
            }

            var md = d.Data;
            if (md != null)
            {
                for (int i = 0; i < md.Markers.Count; i++)
                {
                    var def = md.Markers[i];
                    if (!def.ShowInRaid) continue;
                    var go = GsUI.Rect(_bigStaticRoot, "sm" + i);
                    go.anchorMin = go.anchorMax = new Vector2(0.5f, 0.5f);
                    go.pivot = new Vector2(0.5f, 0.5f);
                    go.sizeDelta = new Vector2(BigIcon, BigIcon);
                    var img = go.gameObject.AddComponent<Image>();
                    img.raycastTarget = false;
                    img.sprite = MarkerIcon(def.Icon);
                    img.color = def.Color;
                    _bigStatic.Add(new StaticUi
                    {
                        rt = go, img = img, q = Q(d, def.Pos),
                        layerIdx = PickLayerStrict(d, def.Pos),
                        baseColor = def.Color, curColor = def.Color, cat = def.Cat,
                        keyId = def.KeyId ?? "",
                        baseIcon = def.Icon, icon = def.Icon
                    });
                }
                ApplyDoorVisual(_bigStatic);

                for (int i = 0; i < md.Labels.Count; i++)
                {
                    var def = md.Labels[i];
                    if (string.IsNullOrEmpty(def.Text)) continue;
                    var go = GsUI.Rect(_bigLabelsRoot, "lab" + i);
                    go.anchorMin = go.anchorMax = new Vector2(0.5f, 0.5f);
                    go.pivot = new Vector2(0.5f, 0.5f);
                    go.sizeDelta = new Vector2(260f, 44f);
                    var t = GsUI.TxtIn(go, "t", def.Text, Mathf.Clamp(def.FontSize * 0.8f, 8f, 20f),
                        def.Color, TextAlignmentOptions.Center, 0f, 0f, 0f, 0f);
                    t.raycastTarget = false;
                    t.enableWordWrapping = false;
                    go.localRotation = Quaternion.Euler(0f, 0f, -def.Deg);
                    _bigLabels.Add(new LabelUi
                    {
                        rt = go, txt = t, q = Q(d, def.Pos),
                        layerIdx = PickLayerStrict(d, def.Pos),
                        baseColor = def.Color, text = def.Text
                    });
                }
            }

            Debug.Log("[Gamesense] 大地图标记已生成：" + d.Name
                      + " 静态" + _bigStatic.Count + " 地名" + _bigLabels.Count + " 层" + _bigLayers.Count);
        }

        static void DrawBig()
        {
            EnsureBig();

            var win = GsWindow.Instance;
            bool menuOpen = win != null && win.Visible;
            bool down = !menuOpen && Input.GetKey(BigKey);
            if (!down)
            {
                if (_big.gameObject.activeSelf) _big.gameObject.SetActive(false);
                return;
            }

            if (!GsWorld.InRaid || _cur == null || CurTex == null)
            {
                if (_big.gameObject.activeSelf) _big.gameObject.SetActive(false);
                return;
            }

            if (!_big.gameObject.activeSelf) _big.gameObject.SetActive(true);

            EnsureAllLayers();
            if (_bigContentMap != _cur) BuildBigContent();

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                _bigZoom = Mathf.Clamp(_bigZoom * (1f + wheel * 0.12f), 0.35f, 4f);
                _bigZoom = Mathf.Clamp(_bigZoom, 0.35f, 4f);
            }

            var d = _cur;
            float scrH = Screen.height / UiScale;
            float baseScale = (scrH * 0.88f) / Mathf.Max(0.01f, d.Rh);
            float scale = baseScale * _bigZoom;
            Vector2 qMe = Q(d, MyPos);
            bool center = GsVars.B("mvAutoCenter", true);
            _bigSpin.anchoredPosition = center ? new Vector2(-qMe.x * scale, -qMe.y * scale) : Vector2.zero;
            _bigSpin.localRotation = Quaternion.identity;

            int selLevel = SelectedLevel;

            // 底图各层
            float lw = d.Rw * scale, lh = d.Rh * scale;
            for (int i = 0; i < _bigLayers.Count; i++)
            {
                var lu = _bigLayers[i];
                var rt = (RectTransform)lu.img.transform;
                rt.sizeDelta = new Vector2(lw, lh);
                rt.anchoredPosition = Vector2.zero;
                lu.img.texture = (_layerTex != null && i < _layerTex.Length) ? _layerTex[i] : null;
                lu.img.enabled = lu.img.texture != null;

                bool active = true;
                float a = 1f;
                float c = Mathf.Clamp01(Mathf.Pow(0.5f, selLevel - lu.level));
                if (lu.level > selLevel)
                {
                    active = false;
                    if (lu.level == d.DefaultLevel)
                    {
                        active = true;
                        a = 0.1f;
                    }
                }
                if (lu.img.gameObject.activeSelf != active) lu.img.gameObject.SetActive(active);
                lu.img.color = new Color(c, c, c, a);
            }

            // 地名标签
            for (int i = 0; i < _bigLabels.Count; i++)
            {
                var L = _bigLabels[i];
                L.rt.anchoredPosition = L.q * scale;
                bool show = StatusOf(d, L.layerIdx, selLevel) == LayerStatus.OnTop
                            || StatusOf(d, L.layerIdx, selLevel) == LayerStatus.FullReveal;
                if (L.txt.color.a > 0f != show) L.txt.color = show ? L.baseColor : WithA(L.baseColor, 0f);
                if (L.txt.enabled != show) L.txt.enabled = show;
            }

            // 静态标记
            for (int i = 0; i < _bigStatic.Count; i++)
            {
                var S = _bigStatic[i];
                S.rt.anchoredPosition = S.q * scale;
                LayerStatus st = StatusOf(d, S.layerIdx, selLevel);
                float al = ImgAlpha(S.cat, st);
                bool show = al > 0f;
                var ssp = MarkerIcon(S.icon);
                if (S.img.sprite != ssp) S.img.sprite = ssp;
                Color sc = WithA(S.curColor, al);
                if (S.img.color != sc) S.img.color = sc;
                if (S.img.enabled != show) S.img.enabled = show;
            }

            // 动态标记：撤离点（普通池）与任务标点（底对齐池）
            int usedEx = 0, usedQ = 0;
            for (int i = 0; i < _dyn.Count; i++)
            {
                var dm = _dyn[i];
                LayerStatus st = StatusOf(d, dm.LayerIdx, selLevel);
                float ia = ImgAlpha(dm.Cat, st);
                float la = LabelAlpha(dm.Cat, st);
                Vector2 pos = Q(d, dm.Pos) * scale;
                bool isQuest = dm.Cat == MkCat.Quest;
                MarkerUi m = isQuest
                    ? EnsureDynPool(_bigQuestPool, usedQ++, _bigQuestRoot, true, BigIcon, true, 12f, dm.Text)
                    : EnsureDynPool(_bigDynPool, usedEx++, _bigDynRoot, false, BigIcon, true, 12f, dm.Text);
                m.rt.anchoredPosition = pos;
                m.rt.sizeDelta = new Vector2(BigIcon, BigIcon);
                m.rt.localRotation = Quaternion.identity;
                m.img.sprite = MarkerIcon(dm.Icon);
                m.img.color = WithA(dm.Color, ia);
                bool imgOn = ia > 0f;
                if (m.img.enabled != imgOn) m.img.enabled = imgOn;
                bool labOn = la > 0f && !string.IsNullOrEmpty(dm.Text);
                if (m.label != null)
                {
                    Color lc = WithA(dm.Color, la);
                    if (m.label.color != lc) m.label.color = lc;
                    if (m.label.enabled != labOn) m.label.enabled = labOn;
                }
                bool rootOn = imgOn || labOn;
                if (m.rt.gameObject.activeSelf != rootOn) m.rt.gameObject.SetActive(rootOn);
            }
            for (int i = usedEx; i < _bigDynPool.Count; i++)
                if (_bigDynPool[i].rt.gameObject.activeSelf) _bigDynPool[i].rt.gameObject.SetActive(false);
            for (int i = usedQ; i < _bigQuestPool.Count; i++)
                if (_bigQuestPool[i].rt.gameObject.activeSelf) _bigQuestPool[i].rt.gameObject.SetActive(false);

            // 玩家箭头
            _bigMe.anchoredPosition = qMe * scale;
            _bigMe.sizeDelta = new Vector2(26f, 26f);
            _bigMe.localRotation = Quaternion.Euler(0f, 0f, d.Rot - MyYaw);

            // 敌人箭头
            _bigDotUsed = 0;
            if (CfgPlayersOn)
            {
                var ents = GsWorld.Entities;
                for (int i = 0; i < ents.Count && _bigDotUsed < DotPool; i++)
                {
                    var e = ents[i];
                    if (!e.Alive || e.Kind == EspKind.Me) continue;
                    if (!SameFloor(e)) continue;

                    Vector3 p = e.Feet;
                    if (p.sqrMagnitude < 0.01f) p = e.Head;
                    if (p.sqrMagnitude < 0.01f) continue;

                    var rt = _bigDotRt[_bigDotUsed];
                    var img = _bigDots[_bigDotUsed];
                    _bigDotUsed++;
                    rt.anchoredPosition = Q(d, p) * scale;
                    rt.sizeDelta = new Vector2(22f, 22f);
                    int li = PickLayerStrict(d, e.Feet);
                    float ea = 1f;
                    if (d.Layers != null && d.Layers.Count > 1 && li >= 0 && d.Layers[li].Level != selLevel) ea = 0.25f;
                    img.color = WithA(DotColor(e.Kind), ea);
                    rt.localRotation = Quaternion.Euler(0f, 0f, d.Rot - EnemyYaw(e));
                    rt.gameObject.SetActive(true);
                }
            }
            for (int i = _bigDotUsed; i < DotPool; i++)
                if (_bigDotRt[i].gameObject.activeSelf) _bigDotRt[i].gameObject.SetActive(false);

            string layerTag = CurLayer != null ? ("  " + CurLayerLabel) : "";
            _bigTitle.text = d.Name + layerTag + "   " + Mathf.RoundToInt(_bigZoom * 100f) + "%";
            _bigTitleRt.anchoredPosition = new Vector2(0f, -18f);
        }

        public static string DumpProbe(Vector3[] pts)
        {
            if (_cur == null) return "无地图";
            var sb = new System.Text.StringBuilder();
            sb.Append("地图 ").Append(_cur.Name).Append(" rot=").Append(_cur.Rot).Append('\n');
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 uv;
                if (WorldToUV(pts[i], out uv))
                    sb.Append(string.Format("({0},{1}) -> u={2:F3} v={3:F3} px={4:F0},{5:F0}\n",
                        pts[i].x, pts[i].z, uv.x, uv.y, uv.x * _cur.W, (1f - uv.y) * _cur.H));
            }
            return sb.ToString();
        }
    }
}