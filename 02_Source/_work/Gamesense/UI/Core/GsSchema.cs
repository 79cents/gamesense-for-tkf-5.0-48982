// GsSchema.cs — ui_schema.json 的内存模型。渲染器只认这些类型，不碰 HTML
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public enum RowKind { Switch, Slider, Combo, Act, Dot, Plain, Note, Audio }

    public class DotSpec { public string Col, Bg; }

    public class RowDef
    {
        public RowKind Kind;
        public string Key = "", Text = "";
        public bool On;

        public float Min, Max, Val;
        public string Unit = "";

        public List<string> Opts = new List<string>();
        public int Idx;
        public bool Multi;
        public List<bool> Checked = new List<bool>();
        public string Empty, Preview, Width;
        /// 自定义改键行（aiKey）用：KeyCode 名字，空串表示未绑定＝始终生效
        public string BindKey = "";

        public string Act = "", ActKey = "", ActText = "";
        public bool Oval;          // act 行用开关同款椭圆按钮（带圆钮、无文字）

        public string Col = "", Bg = "";
        /// audio 行用：选中的 sounds 目录下的文件名（空串=用 schema 默认值）
        public string File = "";
        /// audio 行用：试听时读哪条音量滑条的 key
        public string VolK = "";

        public string Gear = "", GearText = "";
        public string Axis = "";
        public bool Chev, Submenu;
        public string Lock, Tip;
        public DotSpec Dot;
        /// "hidden": true 的行不进界面，但 key 仍参与 GsVars / cfg 读写（齿轮弹层等复用）
        public bool Hidden;

        /// schema 里标了 "ready": true 表示这个功能已经真正接进游戏。
        /// 没标的一律按「未实现」处理，渲染时调暗且不可交互（见 GsDev.TodoMode）
        public bool Ready;

        // 运行时状态
        public bool Value;
    }

    public class DescDef { public string Key = "", Text = ""; }

    public class CardDef
    {
        public string Title = "", TitleText = "";
        public List<RowDef> Rows = new List<RowDef>();
        public List<DescDef> Desc = new List<DescDef>();
        public bool Locked;

        /// 整卡已实现。卡里只有部分行实现时别标这个，去给具体行标 Ready
        public bool Ready;

        /// HTML 里的 data-card 标识，用来做卡间联动（目前只有 combat 页的 "legit"）
        public string Id = "";

        /// 卡内嵌的实时预览台，空串表示没有。目前只有 "crosshair"
        public string Stage = "";
        /// 插在第几行之后（0 表示最前面）
        public int StageAfter;
    }

    public class BlockDef
    {
        public string Sub = "";
        public List<List<CardDef>> Cols = new List<List<CardDef>>();
        public bool Locked;
    }

    public class SubTabDef
    {
        public string Id = "", Key = "", Text = "";
        public bool Active, Muted;
    }

    public class PageDef
    {
        public string Id = "";
        public List<SubTabDef> Subtabs = new List<SubTabDef>();
        public List<BlockDef> Blocks = new List<BlockDef>();
    }

    public class TabDef
    {
        public string Page = "", Key = "", Text = "", Icon = "";
        public bool Active;
        public int G = -1;
    }

    public class GroupDef { public string Key = "", Text = ""; }

    /// 齿轮弹层里的一条配置
    public class GearSpec
    {
        public string K = "";
        public string Type = "";     // col / sw / combo / slider / multi
        public string V = "";        // col 用：主色
        public string V2 = "";       // col 用：第二色（网页 item.v2，双色点）
        public bool Sw;              // col 用：这一行右侧还要挂一个开关（网页 item.sw）
        public bool On;              // 上面那个开关的初值（网页 item.on）
        public string SwKey = "";    // col 用：行内开关绑定的隐藏 Switch 行 key（配置可存取）
        public bool B;               // sw 用
        public float N;              // slider 用
        public float Min, Max;
        public string Unit = "";
        public string VolK = "";     // audio 用：试听时读哪一条音量滑条
        public string Func = "";     // key 用：GsKeybinds.Binds 里的 FuncKey
        public List<string> Opts = new List<string>();
        public List<bool> Checked = new List<bool>();   // multi 用：初始勾选
        public int I;
        public RowKind Kind
        {
            get
            {
                switch (Type)
                {
                    case "col": return RowKind.Dot;
                    case "sw": return RowKind.Switch;
                    case "combo": return RowKind.Combo;
                    case "slider": return RowKind.Slider;
                    case "audio": return RowKind.Audio;
                    case "btn": return RowKind.Act;
                    default: return RowKind.Plain;
                }
            }
        }
    }

    public class UiSchema
    {
        public float WinW = 830f, WinH = 580f;
        public Dictionary<string, string> En = new Dictionary<string, string>();
        public Dictionary<string, string> Zh = new Dictionary<string, string>();
        public Dictionary<string, string> OptZh = new Dictionary<string, string>();
        public Dictionary<string, string> Tips = new Dictionary<string, string>();
        public Dictionary<string, string> TipsEn = new Dictionary<string, string>();
        public Dictionary<string, List<GearSpec>> Gear = new Dictionary<string, List<GearSpec>>();
        public Dictionary<string, List<RowDef>> Axis = new Dictionary<string, List<RowDef>>();
        public List<TabDef> Tabs = new List<TabDef>();
        public List<GroupDef> Groups = new List<GroupDef>();
        public List<PageDef> Pages = new List<PageDef>();

        public PageDef FindPage(string id)
        {
            for (int i = 0; i < Pages.Count; i++)
                if (Pages[i].Id == id) return Pages[i];
            return null;
        }

        // ---------- 加载 ----------
        public static UiSchema Load(TextAsset ta)
        {
            if (ta == null) { Debug.LogError("[Gamesense] ui_schema.json 没加载到"); return new UiSchema(); }
            return FromJson(ta.text);
        }

        public static UiSchema FromJson(string txt)
        {
            var root = GsJson.Obj(GsJson.Parse(txt));
            var s = new UiSchema();
            if (root == null) return s;

            var win = GsJson.Obj(root.ContainsKey("window") ? root["window"] : null);
            s.WinW = GsJson.Num(win, "w", 830f);
            s.WinH = GsJson.Num(win, "h", 580f);

            var i18n = GsJson.Obj(root.ContainsKey("i18n") ? root["i18n"] : null);
            s.En = GsJson.StrMap(i18n, "en");
            s.Zh = GsJson.StrMap(i18n, "zh");
            s.OptZh = GsJson.StrMap(root, "opt_zh");
            s.Tips = GsJson.StrMap(root, "tips");
        s.TipsEn = GsJson.StrMap(root, "tips_en");

            // tabs
            var tabs = GsJson.ListOf(root, "tabs") ?? new List<object>();
            foreach (var t in tabs)
            {
                var d = GsJson.Obj(t); if (d == null) continue;
                s.Tabs.Add(new TabDef
                {
                    Page = GsJson.Str(d, "page", ""),
                    Key = GsJson.Str(d, "key", ""),
                    Text = GsJson.Str(d, "text", ""),
                    Icon = GsJson.Str(d, "icon", ""),
                    Active = GsJson.Bool(d, "active"),
                    G = GsJson.Int(d, "g", -1)
                });
            }

            var grps = GsJson.ListOf(root, "groups") ?? new List<object>();
            foreach (var g in grps)
            {
                var d = GsJson.Obj(g); if (d == null) continue;
                s.Groups.Add(new GroupDef { Key = GsJson.Str(d, "key", ""), Text = GsJson.Str(d, "text", "") });
            }

            // pages
            var pages = GsJson.ListOf(root, "pages") ?? new List<object>();
            foreach (var po in pages)
            {
                var pd = GsJson.Obj(po); if (pd == null) continue;
                var page = new PageDef { Id = GsJson.Str(pd, "id", "") };

                var subs = GsJson.ListOf(pd, "subtabs") ?? new List<object>();
                foreach (var so in subs)
                {
                    var sd = GsJson.Obj(so); if (sd == null) continue;
                    page.Subtabs.Add(new SubTabDef
                    {
                        Id = GsJson.Str(sd, "id", ""),
                        Key = GsJson.Str(sd, "key", ""),
                        Text = GsJson.Str(sd, "text", ""),
                        Active = GsJson.Bool(sd, "active"),
                        Muted = GsJson.Bool(sd, "muted")
                    });
                }

                var blocks = GsJson.ListOf(pd, "blocks") ?? new List<object>();
                foreach (var bo in blocks)
                {
                    var bd = GsJson.Obj(bo); if (bd == null) continue;
                    var blk = new BlockDef
                    {
                        Sub = GsJson.Str(bd, "sub", ""),
                        Locked = GsJson.Bool(bd, "locked")
                    };
                    var cols = GsJson.ListOf(bd, "cols") ?? new List<object>();
                    foreach (var co in cols)
                    {
                        var colList = co as List<object>;
                        var col = new List<CardDef>();
                        if (colList != null)
                            foreach (var cao in colList)
                                col.Add(ParseCard(GsJson.Obj(cao)));
                        blk.Cols.Add(col);
                    }
                    page.Blocks.Add(blk);
                }
                s.Pages.Add(page);
            }

            // gear
            var gearObj = GsJson.Obj(root.ContainsKey("gear") ? root["gear"] : null);
            if (gearObj != null)
            {
                foreach (var kv in gearObj)
                {
                    var list = new List<GearSpec>();
                    var arr = kv.Value as List<object>;
                    if (arr != null)
                        foreach (var io in arr)
                        {
                            var idd = GsJson.Obj(io); if (idd == null) continue;
                            var g = new GearSpec
                            {
                                K = GsJson.Str(idd, "k", ""),
                                Type = GsJson.Str(idd, "type", ""),
                                Min = GsJson.Num(idd, "min", 0f),
                                Max = GsJson.Num(idd, "max", 100f),
                                Unit = GsJson.Str(idd, "unit", ""),
                                VolK = GsJson.Str(idd, "volk", ""),
                                I = GsJson.Int(idd, "i", 0)
                            };
                            var vv = idd.ContainsKey("v") ? idd["v"] : null;
                            if (vv is string ss) g.V = ss;
                            else if (vv is bool bb) g.B = bb;
                            else if (vv is double nn) g.N = (float)nn;
                            // 网页 gearRow 的 col 分支还会读 v2 / sw / on，漏掉的话色点只剩一个、开关整个不画
                            g.Func = GsJson.Str(idd, "func", "");
                            g.V2 = GsJson.Str(idd, "v2", "");
                            g.Sw = GsJson.Bool(idd, "sw");
                            g.On = GsJson.Bool(idd, "on");
                            g.SwKey = GsJson.Str(idd, "swk", "");
                            var oo = GsJson.ListOf(idd, "opts");
                            if (oo != null) foreach (var x in oo) g.Opts.Add(x as string ?? x.ToString());
                            // checked 缺失时网页是 opts.map(() => true)，这里照做
                            var ck = GsJson.ListOf(idd, "checked");
                            if (ck != null)
                                foreach (var x in ck) g.Checked.Add(x is bool bb2 ? bb2 : false);
                            if (g.Checked.Count == 0)
                                for (int ci2 = 0; ci2 < g.Opts.Count; ci2++) g.Checked.Add(true);
                            list.Add(g);
                        }
                    s.Gear[kv.Key] = list;
                }
            }

            // axis
            var axisObj = GsJson.Obj(root.ContainsKey("axis") ? root["axis"] : null);
            if (axisObj != null)
            {
                foreach (var kv in axisObj)
                {
                    var list = new List<RowDef>();
                    var arr = kv.Value as List<object>;
                    if (arr != null)
                        foreach (var ro in arr)
                            list.Add(ParseRow(GsJson.Obj(ro)));
                    s.Axis[kv.Key] = list;
                }
            }

            return s;
        }

        static CardDef ParseCard(Dictionary<string, object> d)
        {
            var c = new CardDef();
            if (d == null) return c;
            c.Title = GsJson.Str(d, "title", "");
            c.TitleText = GsJson.Str(d, "title_text", "");
            c.Id = GsJson.Str(d, "id", "");
            c.Locked = GsJson.Bool(d, "locked");
            c.Ready = GsJson.Bool(d, "ready");
            var rows = GsJson.ListOf(d, "rows") ?? new List<object>();
            foreach (var ro in rows) c.Rows.Add(ParseRow(GsJson.Obj(ro)));
            var descs = GsJson.ListOf(d, "desc") ?? new List<object>();
            foreach (var doo in descs)
            {
                var dd = GsJson.Obj(doo); if (dd == null) continue;
                c.Desc.Add(new DescDef { Key = GsJson.Str(dd, "key", ""), Text = GsJson.Str(dd, "text", "") });
            }
            var stg = GsJson.ListOf(d, "stage");
            if (stg != null && stg.Count > 0)
            {
                var s0 = GsJson.Obj(stg[0]);
                c.Stage = GsJson.Str(s0, "kind", "");
                c.StageAfter = GsJson.Int(s0, "after", 0);
            }
            return c;
        }

        static RowDef ParseRow(Dictionary<string, object> d)
        {
            var r = new RowDef();
            if (d == null) return r;
            r.Key = GsJson.Str(d, "key", "");
            r.Text = GsJson.Str(d, "text", "");

            switch (GsJson.Str(d, "t", "plain"))
            {
                case "switch": r.Kind = RowKind.Switch; break;
                case "slider": r.Kind = RowKind.Slider; break;
                case "combo": r.Kind = RowKind.Combo; break;
                case "act": r.Kind = RowKind.Act; break;
                case "dot": r.Kind = RowKind.Dot; break;
                case "note": r.Kind = RowKind.Note; break;
                case "audio": r.Kind = RowKind.Audio; break;
                default: r.Kind = RowKind.Plain; break;
            }

            r.On = GsJson.Bool(d, "on");
            r.Min = GsJson.Num(d, "min", 0f);
            // 滑条没写 max 时不能沿用 1，否则轨道范围变成 0..1 根本拖不动
            r.Max = GsJson.Num(d, "max", r.Kind == RowKind.Slider ? 100f : 1f);
            if (r.Kind == RowKind.Slider && r.Max <= r.Min) r.Max = r.Min + 100f;
            r.Val = GsJson.Num(d, "val", 0f);
            r.Unit = GsJson.Str(d, "unit", "");
            r.Idx = GsJson.Int(d, "idx", 0);
            r.Multi = GsJson.Bool(d, "multi");
            r.Empty = GsJson.Str(d, "empty");
            r.Preview = GsJson.Str(d, "preview", "");
            r.Width = GsJson.Str(d, "width", "");
            r.BindKey = GsJson.Str(d, "bind", "");
            r.Act = GsJson.Str(d, "act", "");
            r.ActKey = GsJson.Str(d, "akey", "");
            r.ActText = GsJson.Str(d, "atext", "");
            r.Oval = GsJson.Bool(d, "oval");
            r.Col = GsJson.Str(d, "col", "");
            r.File = GsJson.Str(d, "file", "");
            r.VolK = GsJson.Str(d, "volk", "");
            r.Bg = GsJson.Str(d, "bg", "");
            r.Gear = GsJson.Str(d, "gear", "");
            r.Axis = GsJson.Str(d, "axis", "");
            r.GearText = GsJson.Str(d, "gear_text", "");
            r.Chev = GsJson.Bool(d, "chev");
            r.Submenu = GsJson.Bool(d, "submenu");
            r.Lock = GsJson.Str(d, "lock");
            r.Tip = GsJson.Str(d, "tip");
            r.Ready = GsJson.Bool(d, "ready");
            r.Hidden = GsJson.Bool(d, "hidden");

            var opts = GsJson.ListOf(d, "opts");
            if (opts != null) foreach (var o in opts) r.Opts.Add(o as string ?? o.ToString());

            var chk = GsJson.ListOf(d, "checked");
            if (chk != null) foreach (var o in chk) r.Checked.Add(o is bool b ? b : false);

            var dot = GsJson.Obj(d.ContainsKey("dot") ? d["dot"] : null);
            if (dot != null)
                r.Dot = new DotSpec { Col = GsJson.Str(dot, "col", ""), Bg = GsJson.Str(dot, "bg", "") };

            return r;
        }
    }
}
