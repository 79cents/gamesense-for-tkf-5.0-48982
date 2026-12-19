// GsWorld.cs — 数据层：把场上实体扫成一份快照
//
// 为什么单独做一层：
//   ESP、自瞄、地图都要"场上有哪些人、在哪"。三处各写一遍的话，过滤规则迟早对不上，
//   会出现"框住的是 A、瞄的却是 B"这种最难查的问题。
//   所以只在这里读 GameWorld，产出统一快照，其余三处都只读快照。
//
// 频率：0.1 秒一次。一帧一帧扫没必要 —— 实体位置一帧内的变化肉眼看不出来，
//       而每帧遍历 20 个 Player 的 Transform 是白烧 CPU。
//
// 只认 RegisteredPlayers，不碰 AllPlayers：48982 里 GameWorld 没有 AllPlayers，
// 实测挂上去直接 CS1061。RegisteredPlayers 是"已经注册进场景"的那批，
// 远处没激活的不在里面 —— 屏幕上本来也看不见，对 ESP 够用。
#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public enum EspKind { Me, Scav, PmcBear, PmcUsec, Gifter, Other }

    public struct EspEntity
    {
        public Vector3 Chest, Head, HeadCenter, Feet;
        // 骨骼点。48982 的 PlayerBones 只有 Neck / Spine1 / RootJoint / 左右手掌，
        // 没有大腿小腿，所以骨架按「头-颈-脊椎-骨盆-脚」连，腿用脚底兜住。
        public Vector3 Neck, Spine, Pelvis, LPalm, RPalm;
        public bool HasBones;
        public string Nick;
        public EspKind Kind;
        public float Dist;
        public bool Alive;
    }

    public struct LootMark
    {
        public Vector3 Pos;
        public float Dist;
    }

    public static class GsWorld
    {
        public static readonly List<EspEntity> Entities = new List<EspEntity>();
        public static readonly List<LootMark> Loot = new List<LootMark>();
        public static bool InRaid => false;
        public static bool InHideout => false;
        public static string LocationId => "";
        public static Vector3 MyPos => Vector3.zero;
        public static float MyYaw => 0f;
        public static void Tick(float now) { }
    }
}

#else

using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Gamesense.UI
{
    public enum EspKind { Me, Scav, PmcBear, PmcUsec, Gifter, Other }

    public struct EspEntity
    {
        public IPlayer Raw;     // 绘制骨骼 / 头圈时还要用原始对象
        public Vector3 Chest;   // 胸口（画框上沿的锚点之一）
        public Vector3 Head;    // 头顶
        public Vector3 HeadCenter; // 头部骨骼中心（头圈用）
        public Vector3 Feet;    // 脚底
        // 骨骼点。48982 的 PlayerBones 只有 Neck / Spine1 / RootJoint / 左右手掌，
        // 没有大腿小腿，所以骨架按「头-颈-脊椎-骨盆-脚」连，腿用脚底兜住。
        public Vector3 Neck, Spine, Pelvis, LPalm, RPalm;
        public bool HasBones;
        public string Nick;
        public EspKind Kind;
        public float Dist;
        public bool Alive;
    }

    /// <summary>地上的战利品。只留位置和距离 —— 名字是内部 ID（item_battery 这种），
    /// 翻成中文要查 28 MB 的模板表，等做物品过滤时再一起接。</summary>
    public struct LootMark
    {
        public Vector3 Pos;
        public float Dist;
    }

    public static class GsWorld
    {
        public const float Interval = 0.1f;

        public static readonly List<EspEntity> Entities = new List<EspEntity>(64);
        public static readonly List<LootMark> Loot = new List<LootMark>(256);

        public static bool InRaid { get; private set; }
        public static bool InHideout { get; private set; }
        public static string LocationId { get; private set; } = "";
        public static Vector3 MyPos { get; private set; }
        public static float MyYaw { get; private set; }

        /// <summary>本地玩家。自瞄要拿它的 Fireport / MovementContext / LookDirection，
        /// 这些只在具体类 Player 上，接口 IPlayer 够不着，所以这里直接把 Player 暴露出来。</summary>
        public static Player MainPlayer => _me;

        static float _next;
        static Player _me;

        public static void Tick(float now)
        {
            if (now < _next) return;
            _next = now + Interval;
            Scan();
        }

        static void Scan()
        {
            Entities.Clear();
            InRaid = false;
            InHideout = false;
            LocationId = "";

            GameWorld w;
            try { w = Singleton<GameWorld>.Instance; }
            catch { _me = null; return; }
            if (w == null) { _me = null; return; }

            Player me;
            try { me = w.MainPlayer; }
            catch { _me = null; return; }
            if (me == null) { _me = null; return; }

            _me = me;

            // 藏身处也是 GameWorld，但不是战局：把 InRaid 置 false，避免 ESP/自瞄/雷达/战局 HUD
            // 在藏身处里也每帧/每 0.1 秒扫描实体与地面战利品，白烧 CPU。
            bool isHideout = false;
            try { isHideout = w.TryCast<HideoutGameWorld>() != null; } catch { isHideout = false; }
            if (isHideout)
            {
                InRaid = false;
                InHideout = true;
                LocationId = "";
                return;
            }

            InRaid = true;

            try { LocationId = w.LocationId != null ? w.LocationId.ToString() : ""; } catch { }
            try { MyPos = me.Transform.position; } catch { }
            // 用视线方向而不是身体朝向：站着原地转视角时身体 Transform 不跟，
            // 拿 eulerAngles.y 会滞后甚至指反。LookDirection 是当前视线向量（世界空间）。
            try
            {
                var look = me.LookDirection;
                if (look.sqrMagnitude > 0.0001f)
                    MyYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                else
                    MyYaw = me.Transform.eulerAngles.y;
            }
            catch
            {
                try { MyYaw = me.Transform.eulerAngles.y; } catch { }
            }

            // RegisteredPlayers 的元素类型是 IPlayer（接口），不是 Player。
            // 用接口就够：Profile / Transform / HealthController 都在接口上。
            Il2CppSystem.Collections.Generic.List<IPlayer> reg;
            try { reg = w.RegisteredPlayers; } catch { return; }
            if (reg == null) return;

            int n = reg.Count;
            for (int i = 0; i < n; i++)
            {
                IPlayer p;
                try { p = reg[i]; } catch { continue; }
                if (p == null) continue;

                bool isMe = ReferenceEquals(p, me);
                // 自己也要进快照：地图要画自己的朝向，自瞄要排除自己时也得先认出来
                var e = new EspEntity
                {
                    Raw = p,
                    Nick = "",
                    Kind = isMe ? EspKind.Me : EspKind.Other,
                    Dist = 0f,
                    Alive = false,
                };

                if (!isMe)
                {
                    try { e.Nick = p.Profile != null ? (p.Profile.Nickname ?? "") : ""; } catch { }
                    try
                    {
                        string role = p.Profile != null && p.Profile.Info != null && p.Profile.Info.Settings != null
                                      ? p.Profile.Info.Settings.Role.ToString() : "";
                        e.Kind = Classify(role);
                    }
                    catch { }
                }

                try
                {
                    var t = p.Transform;
                    if (t == null) continue;
                    Vector3 pos = t.position;
                    e.Feet = pos;
                    // EFT 的角色原点在脚底。胸口 +0.9m、头顶 +1.55m 是按成人身高 1.8m 估的，
                    // 蹲下和趴下时 Transform 高度会变，但这两个偏移只是画框用，差几厘米不影响命中判断。
                    e.Chest = pos + Vector3.up * 0.90f;
                    e.HeadCenter = pos + Vector3.up * 1.44f;
                    e.Head = pos + Vector3.up * 1.55f;
                    e.Dist = Vector3.Distance(MyPos, pos);
                }
                catch { continue; }

                try { e.Alive = p.HealthController != null && p.HealthController.IsAlive; } catch { }

                // 骨骼：PlayerBones 只在具体类 Player 上，IPlayer 接口没有，得先 TryCast
                try
                {
                    var pl = p.TryCast<Player>();
                    var b = pl != null ? pl.PlayerBones : null;
                    if (b != null)
                    {
                        Transform tn = null, ts = null, tr = null, tl = null, tp = null;
                        try { tn = b.Neck; } catch { }
                        try { ts = b.Spine1; } catch { }
                        try { tr = b.RootJoint; } catch { }
                        try { tl = b.LeftPalm; } catch { }
                        try { tp = b.RightPalm; } catch { }
                        if (tn != null) e.Neck = tn.position;
                        if (ts != null) e.Spine = ts.position;
                        if (tr != null) e.Pelvis = tr.position;
                        if (tl != null) e.LPalm = tl.position;
                        if (tp != null) e.RPalm = tp.position;
                        e.HasBones = tn != null && tr != null;

                        // 用真实的头骨/骨盆位置，蹲下和趴下时框顶与头圈才不会被固定身高带偏
                        try
                        {
                            var hb = b.Head;
                            if (hb != null)
                            {
                                Vector3 hc = hb.position;
                                if (hc.sqrMagnitude > 0.0001f)
                                {
                                    e.HeadCenter = hc;
                                    e.Head = hc + Vector3.up * 0.11f;
                                }
                            }
                        }
                        catch { }
                        try
                        {
                            var pb = b.Pelvis;
                            if (pb != null)
                            {
                                Vector3 pp = pb.position;
                                if (pp.sqrMagnitude > 0.0001f) e.Pelvis = pp;
                            }
                        }
                        catch { }
                    }
                }
                catch { e.HasBones = false; }

                Entities.Add(e);
            }

            ScanLoot(w);
        }

        /// <summary>
        /// 地上的战利品。LootItems 是"散落的物品"，不含保险箱 / 背包 / 尸体 ——
        /// 那几类走的是另一套容器集合，等做容器 ESP 时再接。
        /// </summary>
        static void ScanLoot(GameWorld w)
        {
            Loot.Clear();
            try
            {
                var items = w.LootItems;
                if (items == null) return;
                int n = items.Count;
                for (int i = 0; i < n; i++)
                {
                    try
                    {
                        // LootItems 是 EFT 自己的 DictionaryListHydra<int, LootItem>，
                        // 不是 List —— 没有索引器，只能走 GetByIndex
                        var li = items.GetByIndex(i);
                        if (li == null) continue;
                        var t = li.transform;
                        if (t == null) continue;
                        Vector3 pos = t.position;
                        Loot.Add(new LootMark { Pos = pos, Dist = Vector3.Distance(MyPos, pos) });
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// role 是 WildSpawnType 的字符串形式。side 不能用来分阵营：
        /// 实测 Sandbox 里连 pmcBEAR / pmcUSEC 都报 Savage，只有玩家自己是 Bear。
        static EspKind Classify(string role)
        {
            if (string.IsNullOrEmpty(role)) return EspKind.Other;

            if (role.IndexOf("pmcBEAR", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.PmcBear;
            if (role.IndexOf("pmcUSEC", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.PmcUsec;
            // boss 的 role 名五花八门（bossKilla / bossBully / bossGluhar ...），统一归到 Other 之前先兜一层
            if (role.IndexOf("gifter", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Gifter;
            if (role.IndexOf("assault", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Scav;
            return EspKind.Other;
        }
    }
}

#endif
