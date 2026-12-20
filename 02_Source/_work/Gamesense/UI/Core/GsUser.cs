// GsUser.cs — 当前玩家自定义署名（侧栏左下角用户名）
//
// 用途：新建/保存 cfg 时写进文件头部的「创建者」，以及新建 JS 模板里的 @author。
// 存在 PlayerPrefs（跟界面缩放 / 语言一起走本机配置），默认 79c1nt。
using System;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsUser
    {
        public const string DefaultName = "79c1nt";
        const string Key = "gs_user_name";
        static string _name;

        public static string Name
        {
            get
            {
                if (_name != null) return _name;
                string v = "";
                try { v = PlayerPrefs.GetString(Key, DefaultName); } catch { }
                _name = Clean(v);
                if (_name.Length == 0) _name = DefaultName;
                return _name;
            }
        }

        public static void SetName(string raw)
        {
            string v = Clean(raw);
            if (v.Length == 0) v = DefaultName;
            _name = v;
            try
            {
                PlayerPrefs.SetString(Key, _name);
                PlayerPrefs.Save();
            }
            catch { }
        }

        /// <summary>去掉控制字符 / 尖括号和富文本标记，压成一行，最长 20 字符。</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length && sb.Length < 20; i++)
            {
                char c = s[i];
                if (c == '\r' || c == '\n' || c == '\t') { sb.Append(' '); continue; }
                if (c < 32 || c == '<' || c == '>' || c == '=') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>统一的时间显示：2026-12-20 18:52（本地时间）。</summary>
        public static string FmtTime(DateTime local)
        {
            try { return local.ToString("yyyy-MM-dd HH:mm"); }
            catch { return ""; }
        }
    }
}