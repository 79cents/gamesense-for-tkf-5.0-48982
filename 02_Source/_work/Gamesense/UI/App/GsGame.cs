// GsGame.cs — 真正落到游戏里的动作（第一批：空投 / 炮击 / 火车 / 技能满级）
// 设计原则：每个方法自己把异常挡在外面，拿不到对象就返回 false + 一句人话原因，
// 让 UI 能原样弹给用户，不用在 GsActions 里写一堆判空。
// 参照 sailro-EFT-Trainer 的 AirDrop / Mortar / Train / Skills，签名按 48982 的 interop 重核过。
//
// Unity 预览工程没有游戏程序集（Assembly-CSharp / Comfort），所以整块用条件编译隔开：
// 编辑器里跑空的桩，插件里跑真实现。

#if UNITY_EDITOR

namespace Gamesense.UI
{
    public static class GsGame
    {
        public static bool InRaid => false;
        public static bool Airdrop(out string err) { err = "编辑器预览里不可用"; return false; }
        public static bool Mortar(out string err) { err = "编辑器预览里不可用"; return false; }
        public static bool Train(out string err) { err = "编辑器预览里不可用"; return false; }
        public static bool MaxSkills(out string err) { err = "编辑器预览里不可用"; return false; }
        public static bool Dump(out string err) { err = "编辑器预览里不可用"; return false; }
    }
}

#else

using System;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.MovingPlatforms;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsGame
    {
        /// 红信号弹模板：SPT 48982 物品库里的真实 tpl
        const string FlareTpl = "624c09cfbc2e27219346d955";

        static GameWorld World
        {
            get
            {
                try { return Singleton<GameWorld>.Instance; }
                catch { return null; }
            }
        }

        static Player Me
        {
            get
            {
                var w = World;
                if (w == null) return null;
                try { return w.MainPlayer; }
                catch { return null; }
            }
        }

        /// 在局内才算可用：主菜单、藏身处、读图阶段都是 false
        public static bool InRaid => Me != null;

        // ---------------- 空投 ----------------
        // 走玩家自己的 HandleFlareSuccessEvent，等价于手动打一发红信号弹
        public static bool Airdrop(out string err)
        {
            err = null;
            var me = Me;
            if (me == null) { err = "不在局内"; return false; }

            var flare = FindAmmo(FlareTpl);
            if (flare == null) { err = "找不到红信号弹模板"; return false; }

            try
            {
                me.HandleFlareSuccessEvent(me.Transform.position, flare);
                return true;
            }
            catch (Exception e) { err = Brief(e); return false; }
        }

        // ---------------- 炮击 ----------------
        // 只有带炮击区的地图才有 ServerShellingController，其它图是 null
        public static bool Mortar(out string err)
        {
            err = null;
            var w = World;
            var me = Me;
            if (w == null || me == null) { err = "不在局内"; return false; }

            try
            {
                var ctl = w.ServerShellingController;
                if (ctl == null) { err = "这张图没有炮击区"; return false; }
                ctl.StartShellingPosition(me.Transform.position);
                return true;
            }
            catch (Exception e) { err = Brief(e); return false; }
        }

        // ---------------- 火车 ----------------
        // 只有 Reserve / Lighthouse 这类图场上才有 Locomotive
        public static bool Train(out string err)
        {
            err = null;
            if (Me == null) { err = "不在局内"; return false; }

            try
            {
                var loco = UnityEngine.Object.FindObjectOfType<Locomotive>();
                if (loco == null) { err = "这张图没有火车"; return false; }
                // 48982 的 Init 收的是 Il2CppSystem.DateTime，不是 System.DateTime
                loco.Init(Il2CppSystem.DateTime.UtcNow);
                return true;
            }
            catch (Exception e) { err = Brief(e); return false; }
        }

        // ---------------- 技能满级 ----------------
        // 技能拉到 51（精英），武器掌握写到 2 级 + 3 级之和
        public static bool MaxSkills(out string err)
        {
            err = null;
            var me = Me;
            if (me == null) { err = "不在局内"; return false; }

            try
            {
                var sk = me.Skills;
                if (sk == null) { err = "技能数据未就绪"; return false; }

                int n = 0;
                var list = sk.DisplayList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var s = list[i];
                        if (s == null) continue;
                        s.SetLevel(51);
                        n++;
                    }
                }

                var mas = sk.Mastering;
                if (mas != null)
                {
                    foreach (var m in mas.Values)
                    {
                        if (m == null || m.MasteringGroup == null) continue;
                        m.Current = m.MasteringGroup.Level2 + m.MasteringGroup.Level3;
                    }
                }

                if (n == 0) { err = "技能列表是空的"; return false; }
                return true;
            }
            catch (Exception e) { err = Brief(e); return false; }
        }

        // ---------------- 对局诊断 ----------------
        // 把 GameWorld 的关键内容打到日志里，用来核对 ESP / 地图要用的运行时数据结构。
        // 不画东西、不改状态，只读。
        public static bool Dump(out string err)
        {
            err = null;
            var w = World;
            if (w == null) { err = "不在局内"; return false; }

            var me = Me;
            var sb = new System.Text.StringBuilder(2048);
            sb.AppendLine("===== Gamesense 对局诊断 =====");
            sb.AppendLine("地图 LocationId : " + Safe(() => w.LocationId?.ToString()));

            var reg = Safe(() => w.RegisteredPlayers);
            sb.AppendLine("RegisteredPlayers : " + (reg != null ? reg.Count.ToString() : "null"));

            if (reg != null)
            {
                for (int i = 0; i < reg.Count; i++)
                {
                    var p = reg[i];
                    if (p == null) { sb.AppendLine($"  [{i}] null"); continue; }

                    string nick = Safe(() => p.Profile?.Nickname) ?? "?";
                    string side = Safe(() => p.Profile?.Info?.Side.ToString()) ?? "?";
                    string kind = Safe(() => p.Profile?.Info?.Settings?.Role.ToString()) ?? "?";
                    bool isMe = ReferenceEquals(p, me);
                    float dist = 0f;
                    try { if (me != null) dist = Vector3.Distance(me.Transform.position, p.Transform.position); } catch { }

                    bool alive = false;
                    try { alive = p.HealthController != null && p.HealthController.IsAlive; } catch { }

                    sb.AppendLine($"  [{i}] {(isMe ? "★我" : "  ")} {nick,-18} side={side,-5} role={kind,-12} dist={dist,7:F1} alive={alive}");
                }
            }

            var loot = Safe(() => w.LootItems);
            sb.AppendLine("LootItems         : " + (loot != null ? loot.Count.ToString() : "null"));

            var ex = Safe(() => w.ExfiltrationController);
            sb.AppendLine("ExfiltrationCtrl  : " + (ex != null ? "有" : "null"));

            var shell = Safe(() => w.ServerShellingController);
            sb.AppendLine("ShellingController: " + (shell != null ? "有" : "null"));

            sb.AppendLine("===== 诊断结束 =====");
            Debug.Log(sb.ToString());
            return true;
        }

        // 任何可能抛异常的取值都从这里走，坏掉就返回 default 而不是把整个 Dump 打断
        static T Safe<T>(Func<T> f)
        {
            try { return f(); }
            catch { return default(T); }
        }
        // ---------------- 内部 ----------------
        // 按 tpl 找一份 AmmoTemplate。遍历而不是 ContainsKey(new MongoID(...))，
        // 是为了避开 MongoID 构造在 interop 里的坑（sailro 的注释也提到过这点）
        static AmmoTemplate FindAmmo(string tpl)
        {
            try
            {
                if (!Singleton<ItemFactory>.Instantiated) return null;
                var map = Singleton<ItemFactory>.Instance.ItemTemplates;
                if (map == null) return null;

                foreach (var kv in map)
                {
                    string id;
                    try { id = kv.Key.ToString(); }
                    catch { continue; }
                    if (id != tpl) continue;
                    if (kv.Value is AmmoTemplate a) return a;
                }
            }
            catch { }
            return null;
        }

        // 异常信息压成一行，太长截断，避免把整段堆栈糊到提示条上
        static string Brief(Exception e)
        {
            string m = e?.Message ?? "未知错误";
            int i = m.IndexOf('\n');
            if (i > 0) m = m.Substring(0, i);
            if (m.Length > 60) m = m.Substring(0, 60) + "…";
            return m;
        }
    }
}

#endif
