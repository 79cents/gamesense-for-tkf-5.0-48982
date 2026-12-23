// GsI18n.cs — 中英切换。英文 key 存 schema.i18n.en，中文查 schema.i18n.zh
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsI18n
    {
        public static UiSchema S;
        public static string Lang = "en";     // "en" | "zh"
        public static event Action Changed;

        public static bool IsZh => Lang == "zh";

        /// 侧栏页名、设置面板这类固定文案：HTML 里没有 data-i18n，单独给一张小表
        static readonly Dictionary<string, string> UiZh = new Dictionary<string, string>
        {
            { "Combat", "战斗" },
            { "Reload", "装填" },
            { "Map", "地图" },
            { "Trader", "商人" },
            { "Inventory", "库存" },
            { "ESP", "透视" },
            { "Loot", "物资" },
            { "World", "世界" },
            { "Sense", "感知" },
            { "Vision", "视觉" },
            { "Crosshair", "准星" },
            { "Misc", "杂项" },
            { "Scripts", "JS 加载器" },
            { "Configs", "配置" },
            { "Settings", "设置" },
            { "Language", "语言" },
            { "Anim Speed", "动画速度" },
            { "UI Scale", "界面缩放" },
            { "Menu Scale", "菜单缩放" },
            { "Close", "关闭" },
            { "Save", "保存" },
            { "Export Log", "导出日志" },
            { "Open", "打开" },
            { "Search options…", "搜索选项…" },
        };

        public static void SetLang(string l)
        {
            if (l != "zh") l = "en";
            if (l == Lang) return;
            Lang = l;
            // lang 写在 cfg 首部，切语言也算改配置
            GsAutoSave.Mark();
            Changed?.Invoke();
        }

        public static void Toggle() => SetLang(IsZh ? "en" : "zh");

        /// 主查表：key 为空时直接用 fallback（HTML 原文）
        /// 出口统一过 Sanitize：没有中文字形时把非 ASCII 换掉，
        /// 否则 TMP 会去全局 fallback 表找字，碰到游戏的坏字体资产就崩。
        public static string T(string key, string fallback = "")
        {
            if (S != null && !string.IsNullOrEmpty(key))
            {
                var map = IsZh ? S.Zh : S.En;
                if (map != null && map.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v))
                    return GsFonts.Sanitize(v);
            }
            return GsFonts.Sanitize(string.IsNullOrEmpty(fallback) ? key : fallback);
        }

        /// 固定 UI 文案（英文原文 → 中文）
        public static string U(string en)
        {
            if (string.IsNullOrEmpty(en)) return en;
            if (!IsZh) return GsFonts.Sanitize(en);
            return GsFonts.Sanitize(UiZh.TryGetValue(en, out var zh) ? zh : en);
        }

        /// 下拉选项：英文选项名 → 中文
        public static string Opt(string en)
        {
            if (!IsZh || S == null || string.IsNullOrEmpty(en)) return GsFonts.Sanitize(en);
            if (S.OptZh != null && S.OptZh.TryGetValue(en, out var zh) && !string.IsNullOrEmpty(zh))
                return GsFonts.Sanitize(zh);
            return GsFonts.Sanitize(en);
        }

        /// 悬停提示
        public static string Tip(string key)
        {
            if (S == null || string.IsNullOrEmpty(key)) return null;
            // 中英文各一份表，缺哪边就退回另一边
            var first = IsZh ? S.Tips : S.TipsEn;
            var second = IsZh ? S.TipsEn : S.Tips;
            if (first != null && first.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v))
                return GsFonts.Sanitize(v);
            if (second != null && second.TryGetValue(key, out var w) && !string.IsNullOrEmpty(w))
                return GsFonts.Sanitize(w);
            return null;
        }

        /// <summary>
        /// 顶栏搜索用的匹配文本：中文、英文、schema 原文、key 全拼在一起。
        /// 不管当前界面是中文还是英文，输中文名或英文名都能搜到同一行。
        /// </summary>
        public static string SearchText(string key, string fallback = "")
        {
            string zh = "", en = "";
            if (S != null && !string.IsNullOrEmpty(key))
            {
                if (S.Zh != null && S.Zh.TryGetValue(key, out var z) && z != null) zh = z;
                if (S.En != null && S.En.TryGetValue(key, out var e) && e != null) en = e;
            }
            return zh + "\n" + en + "\n" + (fallback ?? "") + "\n" + (key ?? "") + "\n" + T(key, fallback);
        }
    }
}
