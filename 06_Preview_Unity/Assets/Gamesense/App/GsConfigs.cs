// GsConfigs.cs — 配置页（对应 HTML 里纯 JS 渲染的 #cfgList 那套）
// CSS 出处：index.html 305-364 行；数据与行模板：5504-5590 行
// 结构：工具条（保存 ghost / 排序下拉 150 / 创建 primary）→ 列表头（— 我的物品）→ 行列表 → 底部（市场 / 最近删除）
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsConfigs : MonoBehaviour
    {
        /// <summary>
        /// 当前配置名。插件版由实例状态决定；预览工程只有一套配置，
        /// 恒回 PlayerPrefs 里记下的名字，供 GsAutoSave / GsWindow 读取。
        /// </summary>
        public static string Cur => PlayerPrefs.GetString("gs_last_cfg", "default");

        // ---------------------------------------------------------------- 数据
        class CfgItem
        {
            public string Id, Name, Author, Mtime;
            public long Ts;
            public bool Fav, Def;
            public long DeletedAt;
        }

        readonly List<CfgItem> _items = new List<CfgItem>();
        readonly List<CfgItem> _trash = new List<CfgItem>();
        string _cur = "default";
        int _sort;      // 0 最后修改 / 1 名称 / 2 作者
        int _view;      // 0 我的物品 / 1 最近删除
        int _seq;

        // ---------------------------------------------------------------- 尺寸（CSS 逐条抄）
        const float BarH = 30f;         // .cfg-top 内控件高
        const float GapBar = 8f;
        const float SortW = 150f;       // .cfg-sort min-width:150px
        const float HeadY = 42f;        // 工具条 30 + 12
        const float HeadH = 17f;
        const float HeadPadB = 12f;     // .cfg-head padding-bottom:12px
        const float RowH = 66f;         // padding 12/14 + 名称 20 + gap 5 + meta 15
        const float RowGap = 8f;        // .cfg-list gap:8px
        const float PadX = 14f;         // .cfg-item padding:12px 14px
        const float FootH = 17f;
        const float FootBottom = 6f;    // .cfg-foot padding-bottom:6px

        float W, H;
        RectTransform _listRt;
        TextMeshProUGUI _headTx, _sortPrev, _trashTx;
        GameObject _dashGo;

        // ---------------------------------------------------------------- 文案
        static string L(string k)
        {
            bool zh = GsI18n.IsZh;
            switch (k)
            {
                case "title":         return zh ? "配置" : "Configs";
                case "myItems":       return zh ? "我的物品" : "My Items";
                case "recentDeleted": return zh ? "最近删除" : "Recently deleted";
                case "market":        return zh ? "市场" : "Market";
                case "create":        return zh ? "创建" : "Create";
                case "load":          return zh ? "加载" : "Load";
                case "save":          return zh ? "保存" : "Save";
                case "restore":       return zh ? "恢复" : "Restore";
                case "modified":      return zh ? "修改时间:" : "Modified:";
                case "author":        return zh ? "作者:" : "Author:";
                case "defaultName":   return zh ? "默认配置" : "Default";
                case "namePrefix":    return zh ? "配置" : "Config";
                case "favTag":        return zh ? "★ 收藏" : "★ Fav";
                case "none":          return zh ? "还没有配置 —— 点「创建」新建一个。" : "No configs yet — hit Create to add one.";
                case "trashEmpty":    return zh ? "最近删除是空的。" : "Recently deleted is empty.";
                case "sortModified":  return zh ? "最后修改" : "Last modified";
                case "sortName":      return zh ? "名称" : "Name";
                case "sortAuthor":    return zh ? "作者" : "Author";
                case "savedMsg":      return zh ? "配置保存成功。" : "Config successfully saved.";
                case "loadedMsg":     return zh ? "已载入：" : "Config loaded: ";
                case "createdMsg":    return zh ? "已创建：" : "Config created: ";
                case "restoredMsg":   return zh ? "已恢复：" : "Restored: ";
                case "deletedMsg":    return zh ? "已删除：" : "Deleted: ";
                case "copiedMsg":     return zh ? "已复制：" : "Duplicated: ";
                case "renamedMsg":    return zh ? "已重命名：" : "Renamed: ";
                case "miLoad":        return zh ? "加载" : "Load";
                case "miSave":        return zh ? "保存" : "Save";
                case "miCopy":        return zh ? "复制" : "Duplicate";
                case "miRename":      return zh ? "重命名" : "Rename";
                case "miFav":         return zh ? "收藏" : "Add to favourites";
                case "miUnfav":       return zh ? "取消收藏" : "Remove from favourites";
                case "miDelete":      return zh ? "删除" : "Delete";
            }
            return k;
        }

        // ---------------------------------------------------------------- 构建
        public static GameObject Build(RectTransform parent, float w, float h)
        {
            var rt = GsUI.Place(parent, "configs", 0f, 0f, w, h);
            var c = rt.gameObject.AddComponent<GsConfigs>();
            c.W = w; c.H = h;
            c.Seed();
            c.BuildUI();
            c.Render();
            return rt.gameObject;
        }

        /// 首次进入只有一条默认配置，作者记为本机用户（照 HTML 5523-5529）
        void Seed()
        {
            _items.Add(new CfgItem
            {
                Id = "default",
                Name = "default",
                Author = "best user",
                Mtime = StampNow(),
                Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Fav = false,
                Def = true
            });
            _cur = "default";
        }

        static string StampNow()
        {
            var d = DateTime.Now;
            return d.Day.ToString("00") + "." + d.Month.ToString("00") + " "
                   + d.Hour.ToString("00") + ":" + d.Minute.ToString("00");
        }

        void BuildUI()
        {
            var root = (RectTransform)transform;

            // ---------------- 工具条 ----------------
            Btn(root, "btnSave", 0f, 0f, 78f, BarH, L("save"), false, () =>
            {
                bool ok = GsConfigIO.Save(_cur);
                GsNotify.Notify(L("title"), ok ? L("savedMsg") : GsI18n.T("cfgSaveFail", "Save failed."));
            });

            float sortX = 78f + GapBar;
            var sortBox = GsUI.Panel(root, "sort", sortX, 0f, SortW, BarH, GsTheme.Field, 4, GsTheme.Border, 1f);
            _sortPrev = GsUI.TxtIn(sortBox.rectTransform, "prev", L("sortModified"), 12.5f, GsTheme.Text,
                                   TextAlignmentOptions.Left, 9f, 0f, 22f, 0f);
            GsUI.TxtIn(sortBox.rectTransform, "chev", "▾", 11f, GsTheme.TextDisabled,
                       TextAlignmentOptions.Right, 0f, 0f, 8f, 0f);
            var sPtr = GsUI.Pointer(sortBox);
            sPtr.ClickE = _ => OpenSort(sortBox.rectTransform);

            float createW = 80f;
            Btn(root, "btnCreate", W - createW, 0f, createW, BarH, L("create"), true, () =>
            {
                var it = NewItem();
                _items.Add(it);
                _cur = it.Id;
                _view = 0;
                Render();
                GsNotify.Notify(L("title"), L("createdMsg") + it.Name);
            });

            // ---------------- 列表头 ----------------
            var dashRt = GsUI.Place(root, "dash", 2f, HeadY + 8f, 11f, 1f);
            var dash = dashRt.gameObject.AddComponent<Image>();
            dash.color = new Color(1f, 1f, 1f, 0.24f);
            dash.raycastTarget = false;
            _dashGo = dashRt.gameObject;

            _headTx = GsUI.TxtIn(root, "head", L("myItems"), 12.5f, GsTheme.TextDisabled,
                                 TextAlignmentOptions.Left, 20f, HeadY, 0f, H - HeadY - HeadH);

            // ---------------- 列表 ----------------
            float listY = HeadY + HeadH + HeadPadB;
            float listH = H - listY - FootH - FootBottom - 8f;
            _listRt = GsUI.Place(root, "cfgList", 0f, listY, W, listH);

            // ---------------- 底部 ----------------
            float fy = H - FootBottom - FootH;
            var marketRt = GsUI.Place(root, "market", W * 0.5f - 92f, fy, 84f, FootH);
            var mBg = marketRt.gameObject.AddComponent<Image>();
            mBg.color = new Color(0f, 0f, 0f, 0.001f);
            var marketTx = GsUI.TxtIn(marketRt, "t", L("market"), 12.5f, GsTheme.TextDisabled,
                                      TextAlignmentOptions.Center);
            var mPtr = GsUI.Pointer(mBg);
            mPtr.ClickE = _ =>
            {
                _view = 0;
                Render();
            };
            mPtr.Enter = () => { if (_view != 0) marketTx.color = GsTheme.TextSoft; };
            mPtr.Exit = () => { if (_view != 0) marketTx.color = GsTheme.TextDisabled; };

            var trashRt = GsUI.Place(root, "trash", W * 0.5f + 8f, fy, 104f, FootH);
            _trashTx = GsUI.TxtIn(trashRt, "t", L("recentDeleted"), 12.5f, GsTheme.TextDisabled,
                                  TextAlignmentOptions.Center);
            var tBg = trashRt.gameObject.AddComponent<Image>();
            tBg.color = new Color(0f, 0f, 0f, 0.001f);
            var tPtr = GsUI.Pointer(tBg);
            tPtr.ClickE = _ =>
            {
                _view = 1;
                Render();
            };
            tPtr.Enter = () => { if (_view != 1) _trashTx.color = GsTheme.TextSoft; };
            tPtr.Exit = () => { if (_view != 1) _trashTx.color = GsTheme.TextDisabled; };
        }

        /// ghost = 透明底 + 灰描边；primary = 实心 accent
        static void Btn(Transform p, string n, float x, float y, float w, float h, string label,
                        bool primary, Action onClick)
        {
            var fill = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.03f);
            var bd = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.10f);
            var img = GsUI.Panel(p, n, x, y, w, h, fill, 4, bd, 1f);

            var tx = GsUI.TxtIn(img.rectTransform, "t", label, 12.5f,
                                primary ? Color.white : GsTheme.TextSoft, TextAlignmentOptions.Center);
            var ptr = GsUI.Pointer(img);
            ptr.ClickE = _ => onClick();

            Color baseFill = fill;
            Color hover = primary
                ? new Color(GsTheme.Accent.r + 0.06f, GsTheme.Accent.g + 0.06f, GsTheme.Accent.b + 0.06f, 1f)
                : new Color(1f, 1f, 1f, 0.07f);
            ptr.Enter = () => { img.color = hover; tx.color = Color.white; };
            ptr.Exit = () => { img.color = baseFill; if (!primary) tx.color = GsTheme.TextSoft; };
        }

        // ---------------------------------------------------------------- 排序下拉
        void OpenSort(RectTransform anchor)
        {
            var items = new List<GsOptItem>
            {
                new GsOptItem { Text = L("sortModified"), Sel = _sort == 0, Click = () => SetSort(0) },
                new GsOptItem { Text = L("sortName"),     Sel = _sort == 1, Click = () => SetSort(1) },
                new GsOptItem { Text = L("sortAuthor"),   Sel = _sort == 2, Click = () => SetSort(2) },
            };
            GsPopup.Show(anchor, items, SortW, 31f);
        }

        void SetSort(int i)
        {
            _sort = i;
            _sortPrev.text = i == 0 ? L("sortModified") : i == 1 ? L("sortName") : L("sortAuthor");
            GsPopup.Hide();
            Render();
        }

        // ---------------------------------------------------------------- 列表渲染
        void Render()
        {
            for (int i = _listRt.childCount - 1; i >= 0; i--)
                Destroy(_listRt.GetChild(i).gameObject);

            var src = _view == 1 ? new List<CfgItem>(_trash) : new List<CfgItem>(_items);
            if (_view == 1) src.Sort((a, b) => b.DeletedAt.CompareTo(a.DeletedAt));
            else if (_sort == 1) src.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            else if (_sort == 2) src.Sort((a, b) => string.Compare(a.Author, b.Author, StringComparison.Ordinal));
            else
            {
                src.Sort((a, b) =>
                {
                    int c = b.Ts.CompareTo(a.Ts);
                    if (c != 0) return c;
                    if (a.Id == _cur) return -1;
                    if (b.Id == _cur) return 1;
                    return 0;
                });
            }

            _headTx.text = _view == 1 ? L("recentDeleted") : L("myItems");
            if (_dashGo != null) _dashGo.SetActive(_view == 0);
            _trashTx.color = _view == 1 ? GsTheme.Text : GsTheme.TextDisabled;

            if (src.Count == 0)
            {
                var note = GsUI.TxtIn(_listRt, "note", _view == 1 ? L("trashEmpty") : L("none"),
                                      12f, GsTheme.TextDisabled, TextAlignmentOptions.TopLeft,
                                      2f, 4f, 0f, 0f);
                note.enableWordWrapping = true;
                return;
            }

            float y = 0f;
            for (int i = 0; i < src.Count; i++)
            {
                Row(src[i], y);
                y += RowH + RowGap;
            }
        }

        void Row(CfgItem it, float y)
        {
            bool cur = _view == 0 && _cur == it.Id;
            var rt = GsUI.Place(_listRt, "row_" + it.Id, 0f, y, W, RowH);

            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = cur
                ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.05f)
                : GsTheme.Hex("#0A0D13");
            bg.sprite = GsSprites.RoundRect(6);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var bdRt = GsUI.Fill(rt, "bd", 0f, 0f, 0f, 0f);
            var bd = bdRt.gameObject.AddComponent<Image>();
            bd.color = cur
                ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.30f)
                : new Color(1f, 1f, 1f, 0.03f);
            bd.sprite = GsSprites.RoundRect(6);
            bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;

            // 名称
            string nmText = it.Def ? L("defaultName") : it.Name;
            var nm = GsUI.TxtIn(rt, "nm", nmText, 14.5f, GsTheme.Text, TextAlignmentOptions.Left,
                                PadX, 12f, 220f, RowH - 12f - 20f);

            // 收藏标记
            if (it.Fav)
            {
                var s1 = nm.GetPreferredValues(nmText, 0f, 0f);
                var tag = GsUI.Panel(rt, "fav", PadX + Mathf.Ceil(s1.x) + 8f, 14f, 44f, 15f,
                                     new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.10f),
                                     3, new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.40f), 1f);
                GsUI.TxtIn(tag.rectTransform, "t", L("favTag"), 10.5f, GsTheme.Accent, TextAlignmentOptions.Center);
            }

            // meta：修改时间 / 作者
            var meta = GsUI.TxtIn(rt, "meta", "", 11.5f, new Color(1f, 1f, 1f, 0.40f),
                                  TextAlignmentOptions.Left, PadX, 37f, 220f, RowH - 37f - 15f);
            meta.richText = true;
            string acc = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.Accent);
            string soft = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.TextSoft);
            meta.text = "<color=" + acc + ">" + L("modified") + "</color> <color=" + soft + ">" + it.Mtime + "</b></color>"
                        + "    <color=" + acc + ">" + L("author") + "</color> <color=" + soft + ">" + it.Author + "</color>";

            float rx = W - PadX;

            if (_view == 1)
            {
                rx -= 70f;
                Btn(rt, "restore", rx, (RowH - 30f) * 0.5f, 70f, 30f, L("restore"), false, () =>
                {
                    _trash.Remove(it);
                    it.DeletedAt = 0;
                    _items.Add(it);
                    Render();
                    GsNotify.Notify(L("title"), L("restoredMsg") + (it.Def ? L("defaultName") : it.Name));
                });
                return;
            }

            // ··· 行内菜单 28×26
            rx -= 28f;
            var moreRt = GsUI.Place(rt, "more", rx, (RowH - 26f) * 0.5f, 28f, 26f);
            var moreBg = moreRt.gameObject.AddComponent<Image>();
            moreBg.color = new Color(1f, 1f, 1f, 0.001f);
            for (int d = -1; d <= 1; d++)
            {
                var dot = GsUI.Place(moreRt, "d" + d, 14.5f + d * 7f, 12f, 3f, 3f);
                var dotImg = dot.gameObject.AddComponent<Image>();
                dotImg.color = GsTheme.TextDisabled;
                dotImg.raycastTarget = false;
            }
            var mPtr = GsUI.Pointer(moreBg);
            mPtr.ClickE = _ => OpenRowMenu(moreRt, it);
            mPtr.Enter = () => moreBg.color = new Color(1f, 1f, 1f, 0.06f);
            mPtr.Exit = () => moreBg.color = new Color(1f, 1f, 1f, 0.001f);

            // 加载 / 保存
            float bw = 84f;
            rx -= 10f + bw;
            if (cur)
            {
                Btn(rt, "save", rx, (RowH - 30f) * 0.5f, bw, 30f, L("save"), false,
                    () =>
                    {
                        bool ok = GsConfigIO.Save(it.Id);
                        GsNotify.Notify(L("title"), ok ? L("savedMsg") : GsI18n.T("cfgSaveFail", "Save failed."));
                    });
            }
            else
            {
                Btn(rt, "load", rx, (RowH - 30f) * 0.5f, bw, 30f, L("load"), true, () =>
                {
                    _cur = it.Id;
                    Render();
                    GsNotify.Notify(L("title"), L("loadedMsg") + (it.Def ? L("defaultName") : it.Name));
                });
            }
        }

        // ---------------------------------------------------------------- 行内 ··· 菜单
        void OpenRowMenu(RectTransform anchor, CfgItem it)
        {
            var items = new List<GsOptItem>();

            if (_cur != it.Id)
                items.Add(new GsOptItem { Text = L("miLoad"), Click = () =>
                {
                    _cur = it.Id; Render();
                    GsNotify.Notify(L("title"), L("loadedMsg") + (it.Def ? L("defaultName") : it.Name));
                } });
            else
                items.Add(new GsOptItem { Text = L("miSave"), Click = () =>
                    GsNotify.Notify(L("title"), L("savedMsg")) });

            items.Add(new GsOptItem { Text = L("miCopy"), Click = () => Dup(it) });
            items.Add(new GsOptItem { Text = L("miRename"), Click = () => Rename(it) });
            items.Add(new GsOptItem
            {
                Text = it.Fav ? L("miUnfav") : L("miFav"),
                Click = () => { it.Fav = !it.Fav; Render(); }
            });
            if (!it.Def)
                items.Add(new GsOptItem
                {
                    Text = L("miDelete"),
                    Click = () => Del(it)
                });

            GsPopup.Show(anchor, items, 158f, 32f);
        }

        void Dup(CfgItem it)
        {
            var c = new CfgItem
            {
                Id = NewId(),
                Name = it.Name + " copy",
                Author = it.Author,
                Mtime = StampNow(),
                Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Fav = false,
                Def = false
            };
            _items.Add(c);
            Render();
            GsNotify.Notify(L("title"), L("copiedMsg") + c.Name);
        }

        void Rename(CfgItem it)
        {
            if (it.Def) return;
            it.Name = NextName();
            it.Mtime = StampNow();
            it.Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Render();
            GsNotify.Notify(L("title"), L("renamedMsg") + it.Name);
        }

        void Del(CfgItem it)
        {
            if (it.Def) return;
            _items.Remove(it);
            it.DeletedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _trash.Add(it);
            if (_cur == it.Id && _items.Count > 0) _cur = _items[0].Id;
            Render();
            GsNotify.Notify(L("title"), L("deletedMsg") + it.Name);
        }

        // ---------------------------------------------------------------- 工具
        string NewId() => "c" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString("x") + "_" + (++_seq);

        CfgItem NewItem() => new CfgItem
        {
            Id = NewId(),
            Name = NextName(),
            Author = "best user",
            Mtime = StampNow(),
            Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Fav = false,
            Def = false
        };

        string NextName()
        {
            var used = new HashSet<string>();
            foreach (var i in _items) used.Add(i.Name);
            int n = 1;
            while (used.Contains(L("namePrefix") + " " + n)) n++;
            return L("namePrefix") + " " + n;
        }

        /// 语言切换后由 GsWindow 重建，这里留一个显式刷新入口
        public void RefreshLang()
        {
            _sortPrev.text = _sort == 0 ? L("sortModified") : _sort == 1 ? L("sortName") : L("sortAuthor");
            Render();
        }
    }
}
