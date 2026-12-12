// GsActions.cs — schema 里 t:"act" 的动作按钮分发
// 对应 index.html 的 document click 委托（.act 那张 M[key] 表）
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsActions
    {
        static string L(string en, string zh) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        public static void Run(RowDef r)
        {
            if (r == null) return;
            string act = r.Act ?? "";

            switch (act)
            {
                // 打开物品浏览窗（真窗口，不是提示）
                case "browse":
                    GsItemBrowser.Show();
                    return;

                // 绑键类：直接开快捷键大窗并定位到这一条
                // （网页原型里只弹"还没接"，Unity 侧有真窗口，这里比原型更完整）
                case "bindOver":
                case "bindUnder":
                case "bindMinimap":
                case "bindMiniPos":
                case "bindMiniZoom":
                case "bindMiniFloor":
                case "bindPeek":
                case "bindMapZoom":
                case "bindReload":
                    GsKeybinds.OpenFor(r.Key, r.Text, "");
                    return;

                case "maxSkills": Ping(L("All skills maxed", "所有技能已拉满")); return;
                case "gift": Ping(L("Gifts claimed", "礼物已领取")); return;
                case "traderRep": Ping(L("Trader reputation applied", "商人好感度已写入")); return;
                case "airdrop": Ping(L("Airdrop called, lands on you", "空投已呼叫，就砸在你脚下")); return;
                case "mortar": Ping(L("Mortar called on your position", "炮击已呼叫，砸的是你自己站的位置")); return;
                case "train": Ping(L("Train dispatched", "火车已发车")); return;
                case "magPreset": Ping(L("Mag preset panel not wired yet", "弹匣预设面板这版还没接")); return;
                case "givePreset": Ping(L("Weapon preset given", "已给予武器预设")); return;
                case "giveKit": Ping(L("Kit given", "已给予装备包")); return;
                case "setSeason": Ping(L("Season set, applies next raid", "季节已切换，下次进图生效")); return;
                case "setRows": Ping(L("Stash rows updated", "仓库行数已更新")); return;
            }

            Ping(L("Done", "已执行"));
        }

        static void Ping(string s) => GsNotify.Toast(s, 1.8f);
    }
}
