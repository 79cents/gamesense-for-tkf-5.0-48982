// GsScripts.cs — JS 加载器页面（仿配置页布局）
//
// 位置：侧栏「杂项」与「配置」之间。顶部工具条（打开目录 / 重载全部 / 新建脚本）+ 脚本列表：
// 每行显示自定义名称、作者/版本/文件名、运行状态标签；右侧「启用/停用/重试」按钮 + 「…」菜单
// （重载 / 重命名 / 删除）。逻辑全部走 GsScriptManager，本类只负责界面。
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsScripts : MonoBehaviour
    {
        const float BarH = 30f;
        const float GapBar = 8f;
        const float HeadY = 42f;
        const float HeadH = 17f;
        const float HeadPadB = 12f;
        const float RowH = 66f;
        const float RowGap = 8f;
        const float PadX = 14f;
        const float FootH = 17f;
        const float FootBottom = 6f;

        float W, H;
        RectTransform _listRt;
        TextMeshProUGUI _headTx, _footTx;
        GameObject _dashGo;
        int _lastRev = -1;

        // ------------------------------------------------------------------ 文案
        static string L(string k)
        {
            bool zh = GsI18n.IsZh;
            switch (k)
            {
                case "tab":        return zh ? "JS 加载器" : "JS Loader";
                case "openDir":    return zh ? "打开目录" : "Open folder";
                case "reloadAll":  return zh ? "重载全部" : "Reload all";
                case "newScript":  return zh ? "新建脚本" : "New script";
                case "installed":  return zh ? "已安装脚本" : "Installed scripts";
                case "running":    return zh ? "运行中" : "Running";
                case "stopped":    return zh ? "已停用" : "Disabled";
                case "failed":     return zh ? "加载失败" : "Failed";
                case "enable":     return zh ? "启用" : "Enable";
                case "disable":    return zh ? "停用" : "Disable";
                case "retry":      return zh ? "重试" : "Retry";
                case "author":     return zh ? "作者:" : "Author:";
                case "modified":   return zh ? "最后修改:" : "Modified:";
                case "version":    return zh ? "版本:" : "Version:";
                case "file":       return zh ? "文件:" : "File:";
                case "error":      return zh ? "错误:" : "Error:";
                case "miReload":   return zh ? "重载" : "Reload";
                case "miRename":   return zh ? "重命名" : "Rename";
                case "miFolder":   return zh ? "打开脚本目录" : "Open script folder";
                case "miDelete":   return zh ? "删除" : "Delete";
                case "renameTitle":return zh ? "重命名脚本" : "Rename script";
                case "renamePh":   return zh ? "输入显示名称（留空恢复默认）" : "Display name (empty = default)";
                case "ok":         return zh ? "确认" : "Confirm";
                case "cancel":     return zh ? "取消" : "Cancel";
                case "empty":      return zh ? "还没有脚本 —— 点「新建脚本」，或把 .js 文件放进脚本目录。" : "No scripts yet — hit New script, or drop a .js file into the script folder.";
                case "emptySub":   return zh ? "脚本只能通过安全接口读取游戏数据、绘制屏幕与保存自己的配置，不能访问电脑上的文件或网络。" : "Scripts can only read game data, draw on screen and keep their own storage; no file or network access.";
                case "foot":       return zh ? "脚本目录: " : "Script folder: ";
                case "created":    return zh ? "已创建脚本：" : "Script created: ";
                case "createFail": return zh ? "创建脚本失败，详见日志。" : "Failed to create script, see log.";
                case "deleted":    return zh ? "已删除脚本：" : "Script deleted: ";
                case "deleteFail": return zh ? "删除脚本失败，详见日志。" : "Failed to delete script, see log.";
                case "renamed":    return zh ? "已重命名为：" : "Renamed to: ";
                case "nameReset":  return zh ? "已恢复默认名称。" : "Default name restored.";
                case "reloaded":   return zh ? "已重载脚本：" : "Reloaded: ";
                case "reloadedAll":return zh ? "已重载全部脚本。" : "All scripts reloaded.";
                case "dirOpened":  return zh ? "已打开脚本文件夹。" : "Script folder opened.";
                case "dirFail":    return zh ? "打开脚本文件夹失败，详见日志。" : "Failed to open script folder, see log.";
                case "title":      return zh ? "JS 加载器" : "JS Loader";
            }
            return k;
        }

        // ------------------------------------------------------------------ 构建
        public static GameObject Build(RectTransform parent, float w, float h)
        {
            var rt = GsUI.Place(parent, "scripts", 0f, 0f, w, h);
            var c = rt.gameObject.AddComponent<GsScripts>();
            c.W = w; c.H = h;
            c.BuildUI();
            c.Render();
            return rt.gameObject;
        }

        void BuildUI()
        {
            var root = (RectTransform)transform;

            // ---------------- 工具条 ----------------
            Btn(root, "btnOpen", 0f, 0f, 96f, BarH, L("openDir"), false, () =>
            {
                bool ok = GsScriptManager.OpenFolder();
                GsNotify.Notify(L("title"), ok ? L("dirOpened") : L("dirFail"), 2f);
            });

            Btn(root, "btnReloadAll", 96f + GapBar, 0f, 86f, BarH, L("reloadAll"), false, () =>
            {
                GsScriptManager.ReloadAll();
                Render();
                int fail = 0;
                for (int i = 0; i < GsScriptManager.Entries.Count; i++)
                    if (!string.IsNullOrEmpty(GsScriptManager.Entries[i].Error)) fail++;
                GsNotify.Notify(L("title"), L("reloadedAll") + (fail > 0 ? " " + L("failed") + " " + fail : ""), 2.4f);
            });

            float createW = 88f;
            Btn(root, "btnNew", W - createW, 0f, createW, BarH, L("newScript"), true, () =>
            {
                var e = GsScriptManager.CreateNewScript();
                Render();
                if (e == null)
                {
                    GsNotify.Notify(L("title"), L("createFail"));
                    return;
                }
                var tip = GsI18n.IsZh
                    ? "已创建 " + e.FileName + "，点「打开目录」编辑后点重载。"
                    : "Created " + e.FileName + " — edit it in the folder, then reload.";
                GsNotify.Notify(L("title"), tip, 3.2f);
            });

            // ---------------- 列表头 ----------------
            var dashRt = GsUI.Place(root, "dash", 2f, HeadY + 8f, 11f, 1f);
            var dash = dashRt.gameObject.AddComponent<Image>();
            dash.color = new Color(1f, 1f, 1f, 0.24f);
            dash.raycastTarget = false;
            _dashGo = dashRt.gameObject;

            _headTx = GsUI.TxtIn(root, "head", L("installed"), 12.5f, GsTheme.TextDisabled,
                                 TextAlignmentOptions.Left, 20f, HeadY, 0f, H - HeadY - HeadH);

            // ---------------- 列表 ----------------
            float listY = HeadY + HeadH + HeadPadB;
            float listH = H - listY - FootH - FootBottom - 8f;
            _listRt = GsUI.Place(root, "scriptList", 0f, listY, W, listH);

            // ---------------- 底部说明 ----------------
            float fy = H - FootBottom - FootH;
            _footTx = GsUI.TxtIn(root, "foot", "", 11.5f, GsTheme.TextDisabled,
                                 TextAlignmentOptions.Left, 2f, fy, 0f, FootBottom);
            _footTx.overflowMode = TextOverflowModes.Ellipsis;
            _footTx.raycastTarget = true;
            var fPtr = GsUI.Pointer(_footTx);
            fPtr.ClickE = _ => GsScriptManager.OpenFolder();
        }

        static void Btn(Transform p, string n, float x, float y, float w, float h, string label,
                        bool primary, Action onClick)
        {
            var fill = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.03f);
            var bd = primary ? GsTheme.Accent : new Color(1f, 1f, 1f, 0.10f);
            var img = GsUI.Panel(p, n, x, y, w, h, fill, 4, bd, 1f);

            var tx = GsUI.TxtIn(img.rectTransform, "t", label, 12.5f,
                                primary ? Color.white : GsTheme.TextSoft, TextAlignmentOptions.Center);
            tx.enableWordWrapping = false;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            var ptr = GsUI.Pointer(img);
            ptr.ClickE = _ => onClick();

            Color baseFill = fill;
            Color hover = primary
                ? new Color(GsTheme.Accent.r + 0.06f, GsTheme.Accent.g + 0.06f, GsTheme.Accent.b + 0.06f, 1f)
                : new Color(1f, 1f, 1f, 0.07f);
            ptr.Enter = () => { img.color = hover; tx.color = Color.white; };
            ptr.Exit = () => { img.color = baseFill; if (!primary) tx.color = GsTheme.TextSoft; };
        }

        // ------------------------------------------------------------------ 刷新
        public void RefreshFromDisk()
        {
            if (GsScriptManager.Initialized) GsScriptManager.Sync();
            Render();
        }

        void OnEnable()
        {
            _lastRev = GsScriptManager.Revision;
        }

        void Update()
        {
            if (!GsScriptManager.Initialized) return;
            if (_lastRev == GsScriptManager.Revision) return;
            _lastRev = GsScriptManager.Revision;
            Render();
        }

        // ------------------------------------------------------------------ 渲染
        void Render()
        {
            if (_listRt == null) return;
            _lastRev = GsScriptManager.Revision;
            for (int i = _listRt.childCount - 1; i >= 0; i--)
                Destroy(_listRt.GetChild(i).gameObject);

            var src = new List<ScriptEntry>(GsScriptManager.Entries);
            // 运行中的排前面，其次按显示名排序，方便玩家展示当前生效的脚本
            src.Sort((a, b) =>
            {
                int c = (b.Running ? 1 : 0).CompareTo(a.Running ? 1 : 0);
                if (c != 0) return c;
                return string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
            });

            int running = 0;
            for (int i = 0; i < src.Count; i++) if (src[i].Running) running++;
            _headTx.text = src.Count == 0
                ? L("installed")
                : L("installed") + "  ·  " + running + " / " + src.Count;
            if (_footTx != null)
                _footTx.text = L("foot") + GsScriptManager.ScriptsDir;

            if (src.Count == 0)
            {
                var note = GsUI.TxtIn(_listRt, "note", L("empty"), 12.5f, GsTheme.TextDisabled,
                                       TextAlignmentOptions.TopLeft, 2f, 6f, 20f, 0f);
                note.enableWordWrapping = true;
                var sub = GsUI.TxtIn(_listRt, "note2", L("emptySub"), 11.5f, new Color(1f, 1f, 1f, 0.32f),
                                      TextAlignmentOptions.TopLeft, 2f, 36f, 20f, 0f);
                sub.enableWordWrapping = true;
                return;
            }

            float y = 0f;
            for (int i = 0; i < src.Count; i++)
            {
                Row(src[i], y);
                y += RowH + RowGap;
            }
        }

        void Row(ScriptEntry e, float y)
        {
            bool running = e.Running;
            bool err = !string.IsNullOrEmpty(e.Error);
            var rt = GsUI.Place(_listRt, "row_" + e.Id, 0f, y, W, RowH);

            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = running
                ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.05f)
                : GsTheme.Hex("#0A0D13");
            bg.sprite = GsSprites.RoundRect(6);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var bdRt = GsUI.Fill(rt, "bd", 0f, 0f, 0f, 0f);
            var bd = bdRt.gameObject.AddComponent<Image>();
            bd.color = running
                ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.30f)
                : err ? new Color(1f, 0.42f, 0.42f, 0.22f)
                : new Color(1f, 1f, 1f, 0.03f);
            bd.sprite = GsSprites.RoundRect(6);
            bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;

            // 右侧按钮区占位：… 28 + 间距 10 + 主按钮 76 + 右边距 14
            float btnW = 76f;
            float rightReserve = PadX + 28f + 10f + btnW + 10f;
            float textW = Mathf.Max(120f, W - PadX - rightReserve);

            // 名称（玩家自定义名 / manifest @name / 文件名）
            string title = e.Title ?? "";
            // TxtIn 最后四个参数是 left/top/right/bottom 内边距：右侧留出按钮区
            float nmRight = rightReserve;
            float nmBottom = RowH - 10f - 21f;
            var nm = GsUI.TxtIn(rt, "nm", title, 14.5f, GsTheme.Text, TextAlignmentOptions.Left,
                                PadX, 10f, nmRight, nmBottom);
            nm.richText = false;
            nm.overflowMode = TextOverflowModes.Ellipsis;

            // 状态标签
            string tagText; Color tagFg, tagBg, tagBd;
            if (running)
            {
                tagText = L("running");
                tagFg = GsTheme.Accent;
                tagBg = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.10f);
                tagBd = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.38f);
            }
            else if (err)
            {
                tagText = L("failed");
                tagFg = new Color(1f, 0.48f, 0.48f, 1f);
                tagBg = new Color(1f, 0.30f, 0.30f, 0.10f);
                tagBd = new Color(1f, 0.30f, 0.30f, 0.38f);
            }
            else
            {
                tagText = L("stopped");
                tagFg = GsTheme.TextDisabled;
                tagBg = new Color(1f, 1f, 1f, 0.04f);
                tagBd = new Color(1f, 1f, 1f, 0.10f);
            }
            float tagW = GsI18n.IsZh ? 46f : 60f;
            float namePref = 0f;
            try { namePref = nm.GetPreferredValues(title, 0f, 0f).x; } catch { }
            float tagX = PadX + Mathf.Min(namePref, textW - tagW - 4f) + 8f;
            if (tagX + tagW > PadX + textW) tagX = Mathf.Max(PadX, PadX + textW - tagW);
            var tag = GsUI.Panel(rt, "tag", tagX, 15f, tagW, 16f, tagBg, 3, tagBd, 1f);
            var tagTx = GsUI.TxtIn(tag.rectTransform, "t", tagText, 10f, tagFg, TextAlignmentOptions.Center);
            tagTx.enableWordWrapping = false;

            // meta 行：作者 / 最后修改时间 / 版本 / 文件（字号 11.5，高度给足 18px；之前高度 13px 被 TMP 整行隐藏）
            string acc = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.Accent);
            string soft = "#" + ColorUtility.ToHtmlStringRGB(GsTheme.TextSoft);
            string dim = "#8A8D97";
            var meta = new StringBuilder();
            string author = string.IsNullOrEmpty(e.Author) ? GsUser.Name : e.Author;
            meta.Append("<color=").Append(acc).Append('>').Append(Esc(L("author")))
                .Append("</color> <color=").Append(soft).Append('>').Append(Esc(author)).Append("</color>   ");
            if (!string.IsNullOrEmpty(e.Mtime))
            {
                meta.Append("<color=").Append(acc).Append('>').Append(Esc(L("modified")))
                    .Append("</color> <color=").Append(soft).Append('>').Append(Esc(e.Mtime)).Append("</color>   ");
            }
            if (!string.IsNullOrEmpty(e.Version))
            {
                meta.Append("<color=").Append(acc).Append('>').Append(Esc(L("version")))
                    .Append("</color> <color=").Append(soft).Append('>').Append(Esc(e.Version)).Append("</color>   ");
            }
            meta.Append("<color=").Append(acc).Append('>').Append(Esc(L("file")))
                .Append("</color> <color=").Append(dim).Append('>').Append(Esc(e.FileName)).Append("</color>");

            float metaTop = 34f;
            float metaBottom = RowH - metaTop - 20f;
            var metaTx = GsUI.TxtIn(rt, "meta", meta.ToString(), 11.5f, new Color(1f, 1f, 1f, 0.55f),
                                    TextAlignmentOptions.Left, PadX, metaTop, rightReserve, metaBottom);
            metaTx.richText = true;
            metaTx.overflowMode = TextOverflowModes.Ellipsis;
            metaTx.enableWordWrapping = false;

            // 出错时把错误信息显示在第二行（覆盖 meta 行，红色），避免玩家不知道失败原因
            if (err)
            {
                string errLine = "<color=#FF7A7A>" + Esc(L("error")) + " " + Esc(e.Error) + "</color>";
                var errTx = GsUI.TxtIn(rt, "err", errLine, 11.5f, new Color(1f, 0.48f, 0.48f, 1f),
                                       TextAlignmentOptions.Left, PadX, metaTop, rightReserve, metaBottom);
                errTx.richText = true;
                errTx.overflowMode = TextOverflowModes.Ellipsis;
                errTx.enableWordWrapping = false;
            }

            float rx = W - PadX;

            // … 菜单
            rx -= 28f;
            var moreRt = GsUI.Place(rt, "more", rx, (RowH - 26f) * 0.5f, 28f, 26f);
            var moreBg = moreRt.gameObject.AddComponent<Image>();
            moreBg.color = new Color(1f, 1f, 1f, 0.001f);
            moreBg.raycastTarget = true;
            for (int d = -1; d <= 1; d++)
            {
                var dot = GsUI.Place(moreRt, "d" + d, 14.5f + d * 7f, 12f, 3f, 3f);
                var dotImg = dot.gameObject.AddComponent<Image>();
                dotImg.color = GsTheme.TextDisabled;
                dotImg.raycastTarget = false;
            }
            var mPtr = GsUI.Pointer(moreBg);
            mPtr.ClickE = _ => OpenRowMenu(moreRt, e);
            mPtr.Enter = () => moreBg.color = new Color(1f, 1f, 1f, 0.06f);
            mPtr.Exit = () => moreBg.color = new Color(1f, 1f, 1f, 0.001f);

            // 启用 / 停用 / 重试
            rx -= 10f + btnW;
            if (running)
            {
                Btn(rt, "btnToggle", rx, (RowH - 30f) * 0.5f, btnW, 30f, L("disable"), false, () =>
                {
                    GsScriptManager.SetEnabled(e, false);
                    Render();
                });
            }
            else
            {
                string lbl = err ? L("retry") : L("enable");
                Btn(rt, "btnToggle", rx, (RowH - 30f) * 0.5f, btnW, 30f, lbl, true, () =>
                {
                    GsScriptManager.SetEnabled(e, true);
                    Render();
                });
            }
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        // ------------------------------------------------------------------ 行内菜单
        void OpenRowMenu(RectTransform anchor, ScriptEntry e)
        {
            var items = new List<GsOptItem>
            {
                new GsOptItem
                {
                    Text = L("miReload"),
                    Click = () =>
                    {
                        GsPopup.HideNow();
                        GsScriptManager.ReloadScript(e);
                        Render();
                        if (!string.IsNullOrEmpty(e.Error))
                            GsNotify.Notify(L("title"), L("failed") + "：" + e.Error, 3.2f);
                        else
                            GsNotify.Notify(L("title"), L("reloaded") + e.Title, 2f);
                    }
                },
                new GsOptItem
                {
                    Text = L("miRename"),
                    Click = () =>
                    {
                        GsPopup.HideNow();
                        GsPrompt.ShowOnMain(L("renameTitle"), e.Title,
                            L("ok"), L("cancel"), L("renamePh"), nm =>
                            {
                                GsScriptManager.RenameScript(e, nm ?? "");
                                Render();
                                GsNotify.Notify(L("title"), string.IsNullOrEmpty(e.CustomTitle)
                                    ? L("nameReset") : L("renamed") + e.Title, 2.2f);
                            });
                    }
                },
                new GsOptItem
                {
                    Text = L("miFolder"),
                    Click = () => { GsPopup.HideNow(); GsScriptManager.OpenFolder(); }
                },
                new GsOptItem
                {
                    Text = L("miDelete"),
                    Click = () =>
                    {
                        GsPopup.HideNow();
                        string nm = e.Title;
                        bool ok = GsScriptManager.DeleteScript(e);
                        Render();
                        GsNotify.Notify(L("title"), ok ? L("deleted") + nm : L("deleteFail"), 2.4f);
                    }
                }
            };
            GsPopup.Show(anchor, items, 168f, 32f);
        }
    }
}