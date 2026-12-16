// GsMap.cs — 地图与小地图（2026-12-15 新写）
//
// 数据来源：把 tarkov.dev 的官方矢量地图在构建期转成 RGBA32 原始字节，落到
//   <插件目录>\maps\<地图键>.raw
// 运行时用 Texture2D.SetPixels32 装进显存。不能用 LoadImage / LoadRawTextureData：
// 这两个的 ICall 在 48982 里都没导出（见 GsRes.cs 的注释）。
//
// 坐标换算：每张图带一份世界坐标包围盒，公式跟 SPT-DynamicMaps 一致——
//   平面坐标取 (world.x, world.z)，绕原点旋转 CoordinateRotation 度，
//   再相对包围盒中心归一化到 0..1，最后把 v 轴翻转（图片 y 向下、uv y 向上）。
//   这个映射已在海关图上用 14 个官方地名点验证过，落点全部压在建物上。
//
// 两块显示：
//   小地图  —— HUD 常驻，以玩家为中心裁一块，跟随朝向旋转
//   大地图  —— 按住热键铺满屏幕，可缩放，自动居中到玩家
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EFT;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsMap
    {
        // ==================== 地图定义 ====================

        sealed class Def
        {
            public string Key;     // raw 文件名（不带扩展名）
            public string Name;    // 中文名
            public string[] Ids;   // GameWorld.LocationId，可能多个
            public float MinX, MinY, MaxX, MaxY;
            public float Rot;      // CoordinateRotation
            public int W, H;       // 纹理像素尺寸

            // 派生量，Init 里一次算好
            public float MidX, MidY;
            public float Rw, Rh;   // 旋转后包围盒的宽高（米）
            public float Cos, Sin;
            public float SpanW, SpanH;   // 未旋转时的宽高（米）
            public bool NoRot;     // 保留字段，现全部地图都不旋转，仅为将来个别图留口子
            public float MapW, MapH;     // uv 空间实际覆盖的物理宽高（米）

            // 楼层（来自 maps\layers.txt）。null 或空表示这张图只有一层。
            public List<LayerDef> Layers;

            public void Init()
            {
                MidX = (MinX + MaxX) * 0.5f;
                MidY = (MinY + MaxY) * 0.5f;
                SpanW = MaxX - MinX;
                SpanH = MaxY - MinY;
                float rad = Rot * Mathf.Deg2Rad;
                Cos = Mathf.Cos(rad);
                Sin = Mathf.Sin(rad);
                Rw = Mathf.Abs(SpanW * Cos) + Mathf.Abs(SpanH * Sin);
                Rh = Mathf.Abs(SpanW * Sin) + Mathf.Abs(SpanH * Cos);

                // CoordinateRotation 不是用来旋转底图的。tarkov.dev 官方给出的每张图变换是
                //   transform: [s, tx, s, ty]  —— 纯缩放加平移，没有旋转分量
                // （海关 0.239/168.65/0.239/136.35，森林 0.1855/112.95/0.1855/167.85，全都如此）。
                // 也就是说底图本身就已经按 bounds 摆好，世界坐标直接线性映射进去。
                // 早先把 rotation 当成坐标旋转来用，会让整张图东西镜像 —— 大红仓库会跑到右边。
                // 所以这里一律不旋转，MapW/MapH 就取未旋转的包围盒。
                MapW = SpanW;
                MapH = SpanH;
                Cos = 1f; Sin = 0f;
            }
        }

        // ==================== 楼层 ====================

        // 一层地图。判定盒子来自 SPT-DynamicMaps 的 GameBounds，
        // 注意那边的 z 才是高度，y 是南北轴（和我们取 (x, z) 做平面一致）。
        sealed class LayerDef
        {
            public int Level;
            public string Raw;          // raw 文件名，不含扩展名
            public readonly List<Box> Boxes = new List<Box>();
            public float MidZ;          // 盒子高度的中点，用来挑最贴近玩家的一层
        }

        struct Box
        {
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

            public bool Has(Vector3 p)
            {
                // 平面上下留 2 米余量，防止贴墙时因为浮点误差漏判。
                // 高度只留 0.25 米：地面层和地下层的区间是紧挨着的（工厂 Ground 是 -1~3、
                // Tunnels 是 -100~-1），高度上放宽到 2 米会让地面层把地下层整个吃掉。
                return p.x >= MinX - 2f && p.x <= MaxX + 2f
                    && p.z >= MinY - 2f && p.z <= MaxY + 2f
                    && p.y >= MinZ - 0.25f && p.y <= MaxZ + 0.25f;
            }
        }

        static readonly Dictionary<string, List<LayerDef>> _layerTable =
            new Dictionary<string, List<LayerDef>>(StringComparer.OrdinalIgnoreCase);
        static bool _layerTableTried;

        static float Num(string s)
        {
            float v;
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            return v;
        }

        /// <summary>读 maps\layers.txt，一次即可。读不到就让所有地图退化回单层。</summary>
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

                    var box = new Box
                    {
                        MinX = Num(p[3]), MinY = Num(p[4]), MinZ = Num(p[5]),
                        MaxX = Num(p[6]), MaxY = Num(p[7]), MaxZ = Num(p[8])
                    };
                    ld.Boxes.Add(box);
                    n++;
                }

                // 每层的 MidZ 取所有盒子 z 中点的均值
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

        /// <summary>
        /// 挑出玩家所在的层。
        /// 关键点：地面层的 GameBounds 是 -100~100 的"兜底盒子"，它永远匹配，
        /// 所以先把这类层挑出来当兜底，只在具体层（地下 / 2 楼以上）里找命中。
        /// 具体层里再按高度中点最接近玩家来收口，避免多层重叠时打架。
        /// </summary>
        static int PickLayer(Def d, Vector3 p)
        {
            var ls = d.Layers;
            if (ls == null || ls.Count <= 1) return 0;

            int fallback = -1;
            int best = -1;
            float bestDiff = float.MaxValue;

            for (int i = 0; i < ls.Count; i++)
            {
                var L = ls[i];
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k < L.Boxes.Count; k++)
                {
                    if (L.Boxes[k].MinZ < lo) lo = L.Boxes[k].MinZ;
                    if (L.Boxes[k].MaxZ > hi) hi = L.Boxes[k].MaxZ;
                }
                bool blanket = (lo <= -50f && hi >= 50f);
                if (blanket)
                {
                    if (fallback < 0) fallback = i;
                    continue;
                }

                bool inside = false;
                for (int k = 0; k < L.Boxes.Count; k++)
                {
                    if (L.Boxes[k].Has(p)) { inside = true; break; }
                }
                if (!inside) continue;

                float diff = Mathf.Abs(L.MidZ - p.y);
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }

            if (best >= 0) return best;
            if (fallback >= 0) return fallback;

            // 谁都没命中（图外 / 数据缺口），按高度找最近的一层
            for (int i = 0; i < ls.Count; i++)
            {
                float diff = Mathf.Abs(ls[i].MidZ - p.y);
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }
            return best < 0 ? 0 : best;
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

        static string CurLayerLabel
        {
            get
            {
                var L = CurLayer;
                if (L == null) return "";
                return LayerLabelOf(L.Level);
            }
        }

        /// <summary>层号转显示名：Level 0=1F，1=2F…，-1=1B。</summary>
        static string LayerLabelOf(int level)
        {
            if (level == 0) return "1F";
            return level > 0 ? (level + 1) + "F" : (-level) + "B";
        }

        static Def Mk(string key, string name, string[] ids,
                      float minx, float miny, float maxx, float maxy,
                      float rot, int w, int h, bool noRot = false)
        {
            var d = new Def
            {
                Key = key, Name = name, Ids = ids,
                MinX = minx, MinY = miny, MaxX = maxx, MaxY = maxy,
                Rot = rot, W = w, H = h, NoRot = noRot
            };
            d.Init();
            return d;
        }

        static readonly Def[] Defs = new Def[]
        {
            Mk("Customs_TarkovDev",       "海关",     new[]{"bigmap"},                        -372,   -306,    698,  235, 180f, 1400,  708),
            Mk("Factory_TarkovDev",       "工厂",     new[]{"factory4_day","factory4_night"},  -65,   -64.5f,  77.6f, 67.2f, 90f,  554,  512, true),
            Mk("GroundZero_TarkovDev",    "中心区",   new[]{"Sandbox","Sandbox_high"},          -99,   -124,    249,  364, 180f,  557,  781),
            Mk("Interchange_TarkovDev",   "立交桥",   new[]{"Interchange"},                    -364,   -443,    534,  452, 180f, 1400, 1395),
            Mk("Labs_TarkovDev",          "实验室",   new[]{"laboratory"},                     -292,   -441,    -96, -223, 270f,  512,  569, true),
            Mk("Labyrinth",               "迷宫",     new[]{"Labyrinth"},                       -52.5f, -36.5f,   50.7f, 75.3f, 90f,  512,  555, true),
            Mk("Lighthouse_TarkovData",   "灯塔",     new[]{"Lighthouse"},                     -545,   -998,    512,  721, 180f,  861, 1400),
            Mk("Reserve_TarkovData",      "储备站",   new[]{"RezervBase"},                     -303.5f, -275,    292,  271.5f, 180f, 953,  874),
            Mk("Shoreline_TarkovData",    "海岸线",   new[]{"Shoreline"},                     -1060,   -415,    508,  622, 180f, 1400,  926),
            Mk("Streets_TarkovData",      "街区",     new[]{"TarkovStreets"},                  -279,   -299,    324,  533, 180f,  965, 1331),
            Mk("Woods_TarkovData",        "森林",     new[]{"Woods"},                          -756,   -915,    647,  443, 180f, 1400, 1355),
        };

        // ==================== 运行时状态 ====================

        static Def _cur;                 // 当前地图定义
        static string _curId = "";       // 当前 LocationId

        // 按层缓存纹理。一层一个 raw，先进图只装当前层，需要时再懒加载。
        static Texture2D[] _layerTex;
        static string[] _layerTexName;
        static int _layerIdx;            // 当前显示的层下标
        static bool _layerManual;        // 玩家手动切过层就不再自动覆盖

        static float _probeNext;

        public static bool HasDef { get { return _cur != null; } }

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

        /// <summary>底图的 x 轴是否与世界 x 轴相反（rot=180 这一批，已用官方 2D 地图核对）。</summary>
        static bool IsMirrored(Def d)
        {
            if (d == null) return false;
            return Mathf.Abs(Mathf.DeltaAngle(d.Rot, 180f)) < 1f;
        }

        /// <summary>世界坐标 → 地图像素归一化坐标（0..1，v 轴向上）。</summary>
        public static bool WorldToUV(Vector3 world, out Vector2 uv)
        {
            uv = default(Vector2);
            var d = _cur;
            if (d == null) return false;

            float lx = world.x - d.MidX;
            float ly = world.z - d.MidY;

            // 平面取 (x, z)：x 是东西，z 是南北。
            // y 轴：底图上方 = 世界 z 小 = 北，和 Unity 一致，直接用 0.5 - ly/H。
            // x 轴：这两批 SVG 是 Illustrator 导出的，x 轴与世界 x 相反 ——
            //   拿 tarkov.dev 官方 Ground Zero 地图（带 N/S/E/W 指北针）逐点核对：
            //   TerraGroup 世界 x=-50 在图上位于**东侧偏右**，Mira Ave 世界 x=218 在**西侧偏左**，
            //   也就是 x 越大越靠左。之前按 x 增大往右算，整张图东西镜像，人自然"定位不准"，
            //   朝向也跟着反（东边的敌人显示在西边）。
            //   只反 x、不反 y —— 这是实测结论，不是推的。
            // rot=90/270 的图（工厂、实验室、迷宫）还没有实机样本，先保持原方向不动。
            float signX = IsMirrored(d) ? -1f : 1f;
            uv.x = 0.5f + (lx * signX) / d.MapW;
            uv.y = 0.5f - ly / d.MapH;
            return true;
        }

        /// <summary>米 → 该地图的像素比例（用于算图形大小）。</summary>
        public static float PixelsPerMeter()
        {
            var d = _cur;
            if (d == null) return 1f;
            return Mathf.Max(d.W / d.MapW, d.H / d.MapH);
        }

        public static Vector3 MyPos { get { return GsWorld.MyPos; } }
        public static float MyYaw { get { return GsWorld.MyYaw; } }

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
                // 根目录由 Plugin 注入（正式版 %APPDATA%\Gamesense，测试版 %APPDATA%\Gamesense-beta），
                // 不写死分支名，两个分支共用同一份源码。
                return Path.Combine(GsConfigIO.Root, "maps");
            }
            catch { }
            return "";
        }

        static Texture2D LoadRaw(string dir, string rawName, int w, int h, Def d)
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

                // 文件是 System.Drawing 的 Format32bppArgb 自上而下存盘，内存序 B,G,R,A。
                // Unity 的 Texture2D 原点在左下角，而图片第 0 行是顶部 —— 直接顺序填进去
                // 会让整张图上下颠倒。所以按行倒序搬：文件第 0 行落到纹理最后一行。
                // 配套地 WorldToUV 里的 v 轴用 0.5 - ly/MapH，两处必须同时成立。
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
                t.hideFlags = HideFlags.HideAndDontSave;   // 别被场景切换时的资源清理带走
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

        /// <summary>确保当前层纹理已就位；换层时按需装新的，旧的留着下次回来不用重读。</summary>
        static bool EnsureLayer()
        {
            var d = _cur;
            if (d == null) return false;

            var ls = d.Layers;
            int count = (ls != null && ls.Count > 0) ? ls.Count : 1;

            if (_layerTex == null || _layerTex.Length != count)
            {
                ReleaseLayers();
                _layerTex = new Texture2D[count];
                _layerTexName = new string[count];
            }

            if (_layerIdx < 0 || _layerIdx >= count) _layerIdx = 0;

            if (_layerTex[_layerIdx] != null) return true;

            var dir = MapDir();
            LoadLayerTable(dir);

            string rawName;
            if (ls != null && ls.Count > 0) rawName = ls[_layerIdx].Raw;
            else rawName = d.Key;      // 没有 layers.txt 时退回老的单张图

            if (_layerTexName[_layerIdx] != null && _layerTexName[_layerIdx] != rawName)
                return false;          // 层和名字对不上，等下个 Tick 重整

            var t = LoadRaw(dir, rawName, d.W, d.H, d);
            if (t != null)
            {
                _layerTex[_layerIdx] = t;
                _layerTexName[_layerIdx] = rawName;
                Debug.Log("[Gamesense] 地图底图已载入：" + d.Name
                          + (ls != null && ls.Count > 0 ? (" " + CurLayerLabel + " / " + rawName) : "")
                          + " " + d.W + "x" + d.H);
                return true;
            }

            Debug.LogWarning("[Gamesense] 地图底图缺失：" + rawName + ".raw（目录 " + dir + "），小地图退化为纯雷达");
            // 记成空，避免每帧都去读盘
            _layerTexName[_layerIdx] = rawName;
            return false;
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

        /// <summary>每次进图/换图重新认一次，避免上一张图的状态残留。</summary>
        static void Probe()
        {
            string id = GsWorld.InRaid ? GsWorld.LocationId : "";
            if (id == _curId) return;
            _curId = id;

            var d = FindById(id);
            if (d != _cur)
            {
                _cur = d;
                ReleaseLayers();
            }

            if (d != null)
            {
                // 绑上楼层表；没有就保持单层
                LoadLayerTable(MapDir());
                List<LayerDef> ls;
                if (_layerTable.TryGetValue(d.Key, out ls) && ls.Count > 0)
                {
                    d.Layers = ls;
                    int idx = PickLayer(d, MyPos);
                    _layerIdx = idx;
                    EnsureLayer();
                }
                else
                {
                    d.Layers = null;
                    _layerIdx = 0;
                    EnsureLayer();
                }

                Debug.Log("[Gamesense] 地图识别：LocationId=\"" + id + "\" -> " + d.Name
                          + "（" + d.Key + "，涂布 " + d.MapW.ToString("F0") + "x" + d.MapH.ToString("F0") + " 米）"
                          + (d.Layers != null ? "，共 " + d.Layers.Count + " 层，当前 " + CurLayerLabel : ""));
            }
            else if (!string.IsNullOrEmpty(id))
                Debug.LogWarning("[Gamesense] 地图未匹配：LocationId=\"" + id + "\"，小地图与大地图都不显示");
        }

        // ==================== 配置 ====================

        static bool CfgOn { get { return GsVars.B("mmOn", true); } }
        static int CfgShape { get { return GsVars.I("mmShape", 0); } }        // 0 方 1 圆
        static int CfgPos { get { return GsVars.I("mmPos", 1); } }            // 0..3 四角 4 自定义
        static float CfgSize { get { return GsVars.F("mmSize", 200f); } }
        static float CfgZoom { get { return GsVars.F("mmZoom", 100f); } }
        static float CfgOpacity { get { return GsVars.F("mmOpacity", 85f); } }
        static bool CfgRotate { get { return GsVars.B("mmRotate", true); } }
        static int CfgSource { get { return GsVars.I("mvSource", 1); } }      // 0 关 1 内置 2 原版
        static bool CfgAutoFloor { get { return GsVars.B("mmAutoFloor", true); } }
        static float CfgMargin { get { return 18f; } }

        // ==================== 朝向箭头 ====================

        // 玩家标记必须是个箭头，圆点看不出朝哪。
        // 纹理里三角形顶点朝上是基准方向（对应"北"），用旋转角去指到实际朝向。
        static Sprite _arrowSprite;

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

                    // 顶点 (0.5, 0.90)，底边 y = 0.14、半宽 0.42
                    // fy 越靠近顶部 halfW 越小 → 尖头朝上
                    float t = Mathf.Clamp01((0.90f - fy) / 0.76f);
                    float halfW = t * 0.42f;
                    float d = Mathf.Abs(fx - 0.5f);
                    float a = Mathf.Clamp01((halfW - d) * S * 0.55f);

                    // 尾部挖个三角缺口，看起来才像箭头而不是三角旗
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

        /// <summary>
        /// 玩家朝向换算成方位：世界 +z 在地图下方（南），+x 在右方（东）。
        /// yaw = 0 时 forward 是 +z，也就是朝南；yaw = 90 朝东；yaw = 180 朝北。
        /// 所以方位（从北顺时针）bearing = 180 - yaw，下面两个旋转都从它推出来。
        /// </summary>
        /// <summary>Unity yaw → 罗盘角（0=北 90=东 180=南 270=西，顺时针）。</summary>
        /// <summary>
        /// 塔科夫世界的轴向和直觉相反，这是拿 tarkov.dev 官方 Ground Zero 地图核对出来的：
        ///   x 增大往**西**（TerraGroup x=-50 在东侧，Mira Ave x=218 在西侧）
        ///   z 增大往**南**（Elemental Global z=-118 在北，Nakatani z=324 在南）
        /// 所以罗盘角是 atan2(-look.x, -look.z)，而 atan2(look.x, look.z) 是 yaw，
        /// 两者相差 180 度 —— 原来写的是 180 - yaw，那个只会让朝南的时候碰巧对，
        /// 朝东朝西都会反，所以箭头一直指错。
        /// </summary>
        static float Bearing(float yaw)
        {
            float b = yaw + 180f;
            while (b < 0f) b += 360f;
            while (b >= 360f) b -= 360f;
            return b;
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

        /// <summary>目标是否和玩家在同一层。只有一层的地图恒为 true。</summary>
        static bool SameFloor(EspEntity e)
        {
            var d = _cur;
            if (d == null || d.Layers == null || d.Layers.Count <= 1) return true;
            return PickLayer(d, e.Feet) == _layerIdx;
        }

        // ==================== UI ====================

        // 图层顺序必须落在这套 UI 的 8000+ 区间里，否则会被游戏 HUD 和主菜单整个盖住。
        // 小地图压在 ESP(8900) 之下，免得挡住身份牌；大地图抬到通知(9500)之上、提示(9600)之下。
        const int OrderMini = 8850;
        const int OrderBig = 9550;
        const int DotPool = 48;

        static Canvas _cv;
        static RectTransform _root;
        static RectTransform _mini;       // 小地图外框（定位）
        static Image _miniMaskImg;        // 遮罩形状
        static RectTransform _spin;       // 随朝向旋转的容器
        static RawImage _miniTex;
        static RectTransform _arrow;
        static TMPro.TextMeshProUGUI _miniLayer;
        static readonly List<Image> _dots = new List<Image>(DotPool);
        static readonly List<RectTransform> _dotRt = new List<RectTransform>(DotPool);
        static int _dotUsed;
        static bool _built;
        static bool _shapeRound;
        static float _lastLayoutSize = -1f;

        /// <summary>裸画布：只画不点，所以不挂 GraphicRaycaster（跟 GsEsp 一致）。</summary>
        static Canvas NewCanvas(string name, int order)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            // 必须跨场景保活。进战局是一次场景加载，不标这个的话画布会被销毁，
            // 而 _built 仍然是 true，之后每帧访问 _mini.gameObject 就是空引用 ——
            // 之前日志里 14000 多次 NullReferenceException 全是这个来的。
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

        static void Build()
        {
            _cv = NewCanvas("GsMapCanvas", OrderMini);
            _root = (RectTransform)_cv.transform;

            // ---- 小地图 ----
            _mini = GsUI.Rect(_root, "minimap");
            _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 1f);
            _mini.pivot = new Vector2(1f, 1f);
            _mini.sizeDelta = new Vector2(200f, 200f);
            _mini.anchoredPosition = new Vector2(-CfgMargin, -CfgMargin);
            _mini.gameObject.SetActive(false);

            // 外框底
            var frame = _mini.gameObject.AddComponent<Image>();
            frame.sprite = GsSprites.RoundRect(10);
            frame.type = Image.Type.Sliced;
            frame.color = new Color(0.02f, 0.03f, 0.04f, 0.92f);
            frame.raycastTarget = false;

            // 遮罩容器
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

            var mask = maskGo.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            // 旋转容器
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

            // 敌人点
            for (int i = 0; i < DotPool; i++)
            {
                var d = GsUI.Rect(_spin, "dot" + i);
                d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
                d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(7f, 7f);
                var img = d.gameObject.AddComponent<Image>();
                img.sprite = ArrowSprite();
                img.raycastTarget = false;
                img.color = Color.white;
                d.gameObject.SetActive(false);
                _dots.Add(img);
                _dotRt.Add(d);
            }

            // 玩家箭头（不随 _spin 转，固定朝上）
            var ar = GsUI.Rect(maskGo, "me");
            ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
            ar.pivot = new Vector2(0.5f, 0.5f);
            ar.sizeDelta = new Vector2(14f, 14f);
            ar.anchoredPosition = Vector2.zero;
            var ai = ar.gameObject.AddComponent<Image>();
            ai.sprite = ArrowSprite();
            ai.raycastTarget = false;
            ai.color = new Color(0.40f, 1f, 0.55f, 1f);
            _arrow = ar;

            // 楼层角标：玩家在地下/楼上时这里会变，用来确认自动切层有没有生效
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

        // ==================== 布局 ====================

        static void LayoutMini(float size)
        {
            _mini.sizeDelta = new Vector2(size, size);

            float m = CfgMargin;
            switch (CfgPos)
            {
                case 0: // 左上
                    _mini.anchorMin = _mini.anchorMax = new Vector2(0f, 1f);
                    _mini.pivot = new Vector2(0f, 1f);
                    _mini.anchoredPosition = new Vector2(m, -m);
                    break;
                case 2: // 左下
                    _mini.anchorMin = _mini.anchorMax = new Vector2(0f, 0f);
                    _mini.pivot = new Vector2(0f, 0f);
                    _mini.anchoredPosition = new Vector2(m, m);
                    break;
                case 3: // 右下
                    _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 0f);
                    _mini.pivot = new Vector2(1f, 0f);
                    _mini.anchoredPosition = new Vector2(-m, m);
                    break;
                default: // 右上
                    _mini.anchorMin = _mini.anchorMax = new Vector2(1f, 1f);
                    _mini.pivot = new Vector2(1f, 1f);
                    _mini.anchoredPosition = new Vector2(-m, -m);
                    break;
            }

            bool round = CfgShape == 1;
            if (round != _shapeRound || _lastLayoutSize <= 0f)
            {
                _shapeRound = round;
                _miniMaskImg.sprite = round ? GsSprites.Circle(128) : GsSprites.RoundRect(9);
                _miniMaskImg.type = round ? Image.Type.Simple : Image.Type.Sliced;
            }
            _lastLayoutSize = size;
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

        /// <summary>按玩家高度自动切楼层；PageUp / PageDown 可手动翻，手动后 8 秒恢复自动。</summary>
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

            int idx = PickLayer(d, MyPos);
            if (idx == _layerIdx)
            {
                _pendingIdx = -1;
                _pendingCount = 0;
                return;
            }

            // 防抖：站在两层交界处来回走会 1F/1B 反复横跳（日志里能看到同一高度来回切）。
            // 连续 3 次判定一致（Tick 是 0.25 秒一次，合计约 0.75 秒）才真正切过去。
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
                // 画布可能在场景切换时被销毁，每次都确认一次还在，不在就重建。
                EnsureMini();

                if (!GsWorld.InRaid || _cur == null)
                {
                    if (_mini != null && _mini.gameObject.activeSelf) _mini.gameObject.SetActive(false);
                    if (_bigBuilt && _big != null && _big.gameObject.activeSelf) _big.gameObject.SetActive(false);
                    return;
                }

                EnsureLayer();
                DrawMini();
                DrawBig();
            }
            catch (Exception e)
            {
                // Draw 每帧都跑，出错时会瞬间刷满日志（上一版一局刷了 14000 多条）。
                // 同一个异常最多打 5 次，之后静默，避免把日志搅乱。
                if (_errCount < 5)
                {
                    _errCount++;
                    Debug.LogError("[Gamesense] GsMap.Draw 异常(" + _errCount + ")："
                                   + e.GetType().Name + " - " + e.Message);
                }
            }
        }

        static int _errCount;

        static void EnsureMini()
        {
            if (_built && _cv != null && _mini != null && _spin != null
                && _miniTex != null && _arrow != null && _miniMaskImg != null && _miniLayer != null) return;
            if (_cv != null) { try { UnityEngine.Object.Destroy(_cv.gameObject); } catch { } }
            _cv = null; _root = null; _mini = null; _miniMaskImg = null;
            _spin = null; _miniTex = null; _arrow = null; _miniLayer = null;
            _dots.Clear(); _dotRt.Clear(); _dotUsed = 0;
            _lastLayoutSize = -1f;
            _built = false;
            Build();
        }

        static void EnsureBig()
        {
            if (_bigBuilt && _big != null && _bigSpin != null && _bigTex != null && _bigMe != null) return;
            if (_big != null) { try { UnityEngine.Object.Destroy(_big.gameObject); } catch { } }
            _big = null; _bigPan = null; _bigSpin = null; _bigTex = null;
            _bigMe = null; _bigMeImg = null; _bigTitle = null; _bigTitleRt = null;
            _bigDots.Clear(); _bigDotRt.Clear(); _bigDotUsed = 0;
            _bigBuilt = false;
            BuildBig();
        }

        static void EnsureTex()
        {
            EnsureLayer();
        }

        static void DrawMini()
        {
            // mvSource：0 关 / 1 内置高清图 / 2 游戏原版图（暂未实现，先回落内置）
            bool want = CfgOn && CfgSource != 0;
            if (!want)
            {
                if (_mini.gameObject.activeSelf) _mini.gameObject.SetActive(false);
                return;
            }

            if (!_mini.gameObject.activeSelf) _mini.gameObject.SetActive(true);

                float size = Mathf.Clamp(CfgSize, 120f, 360f);
                LayoutMini(size);

                // 显示直径（米）：zoom 100% → 300 米
                float zoom = Mathf.Clamp(CfgZoom, 50f, 200f);
                float diameter = 300f * (100f / zoom);
                float pxPerM = size / diameter;

                Vector2 uvMe;
                if (!WorldToUV(MyPos, out uvMe)) { _mini.gameObject.SetActive(false); return; }

                // 纹理铺开后的屏幕尺寸
                float texW = _cur.MapW * pxPerM;
                float texH = _cur.MapH * pxPerM;
                var texRt = (RectTransform)_miniTex.transform;
                texRt.sizeDelta = new Vector2(texW, texH);

                // 用整张图平移，让玩家落在容器中心
                float meX = (uvMe.x - 0.5f) * texW;
                float meY = (uvMe.y - 0.5f) * texH;
                texRt.anchoredPosition = new Vector2(-meX, -meY);

                var tex = CurTex;
                _miniTex.texture = tex;
            // 底图缺失（比如某个图还没生成 raw）时不能留着 RawImage 白着，
            // 否则小地图会变成一块白板把视线全挡了，退化成纯点阵雷达更合适。
            if (_miniTex.enabled != (tex != null)) _miniTex.enabled = tex != null;
                float op = Mathf.Clamp01(CfgOpacity / 100f);
                _miniTex.color = new Color(1f, 1f, 1f, op);

                // 跟随视角旋转：把玩家朝向转到屏幕正上方。
                // bearing 是罗盘角（北=0，顺时针），Unity 的 z 轴正角是逆时针，
                // 两者手性相反，所以正好用 +bearing：朝东(bearing=90) 时整张图逆时针 90 度，
                // 图上的东（右侧）转到正上方。
                float yaw = MyYaw;
                float bearing = Bearing(yaw);
                bool rot = CfgRotate;
                _spin.localRotation = rot
                    ? Quaternion.Euler(0f, 0f, bearing)
                    : Quaternion.identity;
                _arrow.localRotation = rot
                    ? Quaternion.identity
                    : Quaternion.Euler(0f, 0f, -bearing);

                // ---- 实体点 ----
                _dotUsed = 0;
                var ents = GsWorld.Entities;
                for (int i = 0; i < ents.Count && _dotUsed < DotPool; i++)
                {
                    var e = ents[i];
                    if (!e.Alive) continue;
                    if (e.Kind == EspKind.Me) continue;
                    // 楼上楼下的不画在这一层上，否则整张图全是叠在一起的点
                    if (!SameFloor(e)) continue;

                    Vector3 p = e.Head;
                    if (p.sqrMagnitude < 0.01f) p = e.Chest;
                    if (p.sqrMagnitude < 0.01f) p = e.Feet;
                    if (p.sqrMagnitude < 0.01f) continue;

                    Vector2 uvP;
                    if (!WorldToUV(p, out uvP)) continue;

                    Vector2 d = new Vector2((uvP.x - uvMe.x) * texW, (uvP.y - uvMe.y) * texH);
                    // 超出容器一半就丢掉（避免贴在边上误导）
                    if (Mathf.Abs(d.x) > size * 0.5f || Mathf.Abs(d.y) > size * 0.5f) continue;

                    var rt = _dotRt[_dotUsed];
                    var img = _dots[_dotUsed];
                    _dotUsed++;

                    rt.anchoredPosition = d;
                    rt.sizeDelta = new Vector2(11f, 11f);
                    img.color = DotColor(e.Kind);
                    // 整张图已经随 _spin 一起转了，箭头这里只需要转到敌人自己的朝向
                    rt.localRotation = Quaternion.Euler(0f, 0f, -Bearing(EnemyYaw(e)));
                    rt.gameObject.SetActive(true);
                }
                for (int i = _dotUsed; i < DotPool; i++)
                    if (_dotRt[i].gameObject.activeSelf) _dotRt[i].gameObject.SetActive(false);

                // 玩家箭头尺寸随容器；三角形比圆点显小，给大一点
                _arrow.sizeDelta = new Vector2(size * 0.115f, size * 0.115f);

                // 楼层角标
                if (_miniLayer != null)
                {
                    var L = CurLayer;
                    string s = L != null ? ("层 " + CurLayerLabel) : "";
                    if (_miniLayer.text != s) _miniLayer.text = s;
                }

                // 位置诊断：每 6 秒打一行，把世界坐标和算出来的图上位置一起记下来。
                // 下次觉得"定位不对"时，这行能直接和截图对照，不用再靠猜。
                if (Time.unscaledTime - _lastDiag > 6f)
                {
                    _lastDiag = Time.unscaledTime;
                    Debug.Log(string.Format(
                        "[Gamesense] 地图诊断：{0} 层{1} 玩家({2:F1}, {3:F1}, {4:F1}) uv({5:F3}, {6:F3}) 镜像{7} 铺布({8:F0}x{9:F0}米) 纹理{10}x{11}",
                        _cur.Name, CurLayerLabel, MyPos.x, MyPos.y, MyPos.z,
                        uvMe.x, uvMe.y, IsMirrored(_cur) ? "是" : "否",
                        _cur.MapW, _cur.MapH, _cur.W, _cur.H) + EnemyLayerDiag());
                }
        }

        /// <summary>
        /// 敌人层判定诊断：把每个活着的敌人（不含自己）的高度 y、被判到的层、到玩家的距离写出来。
        /// 只写日志、不改行为；再遇到"串层"时，这一行能直接看出是哪个敌人被判到了别的层。
        /// </summary>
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
                int li = PickLayer(d, e.Feet);
                bool sf = li == _layerIdx;
                if (sf) same++; else diff++;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(sf ? "同" : "异");
                sb.Append(LayerLabelOf(d.Layers[li].Level));
                sb.Append("(y=").Append(e.Feet.y.ToString("F1")).Append(",d=").Append(e.Dist.ToString("F0")).Append(")");
            }
            return " 敌[" + same + "同/" + diff + "异] " + (sb.Length > 0 ? sb.ToString() : "无");
        }

        static float _lastDiag;

        static Color DotColor(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear: return new Color(1f, 0.42f, 0.35f, 0.95f);
                case EspKind.PmcUsec: return new Color(0.45f, 0.72f, 1f, 0.95f);
                case EspKind.Scav: return new Color(1f, 0.82f, 0.35f, 0.95f);
                case EspKind.Gifter: return new Color(0.72f, 0.55f, 1f, 0.95f);
                default: return new Color(0.85f, 0.85f, 0.85f, 0.9f);
            }
        }

        // ==================== 大地图 ====================

        static RectTransform _big;      // 全屏容器
        static RectTransform _bigPan;   // 平移容器
        static RectTransform _bigSpin;  // 底图与标记的父级
        static RawImage _bigTex;
        static RectTransform _bigMe;
        static Image _bigMeImg;
        static RectTransform _bigTitleRt;
        static TMPro.TextMeshProUGUI _bigTitle;
        static readonly List<Image> _bigDots = new List<Image>(DotPool);
        static readonly List<RectTransform> _bigDotRt = new List<RectTransform>(DotPool);
        static float _bigZoom = 1f;
        static bool _bigBuilt;
        static int _bigDotUsed;

        static KeyCode BigKey
        {
            get
            {
                // 塔科夫默认没有给 M 绑功能，这里当大地图键用；
                // 想改的话在 GsMap.BigBind 上挂自己的键。
                return KeyCode.M;
            }
        }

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

            var texGo = GsUI.Rect(_bigSpin, "tex");
            texGo.anchorMin = texGo.anchorMax = new Vector2(0.5f, 0.5f);
            texGo.pivot = new Vector2(0.5f, 0.5f);
            _bigTex = texGo.gameObject.AddComponent<RawImage>();
            _bigTex.raycastTarget = false;

            for (int i = 0; i < DotPool; i++)
            {
                var d = GsUI.Rect(_bigSpin, "bd" + i);
                d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
                d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(9f, 9f);
                var img = d.gameObject.AddComponent<Image>();
                img.sprite = ArrowSprite();
                img.raycastTarget = false;
                d.gameObject.SetActive(false);
                _bigDots.Add(img);
                _bigDotRt.Add(d);
            }

            var me = GsUI.Rect(_bigSpin, "bme");
            me.anchorMin = me.anchorMax = new Vector2(0.5f, 0.5f);
            me.pivot = new Vector2(0.5f, 0.5f);
            me.sizeDelta = new Vector2(16f, 16f);
            _bigMeImg = me.gameObject.AddComponent<Image>();
            _bigMeImg.sprite = ArrowSprite();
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

        static void DrawBig()
        {
            EnsureBig();

            // 菜单开着的时候不响应大地图键，避免在设置里打字/改键时误触发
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

            // 滚轮缩放
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                _bigZoom = Mathf.Clamp(_bigZoom * (1f + wheel * 0.12f), 0.35f, 4f);

            // 画布坐标是逻辑像素，Screen.height 是物理像素，缩放不为 1 时要换算
            float scrH = Screen.height / UiScale;
            float baseScale = (scrH * 0.88f) / _cur.MapH;   // 屏幕像素 / 米
            float scale = baseScale * _bigZoom;
            float W = _cur.MapW * scale;
            float H = _cur.MapH * scale;

            var texRt = (RectTransform)_bigTex.transform;
            texRt.sizeDelta = new Vector2(W, H);
            texRt.anchoredPosition = Vector2.zero;
            _bigTex.texture = CurTex;
            _bigTex.color = Color.white;

            Vector2 uvMe;
            if (!WorldToUV(MyPos, out uvMe)) return;

            // 玩家在图上的局部坐标（以图中心为原点）
            float meX = (uvMe.x - 0.5f) * W;
            float meY = (uvMe.y - 0.5f) * H;

            // 自动居中：把玩家挪到屏幕中心
            bool center = GsVars.B("mvAutoCenter", true);
            _bigSpin.anchoredPosition = center ? new Vector2(-meX, -meY) : Vector2.zero;
            _bigSpin.localRotation = Quaternion.identity;   // 大地图固定北朝上

            _bigMe.anchoredPosition = new Vector2(meX, meY);
            _bigMe.sizeDelta = new Vector2(22f, 22f);
            // 大地图固定北朝上，所以箭头要自己转到玩家朝向
            _bigMe.localRotation = Quaternion.Euler(0f, 0f, -Bearing(MyYaw));

            _bigDotUsed = 0;
            var ents = GsWorld.Entities;
            for (int i = 0; i < ents.Count && _bigDotUsed < DotPool; i++)
            {
                var e = ents[i];
                if (!e.Alive || e.Kind == EspKind.Me) continue;
                if (!SameFloor(e)) continue;

                Vector3 p = e.Head;
                if (p.sqrMagnitude < 0.01f) p = e.Chest;
                if (p.sqrMagnitude < 0.01f) p = e.Feet;
                if (p.sqrMagnitude < 0.01f) continue;

                Vector2 uvP;
                if (!WorldToUV(p, out uvP)) continue;

                float dx = (uvP.x - 0.5f) * W;
                float dy = (uvP.y - 0.5f) * H;

                var rt = _bigDotRt[_bigDotUsed];
                var img = _bigDots[_bigDotUsed];
                _bigDotUsed++;
                rt.anchoredPosition = new Vector2(dx, dy);
                rt.sizeDelta = new Vector2(13f, 13f);
                img.color = DotColor(e.Kind);
                rt.localRotation = Quaternion.Euler(0f, 0f, -Bearing(EnemyYaw(e)));
                rt.gameObject.SetActive(true);
            }
            for (int i = _bigDotUsed; i < DotPool; i++)
                if (_bigDotRt[i].gameObject.activeSelf) _bigDotRt[i].gameObject.SetActive(false);

            string layerTag = CurLayer != null ? ("  " + CurLayerLabel) : "";
            _bigTitle.text = _cur.Name + layerTag + "   " + Mathf.RoundToInt(_bigZoom * 100f) + "%";
            _bigTitleRt.anchoredPosition = new Vector2(0f, -18f);
        }

        /// <summary>调试用：把当前地图的若干世界坐标点换算成像素，打印出来核对。</summary>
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