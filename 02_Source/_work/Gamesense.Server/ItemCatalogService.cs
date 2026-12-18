using System.Collections.Concurrent;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class ItemCatalogService(
    TemplateTable templateTable,
    ItemHelper itemHelper,
    LocaleService localeService)
{
    private readonly ConcurrentDictionary<string, List<ItemListEntry>> _cache = new();

    public List<ItemListEntry> GetItems(string? lang)
    {
        string code = (lang ?? "").Trim().ToLowerInvariant();
        bool zh = code == "zh" || code.StartsWith("zh-") || code == "ch" || code == "cn";
        string key = zh ? "ch" : "en";
        return _cache.GetOrAdd(key, _ => Build(key));
    }

    private List<ItemListEntry> Build(string localeCode)
    {
        Dictionary<string, string>? db = null;
        try { db = localeService.GetLocaleDb(localeCode); } catch { }

        var result = new List<ItemListEntry>();
        foreach (var kv in templateTable.Items)
        {
            var tpl = kv.Key;
            var t = kv.Value;
            if (string.Equals(t.Type, "Node", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(t.Properties?.Prefab?.Path)) continue;

            string name = string.Empty;
            if (db != null)
            {
                if (db.TryGetValue($"{tpl} Name", out var n) && !string.IsNullOrWhiteSpace(n)) name = n;
                else if (db.TryGetValue($"{tpl} ShortName", out var sn) && !string.IsNullOrWhiteSpace(sn)) name = sn;
            }
            if (string.IsNullOrWhiteSpace(name)) name = t.Properties?.Name ?? tpl.ToString();

            string shortName = name;
            if (db != null && db.TryGetValue($"{tpl} ShortName", out var sh) && !string.IsNullOrWhiteSpace(sh))
                shortName = sh;

            result.Add(new ItemListEntry
            {
                Tpl = tpl.ToString(),
                Name = name,
                Short = shortName,
                Cat = Categorize(tpl)
            });
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private string Categorize(MongoId tpl)
    {
        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.WEAPON)) return "weapons";
        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO) || itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO_BOX)) return "ammo";
        if (itemHelper.IsOfBaseclasses(tpl, new[]
            {
                BaseClasses.ARMOR, BaseClasses.VEST, BaseClasses.CHEST_RIG, BaseClasses.BACKPACK,
                BaseClasses.HELMET, BaseClasses.HEADWEAR, BaseClasses.FACE_COVER,
                BaseClasses.ARMORED_EQUIPMENT, BaseClasses.PLATE_CARRIER, BaseClasses.ARMOR_PLATE
            })) return "armor";
        if (itemHelper.IsOfBaseclasses(tpl, new[]
            {
                BaseClasses.MEDS, BaseClasses.MEDICAL, BaseClasses.MEDICAL_SUPPLIES,
                BaseClasses.MED_KIT, BaseClasses.DRUGS, BaseClasses.STIMULATOR
            })) return "medical";
        if (itemHelper.IsOfBaseclasses(tpl, new[]
            {
                BaseClasses.KEY, BaseClasses.KEY_MECHANICAL, BaseClasses.KEYCARD
            })) return "keys";
        if (itemHelper.IsOfBaseclasses(tpl, new[]
            {
                BaseClasses.JEWELRY, BaseClasses.ELECTRONICS, BaseClasses.INFO, BaseClasses.BATTERY
            })) return "valuables";
        return "barter";
    }
}