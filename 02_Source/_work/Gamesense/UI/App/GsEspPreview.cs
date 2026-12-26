// GsEspPreview.cs — 透视绘制页右侧的「交互式 ESP 预览」侧窗（实时 3D 版）
//   · 舞台是真实离屏 3D 场景（GsPreviewStage）：直接克隆游戏内真实人物模型（原骨骼 + 原 Animator 动画），左侧一堵 3D 砖墙
//   · 墙后/墙外骨骼与头圈按可见/不可见颜色区分
//   · 人物上色直接套用 Gamesense/Chams：墙后自动走不可见色（ZTest Always 透视），墙外走可见色并被墙遮挡
//   · 关闭人物上色时模型走不透明材质，同样被墙正常挡住
//   · 2D 方框 / 骨骼 / 头圈 / 血条 / 血量数字 / 弹药条 / 名称 / 距离武器 / 护甲头盔 逐帧按 3D 关节投影
//   · 所有开关 / 颜色 / 滑条实时读取真实 GsVars 配置，和游戏内 ESP 完全同一套 key
//   · 不再内置静态图片人物、假骨骼、尸体预览
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsEspPreview : MonoBehaviour
    {
        // ---------- 尺寸 ----------
        const float W = 300f, H = 558f, BarH = 40f, FootH = 42f;
        const float StageH = H - BarH - FootH;          // 476
        const float GapX = 18f, OffY = 30f;

        static GsEspPreview _inst;
        static RectTransform _win;
        static bool _onPage;
        static bool _winVisible = true;
        static RectTransform _avoid;

        RectTransform _root, _box, _stage, _ov, _tip, _manage;
        TextMeshProUGUI _title, _wallLabel;
        bool _built;
        bool _tipOpen, _manageOpen;

        GsPreviewStage _stage3D;
        bool _stageOk, _stageTried;
        RectTransform _viewRt;
        RawImage _viewRaw;

        // ---------- 实时 3D 覆盖层元件（一次创建，逐帧更新位置） ----------
        Image _fill;
        Image[] _b2 = new Image[4], _bc = new Image[8], _b3 = new Image[12], _bo = new Image[4];
        Image[] _skel = new Image[18];
        Image[] _skelDot = new Image[9];
        Image[] _headRing = new Image[12];
        Image _hpBg, _hpFill, _ammoBg, _ammoFill;
        TextMeshProUGUI _ovName, _ovSub, _ovHp, _ovGear;

        const float DemoHpRatio = 0.72f;

        // 管理元素（只保留真实存在的开关，按 NL 紧凑分类）
        static readonly string[][] Controls =
        {
            // 主要
            new[]{"box",         "Box",           "方框",     "0", "eBox"},
            new[]{"name",        "Name",          "名称",     "0", "pName"},
            new[]{"role",        "Faction",       "阵营",     "0", "pRoleTag"},
            new[]{"dist",        "Distance",      "距离",     "0", "pDist"},
            new[]{"hpbar",       "Health bar",    "血条",     "0", "pHealth"},
            new[]{"hpnum",       "HP number",     "血量数字", "0", "pHealthNum"},
            new[]{"ammo",        "Ammo",          "弹药条",   "0", "eAmmoBar"},
            new[]{"weapon",      "Weapon",        "武器",     "0", "eWeapon"},
            new[]{"bone",        "Skeleton",      "骨骼",     "0", "pSkeleton"},
            new[]{"head",        "Head circle",   "头圈",     "0", "eHead"},
            new[]{"armor",       "Armor",         "护甲",     "0", "eArmor"},
            new[]{"helmet",      "Helmet",        "头盔",     "0", "eHelmet"},

            // 模型
            new[]{"chams",       "Player chams",  "人物上色", "1", "eChams"},
            new[]{"corpseChams", "Corpse chams",  "尸体上色", "1", "eCorpseChams"},
            new[]{"onlyVis",     "Visible only",  "仅可见",   "1", "eVisibleOnly"},

            // 其它
            new[]{"loot",        "Loot",          "物资",     "2", "lEsp"},
            new[]{"corpse",      "Corpse box",    "尸体方框", "2", "eCorpse"},
            new[]{"fill",        "Fill",          "填充",     "2", "eFill"},
            new[]{"outline",     "Outer outline", "外描边",   "2", "pOutline"},
        };

        static readonly string[] GroupTitleZh = { "主要", "模型", "其它" };
        static readonly string[] GroupTitleEn = { "Main", "Model", "Extra" };
        const int GroupCount = 3;

        // 3D 骨骼连线表（20 关节，18 段，含左右肩 18/19：
        //   0 HeadTop 1 Head 2 Neck 3 Spine3 4 Spine1 5 Pelvis
        //   6 LUpperArm 7 LForearm 8 LPalm 9 RUpperArm 10 RForearm 11 RPalm
        //   12 LThigh 13 LShin 14 LFoot 15 RThigh 16 RShin 17 RFoot 18 LShoulder 19 RShoulder）
        static readonly int[] SkelSegA = { 1, 2, 3, 4, 3, 18, 6, 7, 3, 19, 9, 10, 5, 12, 13, 5, 15, 16 };
        static readonly int[] SkelSegB = { 2, 3, 4, 5, 18, 6, 7, 8, 19, 9, 10, 11, 12, 13, 14, 15, 16, 17 };
        static readonly int[] SkelDotIdx = { 1, 3, 5, 7, 10, 13, 16, 8, 11 };
        Transform[] _joints;

        // ---------- 配置快照 ----------
        class Snap
        {
            public bool pEsp, boxOn, factionCol, fill, outline, visibleOnly;
            public bool nameOn, roleOn, distOn, hpOn, hpNumOn, skelOn, headOn, weaponOn, ammoBarOn, armorOn, helmetOn;
            public bool eChams, chNoOccl, chShowVis, chShowHid;
            public bool skelVisCustom;
            public float fillOpacity, thick, skelThick, font, chBright, chFill, chOutline, chPulse;
            public int boxStyle, chStyle;
            public Color boxCol, occlCol, chVis, chHid, skelVis, skelHid;
        }

        Snap _s = new Snap();

        static bool CfgB(string key, bool def) { try { return GsVars.B(key, def); } catch { return def; } }
        static float CfgF(string key, float def) { try { return GsVars.F(key, def); } catch { return def; } }
        static int CfgI(string key, int def) { try { return GsVars.I(key, def); } catch { return def; } }
        static string CfgOpt(string key, string def) { try { return GsVars.Opt(key, def); } catch { return def; } }
        static string CfgCol(string key, string def) { try { return GsVars.Col(key, def); } catch { return def; } }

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

        static Color ScavColor => new Color(0.95f, 0.82f, 0.30f, 1f);

        static Snap ReadSnap()
        {
            var s = new Snap();
            s.pEsp = CfgB("pEsp", true);
            s.boxOn = CfgB("eBox", true);
            int boxStyle = 1;
            string boxStyleOpt = CfgOpt("eBoxStyle", "2D Box");
            if (string.Equals(boxStyleOpt, "Off", System.StringComparison.OrdinalIgnoreCase)) boxStyle = 0;
            else if (boxStyleOpt.IndexOf("3D", System.StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 2;
            else if (boxStyleOpt.IndexOf("Corner", System.StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 3;
            s.boxStyle = boxStyle;
            s.factionCol = CfgB("eFactionCol", false);
            s.fill = CfgB("eFill", false);
            s.fillOpacity = Mathf.Clamp(CfgF("eFillOpacity", 18f), 0f, 100f);
            s.thick = Mathf.Max(1f, CfgF("eThick", 1f));
            s.outline = CfgB("pOutline", false);
            s.visibleOnly = CfgB("eVisibleOnly", false);

            s.nameOn = CfgB("pName", true);
            s.roleOn = CfgB("pRoleTag", true);
            s.distOn = CfgB("pDist", true);
            s.weaponOn = CfgB("eWeapon", true);
            s.ammoBarOn = CfgB("eAmmoBar", true);
            s.hpOn = CfgB("pHealth", true);
            s.hpNumOn = CfgB("pHealthNum", true);
            s.skelOn = CfgB("pSkeleton", true);
            s.headOn = CfgB("eHead", true);
            s.skelThick = Mathf.Clamp(CfgF("skelThick", 1.6f), 1f, 5f);
            s.skelVisCustom = CfgB("skelVisCustom", true);
            s.font = Mathf.Clamp(CfgF("eFontSize", 12f), 8f, 20f);
            s.armorOn = CfgB("eArmor", true);
            s.helmetOn = CfgB("eHelmet", true);

            s.eChams = CfgB("eChams", true);
            s.chStyle = Mathf.Clamp(CfgI("chStyle", 2), 0, 3);
            s.chBright = Mathf.Clamp(CfgF("chBright", 120f), 0f, 300f);
            s.chFill = Mathf.Clamp(CfgF("chFill", 85f), 0f, 100f);
            s.chOutline = Mathf.Clamp(CfgF("chOutline", 45f), 0f, 100f);
            s.chPulse = Mathf.Clamp(CfgF("chPulse", 3f), 0.5f, 10f);
            s.chNoOccl = CfgB("chNoOccl", false);
            s.chShowVis = CfgB("chShowVis", true);
            s.chShowHid = CfgB("chShowHid", true);

            s.boxCol = ParseHex(CfgCol("pColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            s.occlCol = ParseHex(CfgCol("pOcclColor", "#A78BFA"), new Color(0.65f, 0.55f, 0.98f, 1f));
            s.chVis = ParseHex(CfgCol("chVisColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            s.chHid = ParseHex(CfgCol("chHidColor", "#B14DFF"), new Color(0.69f, 0.30f, 1f, 1f));
            s.skelVis = ParseHex(CfgCol("skelVisColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            s.skelHid = ParseHex(CfgCol("skelHidColor", "#B14DFF"), new Color(0.69f, 0.30f, 1f, 1f));
            return s;
        }

        static string BuildSig(Snap s)
        {
            var sb = new StringBuilder(160);
            sb.Append(s.pEsp ? '1' : '0').Append(s.boxOn ? '1' : '0').Append(s.boxStyle)
              .Append(s.factionCol ? '1' : '0').Append(s.fill ? '1' : '0').Append((int)s.fillOpacity)
              .Append(((int)(s.thick * 10f)).ToString(CultureInfo.InvariantCulture))
              .Append(s.outline ? '1' : '0').Append(s.visibleOnly ? '1' : '0')
              .Append(s.nameOn ? '1' : '0').Append(s.roleOn ? '1' : '0').Append(s.distOn ? '1' : '0')
              .Append(s.weaponOn ? '1' : '0').Append(s.ammoBarOn ? '1' : '0')
              .Append(s.hpOn ? '1' : '0').Append(s.hpNumOn ? '1' : '0')
              .Append(s.skelOn ? '1' : '0').Append(s.headOn ? '1' : '0').Append((int)s.font)
              .Append(s.armorOn ? '1' : '0').Append(s.helmetOn ? '1' : '0')
              .Append(s.eChams ? '1' : '0').Append(s.chStyle)
              .Append((int)s.chBright).Append((int)s.chFill).Append((int)s.chOutline)
              .Append(((int)(s.chPulse * 10f)).ToString(CultureInfo.InvariantCulture))
              .Append(s.chNoOccl ? '1' : '0')
              .Append(s.chShowVis ? '1' : '0').Append(s.chShowHid ? '1' : '0')
              .Append(ColorUtility.ToHtmlStringRGBA(s.boxCol))
              .Append(ColorUtility.ToHtmlStringRGBA(s.occlCol))
              .Append(ColorUtility.ToHtmlStringRGBA(s.chVis))
              .Append(ColorUtility.ToHtmlStringRGBA(s.chHid))
              .Append(((int)(s.skelThick * 10f)).ToString(CultureInfo.InvariantCulture))
              .Append(s.skelVisCustom ? '1' : '0')
              .Append(ColorUtility.ToHtmlStringRGBA(s.skelVis))
              .Append(ColorUtility.ToHtmlStringRGBA(s.skelHid));
            return sb.ToString();
        }

        static void SetCfgBool(string key, bool v)
        {
            var row = GsVars.Get(key);
            if (row != null) { row.On = v; row.Value = v; }
            try { GsHotkeys.SyncSwitch(key, v); } catch { }
        }

        // ---------- 对外接口 ----------
        public static GsEspPreview Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsEspPreview");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsEspPreview>();
                }
                return _inst;
            }
        }

        public static void Attach(RectTransform win)
        {
            _win = win;
            var g = Inst;
            if (!g._built) g.Build();
            g.RefreshVisible();
            Place();
        }

        public static void SetPage(string pageId)
        {
            bool on = pageId == "players";
            if (on == _onPage) return;
            _onPage = on;
            if (_inst != null)
            {
                _inst.RefreshVisible();
                if (on && _inst._built) _inst.RefreshIfChanged(true);
            }
            Place();
        }

        public static void SetAvoid(RectTransform avoid)
        {
            _avoid = avoid;
            if (_inst != null) { _inst.RefreshVisible(); _inst.DoPlace(); }
        }

        public static void SetWinVisible(bool v)
        {
            _winVisible = v;
            if (_inst != null) _inst.RefreshVisible();
            if (v) Place();
        }

        public static void Place()
        {
            if (_inst != null && _inst._built) _inst.DoPlace();
        }

        public static bool CloseTopLayer()
        {
            if (_inst == null || !_inst._built) return false;
            if (_inst._tipOpen || _inst._manageOpen)
            {
                _inst.CloseLayers();
                return true;
            }
            return false;
        }

        public static void RebuildText()
        {
            if (_inst == null || !_inst._built) return;
            _inst.RebuildPanels();
            _inst._s = ReadSnap();
            _inst.ApplyStage(_inst._s);
            _inst._sig = BuildSig(_inst._s);
        }

        string _sig = "";
        float _sigNext;

        // 大厅/藏身处使用游戏原生 PlayerModelView 加载真实角色；战局内没有可借用的模型池时，
        // 舞台会自动退到内置 3D 人体兜底，所以战局内也照常显示预览侧窗。
        bool Visible => _onPage && _winVisible;

        void RefreshVisible()
        {
            if (!_built || _box == null) return;
            bool v = Visible;
            if (_box.gameObject.activeSelf != v) _box.gameObject.SetActive(v);
            if (v)
            {
                EnsureStage();
                RefreshIfChanged(true);
            }
            else CloseLayers();
            if (_stageOk && _stage3D != null)
            {
                if (v)
                {
                    _stage3D.SetWall(true);
                    _stage3D.ShowFor("esp");
                }
                else _stage3D.HideFor("esp");
            }
        }

        void EnsureStage()
        {
            if (_stageTried) return;
            _stageTried = true;
            try
            {
                _stage3D = GsPreviewStage.Shared;
                _stageOk = _stage3D.Texture != null;
            }
            catch (System.Exception e)
            {
                _stageOk = false;
                Debug.LogWarning("[Gamesense] 3D 预览舞台创建失败：" + e.Message);
            }
            if (_stageOk && _stage3D != null)
            {
                if (_viewRaw != null)
                {
                    _viewRaw.texture = _stage3D.Texture;
                    _viewRaw.enabled = true;
                }
                ApplyStage(_s);
            }
        }

        void CloseLayers()
        {
            _tipOpen = _manageOpen = false;
            if (_tip != null) _tip.gameObject.SetActive(false);
            if (_manage != null) _manage.gameObject.SetActive(false);
        }

        void DoPlace()
        {
            if (_win == null || _root == null || _box == null) return;

            float s = GsUI.UiScale;
            if (s <= 0.0001f) return;
            var screen = GsUI.CanvasSize(_root);
            float cvW = screen.x / s, cvH = screen.y / s;

            Vector2 wpos = _win.anchoredPosition;
            float rightLocal = cvW * 0.5f + wpos.x + GsTheme.WinW * 0.5f;
            float topLocal = cvH * 0.5f - wpos.y - GsTheme.WinH * 0.5f;

            float xLocal = rightLocal + GapX / s;
            float yLocal = topLocal + OffY / s;

            if (_avoid != null && _avoid.gameObject.activeInHierarchy)
            {
                Vector2 apos = _avoid.anchoredPosition;
                var arect = _avoid.rect;
                float aLeft = cvW * 0.5f + apos.x - arect.width * 0.5f;
                float aBottom = cvH * 0.5f - apos.y + arect.height * 0.5f;
                if (xLocal + W > aLeft + 8f && yLocal < aBottom + 8f)
                    yLocal = aBottom + 12f;
            }

            if (xLocal + W > cvW - 8f) xLocal = cvW - 8f - W;
            if (xLocal < 8f) xLocal = 8f;
            if (yLocal + H > cvH - 8f) yLocal = cvH - 8f - H;
            if (yLocal < 8f) yLocal = 8f;

            _box.anchoredPosition = new Vector2(xLocal, -yLocal);
        }

        // ---------- 搭建 ----------
        void Build()
        {
            _built = true;
            var cv = GsUI.MakeCanvas("GsEspCanvas", 8900, transform);
            _root = (RectTransform)cv.transform;

            _box = GsUI.Place(_root, "esp", 40f, 40f, W, H);

            var bd = GsUI.Img(_box, "bd", GsTheme.WhiteA(0.10f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(7); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.Hex("#0A0C12"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            BuildBar();
            BuildStage();
            BuildFoot();

            _tip = GsUI.Place(_box, "tip", W - 9f - 238f, 44f, 238f, 10f);
            _tip.gameObject.SetActive(false);
            _manage = GsUI.Place(_box, "manage", 0f, H - 10f, W, 10f);
            _manage.gameObject.SetActive(false);

            RebuildPanels();
            _s = ReadSnap();
            _sig = BuildSig(_s);
            ApplyStage(_s);

            _box.gameObject.SetActive(false);
            GsI18n.Changed += OnLangChanged;
        }

        void OnDestroy()
        {
            GsI18n.Changed -= OnLangChanged;
            _stage3D = null;
            GsPreviewStage.DisposeShared();
        }

        void OnLangChanged()
        {
            if (_built) RebuildText();
        }

        void RebuildPanels()
        {
            BuildTip();
            BuildManage();
            if (_title != null) _title.text = T("交互式 ESP 预览", "Interactive ESP Preview");
            if (_wallLabel != null) _wallLabel.text = T("墙后", "BEHIND WALL");
        }

        string T(string zh, string en) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        void BuildBar()
        {
            var bar = GsUI.Place(_box, "bar", 0f, 0f, W, BarH);
            _title = GsUI.Txt(bar, "title", 13f, 0f, 180f, BarH,
                              T("交互式 ESP 预览", "Interactive ESP Preview"),
                              13f, Color.white, TextAlignmentOptions.Left);
            GsUI.Txt(bar, "live", W - 84f, 0f, 52f, BarH, "LIVE 3D", 8.5f,
                     new Color(0.35f, 0.92f, 0.55f, 0.85f), TextAlignmentOptions.Right);

            float qx = W - 26f;
            var q = GsUI.Place(bar, "q", qx, (BarH - 15f) * 0.5f, 15f, 15f);
            var qImg = q.gameObject.AddComponent<Image>();
            qImg.sprite = GsSprites.Ring(15, 1);
            qImg.color = GsTheme.WhiteA(0.55f);
            qImg.raycastTarget = true;
            var qPtr = q.gameObject.AddComponent<GsPointer>();
            qPtr.ClickE = _ => Toggle(ref _tipOpen, _tip, "tip");
            GsUI.Txt(q, "qm", 0f, 0f, 15f, 15f, "?", 9.5f, Color.white, TextAlignmentOptions.Center);
        }

        void BuildStage()
        {
            _stage = GsUI.Place(_box, "stage", 0f, BarH, W, StageH);

            var stg = GsUI.Img(_stage, "sbg", GsTheme.Hex("#0B0E14"));
            var srt = stg.rectTransform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            stg.raycastTarget = false;

            // 3D 舞台延迟到真正需要显示预览时再创建（战局内不创建，只建占位底图）
            _viewRt = GsUI.Rect(_stage, "view3d");
            _viewRt.anchorMin = Vector2.zero; _viewRt.anchorMax = Vector2.one;
            _viewRt.offsetMin = Vector2.zero; _viewRt.offsetMax = Vector2.zero;
            _viewRaw = _viewRt.gameObject.AddComponent<RawImage>();
            _viewRaw.texture = null;
            _viewRaw.color = Color.white;
            _viewRaw.raycastTarget = false;
            _viewRaw.enabled = false;

            // 右侧与上下轻微压暗，给 2D 文字留出对比度
            var shade = GsUI.Img(_stage, "shade", GsTheme.WhiteA(0f));
            shade.raycastTarget = false;
            shade.gameObject.SetActive(false);

            _wallLabel = GsUI.Txt(_stage, "wl", 10f, 8f, 90f, 12f,
                                  T("墙后", "BEHIND WALL"), 8.5f, GsTheme.WhiteA(0.40f),
                                  TextAlignmentOptions.Left);

            _ov = GsUI.Place(_stage, "ov", 0f, 0f, W, StageH);
            BuildOverlay();
        }

        Image MakeSeg(Transform p, string n)
        {
            var rt = GsUI.Place(p, n, 0f, 0f, 10f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
            return img;
        }

        Image MakeDot(Transform p, string n)
        {
            var rt = GsUI.Place(p, n, 0f, 0f, 4f, 4f);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.Circle(12);
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
            return img;
        }

        void BuildOverlay()
        {
            _fill = GsUI.Img(_ov, "fill", 0f, 0f, 10f, 10f, new Color(1f, 1f, 1f, 0f));
            for (int i = 0; i < _bo.Length; i++) _bo[i] = MakeSeg(_ov, "bo" + i);
            for (int i = 0; i < _b2.Length; i++) _b2[i] = MakeSeg(_ov, "b2_" + i);
            for (int i = 0; i < _bc.Length; i++) _bc[i] = MakeSeg(_ov, "bc" + i);
            for (int i = 0; i < _b3.Length; i++) _b3[i] = MakeSeg(_ov, "b3_" + i);

            for (int i = 0; i < _skel.Length; i++) _skel[i] = MakeSeg(_ov, "sk" + i);
            for (int i = 0; i < _skelDot.Length; i++) _skelDot[i] = MakeDot(_ov, "skd" + i);
            for (int i = 0; i < _headRing.Length; i++) _headRing[i] = MakeSeg(_ov, "hr" + i);

            _hpBg = GsUI.Img(_ov, "hpbg", 0f, 0f, 3f, 10f, new Color(0f, 0f, 0f, 0.62f));
            _hpFill = GsUI.Img(_ov, "hpfill", 0f, 0f, 3f, 10f, new Color(0.34f, 0.92f, 0.50f, 1f));
            _ammoBg = GsUI.Img(_ov, "ammobg", 0f, 0f, 10f, 2f, new Color(1f, 1f, 1f, 0.16f));
            _ammoFill = GsUI.Img(_ov, "ammofill", 0f, 0f, 10f, 2f, new Color(0.3f, 0.64f, 1f, 0.82f));

            _ovName = GsUI.Txt(_ov, "name", 0f, 0f, 10f, 15f, "", 11.5f, Color.white, TextAlignmentOptions.Center);
            _ovSub = GsUI.Txt(_ov, "sub", 0f, 0f, 10f, 14f, "", 10.5f, Color.white, TextAlignmentOptions.Center);
            _ovHp = GsUI.Txt(_ov, "hpnum", 0f, 0f, 30f, 14f, "72", 11f, Color.white, TextAlignmentOptions.Right);
            _ovGear = GsUI.Txt(_ov, "gear", 0f, 0f, 40f, 30f, "", 9.5f, Color.white, TextAlignmentOptions.Left);
            Shadow(_ovName); Shadow(_ovSub); Shadow(_ovHp); Shadow(_ovGear);

            _joints = new Transform[20];
        }

        void BuildFoot()
        {
            var foot = GsUI.Place(_box, "foot", 0f, H - FootH, W, FootH);
            var hit = GsUI.Img(foot, "fh", GsTheme.WhiteA(0f));
            var hrt = hit.rectTransform;
            hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
            hit.raycastTarget = true;
            var ptr = foot.gameObject.AddComponent<GsPointer>();
            ptr.ClickE = _ => Toggle(ref _manageOpen, _manage, "manage");

            var top = GsUI.Img(foot, "ftop", GsTheme.WhiteA(0.04f));
            var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(0f, -1f); trt.offsetMax = Vector2.zero;
            top.raycastTarget = false;

            GsUI.Txt(foot, "fi", W * 0.5f - 62f, 0f, 20f, FootH, "⚙", 12f, GsTheme.WhiteA(0.90f),
                     TextAlignmentOptions.Center);
            GsUI.Txt(foot, "ft", W * 0.5f - 40f, 0f, 110f, FootH, T("管理元素", "Manage elements"),
                     12.5f, GsTheme.WhiteA(0.84f), TextAlignmentOptions.Left);
        }

        // ---------- 帮助卡 ----------
        void BuildTip()
        {
            GsUI.DestroyChildren(_tip);
            string[] lines =
            {
                T("· 左侧 3D 砖墙后：不可见色透视显示", "· Behind the 3D wall: hidden color"),
                T("· 墙外：可见色并按正常遮挡绘制", "· In front of the wall: visible color"),
                T("· 人物保持游戏原生待机站姿", "· Native idle stance from the game"),
                T("· 骨骼与方框逐帧跟随 3D 关节投影", "· Skeleton & box follow 3D joints"),
                T("· 底部按钮直接开关真实 ESP 选项", "· Bottom pills toggle real options"),
            };
            float h = 10f + 17f + 7f + lines.Length * 20.5f + 10f;
            _tip.sizeDelta = new Vector2(238f, h);

            var bd = GsUI.Img(_tip, "bd", GsTheme.WhiteA(0.08f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;
            bd.raycastTarget = true;

            var bg = GsUI.Img(_tip, "bg", GsTheme.Hex("#0B0E15"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            GsUI.Txt(_tip, "t", 12f, 10f, 214f, 17f, T("预览帮助", "Preview help"), 12f, Color.white,
                     TextAlignmentOptions.Left);
            for (int i = 0; i < lines.Length; i++)
                GsUI.Txt(_tip, "l" + i, 12f, 34f + i * 20.5f, 216f, 18f, lines[i], 10.8f,
                         GsTheme.WhiteA(0.60f), TextAlignmentOptions.Left);
        }

        // ---------- 管理元素面板（绑定真实配置） ----------
        void BuildManage()
        {
            GsUI.DestroyChildren(_manage);

            float padH = 12f, padB = 14f, headH = 34f;
            float avail = W - padH * 2f;
            const float tagFs = 11.5f, tagPadH = 6f, tagH = 21f, gap = 5f;

            var px = new List<float>();
            var py = new List<float>();
            var porder = new List<int>();
            var titleY = new float[GroupCount];
            float y = 0f;
            for (int g = 0; g < GroupCount; g++)
            {
                y += (g == 0 ? 0f : 7f);
                titleY[g] = y;
                y += 16f + 5f;
                float x = 0f;
                for (int i = 0; i < Controls.Length; i++)
                {
                    if (Controls[i][3][0] - '0' != g) continue;
                    string label = T(Controls[i][2], Controls[i][1]);
                    float tw = Mathf.Max(30f, GsUI.TextW(label, tagFs) + tagPadH * 2f);
                    if (x > 0f && x + tw > avail) { x = 0f; y += tagH + gap; }
                    px.Add(x); py.Add(y); porder.Add(i);
                    x += tw + gap;
                }
                y += tagH;
            }
            float h = headH + y + padB;
            _manage.sizeDelta = new Vector2(W, h);
            _manage.anchoredPosition = new Vector2(0f, -(H - h));

            var bd = GsUI.Img(_manage, "bd", GsTheme.WhiteA(0.07f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(7); bd.type = Image.Type.Sliced;
            bd.raycastTarget = true;

            var bg = GsUI.Img(_manage, "bg", GsTheme.Hex("#0B0E15"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            GsUI.Txt(_manage, "head", padH, 0f, 160f, headH, T("管理元素", "Manage elements"),
                     12.5f, Color.white, TextAlignmentOptions.Left);

            var xg = GsUI.Place(_manage, "x", W - padH - 20f, (headH - 19f) * 0.5f, 20f, 19f);
            var ximg = GsUI.Img(xg, "xh", GsTheme.WhiteA(0f));
            var xirt = ximg.rectTransform;
            xirt.anchorMin = Vector2.zero; xirt.anchorMax = Vector2.one;
            xirt.offsetMin = Vector2.zero; xirt.offsetMax = Vector2.zero;
            ximg.raycastTarget = true;
            var xptr = xg.gameObject.AddComponent<GsPointer>();
            xptr.ClickE = _ => { _manageOpen = false; _manage.gameObject.SetActive(false); };
            GsUI.Txt(xg, "xm", 0f, 0f, 20f, 19f, "✕", 11f, GsTheme.WhiteA(0.55f),
                     TextAlignmentOptions.Center);

            for (int g = 0; g < GroupCount; g++)
                GsUI.Txt(_manage, "g" + g, padH, headH + titleY[g], avail, 16f,
                         T(GroupTitleZh[g], GroupTitleEn[g]), 11f, GsTheme.WhiteA(0.40f),
                         TextAlignmentOptions.Left);

            for (int k = 0; k < porder.Count; k++)
            {
                int idx = porder[k];
                var def = Controls[idx];
                string label = T(def[2], def[1]);
                float tw = Mathf.Max(30f, GsUI.TextW(label, tagFs) + tagPadH * 2f);
                string id = def[0];
                string key = def[4];
                bool on = CfgB(key, false);

                var tag = GsUI.Panel(_manage, "tag_" + id, padH + px[k], headH + py[k], tw, tagH,
                                     on ? GsTheme.AccentA(0.58f) : GsTheme.WhiteA(0.07f), 4);
                tag.raycastTarget = true;
                var tholder = tag.rectTransform.parent as RectTransform;
                var tp = tag.gameObject.AddComponent<GsPointer>();
                var timg = tag;
                TextMeshProUGUI tlabel = GsUI.TxtIn(tholder, "tl", label, tagFs,
                                                    on ? Color.white : GsTheme.WhiteA(0.36f),
                                                    TextAlignmentOptions.Center, 0f, 0f, 0f, 0f);
                string capt = key;
                tp.ClickE = _ =>
                {
                    bool nv = !CfgB(capt, false);
                    SetCfgBool(capt, nv);
                    timg.color = nv ? GsTheme.AccentA(0.58f) : GsTheme.WhiteA(0.07f);
                    if (tlabel != null) tlabel.color = nv ? Color.white : GsTheme.WhiteA(0.36f);
                    _sig = "";
                    RefreshIfChanged(true);
                };
            }

            _manage.gameObject.SetActive(_manageOpen);
        }

        // ---------- 配置刷新 / 舞台同步 ----------
        void Update()
        {
            if (!_built) return;

            if (_box == null || !_box.gameObject.activeInHierarchy) return;

            if (Time.unscaledTime >= _sigNext)
            {
                _sigNext = Time.unscaledTime + 0.05f;
                var s = ReadSnap();
                string sig = BuildSig(s);
                if (sig != _sig)
                {
                    _sig = sig;
                    _s = s;
                    ApplyStage(s);
                    if (_manageOpen) BuildManage();
                }
            }

            if (_stageOk && _stage3D != null)
            {
                _stage3D.Tick(Time.unscaledDeltaTime);
                UpdateOverlay(_s, Time.unscaledTime);
            }
        }

        void RefreshIfChanged(bool force)
        {
            if (!_built || _box == null || !_box.gameObject.activeInHierarchy) return;
            var s = ReadSnap();
            string sig = BuildSig(s);
            if (force || sig != _sig)
            {
                _sig = sig;
                _s = s;
                ApplyStage(s);
                if (_manageOpen) BuildManage();
            }
        }

        void ApplyStage(Snap s)
        {
            if (_stageOk && _stage3D != null)
            {
                _stage3D.SetWall(true);
                _stage3D.ApplyChams(s.eChams, s.chVis, s.chHid, s.chStyle, s.chBright, s.chFill, s.chOutline, s.chPulse, s.chNoOccl,
                    s.chShowVis, s.chShowHid);
            }
        }

        // ---------- 逐帧 2D 覆盖层 ----------
        static void Show(Graphic g, bool on)
        {
            if (g != null && g.gameObject.activeSelf != on) g.gameObject.SetActive(on);
        }

        static void SetRect(RectTransform rt, float x, float y, float w, float h)
        {
            if (rt == null) return;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void SetSeg(Image img, Vector2 a, Vector2 b, float thick, Color c)
        {
            if (img == null) return;
            if (thick <= 0.02f || c.a <= 0.004f) { Show(img, false); return; }
            float dx = b.x - a.x, dy = b.y - a.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.15f) { Show(img, false); return; }
            Show(img, true);
            var rt = img.rectTransform;
            rt.anchoredPosition = new Vector2(a.x, -a.y);
            rt.sizeDelta = new Vector2(len + thick * 0.4f, thick);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg);
            img.color = c;
        }

        void HideAllOverlay()
        {
            Show(_fill, false);
            for (int i = 0; i < _bo.Length; i++) Show(_bo[i], false);
            for (int i = 0; i < _b2.Length; i++) Show(_b2[i], false);
            for (int i = 0; i < _bc.Length; i++) Show(_bc[i], false);
            for (int i = 0; i < _b3.Length; i++) Show(_b3[i], false);
            for (int i = 0; i < _skel.Length; i++) Show(_skel[i], false);
            for (int i = 0; i < _skelDot.Length; i++) Show(_skelDot[i], false);
            for (int i = 0; i < _headRing.Length; i++) Show(_headRing[i], false);
            Show(_hpBg, false); Show(_hpFill, false);
            Show(_ammoBg, false); Show(_ammoFill, false);
            Show(_ovName, false); Show(_ovSub, false); Show(_ovHp, false); Show(_ovGear, false);
        }

        void UpdateOverlay(Snap s, float time)
        {
            if (!s.pEsp) { HideAllOverlay(); return; }
            if (_stage3D == null || !_stage3D.HasModel) { HideAllOverlay(); return; }

            // 收集关节投影，求包围盒
            _joints[0] = _stage3D.HeadTop; _joints[1] = _stage3D.Head; _joints[2] = _stage3D.Neck;
            _joints[3] = _stage3D.Spine3; _joints[4] = _stage3D.Spine1; _joints[5] = _stage3D.Pelvis;
            _joints[6] = _stage3D.LUpperArm; _joints[7] = _stage3D.LForearm; _joints[8] = _stage3D.LPalm;
            _joints[9] = _stage3D.RUpperArm; _joints[10] = _stage3D.RForearm; _joints[11] = _stage3D.RPalm;
            _joints[12] = _stage3D.LThigh; _joints[13] = _stage3D.LShin; _joints[14] = _stage3D.LFoot;
            _joints[15] = _stage3D.RThigh; _joints[16] = _stage3D.RShin; _joints[17] = _stage3D.RFoot;
            _joints[18] = _stage3D.LShoulder ?? _stage3D.LUpperArm ?? _stage3D.Spine3;
            _joints[19] = _stage3D.RShoulder ?? _stage3D.RUpperArm ?? _stage3D.Spine3;

            var proj = _projBuf;
            float minX = 9999f, minY = 9999f, maxX = -9999f, maxY = -9999f;
            for (int i = 0; i < 20; i++)
            {
                Vector2 p;
                if (_joints[i] != null && _stage3D.Project(_joints[i], out p))
                {
                    proj[i] = p;
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
                else proj[i] = new Vector2(-1000f, -1000f);
            }

            float padX = 9f, padTop = 8f, padBot = 7f;
            float bx = Mathf.Clamp(minX - padX, 6f, W - 10f);
            float by = Mathf.Clamp(minY - padTop, 6f, StageH - 20f);
            float br = Mathf.Clamp(maxX + padX, bx + 12f, W - 6f);
            float bb = Mathf.Clamp(maxY + padBot, by + 24f, StageH - 4f);
            float bw = br - bx, bh = bb - by;

            Color baseCol = s.factionCol ? ScavColor : s.boxCol;
            Color boxCol = baseCol;
            // 骨骼与头圈使用独立配色；关闭“可见色自定义”时可见部分回退为不可见色
            Color hidCol = s.skelHid;
            Color visCol = s.skelVisCustom ? s.skelVis : s.skelHid;
            float thick = Mathf.Max(1.1f, s.thick);

            // ---- 方框填充 ----
            if (s.boxOn && s.boxStyle != 0 && s.fill && s.fillOpacity > 0.5f)
            {
                Show(_fill, true);
                SetRect(_fill.rectTransform, bx, by, bw, bh);
                Color fc = boxCol; fc.a = Mathf.Clamp01(s.fillOpacity / 100f * 0.85f);
                _fill.color = fc;
            }
            else Show(_fill, false);

            // ---- 外描边 ----
            if (s.boxOn && s.boxStyle != 0 && s.outline)
            {
                Color oc = boxCol; oc.a = 0.40f;
                float o = 3f, t = 1.15f;
                SetSeg(_bo[0], new Vector2(bx - o, by - o), new Vector2(br + o, by - o), t, oc);
                SetSeg(_bo[1], new Vector2(br + o, by - o), new Vector2(br + o, bb + o), t, oc);
                SetSeg(_bo[2], new Vector2(br + o, bb + o), new Vector2(bx - o, bb + o), t, oc);
                SetSeg(_bo[3], new Vector2(bx - o, bb + o), new Vector2(bx - o, by - o), t, oc);
            }
            else for (int i = 0; i < 4; i++) Show(_bo[i], false);

            // ---- 方框 ----
            for (int i = 0; i < _b2.Length; i++) Show(_b2[i], false);
            for (int i = 0; i < _bc.Length; i++) Show(_bc[i], false);
            for (int i = 0; i < _b3.Length; i++) Show(_b3[i], false);
            if (s.boxOn && s.boxStyle != 0)
            {
                if (s.boxStyle == 3)
                {
                    float cx = Mathf.Min(20f, bw * 0.30f), cy = Mathf.Min(24f, bh * 0.22f);
                    SetSeg(_bc[0], new Vector2(bx, by), new Vector2(bx + cx, by), thick, boxCol);
                    SetSeg(_bc[1], new Vector2(bx, by), new Vector2(bx, by + cy), thick, boxCol);
                    SetSeg(_bc[2], new Vector2(br - cx, by), new Vector2(br, by), thick, boxCol);
                    SetSeg(_bc[3], new Vector2(br, by), new Vector2(br, by + cy), thick, boxCol);
                    SetSeg(_bc[4], new Vector2(bx, bb), new Vector2(bx + cx, bb), thick, boxCol);
                    SetSeg(_bc[5], new Vector2(bx, bb - cy), new Vector2(bx, bb), thick, boxCol);
                    SetSeg(_bc[6], new Vector2(br - cx, bb), new Vector2(br, bb), thick, boxCol);
                    SetSeg(_bc[7], new Vector2(br, bb - cy), new Vector2(br, bb), thick, boxCol);
                }
                else if (s.boxStyle == 2)
                {
                    float dx = 9f, dy = -9f;
                    Color bc = boxCol; bc.a *= 0.68f;
                    float t = Mathf.Max(1f, thick * 0.9f);
                    SetSeg(_b3[0], new Vector2(bx, by), new Vector2(br, by), t, boxCol);
                    SetSeg(_b3[1], new Vector2(br, by), new Vector2(br, bb), t, boxCol);
                    SetSeg(_b3[2], new Vector2(br, bb), new Vector2(bx, bb), t, boxCol);
                    SetSeg(_b3[3], new Vector2(bx, bb), new Vector2(bx, by), t, boxCol);
                    SetSeg(_b3[4], new Vector2(bx + dx, by + dy), new Vector2(br + dx, by + dy), t, bc);
                    SetSeg(_b3[5], new Vector2(br + dx, by + dy), new Vector2(br + dx, bb + dy), t, bc);
                    SetSeg(_b3[6], new Vector2(br + dx, bb + dy), new Vector2(bx + dx, bb + dy), t, bc);
                    SetSeg(_b3[7], new Vector2(bx + dx, bb + dy), new Vector2(bx + dx, by + dy), t, bc);
                    SetSeg(_b3[8], new Vector2(bx, by), new Vector2(bx + dx, by + dy), t, bc);
                    SetSeg(_b3[9], new Vector2(br, by), new Vector2(br + dx, by + dy), t, bc);
                    SetSeg(_b3[10], new Vector2(br, bb), new Vector2(br + dx, bb + dy), t, bc);
                    SetSeg(_b3[11], new Vector2(bx, bb), new Vector2(bx + dx, bb + dy), t, bc);
                }
                else
                {
                    SetSeg(_b2[0], new Vector2(bx, by), new Vector2(br, by), thick, boxCol);
                    SetSeg(_b2[1], new Vector2(br, by), new Vector2(br, bb), thick, boxCol);
                    SetSeg(_b2[2], new Vector2(br, bb), new Vector2(bx, bb), thick, boxCol);
                    SetSeg(_b2[3], new Vector2(bx, bb), new Vector2(bx, by), thick, boxCol);
                }
            }

            // ---- 骨骼（20 关节 / 18 段，含左右肩；粗细独立于方框） ----
            if (s.skelOn)
            {
                float st = Mathf.Max(1.15f, s.skelThick);
                for (int i = 0; i < SkelSegA.Length; i++)
                {
                    int ia = SkelSegA[i], ib = SkelSegB[i];
                    Vector2 pa = proj[ia], pb = proj[ib];
                    if (pa.x < -900f || pb.x < -900f) { Show(_skel[i], false); continue; }
                    bool hid = false;
                    if (!s.visibleOnly)
                    {
                        var ta = _joints[ia]; var tb = _joints[ib];
                        hid = ta != null && tb != null &&
                              GsPreviewStage.IsBehindWall(ta.position) && GsPreviewStage.IsBehindWall(tb.position);
                    }
                    Color sc = hid ? hidCol : visCol;
                    sc.a = 0.94f;
                    SetSeg(_skel[i], pa, pb, st, sc);
                }
                for (int i = 0; i < _skelDot.Length; i++)
                {
                    int ji = SkelDotIdx[i];
                    Vector2 p = proj[ji];
                    var tr = _joints[ji];
                    if (p.x < -900f || tr == null) { Show(_skelDot[i], false); continue; }
                    bool hid = !s.visibleOnly && GsPreviewStage.IsBehindWall(tr.position);
                    Color dc = hid ? hidCol : visCol; dc.a = 0.96f;
                    Show(_skelDot[i], true);
                    var rt = _skelDot[i].rectTransform;
                    rt.sizeDelta = new Vector2(3.6f, 3.6f);
                    rt.anchoredPosition = new Vector2(p.x - 1.8f, -(p.y - 1.8f));
                    _skelDot[i].color = dc;
                }
            }
            else
            {
                for (int i = 0; i < _skel.Length; i++) Show(_skel[i], false);
                for (int i = 0; i < _skelDot.Length; i++) Show(_skelDot[i], false);
            }

            // ---- 头圈 ----
            if (s.headOn && _stage3D.Head != null && _stage3D.HeadTop != null)
            {
                Vector3 wc = Vector3.Lerp(_stage3D.Head.position, _stage3D.HeadTop.position, 0.55f);
                Vector2 pc, pt;
                if (_stage3D.ProjectPos(wc, out pc) && _stage3D.ProjectPos(_stage3D.HeadTop.position, out pt))
                {
                    float rad = Mathf.Clamp(Vector2.Distance(pc, pt) * 1.06f, 5f, 26f);
                    bool hid = !s.visibleOnly && GsPreviewStage.IsBehindWall(wc);
                    Color hc = hid ? hidCol : visCol; hc.a = 0.95f;
                    float ht = Mathf.Max(1.1f, thick * 0.85f);
                    for (int i = 0; i < 12; i++)
                    {
                        float a0 = i * (Mathf.PI * 2f / 12f);
                        float a1 = (i + 1) * (Mathf.PI * 2f / 12f);
                        Vector2 p0 = new Vector2(pc.x + Mathf.Cos(a0) * rad, pc.y + Mathf.Sin(a0) * rad);
                        Vector2 p1 = new Vector2(pc.x + Mathf.Cos(a1) * rad, pc.y + Mathf.Sin(a1) * rad);
                        SetSeg(_headRing[i], p0, p1, ht, hc);
                    }
                }
                else for (int i = 0; i < 12; i++) Show(_headRing[i], false);
            }
            else for (int i = 0; i < 12; i++) Show(_headRing[i], false);

            // ---- 血条 ----
            if (s.hpOn)
            {
                Show(_hpBg, true); Show(_hpFill, true);
                float hx = bx - 9f;
                SetRect(_hpBg.rectTransform, hx, by, 2.8f, bh);
                float hh = bh * DemoHpRatio;
                SetRect(_hpFill.rectTransform, hx, by + bh - hh, 2.8f, hh);
                Color hc = DemoHpRatio <= 0.30f ? new Color(0.96f, 0.32f, 0.32f, 1f)
                         : DemoHpRatio <= 0.60f ? new Color(0.98f, 0.80f, 0.28f, 1f)
                         : new Color(0.34f, 0.92f, 0.50f, 1f);
                _hpFill.color = hc;
            }
            else { Show(_hpBg, false); Show(_hpFill, false); }

            // ---- 血量数字 ----
            if (s.hpNumOn)
            {
                Show(_ovHp, true);
                float hx = bx - 9f - 32f;
                SetRect(_ovHp.rectTransform, hx, by + bh * 0.5f - 8f, 30f, 16f);
                _ovHp.fontSize = Mathf.Clamp(s.font - 1f, 8f, 16f);
                _ovHp.color = boxCol;
                _ovHp.text = ((int)(DemoHpRatio * 100f)).ToString();
            }
            else Show(_ovHp, false);

            // ---- 名称 / 阵营 ----
            var topParts = new List<string>(2);
            if (s.roleOn) topParts.Add("[SCAV]");
            if (s.nameOn) topParts.Add("Ahmed");
            if (topParts.Count > 0)
            {
                Show(_ovName, true);
                SetRect(_ovName.rectTransform, bx - 46f, by - 18f, bw + 92f, 16f);
                _ovName.fontSize = Mathf.Clamp(s.font - 0.5f, 9f, 16f);
                _ovName.color = boxCol;
                _ovName.text = string.Join(" ", topParts.ToArray());
            }
            else Show(_ovName, false);

            // ---- 弹药条 ----
            if (s.ammoBarOn)
            {
                Show(_ammoBg, true); Show(_ammoFill, true);
                float ay = bb + 3f;
                SetRect(_ammoBg.rectTransform, bx, ay, bw, 2f);
                SetRect(_ammoFill.rectTransform, bx, ay, bw * 0.72f, 2f);
                _ammoBg.color = new Color(1f, 1f, 1f, 0.16f);
                Color ac = boxCol; ac.a = 0.82f;
                _ammoFill.color = ac;
            }
            else { Show(_ammoBg, false); Show(_ammoFill, false); }

            // ---- 底部：距离 / 武器 ----
            var subParts = new List<string>(2);
            if (s.distOn) subParts.Add("12m");
            if (s.weaponOn) subParts.Add("AK-74M");
            if (subParts.Count > 0)
            {
                Show(_ovSub, true);
                SetRect(_ovSub.rectTransform, bx - 50f, bb + 8f, bw + 100f, 15f);
                _ovSub.fontSize = Mathf.Clamp(s.font - 1.5f, 8.5f, 15f);
                _ovSub.color = boxCol;
                _ovSub.text = string.Join(" · ", subParts.ToArray());
            }
            else Show(_ovSub, false);

            // ---- 护甲 / 头盔（框右侧紧凑两行） ----
            if ((s.armorOn || s.helmetOn) && bx + bw + 40f <= W)
            {
                string line = "";
                if (s.armorOn) line += T("甲4 85%", "A4 85%");
                if (s.helmetOn) line += (line.Length > 0 ? "\n" : "") + T("盔3 64%", "H3 64%");
                if (line.Length > 0)
                {
                    Show(_ovGear, true);
                    float gx = br + 5f;
                    SetRect(_ovGear.rectTransform, gx, by + 2f, Mathf.Max(26f, W - gx - 3f), 28f);
                    _ovGear.fontSize = Mathf.Clamp(s.font - 2f, 8f, 12f);
                    _ovGear.color = boxCol;
                    _ovGear.text = line;
                }
                else Show(_ovGear, false);
            }
            else Show(_ovGear, false);
        }

        readonly Vector2[] _projBuf = new Vector2[20];

        static void Shadow(TextMeshProUGUI tx)
        {
            if (tx == null) return;
            var m = tx.fontMaterial;
            if (m == null) return;
            m.EnableKeyword(ShaderUtilities.Keyword_Outline);
            m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.14f);
            m.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.95f));
        }

        // ---------- 浮层开关 ----------
        void Toggle(ref bool flag, RectTransform layer, string which)
        {
            bool willOpen = !flag;
            _tipOpen = _manageOpen = false;
            if (_tip != null) _tip.gameObject.SetActive(false);
            if (_manage != null) _manage.gameObject.SetActive(false);
            if (!willOpen) return;

            flag = true;
            if (which == "manage") BuildManage();
            layer.gameObject.SetActive(true);
            layer.SetAsLastSibling();

            var cg = layer.GetComponent<CanvasGroup>();
            if (cg == null) cg = layer.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;

            var rt = layer;
            Vector2 end = rt.anchoredPosition;
            float from = which == "manage" ? 16f : -7f;
            GsTween.Run("esp_" + which, 0f, 1f, which == "manage" ? 0.19f : 0.17f, t =>
            {
                if (cg != null) cg.alpha = t;
                if (rt != null)
                    rt.anchoredPosition = new Vector2(end.x, end.y + from * (1f - t));
            });
        }
    }
}