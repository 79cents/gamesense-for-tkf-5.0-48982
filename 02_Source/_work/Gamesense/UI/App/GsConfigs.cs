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
                case "modified":      return zh ? "最后修改:" : "Modified:";
                case "author":        return zh ? "创建者:" : "Creator:";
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
                case "renameTitle":   return zh ? "重命名配置" : "Rename config";
                case "renamePh":      return zh ? "输入新的配置名称…" : "Enter a new config name…";
                case "renameOk":      return zh ? "确认" : "Confirm";
                case "cancel":        return zh ? "取消" : "Cancel";
                case "renameEmpty":   return zh ? "名称不能为空。" : "Name cannot be empty.";
                case "renameExists":  return zh ? "同名配置已存在，请换一个名字。" : "A config with that name already exists.";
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

        /// 打开配置页时按磁盘现状建立列表：%APPDATA%\Gamesense\cfg 里有谁，这里就显示谁。
        /// 原来这里只硬塞一条 default、其余全靠 _items.Add，结果新建的条目只活在内存里，
        /// 玩家去文件夹看是空的，重启列表也回原样。
        void Seed()
        {
            var names = GsConfigIO.List();
            for (int i = 0; i < names.Count; i++) _items.Add(MakeItem(names[i]));
            bool hasDef = false;
            for (int i = 0; i < _items.Count; i++) if (_items[i].Def) { hasDef = true; break; }
            // 一份 cfg 都没有时才摆 default 占位；默认配置被改名后不要又冒出一行假默认
            if (!hasDef && _items.Count == 0) _items.Insert(0, MakeItem(GsConfigIO.DefaultName));
            // 保持「当前用的是哪份」：启动时 GsBootstrap 已经把 gs_last_cfg 写进 Cur，
            // 这里如果无脑取 _items[0] 会把它冲掉，顶栏保存就会落到另一份文件上。
            _cur = _items[0].Id;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Id == Cur) { _cur = Cur; break; }
            Cur = _cur;
        }

        CfgItem MakeItem(string id)
        {
            bool def = id == GsConfigIO.DefaultName;
            var it = new CfgItem
            {
                Id = id,
                Name = def ? GsConfigIO.DefaultName : id,   // Id 就是文件名，显示名直接用它
                Fav = false,
                Def = def
            };
            ApplyMeta(it);
            return it;
        }

        /// <summary>从磁盘刷新创建者与最后修改时间（不覆盖收藏 / 选中状态）。</summary>
        void ApplyMeta(CfgItem it)
        {
            if (it == null) return;
            string au; DateTime mt;
            GsConfigIO.ReadMeta(it.Id, out au, out mt);
            it.Author = au;
            it.Mtime = GsUser.FmtTime(mt);
            try { it.Ts = new DateTimeOffset(mt).ToUnixTimeMilliseconds(); }
            catch { it.Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        }

        /// <summary>顶栏「保存」要写哪一份 —— 存当前在配置页选中的那个。</summary>
        public static string Cur = GsConfigIO.DefaultName;

        void BuildUI()
        {
            var root = (RectTransform)transform;

            // ---------------- 工具条 ----------------
            Btn(root, "btnSave", 0f, 0f, 78f, BarH, L("save"), false, () =>
            {
                bool ok = GsConfigIO.Save(GsConfigs.Cur);
                if (ok)
                {
                    PlayerPrefs.SetString("gs_last_cfg", GsConfigs.Cur); PlayerPrefs.Save();
                    for (int i = 0; i < _items.Count; i++)
                        if (_items[i].Id == _cur) { ApplyMeta(_items[i]); break; }
                    Render();
                }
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
                // 建完立刻落盘。新建只是个文件头 + 当前界面状态，
                // 不写下去的话这个条目只活在内存，文件夹里啥也没有，重启就没了。
                if (!GsConfigIO.Save(it.Id))
                {
                    GsNotify.Notify(L("title"), GsI18n.T("cfgSaveFail", "Save failed."));
                    return;
                }
                ApplyMeta(it);      // 创建者 / 文件最后修改时间以刚落盘的文件为准
                _items.Add(it);
                _cur = it.Id;
                Cur = _cur;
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

            // 名称（点名字文字也能直接改名）
            string nmText = it.Def ? L("defaultName") : it.Name;
            var nm = GsUI.TxtIn(rt, "nm", nmText, 14.5f, GsTheme.Text, TextAlignmentOptions.Left,
                                PadX, 10f, 220f, RowH - 10f - 21f);
            if (_view == 0)
            {
                nm.raycastTarget = true;
                var nmPtr = GsUI.Pointer(nm);
                nmPtr.ClickE = _ => Rename(it);
                nmPtr.Enter = () => { if (nm != null) nm.color = GsTheme.AccentHi; };
                nmPtr.Exit = () => { if (nm != null) nm.color = GsTheme.Text; };
            }

            // 收藏标记
            if (it.Fav)
            {
                var s1 = nm.GetPreferredValues(nmText, 0f, 0f);
                var tag = GsUI.Panel(rt, "fav", PadX + Mathf.Ceil(s1.x) + 8f, 14f, 44f, 15f,
                                     new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.10f),
                                     3, new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.40f), 1f);
                GsUI.TxtIn(tag.rectTransform, "t", L("favTag"), 10.5f, GsTheme.Accent, TextAlignmentOptions.Center);
            }

            // meta：创建者 / 最后修改时间。
            // TxtIn 最后四个参数是左/上/右/下内边距：顶部 35 起、高度给足 18px，
            // 之前高度只剩 15px 被 TMP 的 Ellipsis 判定放不下整行，直接整行不显示。
            var meta = GsUI.TxtIn(rt, "meta", "", 11.5f, new Color(1f, 1f, 1f, 0.55f),
                                  TextAlignmentOptions.Left, PadX, 34f, 220f, RowH - 34f - 20f);
            meta.richText = true;
            meta.overflowMode = TextOverflowModes.Ellipsis;
            string acc = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.Accent);
            string soft = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.TextSoft);
            meta.text = "<color=" + acc + ">" + L("author") + "</color> <color=" + soft + ">" + Esc(it.Author) + "</color>"
                        + "    <color=" + acc + ">" + L("modified") + "</color> <color=" + soft + ">" + Esc(it.Mtime) + "</color>";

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
                    () => SaveCfg(it));
            }
            else
            {
                Btn(rt, "load", rx, (RowH - 30f) * 0.5f, bw, 30f, L("load"), true, () => LoadCfg(it));
            }
        }

        // ---------------------------------------------------------------- 行内 ··· 菜单
        void OpenRowMenu(RectTransform anchor, CfgItem it)
        {
            var items = new List<GsOptItem>();

            if (_cur != it.Id)
                items.Add(new GsOptItem { Text = L("miLoad"), Click = () => LoadCfg(it) });
            else
                items.Add(new GsOptItem { Text = L("miSave"), Click = () => SaveCfg(it) });

            items.Add(new GsOptItem { Text = L("miCopy"), Click = () => { GsPopup.Hide(); Dup(it); } });
            items.Add(new GsOptItem { Text = L("miRename"), Click = () => { GsPopup.HideNow(); Rename(it); } });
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
            var nm = (it.Def ? L("defaultName") : it.Name) + " copy";
            var c = new CfgItem
            {
                Id = GsConfigIO.SafeName(nm),
                Name = nm,
                Fav = false,
                Def = false
            };
            // 复制出来的是一份真实文件，内容是「此刻界面上的状态」（Save 走的是当前控件值，
            // 不是 it 对应的那份磁盘内容 —— 和 NL 的 Duplicate 行为一致）；
            // 新文件的创建者记当前用户名，修改时间按刚写的文件算。
            if (!GsConfigIO.Save(c.Id))
            {
                GsNotify.Notify(L("title"), GsI18n.T("cfgSaveFail", "Save failed."));
                return;
            }
            ApplyMeta(c);
            _items.Add(c);
            Render();
            GsNotify.Notify(L("title"), L("copiedMsg") + c.Name);
        }

        void Rename(CfgItem it)
        {
            string shown = it.Def ? L("defaultName") : it.Name;
            GsPrompt.ShowOnMain(L("renameTitle"), shown,
                L("renameOk"), L("cancel"), L("renamePh"), nm =>
                {
                    nm = (nm ?? "").Trim();
                    if (nm.Length == 0)
                    {
                        GsNotify.Notify(L("title"), L("renameEmpty"));
                        return;
                    }
                    if (nm == shown) return;      // 没改就不动
                    var oldId = it.Id;
                    var newId = GsConfigIO.SafeName(nm);
                    // 只改了大小写 / 首尾空白之类，磁盘文件名不变，只更新显示名
                    if (string.Equals(newId, oldId, StringComparison.OrdinalIgnoreCase))
                    {
                        it.Name = nm;
                        Render();
                        return;
                    }
                    if (GsConfigIO.Exists(newId))
                    {
                        GsNotify.Notify(L("title"), L("renameExists"));
                        return;
                    }
                    // 文件名跟着改（default 也允许改），否则界面上叫新名字，磁盘上还是老名字，两边对不上
                    if (!GsConfigIO.Rename(oldId, newId))
                    {
                        GsNotify.Notify(L("title"), GsI18n.T("cfgRenameFail", "Rename failed."));
                        return;
                    }
                    it.Id = newId;
                    it.Name = nm;
                    it.Def = newId == GsConfigIO.DefaultName;
                    ApplyMeta(it);      // 改名不改文件修改时间；创建者沿用文件头
                    if (_cur == oldId)
                    {
                        _cur = newId;
                        Cur = newId;
                        PlayerPrefs.SetString("gs_last_cfg", newId);
                        PlayerPrefs.Save();
                    }
                    Render();
                    GsNotify.Notify(L("title"), L("renamedMsg") + (it.Def ? L("defaultName") : it.Name));
                });
        }

        void Del(CfgItem it)
        {
            if (it.Def) return;
            if (!GsConfigIO.Delete(it.Id))
            {
                GsNotify.Notify(L("title"), GsI18n.T("cfgDeleteFail", "Delete failed."));
                return;
            }
            _items.Remove(it);
            it.DeletedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _trash.Add(it);
            if (_items.Count == 0)
            {
                var ph = MakeItem(GsConfigIO.DefaultName);
                _items.Add(ph);
                _cur = ph.Id;
                Cur = _cur;
            }
            else if (_cur == it.Id) { _cur = _items[0].Id; Cur = _cur; }
            Render();
            GsNotify.Notify(L("title"), L("deletedMsg") + it.Name);
        }

        /// <summary>
        /// 存盘 + 记住「这就是上次用的那份」。
        /// 右键菜单里的「保存」原来只弹一句「配置保存成功」，GsConfigIO.Save 压根没调 —— 假的。
        /// </summary>
        void SaveCfg(CfgItem it)
        {
            bool ok = GsConfigIO.Save(it.Id);
            if (ok)
            {
                ApplyMeta(it);
                _cur = it.Id;
                Cur = it.Id;
                PlayerPrefs.SetString("gs_last_cfg", it.Id);
                PlayerPrefs.Save();
                Render();
            }
            GsNotify.Notify(L("title"), ok ? L("savedMsg") : GsI18n.T("cfgSaveFail", "Save failed."));
        }

        /// <summary>
        /// 把这份 cfg 真正套到界面上。
        /// 原来行内「加载」和右键「加载」都只做了 _cur = it.Id + Render()，
        /// GsConfigIO.Load 压根没调 —— 弹了「已载入：xxx」，开关滑条一个都没变。
        /// 控件是照 RowDef 的初值建的，所以 Load 写完 RowDef 之后必须 RebuildAll 才看得见。
        /// </summary>
        void LoadCfg(CfgItem it)
        {
            _cur = it.Id;
            Cur = it.Id;
            int n = GsConfigIO.Load(it.Id);
            if (GsWindow.Instance != null) GsWindow.Instance.RebuildAll();
            Render();
            PlayerPrefs.SetString("gs_last_cfg", it.Id);
            PlayerPrefs.Save();
            Debug.Log("[Gamesense] 载入配置 " + it.Id + "：" + n + " 项生效");
            GsNotify.Notify(L("title"), L("loadedMsg") + (it.Def ? L("defaultName") : it.Name));
        }

        // ---------------------------------------------------------------- 工具
        string NewId() => "c" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString("x") + "_" + (++_seq);

        CfgItem NewItem()
        {
            // Id 现在直接取显示名洗出来的结果：文件叫「配置 1.cfg」，玩家在资源管理器里认得出
            var nm = NextName();
            var it = new CfgItem
            {
                Id = GsConfigIO.SafeName(nm),
                Name = nm,
                Fav = false,
                Def = false
            };
            it.Author = GsUser.Name;
            it.Mtime = GsUser.FmtTime(DateTime.Now);
            it.Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return it;
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        string NextName()
        {
            var used = new HashSet<string>();
            foreach (var i in _items) used.Add(i.Name);
            int n = 1;
            while (used.Contains(L("namePrefix") + " " + n)) n++;
            return L("namePrefix") + " " + n;
        }

        /// <summary>重新扫一遍 cfg 目录：外部新增/删除、保存后的修改时间都靠这里回到界面。</summary>
        public void RefreshFromDisk()
        {
            if (_listRt == null) return;
            _items.Clear();
            var names = GsConfigIO.List();
            for (int i = 0; i < names.Count; i++) _items.Add(MakeItem(names[i]));
            bool hasDef = false;
            for (int i = 0; i < _items.Count; i++) if (_items[i].Def) { hasDef = true; break; }
            if (!hasDef && _items.Count == 0) _items.Insert(0, MakeItem(GsConfigIO.DefaultName));

            bool found = false;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Id == Cur) { _cur = Cur; found = true; break; }
            if (!found && _items.Count > 0) { _cur = _items[0].Id; Cur = _cur; }
            Render();
        }

        /// <summary>语言切换后由 GsWindow 重建，这里留一个显式刷新入口</summary>
        public void RefreshLang()
        {
            _sortPrev.text = _sort == 0 ? L("sortModified") : _sort == 1 ? L("sortName") : L("sortAuthor");
            Render();
        }
    }
}
