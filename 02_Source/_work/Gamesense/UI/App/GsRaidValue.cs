// GsRaidValue.cs — 战局收益：战局中常驻 HUD + 结算界面显示本局最终收益
//
// 修复要点：
//   1. 旧版把显示条件绑在 ContainersPanel.Show 上（_containerOpen），结果只有打开容器面板时才显示，
//      加载阶段面板初始化时反而会亮一下；现在改为真正进入战局（InGameStatus.InRaid && GsWorld.InRaid）
//      就常驻显示，加载界面/藏身处不显示。
//   2. 战局结束时冻结最终收益，并挂载 EFT 战后结算界面（SessionResultStatistics / ExperienceCount /
//      KillList / ExitStatus）的 Show/Close，在结算界面顶部显示“本局最终收益”。
//   3. 价值改用 GsItemTint 的跳蚤行情表单价（逐件累加，不递归子物品避免重复计算），并用
//      GetPlayerItemsNonAlloc + 复用字典计算，减少 GC 与主线程卡顿。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsRaidValue
    {
        public static void Init() { }
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.SessionEnd;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsRaidValue
    {
        const int Order = 7206;
        const float PanelW = 360f;
        const float PanelH = 34f;
        static Canvas _cv;
        static CanvasScaler _sc;
        static GraphicRaycaster _ray;
        static RectTransform _root, _panel;
        static Image _bg;
        static TMP_Text _txt;
        static CanvasGroup _cg;
        static bool _built;

        static bool _wasInRaid;
        static bool _hasBase;
        static bool _hasResult;
        static float _nextBaseTry;
        static float _nextCalc;
        static long _gain;
        static int _newItems;
        static long _finalGain;
        static int _finalItems;
        static readonly Dictionary<string, int> _baseStack = new Dictionary<string, int>(128);
        static readonly HashSet<long> _baseUnique = new HashSet<long>(256);
        static readonly Dictionary<string, int> _curStack = new Dictionary<string, int>(128);
        static readonly Dictionary<string, Item> _curSample = new Dictionary<string, Item>(128);
        static readonly Il2CppSystem.Collections.Generic.List<Item> _itemsBuf =
            new Il2CppSystem.Collections.Generic.List<Item>();

        // 战后结算界面生命周期：Show 时登记界面实例；Close 后延迟 0.6 秒隐藏，避免界面切换瞬间闪烁
        // 另外逐帧检查登记的结算界面是否还 active：有些结算界面不调用 Close 而是直接销毁/隐藏，
        // 只靠 Close 补丁会让“本局最终收益”一直卡在主菜单上。
        static bool _endActive;
        static float _endHideAt;
        static float _endSeenAt;
        static float _nextEndScan;
        static bool _endHadView;
        static readonly List<Component> _endViews = new List<Component>();
        static string _lastText;

        static bool CfgOn => GsVars.B("rvOn", true);

        public static void Init()
        {
            if (_built) return;
            Build();
        }

        public static void Install(object harmonyObj)
        {
            var h = harmonyObj as Harmony;
            if (h == null) return;
            try
            {
                int patched = 0;
                Type[] endScreens =
                {
                    typeof(SessionResultStatistics),
                    typeof(SessionResultExperienceCount),
                    typeof(SessionResultKillList),
                    typeof(SessionResultExitStatus),
                    typeof(HealthTreatmentScreen),
                };
                var showPost = new HarmonyMethod(typeof(GsRaidValue).GetMethod(nameof(EndScreenShowPostfix),
                    BindingFlags.Static | BindingFlags.NonPublic));
                var closePost = new HarmonyMethod(typeof(GsRaidValue).GetMethod(nameof(EndScreenClosePostfix),
                    BindingFlags.Static | BindingFlags.NonPublic));
                for (int i = 0; i < endScreens.Length; i++)
                {
                    var t = endScreens[i];
                    var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    for (int m = 0; m < methods.Length; m++)
                    {
                        var mi = methods[m];
                        if (mi.IsGenericMethod) continue;
                        try
                        {
                            if (mi.Name == "Show" && mi.GetParameters().Length >= 1)
                            {
                                h.Patch(mi, postfix: showPost);
                                patched++;
                            }
                            else if (mi.Name == "Close" && mi.GetParameters().Length == 0)
                            {
                                h.Patch(mi, postfix: closePost);
                                patched++;
                            }
                        }
                        catch { }
                    }
                }
                Debug.Log("[Gamesense] 战局收益：补丁已挂载（结算界面 " + patched + " 个）");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 战局收益挂载失败：" + e.Message); }
        }

        static Component AsComponent(object inst)
        {
            if (inst == null) return null;
            try
            {
                var c = inst as Component;
                if (c != null) return c;
                var il = inst as Il2CppObjectBase;
                if (il != null) return il.TryCast<Component>();
            }
            catch { }
            return null;
        }

        static void EndScreenShowPostfix(object __instance)
        {
            _endActive = true;
            _endHideAt = 0f;
            _endSeenAt = Time.unscaledTime;
            _nextEndScan = 0f;
            var comp = AsComponent(__instance);
            if (comp != null)
            {
                _endHadView = true;
                if (!_endViews.Contains(comp)) _endViews.Add(comp);
            }
        }

        static void EndScreenClosePostfix(object __instance)
        {
            var comp = AsComponent(__instance);
            if (comp != null) _endViews.Remove(comp);
            if (_endActive && (!_endHadView || _endViews.Count == 0))
                _endHideAt = Time.unscaledTime + 0.6f;
        }

        static void Build()
        {
            var go = new GameObject("GsRaidValueCanvas");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RectTransform>();
            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = Order;
            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            sc.referencePixelsPerUnit = 100f;
            _cv = cv;
            _sc = sc;
            _root = (RectTransform)go.transform;
            _ray = go.AddComponent<GraphicRaycaster>();
            _ray.enabled = false;

            _panel = GsUI.Rect(_root, "panel");
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.anchoredPosition = new Vector2(0f, -18f);
            _panel.sizeDelta = new Vector2(PanelW, PanelH);
            _bg = _panel.gameObject.AddComponent<Image>();
            _bg.sprite = GsSprites.RoundRect(8);
            _bg.type = Image.Type.Sliced;
            _bg.color = new Color(0.05f, 0.07f, 0.11f, 0.88f);
            _bg.raycastTarget = false;
            _cg = _panel.gameObject.AddComponent<CanvasGroup>();
            _cg.alpha = 0f;
            _cg.blocksRaycasts = false;
            _cg.interactable = false;

            _txt = GsUI.Txt(_panel, "t", "", 14f, new Color(0.95f, 0.92f, 0.78f, 1f), TextAlignmentOptions.Center);
            var trt = _txt.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = new Vector2(-8f, 0f);
            _panel.gameObject.SetActive(false);
            _built = true;
        }

        static bool IsCustomPos()
        {
            return string.Equals(GsVars.Opt("rvPos", "Top Center"), "Custom", StringComparison.OrdinalIgnoreCase);
        }

        static void ApplyPos()
        {
            float ui = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            if (_sc != null && Mathf.Abs(_sc.scaleFactor - ui) > 0.0001f) _sc.scaleFactor = ui;

            if (IsCustomPos())
            {
                _panel.anchorMin = _panel.anchorMax = new Vector2(0f, 0f);
                _panel.pivot = new Vector2(0f, 0f);
                float rw = _root != null ? _root.rect.width : Screen.width / ui;
                float rh = _root != null ? _root.rect.height : Screen.height / ui;
                if (rw <= 0f) rw = Screen.width / ui;
                if (rh <= 0f) rh = Screen.height / ui;
                float maxX = Mathf.Max(0f, rw - PanelW);
                float maxY = Mathf.Max(0f, rh - PanelH);
                Vector2 n = GsHudPos.Get("raidValue", new Vector2(0.5f, 1f));
                _panel.anchoredPosition = new Vector2(n.x * maxX, n.y * maxY);
                return;
            }

            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.anchoredPosition = new Vector2(0f, -18f);
        }

        static void SetCanvasMode(bool preview)
        {
            int order = preview ? 8200 : Order;
            if (_cv != null && _cv.sortingOrder != order) _cv.sortingOrder = order;
            if (_ray != null && _ray.enabled != preview) _ray.enabled = preview;
            if (_bg != null && _bg.raycastTarget != preview) _bg.raycastTarget = preview;
            if (_cg != null && _cg.blocksRaycasts != preview) _cg.blocksRaycasts = preview;
        }

        /// <summary>真正的战局内才显示：排除加载界面（此时 GameWorld 可能已出现但 InGameStatus 还没到位）和藏身处。</summary>
        static bool IsRaidActive()
        {
            if (!GsWorld.InRaid) return false;
            try { return InGameStatus.InRaid; } catch { return true; }
        }

        static string BuildText(bool final, long value, int items)
        {
            if (GsI18n.IsZh)
            {
                string label = final ? "本局最终收益" : "本局收益";
                return label + "  <b>₽" + value.ToString("N0") + "</b>   新增 " + items + " 件";
            }
            string enLabel = final ? "Final raid profit" : "Raid profit";
            return enLabel + "  <b>₽" + value.ToString("N0") + "</b>   +" + items + " items";
        }

        public static void Tick(float dt)
        {
            if (!_built) return;
            float now = Time.unscaledTime;
            bool inRaid = IsRaidActive();

            if (inRaid && !_wasInRaid) BeginRaid();
            else if (inRaid && !_hasBase && now >= _nextBaseTry)
            {
                _nextBaseTry = now + 0.5f;
                TryCaptureBaseline();
            }

            if (!inRaid && _wasInRaid)
            {
                if (_hasBase)
                {
                    Recalc(); // 趁 GameWorld 还在，尽量拿最后一次完整背包数据
                    _finalGain = _gain;
                    _finalItems = _newItems;
                    _hasResult = true;
                    Debug.Log("[Gamesense] 战局收益：结算 最终收益 ₽" + _finalGain + " 新增 " + _finalItems + " 件");
                }
                _wasInRaid = false;
                _hasBase = false;
                _baseStack.Clear();
                _baseUnique.Clear();
            }

            if (_endActive)
            {
                if (_endHideAt > 0f)
                {
                    if (now >= _endHideAt)
                    {
                        _endActive = false;
                        _endHideAt = 0f;
                        _endHadView = false;
                        _endViews.Clear();
                    }
                }
                else if (now - _endSeenAt > 0.4f && now >= _nextEndScan)
                {
                    _nextEndScan = now + 0.2f;
                    bool anyAlive = false;
                    for (int i = _endViews.Count - 1; i >= 0; i--)
                    {
                        var c = _endViews[i];
                        bool alive = false;
                        try { alive = c != null && c.gameObject != null && c.gameObject.activeInHierarchy; }
                        catch { }
                        if (!alive) _endViews.RemoveAt(i);
                        else anyAlive = true;
                    }
                    if (_endHadView)
                    {
                        // 登记过的结算界面全部不在了（被销毁/隐藏且没走 Close）→ “本局最终收益”随界面一起收起
                        if (!anyAlive && _endViews.Count == 0)
                        {
                            _endActive = false;
                            _endHideAt = 0f;
                            _endHadView = false;
                        }
                    }
                    else if (now - _endSeenAt > 20f)
                    {
                        // 极端兜底：没拿到界面实例时最多保留 20 秒，避免又卡在主菜单
                        _endActive = false;
                        _endHideAt = 0f;
                    }
                }
            }

            bool custom = IsCustomPos();
            bool menuVis = GsWindow.Instance != null && GsWindow.Instance.Visible;
            bool modal = GsHudPos.ModalOpen() || GsSplash.IsPlaying;
            bool previewVis = CfgOn && custom && menuVis && !modal;
            bool block = GsSplash.IsPlaying || GsCtxMenu.IsOpen || GsKeybinds.IsOpen;

            bool showRaid = CfgOn && inRaid && !block;
            bool showEnd = CfgOn && !inRaid && !GsWorld.InHideout && _hasResult && _endActive && !block;
            bool vis = showRaid || showEnd;

            if (previewVis)
            {
                // 自定义位置：菜单里显示预览条，可直接拖动到想要的位置
                SetCanvasMode(true);
                if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);
                _cg.alpha = 1f;
                bool finalPreview = !inRaid && _hasResult;
                string pt = BuildText(finalPreview,
                    finalPreview ? _finalGain : _gain,
                    finalPreview ? _finalItems : _newItems);
                if (_lastText != pt) { _txt.text = pt; _lastText = pt; }
                ApplyPos();
                GsHudPos.HandleDrag("raidValue", _panel, _root, PanelW, PanelH);
                return;
            }

            SetCanvasMode(false);

            if (!vis)
            {
                if (_panel.gameObject.activeSelf)
                {
                    _cg.alpha = Mathf.MoveTowards(_cg.alpha, 0f, Time.unscaledDeltaTime * 6f);
                    if (_cg.alpha <= 0.02f) _panel.gameObject.SetActive(false);
                }
                return;
            }
            if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);
            _cg.alpha = Mathf.MoveTowards(_cg.alpha, 1f, Time.unscaledDeltaTime * 6f);

            if (inRaid)
            {
                if (now >= _nextCalc)
                {
                    _nextCalc = now + 0.5f;
                    Recalc();
                }
                string text = BuildText(false, _gain, _newItems);
                if (_lastText != text) { _txt.text = text; _lastText = text; }
            }
            else
            {
                string text = BuildText(true, _finalGain, _finalItems);
                if (_lastText != text) { _txt.text = text; _lastText = text; }
            }

            ApplyPos();
            if (custom) GsHudPos.HandleDrag("raidValue", _panel, _root, PanelW, PanelH);
        }

        static void BeginRaid()
        {
            _wasInRaid = true;
            _gain = 0;
            _newItems = 0;
            _finalGain = 0;
            _finalItems = 0;
            _hasBase = false;
            _hasResult = false;
            _endActive = false;
            _endHideAt = 0f;
            _endSeenAt = 0f;
            _nextEndScan = 0f;
            _endHadView = false;
            _endViews.Clear();
            _nextCalc = 0f;
            _nextBaseTry = Time.unscaledTime + 0.5f;
            _baseStack.Clear();
            _baseUnique.Clear();
            TryCaptureBaseline();
        }

        static bool TryCaptureBaseline()
        {
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                var mp = gw != null ? gw.MainPlayer : null;
                var inv = mp != null ? mp.Inventory : null;
                if (inv == null) return false;

                _itemsBuf.Clear();
                inv.GetPlayerItemsNonAlloc(_itemsBuf, (EPlayerItems)6);
                int n = _itemsBuf.Count;
                if (n <= 0) return false; // 背包还没初始化好，过 0.5 秒再试，避免把出生自带装备算成新拾取

                _baseStack.Clear();
                _baseUnique.Clear();
                for (int i = 0; i < n; i++)
                {
                    Item it = null;
                    try { it = _itemsBuf[i]; } catch { continue; }
                    if (it == null) continue;
                    if (IsStackable(it))
                    {
                        string tid = it.StringTemplateId ?? "";
                        int cnt = 0;
                        _baseStack.TryGetValue(tid, out cnt);
                        _baseStack[tid] = cnt + Math.Max(1, StackCount(it));
                    }
                    else _baseUnique.Add(Ptr(it));
                }
                _hasBase = true;
                _nextCalc = 0f;
                Debug.Log("[Gamesense] 战局收益：基线已记录 " + n + " 件");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 战局收益：记录基线异常 " + e.Message);
                return false;
            }
        }

        static bool IsStackable(Item it)
        {
            try
            {
                var tpl = it != null ? it.Template : null;
                if (tpl != null && tpl.StackMaxSize > 1) return true;
            }
            catch { }
            return StackCount(it) > 1;
        }

        static long Ptr(Item it)
        {
            try { return (long)((Il2CppObjectBase)it).Pointer; } catch { return 0L; }
        }

        static int StackCount(Item it)
        {
            try { return Math.Max(1, it.StackObjectsCount); } catch { return 1; }
        }

        static double PriceOf(Item it)
        {
            try { return GsItemTint.ItemUnitPrice(it); }
            catch { return 0.0; }
        }

        static void Recalc()
        {
            if (!_hasBase) return;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                var mp = gw != null ? gw.MainPlayer : null;
                var inv = mp != null ? mp.Inventory : null;
                if (inv == null) return;

                _itemsBuf.Clear();
                inv.GetPlayerItemsNonAlloc(_itemsBuf, (EPlayerItems)6);
                int n = _itemsBuf.Count;
                _curStack.Clear();
                _curSample.Clear();

                double gainD = 0.0;
                int newCount = 0;
                for (int i = 0; i < n; i++)
                {
                    Item it = null;
                    try { it = _itemsBuf[i]; } catch { continue; }
                    if (it == null) continue;
                    if (IsStackable(it))
                    {
                        string tid = it.StringTemplateId ?? "";
                        int cnt = 0;
                        _curStack.TryGetValue(tid, out cnt);
                        _curStack[tid] = cnt + Math.Max(1, StackCount(it));
                        _curSample[tid] = it;
                    }
                    else
                    {
                        if (_baseUnique.Contains(Ptr(it))) continue;
                        gainD += PriceOf(it);
                        newCount++;
                    }
                }
                foreach (var kv in _curStack)
                {
                    int baseCnt = 0;
                    _baseStack.TryGetValue(kv.Key, out baseCnt);
                    int delta = kv.Value - baseCnt;
                    if (delta <= 0) continue;
                    Item sample;
                    if (_curSample.TryGetValue(kv.Key, out sample) && sample != null)
                    {
                        double unit = PriceOf(sample);
                        gainD += unit * delta;
                        newCount += delta;
                    }
                }
                _gain = gainD > 0.0 ? (long)Math.Round(gainD) : 0L;
                _newItems = Math.Max(0, newCount);
            }
            catch { }
        }
    }
}
#endif
