// GsAmmoHud.cs — HUD 武器弹药：战局内角落常驻显示弹匣余弹/备弹上限、武器名、开火模式
//
// 样式对齐 LostMod「HUD-武器弹药」：无背景框、纯文字 + 黑色描边、三行全部右对齐，
// 主数字白色（低弹量 #FF4D4F），容量/武器名 50% 字号、开火模式 25% 字号，
// 文字大小按屏幕高度等比缩放（1080p 基准），不受菜单 UI 缩放影响。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsAmmoHud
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
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsAmmoHud
    {
        const int Order = 7205;
        static Canvas _cv;
        static CanvasScaler _sc;
        static GraphicRaycaster _ray;
        static RectTransform _root, _panel;
        static TMP_Text _ammoTxt, _nameTxt, _modeTxt;
        static bool _built;
        static float _nextBeat;
        static string _lastAmmo, _lastName, _lastMode;
        static bool _shown;

        // 动态尺寸（Canvas 单位）：随字体大小与行显示情况变化，供拖动钳制使用
        static float _pw = 220f, _ph = 72f;
        // 上次应用样式时的缓存键，避免每 0.1s 重复重排
        static float _lastMainUi = -1f, _lastUnit = -1f, _lastAlpha = -1f;
        static bool _lastShowName, _lastShowMode, _styleInit;
        static readonly Dictionary<string, string> _nameCache = new Dictionary<string, string>(32);

        static bool CfgOn => GsVars.B("wHudOn", false);
        static float UiScale => GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
        static float ResScale => Mathf.Max(1f, (float)Screen.height / 1080f);

        public static void Init()
        {
            if (_built) return;
            Build();
        }

        static void Build()
        {
            var go = new GameObject("GsAmmoHudCanvas");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RectTransform>();
            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = Order;
            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = UiScale;
            sc.referencePixelsPerUnit = 100f;
            _cv = cv;
            _sc = sc;
            _root = (RectTransform)go.transform;
            _ray = go.AddComponent<GraphicRaycaster>();
            _ray.enabled = false;

            // 面板只做布局容器，不再挂任何背景 Image（LostMod 同款：透明底纯文字）
            _panel = GsUI.Rect(_root, "panel");
            _panel.anchorMin = _panel.anchorMax = new Vector2(1f, 0f);
            _panel.pivot = new Vector2(1f, 0f);
            _panel.sizeDelta = new Vector2(_pw, _ph);
            _panel.anchoredPosition = new Vector2(-26f, 26f);

            _ammoTxt = MakeLine("ammo", "0/0", 40f);
            _nameTxt = MakeLine("name", "", 20f);
            _modeTxt = MakeLine("mode", "", 10f);

            _panel.gameObject.SetActive(false);
            _built = true;
        }

        static TMP_Text MakeLine(string n, string s, float size)
        {
            var t = GsUI.Txt(_panel, n, s, size, Color.white, TextAlignmentOptions.TopRight);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(_pw, size * 1.2f);
            t.fontStyle = FontStyles.Bold;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            t.extraPadding = false;
            ApplyBlackOutline(t);
            return t;
        }

        static void ApplyBlackOutline(TMP_Text t)
        {
            if (t == null) return;
            try
            {
                Material mat = t.fontMaterial;
                if (mat == null) return;
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetFloat("_OutlineWidth", 0.125f);
                mat.SetColor("_OutlineColor", Color.black);
                t.UpdateMeshPadding();
            }
            catch { }
        }

        static string MapFireMode(Weapon.EFireMode m)
        {
            int v = (int)m;
            switch (v)
            {
                case 0: return GsI18n.IsZh ? "全自动" : "AUTO";
                case 1: return GsI18n.IsZh ? "单发" : "SINGLE";
                case 2: return GsI18n.IsZh ? "双发" : "DOUBLE";
                case 3: return GsI18n.IsZh ? "点射" : "BURST";
                case 4: return GsI18n.IsZh ? "双动" : "DOUBLE ACTION";
                case 5: return GsI18n.IsZh ? "半自动" : "SEMI";
                default: return m.ToString();
            }
        }

        static bool IsLauncherMode(object fc)
        {
            try
            {
                var m = fc.GetType().GetMethod("IsInLauncherMode");
                if (m == null) return false;
                return (bool)m.Invoke(fc, null);
            }
            catch { return false; }
        }

        static string ResolveWeaponName(Weapon weapon)
        {
            string tid = null;
            try { tid = weapon.TemplateId; } catch { }
            if (!string.IsNullOrEmpty(tid))
            {
                string cached;
                if (_nameCache.TryGetValue(tid, out cached)) return cached;
            }
            string name = "—";
            try
            {
                if (!string.IsNullOrEmpty(tid))
                {
                    try
                    {
                        string loc = LocalizationExtensions.Localized(tid + " ShortName", (EStringCase)0);
                        if (!string.IsNullOrWhiteSpace(loc) && !loc.Contains("ShortName") && loc.Length < 40)
                            name = loc.Trim();
                    }
                    catch { }
                }
                if (name == "—")
                {
                    try { if (!string.IsNullOrWhiteSpace(weapon.ShortName)) name = weapon.ShortName.Trim(); } catch { }
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(tid))
            {
                if (_nameCache.Count > 256) _nameCache.Clear();
                _nameCache[tid] = name;
            }
            return name;
        }

        static bool IsCustomPos()
        {
            return string.Equals(GsVars.Opt("wHudPos", "Bottom Right"), "Custom", StringComparison.OrdinalIgnoreCase);
        }

        static void SetPos()
        {
            float ui = UiScale;
            if (_sc != null && Mathf.Abs(_sc.scaleFactor - ui) > 0.0001f) _sc.scaleFactor = ui;

            if (IsCustomPos())
            {
                // 自定义位置：左下锚点 + 归一化坐标，菜单打开时可直接拖动预览摆放
                _panel.anchorMin = _panel.anchorMax = new Vector2(0f, 0f);
                _panel.pivot = new Vector2(0f, 0f);
                float rw = _root != null ? _root.rect.width : Screen.width / ui;
                float rh = _root != null ? _root.rect.height : Screen.height / ui;
                if (rw <= 0f) rw = Screen.width / ui;
                if (rh <= 0f) rh = Screen.height / ui;
                float maxX = Mathf.Max(0f, rw - _pw);
                float maxY = Mathf.Max(0f, rh - _ph);
                Vector2 n = GsHudPos.Get("ammoHud", new Vector2(1f, 0f));
                _panel.anchoredPosition = new Vector2(n.x * maxX, n.y * maxY);
                return;
            }

            string pos = GsVars.Opt("wHudPos", "Bottom Right");
            bool left = pos.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0;
            bool top = pos.IndexOf("Top", StringComparison.OrdinalIgnoreCase) >= 0;
            _panel.anchorMin = _panel.anchorMax = new Vector2(left ? 0f : 1f, top ? 1f : 0f);
            _panel.pivot = new Vector2(left ? 0f : 1f, top ? 1f : 0f);
            float ox = left ? 26f : -26f;
            float oy = top ? -86f : 26f;
            _panel.anchoredPosition = new Vector2(ox, oy);
        }

        static void SetInteractive(bool on)
        {
            if (_ray != null && _ray.enabled != on) _ray.enabled = on;
        }

        // 应用 LostMod 同款字号/颜色/透明度与三行紧凑右对齐布局。
        // 返回主行字号（Canvas 单位制），供拼富文本 <size> 用。
        static float ApplyStyleAndLayout()
        {
            float ui = UiScale;
            float res = ResScale;
            float unit = res / ui; // 1 物理像素（1080p 基准）折算到 Canvas 单位

            float size = Mathf.Clamp(GsVars.F("wHudSize", 24f), 12f, 44f);
            // wHudSize 24 → 72px@1080p（LostMod 默认值）；范围 12~44 → 36~110px@1080p
            float mainUi = Mathf.Clamp(72f * (size / 24f), 36f, 110f) * unit;
            float nameUi = mainUi * 0.5f;
            float modeUi = mainUi * 0.25f;
            float alpha = Mathf.Clamp(GsVars.F("wHudAlpha", 85f), 20f, 100f) / 100f;
            bool showName = GsVars.B("wHudName", true);
            bool showMode = GsVars.B("wHudMode", true);

            if (_styleInit
                && Mathf.Abs(mainUi - _lastMainUi) < 0.01f
                && Mathf.Abs(unit - _lastUnit) < 0.0001f
                && Mathf.Abs(alpha - _lastAlpha) < 0.001f
                && showName == _lastShowName
                && showMode == _lastShowMode)
                return mainUi;

            _lastMainUi = mainUi; _lastUnit = unit; _lastAlpha = alpha;
            _lastShowName = showName; _lastShowMode = showMode; _styleInit = true;

            _ammoTxt.fontSize = Mathf.Max(1f, mainUi);
            _nameTxt.fontSize = Mathf.Max(1f, nameUi);
            _modeTxt.fontSize = Mathf.Max(1f, modeUi);

            var gray = new Color(0.706f, 0.706f, 0.706f, 1f);
            _ammoTxt.color = Color.white;
            _nameTxt.color = gray;
            _modeTxt.color = gray;
            _ammoTxt.alpha = alpha;
            _nameTxt.alpha = alpha;
            _modeTxt.alpha = alpha;

            float width = Mathf.Max(220f * unit, 180f * unit);
            _pw = width;

            float y = 0f;
            float h1 = mainUi * 1.18f;
            PlaceLine(_ammoTxt, width, h1, y);
            float bottom = h1;
            y = mainUi * 0.84f; // 下一行贴住主数字墨迹底部，LostMod 行距 0 的紧凑叠法

            if (showName)
            {
                float h2 = nameUi * 1.18f;
                PlaceLine(_nameTxt, width, h2, y);
                y += nameUi * 0.84f;
                bottom = y + h2;
            }
            else
            {
                PlaceLine(_nameTxt, width, nameUi * 1.18f, y);
                y += nameUi * 0.84f;
            }

            if (showMode)
            {
                float h3 = modeUi * 1.18f;
                PlaceLine(_modeTxt, width, h3, y);
                bottom = y + h3;
            }
            else
            {
                PlaceLine(_modeTxt, width, modeUi * 1.18f, y);
            }

            _ph = Mathf.Max(bottom, h1);
            _panel.sizeDelta = new Vector2(_pw, _ph);
            return mainUi;
        }

        static void PlaceLine(TMP_Text t, float w, float h, float y)
        {
            if (t == null) return;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(0f, -y);
            rt.sizeDelta = new Vector2(w, Mathf.Max(1f, h));
        }

        static string BuildAmmoText(int cur, int max, bool low, float mainUi)
        {
            int mainPx = Mathf.Max(1, Mathf.RoundToInt(mainUi));
            int subPx = Mathf.Max(1, Mathf.RoundToInt(mainUi * 0.5f));
            string cc = low ? "#FF4D4F" : "#FFFFFF";
            string sc = low ? "#FF4D4F" : "#B4B4B4";
            return "<size=" + mainPx + "><color=" + cc + ">" + cur + "</color></size>"
                 + "<size=" + subPx + "><color=" + sc + ">/" + (max > 0 ? max.ToString() : "--") + "</color></size>";
        }

        static void ShowPreview()
        {
            if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);
            if (_cv != null && _cv.sortingOrder != 8200) _cv.sortingOrder = 8200;
            SetInteractive(true);
            _shown = true;

            float mainUi = ApplyStyleAndLayout();
            string a = BuildAmmoText(30, 60, false, mainUi);
            string nm = GsVars.B("wHudName", true) ? "AK-74M" : "";
            string md = GsVars.B("wHudMode", true) ? (GsI18n.IsZh ? "全自动" : "AUTO") : "";
            if (_ammoTxt.text != a) _ammoTxt.text = a;
            if (_nameTxt.text != nm) _nameTxt.text = nm;
            if (_modeTxt.text != md) _modeTxt.text = md;
            _lastAmmo = a; _lastName = nm; _lastMode = md;

            SetPos();
            GsHudPos.HandleDrag("ammoHud", _panel, _root, _pw, _ph);
        }

        public static void Tick(float dt)
        {
            if (!_built) return;
            bool hideModal = GsSplash.IsPlaying || !CfgOn || GsCtxMenu.IsOpen || GsKeybinds.IsOpen || GsGearPop.IsOpen;
            if (hideModal)
            {
                if (_cv != null && _cv.sortingOrder != Order) _cv.sortingOrder = Order;
                SetInteractive(false);
                Hide();
                return;
            }

            bool custom = IsCustomPos();
            bool menuVis = GsWindow.Instance != null && GsWindow.Instance.Visible;

            if (!GsWorld.InRaid)
            {
                // 不在战局时：菜单打开且选了自定义位置，就显示预览让玩家提前摆位置
                if (custom && menuVis) { ShowPreview(); return; }
                if (_cv != null && _cv.sortingOrder != Order) _cv.sortingOrder = Order;
                Hide();
                return;
            }

            if (menuVis)
            {
                if (custom) { ShowPreview(); return; }
                if (_cv != null && _cv.sortingOrder != Order) _cv.sortingOrder = Order;
                SetInteractive(false);
                Hide();
                return;
            }

            if (_cv != null && _cv.sortingOrder != Order) _cv.sortingOrder = Order;
            SetInteractive(false);

            if (Time.unscaledTime < _nextBeat)
            {
                // 节拍间隔内只跟随定位/拖动，绝不再把已隐藏的面板强行 SetActive(true)，
                // 否则 Refresh 的 Hide() 与这里的激活会每 0.1 秒交替，造成 HUD 闪烁。
                if (!_panel.gameObject.activeSelf) return;
                SetPos();
                if (custom) GsHudPos.HandleDrag("ammoHud", _panel, _root, _pw, _ph);
                return;
            }
            _nextBeat = Time.unscaledTime + 0.10f;
            Refresh();
        }

        static void Refresh()
        {
            try
            {
                Player mp = null;
                try { var gw = Singleton<GameWorld>.Instance; mp = gw != null ? gw.MainPlayer : null; } catch { }
                if (mp == null) { Hide(); return; }
                bool invOpen = false; try { invOpen = mp.IsInventoryOpened; } catch { }
                if (invOpen) { Hide(); return; }

                Player.FirearmController fc = null;
                try { fc = mp.HandsController as Player.FirearmController; } catch { }
                if (fc == null || IsLauncherMode(fc)) { Hide(); return; }
                Weapon weapon = null;
                try { weapon = fc.Weapon; } catch { }
                if (weapon == null) { Hide(); return; }

                int cur = 0, max = 0;
                try
                {
                    int reloadMode = (int)weapon.ReloadMode;
                    if (reloadMode == 2)
                    {
                        cur = Math.Max(0, weapon.ChamberAmmoCount);
                        max = weapon.Chambers != null ? Math.Max(0, weapon.Chambers.Length) : 0;
                    }
                    else
                    {
                        Magazine mag = weapon.GetCurrentMagazine();
                        int chamber = Math.Max(0, weapon.ChamberAmmoCount);
                        if (mag != null)
                        {
                            cur = Math.Max(0, mag.Count) + chamber;
                            max = mag.MaxCount > 0 ? mag.MaxCount : Math.Max(0, weapon.GetMaxMagazineCount());
                        }
                        else
                        {
                            cur = Math.Max(0, weapon.GetCurrentMagazineCount());
                            max = Math.Max(0, weapon.GetMaxMagazineCount());
                        }
                    }
                }
                catch { Hide(); return; }

                float mainUi = ApplyStyleAndLayout();

                float th = Mathf.Clamp(GsVars.F("wHudLow", 25f), 1f, 90f);
                bool low = GsVars.B("wHudLowOn", true) && max > 0 && cur * 100f / max < th;
                string a = BuildAmmoText(cur, max, low, mainUi);
                string nm = GsVars.B("wHudName", true) ? ResolveWeaponName(weapon) : "";
                string md = GsVars.B("wHudMode", true) ? MapFireMode(weapon.SelectedFireMode) : "";

                if (_lastAmmo != a) { _ammoTxt.text = a; _lastAmmo = a; }
                if (_lastName != nm) { _nameTxt.text = nm; _lastName = nm; }
                if (_lastMode != md) { _modeTxt.text = md; _lastMode = md; }

                SetPos();
                if (IsCustomPos()) GsHudPos.HandleDrag("ammoHud", _panel, _root, _pw, _ph);
                if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);
                _shown = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] HUD弹药刷新异常 " + e.Message);
                Hide();
            }
        }

        static void Hide()
        {
            if (_shown || (_panel != null && _panel.gameObject.activeSelf))
            {
                if (_panel != null && _panel.gameObject.activeSelf) _panel.gameObject.SetActive(false);
                _shown = false;
            }
        }
    }
}
#endif