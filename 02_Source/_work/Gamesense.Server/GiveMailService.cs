using System.Collections.Concurrent;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class GiveMailService(
    ISptLogger<GiveMailService> logger,
    TemplateTable templateTable,
    ItemHelper itemHelper,
    MailSendService mailSendService,
    SaveServer saveServer,
    PresetHelper presetHelper,
    LocaleService localeService,
    ICloner cloner,
    TarcoinStoreService tarcoinStoreService)
{
    private const string SenderIdRaw = "47616d6573656e7365000001";
    private static readonly MongoId SenderId = new(SenderIdRaw);
    private const int MaxCount = 100;
    private const int MaxPresetCount = 10;
    private const long MailMaxStorageSeconds = 172800L;

    private readonly ConcurrentDictionary<string, byte> _inflight = new();

    private static UserDialogInfo BuildSender() => new()
    {
        Id = SenderId,
        Aid = 0,
        Info = new UserDialogDetails
        {
            Nickname = "Gamesense",
            Side = "Usec",
            Level = 1,
            PrestigeLevel = 0,
            MemberCategory = MemberCategory.UniqueId,
            SelectedMemberCategory = MemberCategory.UniqueId
        }
    };

    private static bool IsZh(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return false;
        var l = lang.Trim().ToLowerInvariant();
        return l == "zh" || l.StartsWith("zh-") || l == "ch" || l == "cn";
    }

    private static string LocaleCode(string? lang) => IsZh(lang) ? "ch" : "en";

    private string LocText(string? lang, string zh, string en) => IsZh(lang) ? zh : en;

    public string LocalizedItemName(MongoId tpl, string? lang)
    {
        try
        {
            var db = localeService.GetLocaleDb(LocaleCode(lang));
            if (db != null)
            {
                if (db.TryGetValue($"{tpl} Name", out var name) && !string.IsNullOrWhiteSpace(name)) return name;
                if (db.TryGetValue($"{tpl} ShortName", out var shortName) && !string.IsNullOrWhiteSpace(shortName)) return shortName;
            }
        }
        catch { /* ignore locale problems, fall back to template name */ }

        if (templateTable.Items.TryGetValue(tpl, out var template) && !string.IsNullOrWhiteSpace(template.Properties?.Name))
            return template.Properties.Name;
        return tpl.ToString();
    }

    public async Task<BasicResponse> GiveAsync(GiveRequest req, MongoId sessionId, CancellationToken ct)
    {
        var lang = req.Lang;
        if (sessionId.IsEmpty || !saveServer.ProfileExists(sessionId))
            return Fail(lang, "无效的玩家会话，请重新登录后再试。", "Invalid player session. Please relog and try again.");

        var key = sessionId.ToString();
        if (!_inflight.TryAdd(key, 1))
            return Fail(lang, "上一封邮件还在发送中，请稍候。", "A delivery is already in progress, please wait.");

        try
        {
            var profile = saveServer.GetProfile(sessionId);
            string kind = (req.Kind ?? "item").Trim().ToLowerInvariant();
            bool fir = req.Fir ?? true;

            List<Item>? items = null;
            string displayName = string.Empty;
            int totalCount = 1;

            if (kind is "weapon_build" or "weapon_preset" or "equipment_build" or "gear_build")
                return await GivePresetAsync(req, profile, sessionId, lang, fir, kind, ct);

            // ---- 单件/堆叠物品 ----
            if (string.IsNullOrWhiteSpace(req.Tpl) || !IsValidHex24(req.Tpl, out var tpl))
                return Fail(lang, "物品模板 ID 格式不正确（需要 24 位十六进制）。", "Invalid item template ID (expected 24 hex characters).");

            if (!templateTable.Items.TryGetValue(tpl, out var template))
                return Fail(lang, "服务端数据库里找不到这个物品模板。", "That item template does not exist in the server database.");

            if (!IsRealItem(template))
                return Fail(lang, "这不是可给予的实体物品。", "That template is not a real, giveable item.");

            int count = Math.Clamp(req.Count ?? 1, 1, MaxCount);
            displayName = LocalizedItemName(tpl, lang);

            // 塔币是通行证/扩展包商城货币，不能带进战局；给予时直接充入账户余额，不再发实体物品邮件。
            if (tpl == ItemTpl.MONEY_TARCOIN)
                return await CreditTarCoinsAsync(sessionId, count, displayName, lang, ct);

            totalCount = count;

            var preset = presetHelper.GetDefaultPreset(tpl);
            if (preset != null && preset.Items != null && preset.Items.Count > 0)
            {
                int reps = Math.Clamp(count, 1, MaxPresetCount);
                totalCount = reps;
                items = new List<Item>();
                for (int i = 0; i < reps; i++)
                {
                    var copy = cloner.Clone(preset.Items) ?? new List<Item>();
                    items.AddRange(copy.ReplaceIDs());
                }
            }
            else if (itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO_BOX))
            {
                items = new List<Item>();
                for (int i = 0; i < count; i++)
                    items.Add(new Item { Id = new MongoId(), Template = tpl });
            }
            else if ((template.Properties?.StackMaxSize ?? 1) <= 1)
            {
                items = new List<Item>();
                for (int i = 0; i < count; i++)
                    items.Add(NewSingleItem(template, tpl));
            }
            else
            {
                var stackItem = NewSingleItem(template, tpl);
                try
                {
                    if (stackItem.Upd != null)
                        stackItem.Upd.StackObjectsCount = count;
                    items = itemHelper.SplitStack(stackItem);
                }
                catch (Exception ex)
                {
                    logger.Warning(ServerInfo.LogTag + $"split stack failed: {ex.Message}", null);
                    return Fail(lang, "请求的数量过多，请减少数量后再试。", "Too many items requested. Please lower the amount and try again.");
                }
            }

            if (items == null || items.Count == 0)
                return Fail(lang, "没有生成可发送的物品。", "No items were generated for delivery.");

            ApplyFoundInRaid(items, fir);

            string body = BuildBody(lang, displayName, totalCount, fir, null);
            return await SendMailAsync(sessionId, items, body, displayName, totalCount, lang, ct);
        }
        catch (Exception ex)
        {
            logger.Error(ServerInfo.LogTag + $"give failed: {ex.GetType().Name}: {ex.Message}", null);
            return Fail(lang, "发送邮件失败：" + ex.Message, "Failed to send mail: " + ex.Message);
        }
        finally
        {
            _inflight.TryRemove(key, out _);
        }
    }

    private async Task<BasicResponse> CreditTarCoinsAsync(MongoId sessionId, int amount, string displayName, string? lang, CancellationToken ct)
    {
        int before = 0;
        try { before = tarcoinStoreService.GetBalance(sessionId); } catch { }

        bool credited = false;
        try
        {
            await tarcoinStoreService.CreditAsync(sessionId, amount);
            credited = tarcoinStoreService.GetBalance(sessionId) >= before + amount;
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + $"TarCoin credit notify failed: {ex.Message}", null);
        }

        // 通知通道异常时兜底直接改存档字段，确保余额一定到账
        if (!credited)
        {
            try
            {
                var pmc = saveServer.GetProfile(sessionId)?.CharacterData?.PmcData;
                if (pmc != null)
                {
                    pmc.TarCoinBalance = before + amount;
                    credited = true;
                }
            }
            catch (Exception ex)
            {
                logger.Error(ServerInfo.LogTag + $"TarCoin balance fallback failed: {ex.GetType().Name}: {ex.Message}", null);
            }
        }
        if (!credited)
            return Fail(lang, "塔币入账失败。", "Failed to credit TarCoin balance.");

        try { await saveServer.SaveProfileAsync(sessionId, ct); }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + $"TarCoin profile save failed: {ex.Message}", null);
        }

        int balance = before + amount;
        try { balance = Math.Max(balance, tarcoinStoreService.GetBalance(sessionId)); } catch { }
        logger.Info(ServerInfo.LogTag + $"TarCoin credited to {sessionId}: +{amount}, balance={balance}", null);
        return new BasicResponse
        {
            Ok = true,
            Message = LocText(lang,
                $"已将 {amount} 个塔币直接存入账户余额（当前余额 {balance}）。",
                $"Credited {amount} TarCoin directly to your account balance (current balance {balance})."),
            Name = displayName,
            Count = amount,
            Applied = amount
        };
    }

    private async Task<BasicResponse> GivePresetAsync(GiveRequest req, SptProfile profile, MongoId sessionId, string? lang, bool fir, string kind, CancellationToken ct)
    {
        var builds = profile.UserBuildData;
        bool weapon = kind is "weapon_build" or "weapon_preset";

        List<Item>? source = null;
        string buildName = string.Empty;
        MongoId wantedId = default;
        bool hasWanted = !string.IsNullOrWhiteSpace(req.BuildId) && IsValidHex24(req.BuildId, out wantedId);

        if (weapon)
        {
            var list = builds?.WeaponBuilds;
            if (list == null || list.Count == 0)
                return Fail(lang, "你的存档里还没有保存过武器预设。", "You do not have any saved weapon presets yet.");
            WeaponBuild? build = null;
            if (hasWanted) build = list.FirstOrDefault(x => x.Id == wantedId);
            else build = list[^1];
            if (build?.Items == null || build.Items.Count == 0)
                return Fail(lang, "找不到对应的武器预设。", "Could not find that weapon preset.");
            buildName = string.IsNullOrWhiteSpace(build.Name) ? LocText(lang, "武器预设", "Weapon preset") : build.Name!;
            source = cloner.Clone(build.Items) ?? new List<Item>();
            source = source.ReplaceIDs().ToList();
        }
        else
        {
            var list = builds?.EquipmentBuilds;
            if (list == null || list.Count == 0)
                return Fail(lang, "你的存档里还没有保存过装备包。", "You do not have any saved equipment builds yet.");
            EquipmentBuild? build = null;
            if (hasWanted) build = list.FirstOrDefault(x => x.Id == wantedId);
            else build = list[^1];
            if (build?.Items == null || build.Items.Count == 0)
                return Fail(lang, "找不到对应的装备包。", "Could not find that equipment build.");
            buildName = string.IsNullOrWhiteSpace(build.Name) ? LocText(lang, "装备包", "Equipment build") : build.Name!;
            source = cloner.Clone(build.Items) ?? new List<Item>();
            if (source.Count > 0) source.RemoveAt(0); // remove default inventory root item, same as Give UI
            source = source.Where(item =>
                item.SlotId != "Pockets" && item.SlotId != "SecuredContainer" &&
                item.SlotId != "ArmBand" && item.SlotId != "Dogtag").ToList();
            source = source.ReplaceIDs().ToList();
        }

        if (source.Count == 0)
            return Fail(lang, "预设里没有可发送的物品。", "That preset contains no items that can be delivered.");

        ApplyFoundInRaid(source, fir);

        string body = BuildBody(lang, buildName, 1, fir, weapon ? "weapon" : "equipment");
        return await SendMailAsync(sessionId, source, body, buildName, 1, lang, ct);
    }

    private Item NewSingleItem(TemplateItem template, MongoId tpl) => new()
    {
        Id = new MongoId(),
        Template = tpl,
        Upd = itemHelper.GenerateUpdForItem(template)
    };

    private void ApplyFoundInRaid(List<Item> items, bool fir)
    {
        if (fir)
        {
            itemHelper.SetFoundInRaid(items);
            return;
        }

        foreach (var item in items)
        {
            if (item.Upd == null) continue;
            try { item.Upd.SpawnedInSession = false; } catch { }
        }
    }

    private string BuildBody(string? lang, string targetName, int count, bool fir, string? kind)
    {
        bool zh = IsZh(lang);
        string firLine = fir
            ? (zh ? "状态：已标为「战局中发现」。\n" : "Status: marked Found in Raid.\n")
            : (zh ? "状态：未标为「战局中发现」。\n" : "Status: not marked Found in Raid.\n");

        if (zh)
        {
            string title = kind == "weapon" ? "武器预设投递" : kind == "equipment" ? "装备包投递" : "物品投递";
            string amount = kind == null ? $" ×{count}" : string.Empty;
            return $"Gamesense {title}\n\n{targetName}{amount}\n{firLine}\n物品已放入本邮件附件，请在 48 小时内领取。";
        }
        else
        {
            string title = kind == "weapon" ? "Weapon preset delivery" : kind == "equipment" ? "Equipment build delivery" : "Item delivery";
            string amount = kind == null ? $" x{count}" : string.Empty;
            return $"Gamesense {title}\n\n{targetName}{amount}\n{firLine}\nThe items are attached to this message. Please collect them within 48 hours.";
        }
    }

    private async Task<BasicResponse> SendMailAsync(MongoId sessionId, List<Item> items, string body, string displayName, int count, string? lang, CancellationToken ct)
    {
        var sender = BuildSender();
        mailSendService.SendUserMessageToPlayer(sessionId, sender, body, items, MailMaxStorageSeconds);

        // MailSendService creates UserMessage dialogs without Users; the client needs the sender
        // profile there so it renders the dialog nickname as "Gamesense".
        var profile = saveServer.GetProfile(sessionId);
        if (profile?.DialogueRecords != null && profile.DialogueRecords.TryGetValue(SenderId, out var dialog))
        {
            dialog.Users = new List<UserDialogInfo> { sender };
            dialog.Type = MessageType.UserMessage;
        }

        try
        {
            await saveServer.SaveProfileAsync(sessionId, ct);
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + $"profile save after mail failed: {ex.Message}", null);
        }

        string msg = IsZh(lang)
            ? $"已通过邮件发送：{displayName} ×{count}（发件人 Gamesense）"
            : $"Sent by mail: {displayName} x{count} (sender: Gamesense)";
        logger.Info(ServerInfo.LogTag + $"mail sent to {sessionId}: {displayName} x{count}", null);
        return new BasicResponse { Ok = true, Message = msg, Name = displayName, Count = count };
    }

    /// <summary>
    /// 藏身处补料专用：把多种缺料合并成一封 Gamesense 邮件发出（全部标为战局中发现）。
    /// 不做 Total 上限，按每种材料的堆叠上限自动拆堆。
    /// </summary>
    public async Task<BasicResponse> SendHideoutMaterialsAsync(
        MongoId sessionId,
        IReadOnlyList<(MongoId Tpl, int Count)> materials,
        string? lang,
        CancellationToken ct)
    {
        try
        {
            var items = new List<Item>();
            var lines = new System.Text.StringBuilder();
            int totalPieces = 0;
            int kinds = 0;

            foreach (var (tpl, count) in materials)
            {
                int need = count;
                if (need <= 0) continue;
                if (!templateTable.Items.TryGetValue(tpl, out var template) || template == null) continue;
                if (!IsRealItem(template)) continue;

                int maxPieces = Math.Min(need, 5000);
                string name = LocalizedItemName(tpl, lang);
                lines.Append("· ").Append(name).Append(" ×").Append(maxPieces).Append('\n');

                var preset = presetHelper.GetDefaultPreset(tpl);
                if (preset != null && preset.Items != null && preset.Items.Count > 0)
                {
                    int reps = Math.Min(maxPieces, 100);
                    for (int i = 0; i < reps; i++)
                    {
                        var copy = cloner.Clone(preset.Items) ?? new List<Item>();
                        items.AddRange(copy.ReplaceIDs());
                    }
                    totalPieces += reps;
                    kinds++;
                    continue;
                }

                if (itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO_BOX))
                {
                    for (int i = 0; i < maxPieces; i++)
                        items.Add(new Item { Id = new MongoId(), Template = tpl });
                    totalPieces += maxPieces;
                    kinds++;
                    continue;
                }

                int stackMax = Math.Max(1, template.Properties?.StackMaxSize ?? 1);
                int remaining = maxPieces;
                while (remaining > 0)
                {
                    int n = Math.Min(remaining, stackMax);
                    var it = NewSingleItem(template, tpl);
                    if (it.Upd != null)
                    {
                        try { it.Upd.StackObjectsCount = n; } catch { }
                    }
                    items.Add(it);
                    remaining -= n;
                }
                totalPieces += maxPieces;
                kinds++;
            }

            if (items.Count == 0)
                return Fail(lang, "没有生成可发送的补料物品。", "No hideout materials could be generated.");

            ApplyFoundInRaid(items, true);

            bool zh = IsZh(lang);
            string body = zh
                ? $"Gamesense 藏身处补料\n\n已按当前「前置满足、仅差材料」的藏身处升级补齐以下缺料（共 {kinds} 种 / {totalPieces} 件）：\n{lines}\n所有材料已标为「战局中发现」，并放入本邮件附件，请在 48 小时内领取。"
                : $"Gamesense hideout materials\n\nMissing materials for upgrades whose prerequisites are already met ({kinds} kinds / {totalPieces} items):\n{lines}\nAll materials are marked Found in Raid and attached to this message. Please collect them within 48 hours.";

            string displayName = zh ? "藏身处升级材料" : "Hideout upgrade materials";
            return await SendMailAsync(sessionId, items, body, displayName, totalPieces, lang, ct);
        }
        catch (Exception ex)
        {
            logger.Error(ServerInfo.LogTag + $"hideout materials mail failed: {ex.GetType().Name}: {ex.Message}", null);
            return Fail(lang, "发送补料邮件失败：" + ex.Message, "Failed to mail hideout materials: " + ex.Message);
        }
    }

    private static BasicResponse Fail(string? lang, string zh, string en) => new()
    {
        Ok = false,
        Message = IsZh(lang) ? zh : en
    };

    private static bool IsValidHex24(string? raw, out MongoId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim().ToLowerInvariant();
        if (s.Length != 24) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
            if (!ok) return false;
        }
        id = new MongoId(s);
        return true;
    }

    private static bool IsRealItem(TemplateItem t)
    {
        if (string.Equals(t.Type, "Node", StringComparison.OrdinalIgnoreCase)) return false;
        var prefab = t.Properties?.Prefab?.Path;
        return !string.IsNullOrEmpty(prefab);
    }
}