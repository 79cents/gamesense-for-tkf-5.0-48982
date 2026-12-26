using System.Collections.Concurrent;
using IOPath = System.IO.Path;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class ItemCatalogService(
    TemplateTable templateTable,
    LocaleService localeService)
{
    private const string OtherCategoryId = "__other__";
    private readonly ConcurrentDictionary<string, ItemCatalogView> _cache = new();

    public ItemCatalogView GetCatalog(string? lang)
    {
        string code = (lang ?? "").Trim().ToLowerInvariant();
        bool zh = code == "zh" || code.StartsWith("zh-") || code == "ch" || code == "cn";
        string key = zh ? "ch" : "en";
        return _cache.GetOrAdd(key, _ => Build(key, zh));
    }

    private ItemCatalogView Build(string localeCode, bool zh)
    {
        Dictionary<string, string>? db = null;
        try { db = localeService.GetLocaleDb(localeCode); } catch { }

        string Loc(string key)
        {
            if (db != null && db.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
            return "";
        }

        // ---------- 手册分类树：直接使用 SPT 的 handbook 数据（和游戏内跳蚤分类同源） ----------
        var handbook = templateTable.Handbook;
        var handbookCategories = handbook?.Categories ?? new List<HandbookCategory>();
        var handbookItems = handbook?.Items ?? new List<HandbookItem>();

        var catById = new Dictionary<string, HandbookCategory>(StringComparer.Ordinal);
        foreach (var c in handbookCategories)
        {
            string id = c.Id.ToString();
            if (!string.IsNullOrEmpty(id)) catById[id] = c;
        }

        var nameById = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in catById)
        {
            string name = CleanCatName(Loc(kv.Key));
            if (name.Length == 0) name = CleanCatName(Loc(kv.Key + " Name"));
            if (name.Length > 0) nameById[kv.Key] = name;
        }

        static long OrderOf(string? s) => long.TryParse(s, out var n) ? n : 0L;

        var childMap = new Dictionary<string, List<HandbookCategory>>(StringComparer.Ordinal);
        var roots = new List<HandbookCategory>();
        foreach (var c in catById.Values)
        {
            string id = c.Id.ToString();
            if (!nameById.ContainsKey(id)) continue;
            string pid = c.ParentId?.ToString() ?? "";
            if (pid.Length > 0 && nameById.ContainsKey(pid))
            {
                if (!childMap.TryGetValue(pid, out var list))
                {
                    list = new List<HandbookCategory>();
                    childMap[pid] = list;
                }
                list.Add(c);
            }
            else
            {
                roots.Add(c);
            }
        }
        // 根分类按 Order 从大到小（武器→武器零件→弹药→装备…），子分类按从小到大
        roots.Sort((a, b) => OrderOf(b.Order).CompareTo(OrderOf(a.Order)));
        foreach (var list in childMap.Values)
            list.Sort((a, b) => OrderOf(a.Order).CompareTo(OrderOf(b.Order)));

        var hbParent = new Dictionary<string, string>(StringComparer.Ordinal);
        var hbPrice = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var hi in handbookItems)
        {
            string id = hi.Id.ToString();
            if (string.IsNullOrEmpty(id)) continue;
            hbParent[id] = hi.ParentId.ToString();
            hbPrice[id] = hi.Price ?? 0d;
        }

        // ---------- 物品目录（与旧版一致：非 Node 且 Prefab 有路径） ----------
        var result = new List<ItemListEntry>();
        foreach (var kv in templateTable.Items)
        {
            var tpl = kv.Key;
            var t = kv.Value;
            if (string.Equals(t.Type, "Node", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(t.Properties?.Prefab?.Path)) continue;

            string tplId = tpl.ToString();
            string name = Loc(tplId + " Name");
            if (name.Length == 0) name = Loc(tplId + " ShortName");
            if (name.Length == 0) name = t.Properties?.Name ?? tplId;

            string shortName = name;
            string sn = Loc(tplId + " ShortName");
            if (sn.Length > 0) shortName = sn;

            string catId = OtherCategoryId;
            if (hbParent.TryGetValue(tplId, out var hbCat) && nameById.ContainsKey(hbCat))
                catId = hbCat;

            result.Add(new ItemListEntry
            {
                Tpl = tplId,
                Name = name,
                Short = shortName,
                Cat = catId,
                W = Math.Max(1, t.Properties?.Width ?? 1),
                H = Math.Max(1, t.Properties?.Height ?? 1),
                Price = hbPrice.TryGetValue(tplId, out var pr) ? pr : 0d
            });
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        // ---------- 递归统计每个分类下的物品数量（包含所有子分类） ----------
        var direct = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var it in result)
            direct[it.Cat] = direct.GetValueOrDefault(it.Cat) + 1;

        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        int CountOf(string id, int depth)
        {
            if (depth > 12) return 0;
            if (totals.TryGetValue(id, out var cached)) return cached;
            int n = direct.GetValueOrDefault(id);
            if (childMap.TryGetValue(id, out var kids))
            {
                foreach (var kid in kids) n += CountOf(kid.Id.ToString(), depth + 1);
            }
            totals[id] = n;
            return n;
        }

        var catOut = new List<ItemCategoryEntry>();
        void Emit(HandbookCategory c, string parentId, int depth)
        {
            if (depth > 12) return;
            string id = c.Id.ToString();
            int cnt = CountOf(id, 0);
            if (cnt <= 0) return; // 空分类不显示，避免左侧树出现一堆 0 项节点
            catOut.Add(new ItemCategoryEntry
            {
                Id = id,
                Parent = parentId,
                Name = nameById[id],
                Icon = c.Icon ?? "",
                Count = cnt
            });
            if (!childMap.TryGetValue(id, out var kids)) return;
            foreach (var kid in kids) Emit(kid, id, depth + 1);
        }
        foreach (var r in roots) Emit(r, "", 0);

        int otherCount = direct.GetValueOrDefault(OtherCategoryId);
        if (otherCount > 0)
        {
            catOut.Add(new ItemCategoryEntry
            {
                Id = OtherCategoryId,
                Parent = "",
                Name = zh ? "其他" : "Other",
                Icon = "",
                Count = otherCount
            });
        }

        // ---------- 分类图标：读取 SPT 本地 handbook PNG，转成 base64 交给客户端 ----------
        var icons = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in catOut)
        {
            if (string.IsNullOrWhiteSpace(c.Icon) || icons.ContainsKey(c.Icon)) continue;
            string? b64 = ReadIconBase64(c.Icon);
            if (!string.IsNullOrEmpty(b64)) icons[c.Icon] = b64;
        }

        return new ItemCatalogView
        {
            Items = result,
            Categories = catOut,
            Icons = icons
        };
    }

    private static string CleanCatName(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        // SPT 5.0 部分分类名带 "[!]" 标记，界面上没必要显示
        return s.Replace("[!]", "").Trim();
    }

    private static string? ReadIconBase64(string icon)
    {
        try
        {
            string raw = icon.Replace('\\', '/').Trim();
            string rel = raw.TrimStart('/');
            string relNoFiles = rel.StartsWith("files/", StringComparison.OrdinalIgnoreCase)
                ? rel.Substring(6)
                : rel;

            foreach (var root in GetRootCandidates())
            {
                var paths = new[]
                {
                    IOPath.Combine(root, "user", "sptappdata", rel.Replace('/', IOPath.DirectorySeparatorChar)),
                    IOPath.Combine(root, "SPT_Data", "images", relNoFiles.Replace('/', IOPath.DirectorySeparatorChar)),
                    IOPath.Combine(root, "images", relNoFiles.Replace('/', IOPath.DirectorySeparatorChar))
                };
                foreach (var p in paths)
                {
                    if (!File.Exists(p)) continue;
                    return Convert.ToBase64String(File.ReadAllBytes(p));
                }
            }
        }
        catch
        {
            // 图标读取失败不影响物品目录本身，客户端没有图标会自动留空
        }
        return null;
    }

    private static IEnumerable<string> GetRootCandidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dirs = new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
        foreach (var d in dirs)
        {
            if (string.IsNullOrWhiteSpace(d)) continue;
            string full;
            try { full = IOPath.GetFullPath(d); } catch { continue; }
            if (seen.Add(full)) yield return full;
        }
    }
}