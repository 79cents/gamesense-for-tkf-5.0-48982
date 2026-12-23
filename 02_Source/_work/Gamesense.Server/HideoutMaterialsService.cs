using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace Gamesense.Server;

/// <summary>
/// 藏身处一键补齐升级材料（B5）：
/// 只对「非材料前置全部满足、且当前等级还有下一阶段、不在建造中」的设施计算缺料，
/// 通过 Gamesense 邮件发送缺的部分，绝不跳过前置/等级强行升级。
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class HideoutMaterialsService(
    ISptLogger<HideoutMaterialsService> logger,
    SaveServer saveServer,
    HideoutTable hideoutTable,
    GiveMailService giveMailService)
{
    private readonly ConcurrentDictionary<string, byte> _inflight = new();

    private static bool IsZh(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return false;
        var l = lang.Trim().ToLowerInvariant();
        return l == "zh" || l.StartsWith("zh-") || l == "ch" || l == "cn";
    }

    private static string T(string? lang, string zh, string en) => IsZh(lang) ? zh : en;

    public async Task<HideoutMaterialsResponse> FillAsync(HideoutMaterialsRequest? req, MongoId sessionId, CancellationToken ct)
    {
        string? lang = req?.Lang;
        if (sessionId.IsEmpty || !saveServer.ProfileExists(sessionId))
        {
            return new HideoutMaterialsResponse
            {
                Ok = false,
                Message = T(lang, "无效的玩家会话，请重新登录后再试。", "Invalid player session. Please relog and try again.")
            };
        }

        string key = sessionId.ToString();
        if (!_inflight.TryAdd(key, 1))
        {
            return new HideoutMaterialsResponse
            {
                Ok = false,
                Message = T(lang, "上一封补料邮件还在发送中，请稍候。", "A material delivery is already in progress, please wait.")
            };
        }

        try
        {
            var profile = saveServer.GetProfile(sessionId);
            var pmc = profile?.CharacterData?.PmcData;
            if (pmc == null)
            {
                return new HideoutMaterialsResponse
                {
                    Ok = false,
                    Message = T(lang, "找不到玩家存档数据。", "Could not read player profile data.")
                };
            }

            var profileAreas = pmc.Hideout?.Areas;
            if (profileAreas == null)
            {
                return new HideoutMaterialsResponse
                {
                    Ok = true,
                    Message = T(lang, "这个存档还没有藏身处数据。", "This profile has no hideout data yet.")
                };
            }

            var profileAreaMap = new Dictionary<HideoutAreas, BotHideoutArea>();
            foreach (var pa in profileAreas)
            {
                if (pa != null) profileAreaMap[pa.Type] = pa;
            }

            // 汇总所有「前置满足、只差材料」设施的下一阶段材料需求
            var required = new Dictionary<string, int>();
            var eligibleAreas = new List<int>();
            int skippedPrereq = 0;

            foreach (var area in hideoutTable.Areas)
            {
                if (area == null || !area.IsEnabled) continue;
                if (area.Stages == null || area.Stages.Count == 0) continue;

                int currentLevel = 0;
                if (profileAreaMap.TryGetValue(area.Type, out var pa))
                {
                    if (pa.Constructing == true) continue; // 正在建造/升级中，不需要补料
                    currentLevel = pa.Level ?? 0;
                }

                // 当前等级已经是最高级（或没有下一阶段）就不处理
                if (!TryGetStage(area.Stages, currentLevel + 1, out var nextStage) || nextStage == null)
                    continue;

                // 区域顶层要求（部分区域的可见性/开放要求）
                if (!AreaTopRequirementsMet(area, profileAreaMap))
                {
                    skippedPrereq++;
                    continue;
                }

                bool prereqOk = true;
                var areaItems = new Dictionary<string, int>();
                foreach (var r in nextStage.Requirements ?? new List<StageRequirement>())
                {
                    if (r == null) continue;
                    string type = (r.Type ?? string.Empty).Trim();

                    if (type.Equals("Item", StringComparison.OrdinalIgnoreCase))
                    {
                        if (r.TemplateId.IsEmpty || (r.Count ?? 0) <= 0) continue;
                        string tpl = r.TemplateId.ToString();
                        areaItems[tpl] = areaItems.TryGetValue(tpl, out int old) ? old + (r.Count ?? 0) : (r.Count ?? 0);
                        continue;
                    }

                    if (!NonItemRequirementMet(r, pmc, profileAreaMap))
                    {
                        prereqOk = false;
                        break;
                    }
                }

                if (!prereqOk)
                {
                    skippedPrereq++;
                    continue;
                }

                if (areaItems.Count == 0) continue;

                eligibleAreas.Add((int)area.Type);
                foreach (var kv in areaItems)
                {
                    required[kv.Key] = required.TryGetValue(kv.Key, out int old) ? old + kv.Value : kv.Value;
                }
            }

            if (required.Count == 0)
            {
                string msg = skippedPrereq > 0
                    ? T(lang, "没有可补齐的设施：前置条件还没满足（不会跳过前置强升）。", "Nothing to fill: prerequisites are not met yet (prerequisites are never skipped).")
                    : T(lang, "当前没有需要补齐的升级材料。", "No missing upgrade materials right now.");
                return new HideoutMaterialsResponse { Ok = true, Message = msg };
            }

            // 扣掉仓库里已有的数量，只补缺的部分
            var missing = new List<(MongoId Tpl, int Count)>();
            var entries = new List<HideoutMaterialEntry>();
            int totalPieces = 0;
            foreach (var kv in required)
            {
                if (!TryMongo(kv.Key, out var tpl))
                    continue;
                int have = CountInStash(pmc, tpl);
                int need = kv.Value - have;
                if (need <= 0) continue;
                missing.Add((tpl, need));
                totalPieces += need;
                entries.Add(new HideoutMaterialEntry
                {
                    Tpl = kv.Key,
                    Name = giveMailService.LocalizedItemName(tpl, lang),
                    Count = need
                });
            }

            if (missing.Count == 0)
            {
                return new HideoutMaterialsResponse
                {
                    Ok = true,
                    Message = T(lang, "前置满足的设施材料都已经齐了，直接去升级即可。", "All materials for eligible upgrades are already in stash — go ahead and upgrade.")
                };
            }

            entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));

            var mail = await giveMailService.SendHideoutMaterialsAsync(sessionId, missing, lang, ct);
            logger.Info(ServerInfo.LogTag + $"hideout materials: areas={eligibleAreas.Count} kinds={missing.Count} pieces={totalPieces} ok={mail.Ok}", null);

            if (!mail.Ok)
            {
                return new HideoutMaterialsResponse
                {
                    Ok = false,
                    Message = mail.Message
                };
            }

            string success = T(lang,
                $"已通过邮件补齐 {eligibleAreas.Count} 个设施的材料：{missing.Count} 种 / {totalPieces} 件（前置不满足的设施已跳过）",
                $"Mailed materials for {eligibleAreas.Count} facilities: {missing.Count} kinds / {totalPieces} items (unmet prerequisites skipped)");

            return new HideoutMaterialsResponse
            {
                Ok = true,
                Message = success,
                Areas = eligibleAreas.Count,
                Count = totalPieces,
                Items = entries
            };
        }
        catch (Exception ex)
        {
            logger.Error(ServerInfo.LogTag + $"hideout materials failed: {ex.GetType().Name}: {ex.Message}", null);
            return new HideoutMaterialsResponse
            {
                Ok = false,
                Message = T(lang, "补料失败：" + ex.Message, "Fill materials failed: " + ex.Message)
            };
        }
        finally
        {
            _inflight.TryRemove(key, out _);
        }
    }

    private static bool TryGetStage(Dictionary<string, Stage> stages, int level, out Stage? stage)
    {
        stage = null;
        if (stages.TryGetValue(level.ToString(), out stage) && stage != null) return true;
        // 兜底：配置里键可能带前导 0 / 不同格式，按 int 解析再找一遍
        foreach (var kv in stages)
        {
            if (int.TryParse(kv.Key, out int lv) && lv == level)
            {
                stage = kv.Value;
                return stage != null;
            }
        }
        return false;
    }

    private static bool AreaTopRequirementsMet(HideoutArea area, Dictionary<HideoutAreas, BotHideoutArea> profileAreas)
    {
        if (area.Requirements == null || area.Requirements.Count == 0) return true;
        foreach (var r in area.Requirements)
        {
            if (r == null) continue;
            string type = (r.Type ?? string.Empty).Trim();
            if (type.Equals("Area", StringComparison.OrdinalIgnoreCase))
            {
                var wantType = (HideoutAreas)r.AreaType;
                int lv = profileAreas.TryGetValue(wantType, out var pa) ? (pa.Level ?? 0) : 0;
                if (lv < r.RequiredLevel) return false;
            }
            else
            {
                // 未知顶层条件按保守处理：不补料
                return false;
            }
        }
        return true;
    }

    private static bool NonItemRequirementMet(StageRequirement r, PmcData pmc, Dictionary<HideoutAreas, BotHideoutArea> profileAreas)
    {
        string type = (r.Type ?? string.Empty).Trim();
        if (type.Equals("Area", StringComparison.OrdinalIgnoreCase))
        {
            if (r.AreaType == null) return false;
            var wantType = (HideoutAreas)r.AreaType.Value;
            int lv = profileAreas.TryGetValue(wantType, out var pa) ? (pa.Level ?? 0) : 0;
            return lv >= (r.RequiredLevel ?? 0);
        }

        if (type.Equals("Skill", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(r.SkillName)) return false;
            if (!Enum.TryParse<SkillTypes>(r.SkillName, true, out var skillId)) return false;
            double progress = 0;
            var common = pmc.Skills?.Common;
            if (common != null)
            {
                foreach (var s in common)
                {
                    if (s != null && s.Id == skillId)
                    {
                        progress = s.Progress;
                        break;
                    }
                }
            }
            int lv = (int)Math.Floor(progress / 100.0);
            return lv >= (r.SkillLevel ?? 0);
        }

        if (type.Equals("TraderLoyalty", StringComparison.OrdinalIgnoreCase))
        {
            if (r.TraderId.IsEmpty) return false;
            int lv = 0;
            if (pmc.TradersInfo != null && pmc.TradersInfo.TryGetValue(r.TraderId, out var ti) && ti != null)
                lv = ti.LoyaltyLevel ?? 0;
            return lv >= (r.LoyaltyLevel ?? 0);
        }

        // 其他未识别的前置条件一律视为不满足，避免误补料
        return false;
    }

    private static int CountInStash(PmcData pmc, MongoId tpl)
    {
        var inv = pmc.Inventory;
        var items = inv?.Items;
        if (inv == null || items == null || items.Count == 0) return 0;
        string? stashId = inv.Stash?.ToString();
        if (string.IsNullOrEmpty(stashId)) return 0;

        var byId = new Dictionary<string, Item>();
        foreach (var it in items)
        {
            if (it == null) continue;
            string id = it.Id.ToString();
            if (!string.IsNullOrEmpty(id)) byId[id] = it;
        }

        int total = 0;
        foreach (var it in items)
        {
            if (it == null || it.Template != tpl) continue;
            string id = it.Id.ToString();
            if (id == stashId) continue;
            if (!IsInside(it, stashId, byId)) continue;
            total += (int)Math.Max(1, it.Upd?.StackObjectsCount ?? 1);
        }
        return total;
    }

    private static bool IsInside(Item item, string rootId, Dictionary<string, Item> byId)
    {
        string? cur = item.ParentId;
        int guard = 0;
        while (!string.IsNullOrEmpty(cur) && guard++ < 128)
        {
            if (cur == rootId) return true;
            if (!byId.TryGetValue(cur, out var parent) || parent == null) return false;
            cur = parent.ParentId;
        }
        return false;
    }

    private static bool TryMongo(string raw, out MongoId id)
    {
        id = default;
        try
        {
            id = new MongoId(raw);
            return !id.IsEmpty;
        }
        catch
        {
            return false;
        }
    }
}