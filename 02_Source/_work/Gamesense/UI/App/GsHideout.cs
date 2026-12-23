// GsHideout.cs — 藏身处核心功能（2026-12-21 修正）
//
// 1) 瞬间完成建造 / 升级（hiInstantBuild，椭圆按钮点击单次触发）：
//    游戏中建造/升级的本地等待逻辑（AreaData.InitConstructing）被 IL2CPP 内联进 InitProfileData，
//    直接 Harmony Patch InitConstructing 不会生效。改为独立按钮：
//    玩家先在设施上正常点「安装」开始建造（材料/前置按原版扣），再点此按钮调用
//    HideoutRepresentation.CompleteUpgradeZone(areaType) 走游戏原生完成流程（服务端不校验时间），
//    客户端与服务端/存档同步刷新。
//
// 2) 瞬间完成生产（hiInstantCraft，椭圆按钮点击单次触发）：
//    从 HideoutRepresentation.ProductionController 枚举 producer（并保留 Update Prefix 缓存兜底），
//    把 ProducingItems 里除比特币矿场 / 燃料外的项推进到完成并移入待领取，
//    随后触发 ProductionController.ProduceStatusChanged / RaiseProductionCompleteNotifications 刷新界面。
//    排除配方：水过滤/燃料 5d5589c1f934db045e6c5492、比特币 5d5c205bd582a50d042a3c0e。
//
// 3) 一键补齐藏身处升级材料（按钮 -> 服务端 /gamesense/hideout/materials）：
//    服务端只对「前置满足、只差材料」的设施计算缺料并通过 Gamesense 邮件发送，不跳过前置强升。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsHideout
    {
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
        public static void RequestMaterials() { }
        public static void CompleteBuildNow() { }
        public static void CompleteCraftNow() { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsHideout
    {
        const string FuelRecipeId = "5d5589c1f934db045e6c5492";
        const string BitcoinRecipeId = "5d5c205bd582a50d042a3c0e";

        static readonly List<ItemsProducerBase> _producers = new List<ItemsProducerBase>();
        static readonly HashSet<string> _loggedCrafts = new HashSet<string>();
        static HideoutRepresentation _rep;
        static bool _warnedBuild;
        static bool _warnedCraft;
        static bool _warnedRep;
        static bool _busy;
        static bool _wasInHideout;
        static int _buildLogsLeft = 12;

        // 正在等待 CompleteUpgradeZone 异步任务返回的设施（防止按住/连点重复发 HideoutUpgradeComplete）
        sealed class PendingBuild
        {
            public EAreaType Type;
            public AreaData Area;
            public int LevelBefore;
            public float StartedAt;
            public float TaskDoneAt;
            public bool TaskSawCompleted;
            public Il2CppSystem.Threading.Tasks.Task Task;
        }
        static readonly List<PendingBuild> _pendingBuilds = new List<PendingBuild>();

        static string L(string en, string zh) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);
        static string Lang => GsI18n.IsZh ? "zh" : "en";
        static void Toast(string s, float sec = 2.6f) => GsNotify.Toast((s ?? "").Replace("\r", " ").Replace("\n", " "), sec);

        public static void Install(Harmony h)
        {
            if (h == null) return;
            InstallProducerTracker(h);
            InstallRepresentationCapture(h);
        }

        // ---------------------------------------------------------------- 捕获 HideoutRepresentation

        static void InstallRepresentationCapture(Harmony h)
        {
            try
            {
                var pre = typeof(GsHideout).GetMethod(nameof(CaptureRepPrefix), BindingFlags.Static | BindingFlags.NonPublic);
                int n = 0;
                var ms = typeof(HideoutRepresentation).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i];
                    if (m == null) continue;
                    if (m.Name != "Init" && m.Name != "InitProfileData" && m.Name != "UpdateProduction" && m.Name != "UpdateLinkedAreas")
                        continue;
                    try { h.Patch(m, prefix: new HarmonyMethod(pre)); n++; } catch { }
                }
                Debug.Log("[Gamesense] 藏身处·Representation 捕获补丁已挂 " + n + " 个入口（Init/InitProfileData/UpdateProduction/UpdateLinkedAreas）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 藏身处·Representation 捕获补丁失败：" + e.Message);
            }
        }

        static void CaptureRepPrefix(HideoutRepresentation __instance)
        {
            if (__instance != null) _rep = __instance;
        }

        // ---------------------------------------------------------------- 1) 瞬间建造 / 升级

        static bool TryGetAreas(out List<AreaData> areas)
        {
            areas = null;
            var rep = _rep;
            if (rep != null)
            {
                try
                {
                    var list = rep.AreaDatas;
                    if (list != null && list.Count > 0)
                    {
                        var copy = new List<AreaData>(list.Count);
                        for (int i = 0; i < list.Count; i++)
                        {
                            var a = list[i];
                            if (a != null) copy.Add(a);
                        }
                        if (copy.Count > 0) { areas = copy; return true; }
                    }
                }
                catch (Exception e)
                {
                    if (!_warnedRep)
                    {
                        _warnedRep = true;
                        Debug.LogWarning("[Gamesense] 藏身处·读取 AreaDatas 异常：" + e.Message);
                    }
                }
            }

            // 兜底：从场景里的 HideoutController.Areas 取 AreaData
            try
            {
                var ctrls = UnityEngine.Object.FindObjectsOfType<HideoutController>(true);
                if (ctrls != null)
                {
                    for (int i = 0; i < ctrls.Length; i++)
                    {
                        var c = ctrls[i];
                        if (c == null) continue;
                        var dict = c.Areas;
                        if (dict == null || dict.Count == 0) continue;
                        var list = new List<AreaData>(dict.Count);
                        foreach (var kv in dict)
                        {
                            var ha = kv.Value;
                            if (ha == null) continue;
                            AreaData d = null;
                            try { d = ha.Data; } catch { }
                            if (d != null) list.Add(d);
                        }
                        if (list.Count > 0) { areas = list; return true; }
                    }
                }
            }
            catch { }
            return false;
        }

        static bool PrepareAreaReady(AreaData area)
        {
            if (area == null) return false;
            Stage st = area.CurrentStage;
            if (st == null) return false;

            // 先让客户端本地进入「等待安装/完成」阶段，再调用 CompleteUpgradeZone。
            // 游戏原本是在倒计时结束后才把 Stage 置成 ActionReady + ReadyToInstall*；
            // 直接对 Upgrading/Constructing 调用 CompleteUpgradeZone 时，服务端会完成升级，
            // 但客户端回调因为设施还没进入可安装状态而跳过本地升级/刷新，界面就一直停在倒计时。
            st.Waiting = false;
            st.ActionGoing = false;
            st.AutoUpgrade = false;
            st.ActionReady = true;
            int lvl = area.CurrentLevel;
            area.Status = lvl > 0 ? EAreaStatus.ReadyToInstallUpgrade : EAreaStatus.ReadyToInstallConstruct;
            return true;
        }

        static bool ApplyLocalUpgrade(HideoutRepresentation rep, AreaData area, int levelBefore)
        {
            if (area == null) return false;
            if (area.CurrentLevel > levelBefore)
            {
                // 游戏异步回调已经完成本地升级，只需要补一次周边刷新
                try { if (rep != null) rep.UpdateLinkedAreas(area); } catch { }
                return true;
            }
            try
            {
                // 服务端已经完成升级，但客户端回调没有刷新本地数据时的兜底：
                // AreaData.Upgrade 是游戏原本在点击「安装」后执行的本地收尾（升一级 + 状态/事件刷新）。
                area.Upgrade(false);
                try { if (rep != null) rep.UpdateLinkedAreas(area); } catch { }
                try { if (rep != null) rep.UpdateAllAreaRequirementsList(area); } catch { }
                try { if (rep != null) rep.DecideStatuses(); } catch { }
                return area.CurrentLevel > levelBefore;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 藏身处·本地收尾异常：" + e.Message);
                return false;
            }
        }

        /// <summary>瞬间完成建造/升级：点击按钮单次触发。调用游戏原生 CompleteUpgradeZone，服务端不校验时间。</summary>
        public static void CompleteBuildNow()
        {
            Debug.Log("[Gamesense] 藏身处·完成建造/升级 按钮触发：InHideout=" + GsWorld.InHideout + " rep=" + (_rep != null) + " pending=" + _pendingBuilds.Count);
            if (!GsWorld.InHideout)
            {
                Toast(L("Enter the Hideout first", "请先进入藏身处"), 2.4f);
                return;
            }
            if (!TryGetAreas(out var areas))
            {
                Debug.LogWarning("[Gamesense] 藏身处·完成建造：找不到 AreaData（rep=" + (_rep != null) + "）");
                Toast(L("Hideout data is not ready", "藏身处数据尚未就绪"), 2.4f);
                return;
            }

            var rep = _rep;
            int requested = 0;
            int localDone = 0;
            int skippedPending = 0;
            for (int i = 0; i < areas.Count; i++)
            {
                var area = areas[i];
                if (area == null) continue;
                try
                {
                    EAreaStatus st = area.Status;
                    Debug.Log("[Gamesense] 藏身处·检查设施 area=" + (area.Template != null ? area.Template.Type.ToString() : "?") + " status=" + st + " level=" + area.CurrentLevel);
                    if (st != EAreaStatus.Constructing && st != EAreaStatus.Upgrading && st != EAreaStatus.AutoUpgrading)
                        continue;

                    var tpl = area.Template;
                    if (tpl == null) continue;
                    EAreaType type = tpl.Type;

                    bool alreadyPending = false;
                    for (int p = 0; p < _pendingBuilds.Count; p++)
                    {
                        if (_pendingBuilds[p] != null && _pendingBuilds[p].Type == type) { alreadyPending = true; break; }
                    }
                    if (alreadyPending)
                    {
                        skippedPending++;
                        Debug.Log("[Gamesense] 藏身处·跳过仍在处理中的设施：" + type);
                        continue;
                    }

                    if (rep != null)
                    {
                        try
                        {
                            int levelBefore = area.CurrentLevel;
                            // 关键：先把本地设施状态切到 ReadyToInstall*，否则异步回调不会刷新本地等级/界面
                            PrepareAreaReady(area);
                            var task = rep.CompleteUpgradeZone(type);
                            var pb = new PendingBuild
                            {
                                Type = type,
                                Area = area,
                                LevelBefore = levelBefore,
                                StartedAt = Time.realtimeSinceStartup,
                                Task = task
                            };
                            _pendingBuilds.Add(pb);
                            requested++;
                            if (_buildLogsLeft-- > 0)
                                Debug.Log("[Gamesense] 藏身处·已调用 CompleteUpgradeZone：area=" + type + " levelBefore=" + levelBefore + " task=" + (task != null ? task.Status.ToString() : "null"));
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning("[Gamesense] 藏身处·CompleteUpgradeZone 异常：" + e.Message);
                            if (PrepareAreaReady(area) && ApplyLocalUpgrade(rep, area, area.CurrentLevel - 1)) localDone++;
                        }
                    }
                    else
                    {
                        // 没抓到 HideoutRepresentation 时的本地兜底（可能不会立刻刷新 UI）
                        if (PrepareAreaReady(area)) localDone++;
                    }
                }
                catch (Exception e)
                {
                    if (!_warnedBuild)
                    {
                        _warnedBuild = true;
                        Debug.LogWarning("[Gamesense] 藏身处·完成建造异常：" + e.Message);
                    }
                }
            }

            if (requested > 0)
                Toast(L("Requested instant completion for " + requested + " area(s)", "已请求立即完成 " + requested + " 个设施"), 2.8f);
            else if (localDone > 0)
                Toast(L("Finished " + localDone + " construction / upgrade(s) locally", "已在本地完成 " + localDone + " 项建造 / 升级"), 2.8f);
            else if (skippedPending > 0)
                Toast(L("Completion is already in progress…", "完成请求正在处理中，请稍候…"), 2.0f);
            else
                Toast(L("No construction / upgrade in progress. Start it in the facility first, then click Finish", "没有正在进行的建造 / 升级，请先在设施上点安装开始，再点完成"), 3.4f);
        }

        // 在 Tick 里轮询 CompleteUpgradeZone 返回的 Task：
        // 成功但本地状态没变时补一次游戏原生的本地 Upgrade 收尾，避免出现「服务端升了、界面还在倒计时」。
        static void PollPendingBuilds(float now)
        {
            for (int i = _pendingBuilds.Count - 1; i >= 0; i--)
            {
                var pb = _pendingBuilds[i];
                if (pb == null) { _pendingBuilds.RemoveAt(i); continue; }
                var area = pb.Area;
                if (area == null) { _pendingBuilds.RemoveAt(i); continue; }

                var task = pb.Task;
                try
                {
                    bool taskDone = task == null || task.IsCompleted;
                    if (taskDone && !pb.TaskSawCompleted)
                    {
                        pb.TaskSawCompleted = true;
                        pb.TaskDoneAt = now;
                        bool faulted = false, canceled = false;
                        string err = "";
                        try
                        {
                            faulted = task != null && task.IsFaulted;
                            canceled = task != null && task.IsCanceled;
                            if (faulted && task.Exception != null) err = task.Exception.ToString();
                        }
                        catch { }
                        Debug.Log("[Gamesense] 藏身处·CompleteUpgradeZone 任务结束：area=" + pb.Type + " status=" + (task != null ? task.Status.ToString() : "null") + (faulted ? " faulted=" + err : ""));
                        if (faulted || canceled)
                        {
                            Toast(L("Server rejected completion: ", "完成请求失败：") + (string.IsNullOrEmpty(err) ? pb.Type.ToString() : err), 3.4f);
                            _pendingBuilds.RemoveAt(i);
                            continue;
                        }
                    }

                    if (!taskDone)
                    {
                        if (now - pb.StartedAt > 8f)
                        {
                            Debug.LogWarning("[Gamesense] 藏身处·CompleteUpgradeZone 超时：area=" + pb.Type);
                            _pendingBuilds.RemoveAt(i);
                        }
                        continue;
                    }

                    // 给游戏异步回调一点时间跑完本地刷新，再判断是否要兜底
                    if (now - pb.TaskDoneAt < 0.35f) continue;

                    if (area.CurrentLevel <= pb.LevelBefore && (area.Status == EAreaStatus.Upgrading || area.Status == EAreaStatus.Constructing || area.Status == EAreaStatus.AutoUpgrading || area.Status == EAreaStatus.ReadyToInstallUpgrade || area.Status == EAreaStatus.ReadyToInstallConstruct))
                    {
                        Debug.LogWarning("[Gamesense] 藏身处·任务已成功但本地未升级，执行本地收尾：area=" + pb.Type + " level=" + area.CurrentLevel + " status=" + area.Status);
                        bool ok = ApplyLocalUpgrade(_rep, area, pb.LevelBefore);
                        Debug.Log("[Gamesense] 藏身处·本地收尾结果：area=" + pb.Type + " ok=" + ok + " level=" + area.CurrentLevel + " status=" + area.Status);
                    }
                    else
                    {
                        Debug.Log("[Gamesense] 藏身处·完成已生效：area=" + pb.Type + " level=" + area.CurrentLevel + " status=" + area.Status);
                    }
                    _pendingBuilds.RemoveAt(i);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Gamesense] 藏身处·轮询完成任务异常：" + e.Message);
                    _pendingBuilds.RemoveAt(i);
                }
            }
        }

        // ---------------------------------------------------------------- 2) 瞬间完成生产

        static void InstallProducerTracker(Harmony h)
        {
            try
            {
                var m = AccessTools.Method(typeof(ItemsProducerBase), "Update", new[] { typeof(float) });
                if (m == null)
                {
                    Debug.LogWarning("[Gamesense] 瞬间生产补丁未挂上：找不到 ItemsProducerBase.Update(float)");
                    return;
                }
                var pre = typeof(GsHideout).GetMethod(nameof(ProduceUpdatePrefix), BindingFlags.Static | BindingFlags.NonPublic);
                h.Patch(m, prefix: new HarmonyMethod(pre));
                Debug.Log("[Gamesense] 藏身处·生产缓存补丁已挂（ItemsProducerBase.Update）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 瞬间生产补丁失败：" + e.Message);
            }
        }

        static void TrackProducer(ItemsProducerBase p)
        {
            if (p == null) return;
            for (int i = 0; i < _producers.Count; i++)
            {
                var q = _producers[i];
                if (q == null) { _producers[i] = p; return; }
                if (q.Pointer == p.Pointer) return;
            }
            if (_producers.Count >= 128) _producers.RemoveAt(0);
            _producers.Add(p);
        }

        static bool ProduceUpdatePrefix(ItemsProducerBase __instance)
        {
            try { TrackProducer(__instance); } catch { }
            return true; // 只做缓存，不干预原版生产更新
        }

        static bool ContainsProducer(List<ItemsProducerBase> list, ItemsProducerBase p)
        {
            if (list == null || p == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var q = list[i];
                if (q != null && q.Pointer == p.Pointer) return true;
            }
            return false;
        }

        static List<ItemsProducerBase> CollectProducers(out ProductionController pcOut)
        {
            var list = new List<ItemsProducerBase>();
            pcOut = null;
            var rep = _rep;
            if (rep != null)
            {
                try
                {
                    var pc = rep.ProductionController;
                    pcOut = pc;
                    var areas = rep.AreaDatas;
                    if (pc != null && areas != null)
                    {
                        for (int i = 0; i < areas.Count; i++)
                        {
                            var area = areas[i];
                            if (area == null) continue;
                            try
                            {
                                var ps = pc.GetAreaProducers(area);
                                if (ps == null) continue;
                                for (int j = 0; j < ps.Count; j++)
                                {
                                    var p = ps[j];
                                    if (p != null && !ContainsProducer(list, p)) list.Add(p);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!_warnedRep)
                    {
                        _warnedRep = true;
                        Debug.LogWarning("[Gamesense] 藏身处·读取 ProductionController 异常：" + e.Message);
                    }
                }
            }
            if (list.Count == 0 && _producers.Count > 0)
            {
                for (int i = 0; i < _producers.Count; i++)
                {
                    var p = _producers[i];
                    if (p != null && !ContainsProducer(list, p)) list.Add(p);
                }
            }
            return list;
        }

        static int CompleteProducer(ItemsProducerBase producer)
        {
            int done = 0;
            if (producer == null) return 0;
            try
            {
                var producing = producer.ProducingItems;
                if (producing == null || producing.Count == 0) return 0;
                var schemes = producer.Schemes;
                if (schemes == null) return 0;

                List<string> ids = new List<string>(producing.Count);
                foreach (var kv in producing)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) ids.Add(kv.Key);
                }
                if (ids.Count == 0) return 0;

                for (int i = 0; i < ids.Count; i++)
                {
                    string id = ids[i];
                    if (id == FuelRecipeId || id == BitcoinRecipeId) continue;

                    ProducingItemController ctrl = null;
                    BaseHideoutScheme scheme = null;
                    if (!producing.TryGetValue(id, out ctrl) || ctrl == null) continue;
                    if (!schemes.TryGetValue(id, out scheme) || scheme == null) continue;

                    try
                    {
                        var pp = ctrl._producingProcess;
                        if (pp != null)
                        {
                            pp._Progress_k__BackingField = 1.0;
                            pp._isInProgress = false;
                            pp._timeLeft = 0;
                        }
                    }
                    catch { }

                    Item item = producer.CreateCompleteItem(scheme);
                    if (item == null) continue;

                    producer.BeforeProductionComplete(id);
                    producer.CompleteItemsStorage.AddItem(id, item);
                    producing.Remove(id);
                    producer.SetDetailsData();
                    try { producer.CallWorkingStatusChanged(); } catch { }
                    try { producer.CallDataChanged(); } catch { }

                    done++;
                    if (_loggedCrafts.Count < 64 && _loggedCrafts.Add(id))
                        Debug.Log("[Gamesense] 藏身处·瞬间生产完成：recipe=" + id + " tpl=" + item.Template + " area=" + producer.AreaType);
                }
            }
            catch (Exception e)
            {
                if (!_warnedCraft)
                {
                    _warnedCraft = true;
                    Debug.LogWarning("[Gamesense] 瞬间生产异常（首次告警）：" + e.Message);
                }
            }
            return done;
        }

        /// <summary>瞬间完成生产：点击按钮单次触发，只完成当前已排队的生产（排除燃料/比特币），产物进待领取。</summary>
        public static void CompleteCraftNow()
        {
            Debug.Log("[Gamesense] 藏身处·完成生产 按钮触发：InHideout=" + GsWorld.InHideout + " rep=" + (_rep != null) + " cached=" + _producers.Count);
            if (!GsWorld.InHideout)
            {
                Toast(L("Enter the Hideout first", "请先进入藏身处"), 2.4f);
                return;
            }

            var producers = CollectProducers(out var pc);
            Debug.Log("[Gamesense] 藏身处·完成生产：producers=" + producers.Count + " pc=" + (pc != null));

            int done = 0;
            try
            {
                for (int i = 0; i < producers.Count; i++)
                    done += CompleteProducer(producers[i]);
            }
            catch (Exception e)
            {
                if (!_warnedCraft)
                {
                    _warnedCraft = true;
                    Debug.LogWarning("[Gamesense] 瞬间生产异常：" + e.Message);
                }
            }

            // 通知游戏生产控制器/UI 刷新状态与完成通知
            try
            {
                if (pc == null && _rep != null) pc = _rep.ProductionController;
                if (pc != null)
                {
                    try { pc.ProduceStatusChanged(); } catch { }
                    try { pc.RaiseProductionCompleteNotifications(); } catch { }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 藏身处·生产刷新通知异常：" + e.Message);
            }

            if (done > 0)
                Toast(L("Finished " + done + " production item(s); claim at the facility", "已瞬间完成 " + done + " 项生产，请到生产设施领取"), 3.4f);
            else if (producers.Count == 0)
                Toast(L("Hideout production data is not ready yet", "藏身处生产数据尚未就绪，请稍后再试"), 2.8f);
            else
                Toast(L("No production in progress (fuel and Bitcoin are excluded)", "当前没有进行中的生产（燃料与比特币矿场除外）"), 2.8f);
        }

        // ---------------------------------------------------------------- 每帧收尾

        public static void Tick(float dt)
        {
            bool inH = GsWorld.InHideout;
            if (inH)
            {
                PollPendingBuilds(Time.realtimeSinceStartup);
            }
            // 只在「从藏身处离开」时清 producer 与待完成缓存；_rep 保留，下一次进藏身处 Init 补丁会覆盖成新实例
            if (_wasInHideout && !inH)
            {
                if (_producers.Count > 0) _producers.Clear();
                if (_pendingBuilds.Count > 0) _pendingBuilds.Clear();
            }
            _wasInHideout = inH;
        }

        // ---------------------------------------------------------------- 3) 一键补齐材料（服务端邮件）

        public static void RequestMaterials()
        {
            if (_busy) { Toast(L("Please wait…", "请稍候…"), 1.5f); return; }
            _busy = true;
            try
            {
                string body = "{\"lang\":\"" + Lang + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/hideout/materials", body, out resp, out err))
                {
                    Toast(GsServerClient.Describe(err), 4.0f);
                    return;
                }

                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                if (d == null) { Toast(L("Invalid server response", "服务端返回异常"), 3.0f); return; }
                bool ok = GsJson.Bool(d, "ok", false);
                string msg = GsJson.Str(d, "message", "");
                if (string.IsNullOrEmpty(msg))
                    msg = ok ? L("Hideout materials sent by mail", "藏身处缺料已通过邮件发送") : L("No materials sent", "没有发送补料");
                Toast(msg, ok ? 4.6f : 4.0f);
            }
            catch (Exception e)
            {
                Toast(L("Hideout materials request failed: ", "藏身处补料请求失败：") + e.Message, 3.6f);
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
#endif