// GsVars.cs — 从菜单 schema 里按键读当前值
//
// 菜单里每个开关 / 滑条 / 下拉，值都挂在各自的 RowDef 上（点一下改的就是那个对象）。
// 功能侧不该知道"这个开关在第几页第几张卡"，只认 key。
// 所以这里建一张 key → RowDef 的表，功能代码统一用 GsVars.B("pEsp") 这种写法。
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsVars
    {
        static Dictionary<string, RowDef> _map;

        /// 菜单整体重建后要调一次，否则表里存的还是旧 RowDef
        public static void Invalidate() => _map = null;

        static void Ensure()
        {
            if (_map != null) return;
            _map = new Dictionary<string, RowDef>(600);

            var w = GsWindow.Instance;
            var schema = w != null ? w.Schema : null;
            if (schema == null || schema.Pages == null) return;

            for (int p = 0; p < schema.Pages.Count; p++)
            {
                var pg = schema.Pages[p];
                if (pg == null || pg.Blocks == null) continue;

                for (int b = 0; b < pg.Blocks.Count; b++)
                {
                    var blk = pg.Blocks[b];
                    if (blk == null || blk.Cols == null) continue;

                    for (int c = 0; c < blk.Cols.Count; c++)
                    {
                        var col = blk.Cols[c];
                        if (col == null) continue;

                        for (int k = 0; k < col.Count; k++)
                        {
                            var card = col[k];
                            if (card == null || card.Rows == null) continue;

                            for (int r = 0; r < card.Rows.Count; r++)
                            {
                                var row = card.Rows[r];
                                if (row == null || string.IsNullOrEmpty(row.Key)) continue;
                                // 同一个 key 在两个页面出现时以第一个为准，避免后建的覆盖先建的
                                if (!_map.ContainsKey(row.Key)) _map[row.Key] = row;
                            }
                        }
                    }
                }
            }
        }

        public static RowDef Get(string key)
        {
            Ensure();
            RowDef r;
            return (_map != null && _map.TryGetValue(key, out r)) ? r : null;
        }

        public static bool B(string key, bool def)
        {
            var r = Get(key);
            return r != null ? r.On : def;
        }

        public static float F(string key, float def)
        {
            var r = Get(key);
            return r != null ? r.Val : def;
        }

        public static string Str(string key, string def)
        {
            var r = Get(key);
            return r != null && !string.IsNullOrEmpty(r.File) ? r.File : def;
        }

        /// 颜色行（Dot/col）当前存的 hex，例如 "#3DE08A"
        public static string Col(string key, string def)
        {
            var r = Get(key);
            return r != null && !string.IsNullOrEmpty(r.Col) ? r.Col : def;
        }

        public static int I(string key, int def)
        {
            var r = Get(key);
            return r != null ? r.Idx : def;
        }

        /// 下拉框当前选中的那一项文字；控件不存在时返回 def
        public static string Opt(string key, string def)
        {
            var r = Get(key);
            if (r == null || r.Opts == null || r.Opts.Count == 0) return def;
            int i = Mathf.Clamp(r.Idx, 0, r.Opts.Count - 1);
            return r.Opts[i];
        }
    }
}
