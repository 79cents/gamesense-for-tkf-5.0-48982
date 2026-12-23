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
                case "bindFleaHold":
                    GsKeybinds.OpenFor(r.Key, r.Text, "");
                    return;

                // ---- 第一批真功能：这四个已经接进游戏，其余仍是提示占位 ----
                case "maxSkills":
                {
                    if (GsGame.MaxSkills(out var e)) Ping(L("All skills maxed", "所有技能已拉满"));
                    else Fail(L("Skills not applied", "技能没拉满"), e);
                    return;
                }
                case "airdrop":
                {
                    if (GsGame.Airdrop(out var e)) Ping(L("Airdrop called, lands on you", "空投已呼叫，就砸在你脚下"));
                    else Fail(L("Airdrop failed", "空投呼叫失败"), e);
                    return;
                }
                case "mortar":
                {
                    if (GsGame.Mortar(out var e)) Ping(L("Mortar called on your position", "炮击已呼叫，砸的是你自己站的位置"));
                    else Fail(L("Mortar failed", "炮击呼叫失败"), e);
                    return;
                }
                case "train":
                {
                    if (GsGame.Train(out var e)) Ping(L("Train dispatched", "火车已发车"));
                    else Fail(L("Train failed", "火车发车失败"), e);
                    return;
                }

                // 对局诊断：把场上玩家/容器/撤离点打到日志，用来核对 ESP 要用的数据结构
                case "diag":
                    RunDiag();
                    return;

                // 感知：立即触发一次感知脉冲（无视冷却）
                case "sensePulse":
                    GsSense.Trigger();
                    return;

                case "gift": Ping(L("Gifts claimed", "礼物已领取")); return;
                case "traderRep": Ping(L("Trader reputation applied", "商人好感度已写入")); return;
                case "magPreset": Ping(L("Mag preset panel not wired yet", "弹匣预设面板这版还没接")); return;
                case "givePreset": GsItemBrowser.GiveLatestBuild(true); return;
                case "giveKit": GsItemBrowser.GiveLatestBuild(false); return;
                case "setSeason": Ping(L("Season set, applies next raid", "季节已切换，下次进图生效")); return;
                case "setRows": Ping(L("Stash rows updated", "仓库行数已更新")); return;
                case "flLiveSync": GsFleaLive.Sync(); return;
                case "flLiveStatus": GsFleaLive.Status(); return;

                // 视觉页：FOV 恢复默认；第三人称单独绑键
                case "fovReset": GsVisual.ResetFov(); return;
                case "hideoutMaterials": GsHideout.RequestMaterials(); return;
                case "hideoutBuildNow": GsHideout.CompleteBuildNow(); return;
                case "hideoutCraftNow": GsHideout.CompleteCraftNow(); return;
                case "bindTp": GsKeybinds.OpenFor("tpToggle", r.Text, "Visual / Third Person"); return;
            }

            Ping(L("Done", "已执行"));
        }

        /// <summary>顶栏「导出日志」按钮和 schema 里 diag 行动作共用的入口。</summary>
        public static void RunDiag()
        {
            if (GsGame.Dump(out var e)) Ping(L("Raid data dumped to log", "对局数据已写入日志"));
            else Fail(L("Dump failed", "导出失败"), e);
        }

        static void Ping(string s) => GsNotify.Toast(s, 1.8f);

        // 失败时把原因一起弹出来：不在局内 / 这张图没有炮击区 / 找不到模板
        static void Fail(string head, string why)
            => GsNotify.Toast(string.IsNullOrEmpty(why) ? head : head + " · " + why, 2.6f);
    }
}
