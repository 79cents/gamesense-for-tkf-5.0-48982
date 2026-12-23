// GsWorld.cs — 数据层：把场上实体扫成一份快照 + 给 ESP 用的实时骨骼引用
//
// 为什么单独做一层：
//   ESP、自瞄、地图都要"场上有哪些人、在哪"。三处各写一遍的话，过滤规则迟早对不上，
//   会出现"框住的是 A、瞄的却是 B"这种最难查的问题。
//   所以只在这里读 GameWorld，产出统一快照，其余三处都只读快照。
//
// 频率：玩家元数据 / 阵营 / 血量 0.1 秒一次；战利品 0.25 秒一次（只扫渲染距离内）；
//       ESP 的框和骨骼直接读缓存的 Transform 引用，每帧拿最新位置，不再 10Hz 跳格。
//       每帧只读当前可见实体的少量 Transform.position，不再碰 Profile / HealthController。
//
// 只认 RegisteredPlayers，不碰 AllPlayers：48982 里 GameWorld 没有 AllPlayers，
// 实测挂上去直接 CS1061。RegisteredPlayers 是"已经注册进场景"的那批，
// 远处没激活的不在里面 —— 屏幕上本来也看不见，对 ESP 够用。
#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public enum EspKind { Me, Scav, PmcBear, PmcUsec, Gifter, Raider, Rogue, Boss, Other }

    public sealed class PlayerBoneRefs
    {
        public Transform Root;
        public bool HasBones => false;
        public bool HasFull => false;
        public bool Bound => false;
    }

    public struct EspEntity
    {
        public Vector3 Chest, Head, HeadCenter, Feet;
        public Vector3 Neck, Spine, Pelvis, LPalm, RPalm;
        public bool HasBones;
        public string Nick;
        public EspKind Kind;
        public float Dist;
        public bool Alive;
        public float ChestRatio, HeadRatio;
        public bool HasHp;
        public float ChestCur, ChestMax, HeadCur, HeadMax;
        public bool Visible;
        public float HpCur, HpMax, HpRatio;
        public bool HasArmor, HasHelmet;
        public float ArmorPct, HelmetPct;
        public int ArmorClass, HelmetClass;
        public bool HasWeapon;
        public string WeaponName;
        public int WeaponAmmo, WeaponAmmoMax;
        public bool IsAiming, IsSearching, IsCrouching, IsProne, IsSprinting;
        public BifacialTransform RootT;
        public PlayerBoneRefs Bones;
    }

    public struct LootMark
    {
        public Vector3 Pos;
        public float Dist;
        public int Key;
        public string Name;
        public double Price;
        public sbyte Tier;
        public bool Banned;
        public int Count;
    }

    public struct CorpseMark
    {
        public Vector3 Pos;
        public Vector3 BMin, BMax;
        public bool HasBounds;
        public float Dist;
        public bool Visible;
        public string Name, Role;
        public EspKind Kind;
    }

    public static class GsWorld
    {
        public const float Interval = 0.1f;
        public const float LootInterval = 0.25f;
        public static readonly List<EspEntity> Entities = new List<EspEntity>();
        public static readonly List<LootMark> Loot = new List<LootMark>();
        public static readonly List<CorpseMark> CorpseMarks = new List<CorpseMark>();
        public static bool InRaid => false;
        public static bool InHideout => false;
        public static string LocationId => "";
        public static Vector3 MyPos => Vector3.zero;
        public static float MyYaw => 0f;
        public static void Tick(float now) { }
        public static bool Pos(Transform t, out Vector3 p) { p = default; return false; }
    }
}

#else

using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using UnityEngine;

namespace Gamesense.UI
{
    public enum EspKind { Me, Scav, PmcBear, PmcUsec, Gifter, Raider, Rogue, Boss, Other }

    /// <summary>缓存的骨骼 Transform / BifacialTransform 引用。只在第一次遇到玩家时取一次，
    /// ESP 每帧直接读 position，框和骨骼跟手不再 10Hz 抽动。</summary>
    public sealed class PlayerBoneRefs
    {
        public BifacialTransform Root;
        public Transform Neck, Spine1, RootJoint, LPalm, RPalm;
        public Transform LUpperArm, RUpperArm, LForearm, RForearm;
        public BifacialTransform Head, Spine3, Pelvis, LShoulder, RShoulder;
        public BifacialTransform LThigh1, LThigh2, RThigh1, RThigh2;
        public bool HasFull;
        public bool Bound;
        public bool HasBones => Root != null && (Head != null || Neck != null);
    }

    public struct EspEntity
    {
        public IPlayer Raw;          // 旧接口（地图/自瞄兼容用）；ESP 绘制不依赖它
        public Vector3 Chest;        // 胸口（快照）
        public Vector3 Head;         // 头顶（快照，地图/自瞄用）
        public Vector3 HeadCenter;   // 头部骨骼中心（快照）
        public Vector3 Feet;         // 脚底（快照）
        public Vector3 Neck, Spine, Pelvis, LPalm, RPalm; // 旧骨骼快照（兼容保留）
        public bool HasBones;
        public string Nick;
        public EspKind Kind;
        public float Dist;           // 快照距离（地图/自瞄用）
        public bool Alive;
        // 血量快照：0.1s 刷一次，绘制层每帧直接读，不再每帧调 IL2CPP 的 GetBodyPartHealth
        public bool HasHp;
        public float ChestCur, ChestMax, HeadCur, HeadMax;
        public float ChestRatio, HeadRatio;
        // ---- ESP v3 扩展 ----
        public bool Visible;         // 10Hz 视线遮挡结果（任一关键点无遮挡 = 可见）
        public float HpCur, HpMax, HpRatio; // 七部位总血量
        public bool HasArmor, HasHelmet;
        public float ArmorPct, HelmetPct;
        public int ArmorClass, HelmetClass;
        public bool HasWeapon;
        public string WeaponName;
        public int WeaponAmmo, WeaponAmmoMax;
        public bool IsAiming, IsSearching, IsCrouching, IsProne, IsSprinting;
        // 实时引用：ESP 每帧用它们取当前位置
        public BifacialTransform RootT;
        public PlayerBoneRefs Bones;
    }

    /// <summary>地上的尸体（从 GameWorld.LootList 里的 EFT.Interactive.Corpse 扫出来）。
    /// 与 RegisteredPlayers 里的死亡玩家区分开：人死了往往已经被移出注册表，只剩尸体对象。</summary>
    public struct CorpseMark
    {
        public EFT.Interactive.Corpse Raw;
        public PlayerBody Body;
        public Vector3 Pos;
        public Vector3 BMin, BMax;   // 渲染器包围盒（世界空间轴对齐）
        public bool HasBounds;
        public float Dist;
        public bool Visible;
        public string Name, Role;
        public EspKind Kind;
    }

    /// <summary>地上的战利品。扫描阶段只收渲染距离内、并按距离排序截断的条目。</summary>
    public struct LootMark
    {
        public Vector3 Pos;
        public float Dist;
        public int Key;         // LootItem 实例指针哈希，用于标签缓存
        public string Name;
        public double Price;    // 整堆总价（单件跳蚤价 × 数量）
        public sbyte Tier;      // 0..5，按 GsItemTint 同规则分档；-1=无价格
        public bool Banned;     // 跳蚤禁售
        public int Count;       // 堆叠数量
    }

    public static class GsWorld
    {
        public const float Interval = 0.1f;
        public const float LootInterval = 0.25f;
        public const float CorpseInterval = 0.5f;

        public static readonly List<EspEntity> Entities = new List<EspEntity>(64);
        public static readonly List<LootMark> Loot = new List<LootMark>(128);
        public static readonly List<CorpseMark> CorpseMarks = new List<CorpseMark>(32);
        public static bool MapCorpsesWanted; // 地图/小地图正在显示：即使 ESP 尸体框关着也要扫描尸体

        public static bool InRaid { get; private set; }
        public static bool InHideout { get; private set; }
        public static string LocationId { get; private set; } = "";
        public static Vector3 MyPos { get; private set; }
        public static float MyYaw { get; private set; }

        /// <summary>本地玩家。自瞄要拿它的 Fireport / MovementContext / LookDirection，
        /// 这些只在具体类 Player 上，接口 IPlayer 够不着，所以这里直接把 Player 暴露出来。</summary>
        public static Player MainPlayer => _me;

        static float _next;
        static float _nextLoot;
        class CorpseCache
        {
            public PlayerBody Body;
            public Vector3 BMin, BMax;
            public bool HasBounds;
            public EspKind Kind;
            public string Role;
        }
        static readonly Dictionary<IntPtr, CorpseCache> _corpseCache = new Dictionary<IntPtr, CorpseCache>();
        static float _nextCorpse;
        static float _corpseScanAt;
        static Player _me;
        static bool _lootWasActive;
        static IntPtr _worldPtr;

        sealed class PlayerCache
        {
            public IPlayer Raw;
            public Player Pl;
            public PlayerBoneRefs Bones;
            public string Nick = "";
            public EspKind Kind = EspKind.Other;
            public string Role = "";
            public bool MetaOk;
            // 分项错峰节流：位置/骨骼每帧读；血量/战斗 0.1s；可见性 0.05s；装备 1s
            public float NextHp, NextCombat, NextVis, NextGear;
            public bool Alive;
            public bool HasHp;
            public float ChestCur, ChestMax, HeadCur, HeadMax, ChestRatio = 1f, HeadRatio = 1f;
            public float HpCur, HpMax, HpRatio = 1f;
            public bool Visible = true;
            public bool HasArmor, HasHelmet;
            public float ArmorPct, HelmetPct;
            public int ArmorClass, HelmetClass;
            public bool HasWeapon;
            public string WeaponName = "";
            public int WeaponAmmo, WeaponAmmoMax;
            public bool IsAiming, IsSearching, IsCrouching, IsProne, IsSprinting;
        }

        static readonly Dictionary<IntPtr, PlayerCache> _cache = new Dictionary<IntPtr, PlayerCache>(64);
        static readonly HashSet<IntPtr> _seen = new HashSet<IntPtr>();
        static readonly List<IntPtr> _dead = new List<IntPtr>(16);
        static readonly Dictionary<string, string> _weaponNames = new Dictionary<string, string>(64, StringComparer.Ordinal);

        // 物品名缓存：模板 ID -> 本地化名称。一个模板只解析一次，避免每次扫描都做本地化查表。
        static readonly Dictionary<string, string> _lootNames = new Dictionary<string, string>(512, StringComparer.Ordinal);
        static Comparison<LootMark> _lootCmp;

        public static void Tick(float now)
        {
            // 每个渲染帧都跑：轻量路径读实时位置/骨骼，重数据在 PlayerCache 内按 0.05~1s 错峰刷新
            ScanPlayers();

            if (!InRaid)
            {
                if (_lootWasActive || Loot.Count > 0) { Loot.Clear(); _lootWasActive = false; }
                if (CorpseMarks.Count > 0) CorpseMarks.Clear();
                return;
            }

            bool espCorpse = false;
            try { espCorpse = GsVars.B("eCorpse", false) || GsVars.B("eCorpseChams", false); } catch { espCorpse = false; }
            bool wantCorpse = espCorpse || MapCorpsesWanted;
            if (wantCorpse)
            {
                if (now >= _nextCorpse)
                {
                    _nextCorpse = now + (espCorpse ? CorpseInterval : 0.5f);
                    EnsureCorpseScan();
                }
            }
            else if (CorpseMarks.Count > 0)
            {
                CorpseMarks.Clear();
            }

            bool wantLoot = false;
            try { wantLoot = GsVars.B("pEsp", true) && GsVars.B("lEsp", true); } catch { wantLoot = false; }
            if (!wantLoot)
            {
                if (_lootWasActive || Loot.Count > 0) { Loot.Clear(); _lootWasActive = false; }
                return;
            }
            _lootWasActive = true;

            if (now < _nextLoot) return;
            _nextLoot = now + LootInterval;
            try
            {
                GameWorld w = Singleton<GameWorld>.Instance;
                if (w != null) ScanLoot(w);
            }
            catch { }
        }

        static void ScanPlayers()
        {
            Entities.Clear();
            InRaid = false;
            InHideout = false;
            LocationId = "";

            GameWorld w;
            try { w = Singleton<GameWorld>.Instance; }
            catch { _me = null; return; }
            if (w == null) { _me = null; return; }

            // 换了新一局（GameWorld 指针变化）就清掉上一局缓存的骨骼引用，防止残留/指针复用
            try
            {
                IntPtr wp = w.Pointer;
                if (wp != _worldPtr)
                {
                    _worldPtr = wp;
                    _cache.Clear();
                    _corpseCache.Clear();
                    _nextLoot = 0f;
                    _nextCorpse = 0f;
                }
            }
            catch { }

            Player me;
            try { me = w.MainPlayer; }
            catch { _me = null; return; }
            if (me == null) { _me = null; return; }

            _me = me;

            // 藏身处也是 GameWorld，但不是战局
            bool isHideout = false;
            try { isHideout = w.TryCast<HideoutGameWorld>() != null; } catch { isHideout = false; }
            if (isHideout)
            {
                InRaid = false;
                InHideout = true;
                LocationId = "";
                _cache.Clear();
                return;
            }

            InRaid = true;

            try { LocationId = w.LocationId != null ? w.LocationId.ToString() : ""; } catch { }
            try { MyPos = me.Transform.position; } catch { }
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

            Il2CppSystem.Collections.Generic.List<IPlayer> reg;
            try { reg = w.RegisteredPlayers; } catch { return; }
            if (reg == null) return;

            float now = Time.unscaledTime;
            _seen.Clear();
            Vector3 camPos; bool hasCam = TryCamPos(out camPos);
            int n = reg.Count;
            for (int i = 0; i < n; i++)
            {
                IPlayer p;
                try { p = reg[i]; } catch { continue; }
                if (p == null) continue;

                bool isMe = ReferenceEquals(p, me);
                IntPtr ptr = IntPtr.Zero;
                if (!isMe) { try { ptr = p.Pointer; } catch { } }
                if (ptr != IntPtr.Zero) _seen.Add(ptr);

                BifacialTransform root = null;
                try { root = p.Transform; } catch { }
                if (root == null) continue;

                var e = new EspEntity
                {
                    Raw = p,
                    RootT = root,
                    Nick = "",
                    Kind = isMe ? EspKind.Me : EspKind.Other,
                    Dist = 0f,
                    Alive = false,
                    HasHp = false,
                };

                if (isMe)
                {
                    Vector3 mp = default;
                    if (Pos(root, out mp))
                    {
                        e.Feet = mp;
                        e.Chest = mp + Vector3.up * 0.90f;
                        e.HeadCenter = mp + Vector3.up * 1.44f;
                        e.Head = mp + Vector3.up * 1.55f;
                    }
                    e.Alive = true;
                    Entities.Add(e);
                    continue;
                }

                PlayerCache c = null;
                if (ptr != IntPtr.Zero) _cache.TryGetValue(ptr, out c);
                if (c == null)
                {
                    c = new PlayerCache { Raw = p };
                    try { c.Pl = p.TryCast<Player>(); } catch { }
                    ReadMeta(c, p);
                    c.Bones = BindBones(p, root);
                    // 错开各玩家的重数据/射线相位，避免 20+ 敌人全部在同一帧爆发读取与 Linecast
                    int phase = i % 10;
                    c.NextHp = now + phase * 0.01f;
                    c.NextCombat = now + ((phase + 3) % 10) * 0.01f;
                    c.NextVis = now + ((phase + 5) % 10) * 0.01f;
                    c.NextGear = now + phase * 0.1f;
                    if (ptr != IntPtr.Zero) _cache[ptr] = c;
                }
                else
                {
                    if (!c.MetaOk) ReadMeta(c, p);
                    if (c.Bones == null || !c.Bones.Bound) c.Bones = BindBones(p, root);
                }

                Vector3 pos = default;
                if (!Pos(root, out pos)) continue;

                // ---- 每帧实时部分：位置 + 骨骼 transform 读取 ----
                e.Bones = c.Bones;
                e.Nick = c.Nick;
                e.Kind = c.Kind;
                e.Feet = pos;
                e.Chest = pos + Vector3.up * 0.90f;
                e.HeadCenter = pos + Vector3.up * 1.44f;
                e.Head = pos + Vector3.up * 1.55f;
                try { e.Dist = Vector3.Distance(MyPos, pos); } catch { e.Dist = 0f; }

                var br = c.Bones;
                if (br != null && br.HasBones)
                {
                    Vector3 v;
                    if (Pos(br.Head, out v)) { e.HeadCenter = v; e.Head = v + Vector3.up * 0.11f; }
                    if (TryPos(br.Neck, out v)) e.Neck = v;
                    if (TryPos(br.Spine1, out v)) e.Spine = v; else e.Spine = e.Neck;
                    if (Pos(br.Pelvis, out v)) e.Pelvis = v;
                    else if (TryPos(br.RootJoint, out v)) e.Pelvis = v;
                    if (TryPos(br.LPalm, out v)) e.LPalm = v;
                    if (TryPos(br.RPalm, out v)) e.RPalm = v;
                    e.HasBones = br.Neck != null && br.Head != null;
                }
                else
                {
                    e.HasBones = false;
                }

                // ---- 错峰重数据：血量/存活 0.1s ----
                if (now >= c.NextHp)
                {
                    c.NextHp = now + 0.1f;
                    try { RefreshHealth(p, c); } catch { c.Alive = false; }
                }
                e.Alive = c.Alive;
                e.HasHp = c.HasHp;
                e.ChestCur = c.ChestCur; e.ChestMax = c.ChestMax; e.ChestRatio = c.ChestRatio;
                e.HeadCur = c.HeadCur; e.HeadMax = c.HeadMax; e.HeadRatio = c.HeadRatio;
                e.HpCur = c.HpCur; e.HpMax = c.HpMax; e.HpRatio = c.HpRatio;

                // ---- 装备 1s ----
                if (now >= c.NextGear)
                {
                    c.NextGear = now + 1.0f;
                    try { RefreshGear(c); } catch { }
                }
                e.HasArmor = c.HasArmor; e.ArmorPct = c.ArmorPct; e.ArmorClass = c.ArmorClass;
                e.HasHelmet = c.HasHelmet; e.HelmetPct = c.HelmetPct; e.HelmetClass = c.HelmetClass;

                // ---- 武器/姿态 0.1s ----
                if (now >= c.NextCombat)
                {
                    c.NextCombat = now + 0.1f;
                    try { RefreshCombat(p, c); } catch { }
                }
                e.HasWeapon = c.HasWeapon; e.WeaponName = c.WeaponName ?? "";
                e.WeaponAmmo = c.WeaponAmmo; e.WeaponAmmoMax = c.WeaponAmmoMax;
                e.IsAiming = c.IsAiming; e.IsSearching = c.IsSearching;
                e.IsCrouching = c.IsCrouching; e.IsProne = c.IsProne; e.IsSprinting = c.IsSprinting;

                // ---- 可见性 0.1s（10Hz），用当前帧骨骼位置做 3 条射线；相位已错开 ----
                if (hasCam && now >= c.NextVis)
                {
                    c.NextVis = now + 0.10f;
                    Vector3 pv = (e.HasBones && e.Pelvis.sqrMagnitude > 0.01f) ? e.Pelvis : e.Feet + Vector3.up * 0.5f;
                    Vector3 hd = e.HeadCenter.sqrMagnitude > 0.01f ? e.HeadCenter : e.Head;
                    Vector3 ch = e.Chest.sqrMagnitude > 0.01f ? e.Chest : e.Feet + Vector3.up * 0.9f;
                    try { c.Visible = CheckVisible(camPos, hd, ch, pv); } catch { c.Visible = true; }
                }
                e.Visible = c.Visible;

                Entities.Add(e);
            }

            // 清理离场玩家的缓存，防止指针表无限增长
            if (_cache.Count > 0)
            {
                _dead.Clear();
                foreach (var kv in _cache)
                    if (!_seen.Contains(kv.Key)) _dead.Add(kv.Key);
                for (int i = 0; i < _dead.Count; i++) _cache.Remove(_dead[i]);
            }
        }

        static void RefreshHealth(IPlayer p, PlayerCache c)
        {
            bool alive = false, hasHp = false;
            float chestCur = 0f, chestMax = 0f, chestRatio = 1f;
            float headCur = 0f, headMax = 0f, headRatio = 1f;
            float hpCur = 0f, hpMax = 0f, hpRatio = 1f;
            try
            {
                var hc = p.HealthController;
                if (hc != null)
                {
                    alive = hc.IsAlive;
                    if (alive)
                    {
                        var head = hc.GetBodyPartHealth(EBodyPart.Head, false);
                        var chest = hc.GetBodyPartHealth(EBodyPart.Chest, false);
                        if (chest.Maximum > 0.01f)
                        {
                            hasHp = true;
                            chestCur = chest.Current; chestMax = chest.Maximum;
                            chestRatio = Mathf.Clamp01(chest.Current / chest.Maximum);
                            if (head.Maximum > 0.01f)
                            {
                                headCur = head.Current; headMax = head.Maximum;
                                headRatio = Mathf.Clamp01(head.Current / head.Maximum);
                            }
                        }
                        float cur = head.Current + chest.Current;
                        float max = head.Maximum + chest.Maximum;
                        var st = hc.GetBodyPartHealth(EBodyPart.Stomach, false);
                        cur += st.Current; max += st.Maximum;
                        var la = hc.GetBodyPartHealth(EBodyPart.LeftArm, false);
                        cur += la.Current; max += la.Maximum;
                        var ra = hc.GetBodyPartHealth(EBodyPart.RightArm, false);
                        cur += ra.Current; max += ra.Maximum;
                        var ll = hc.GetBodyPartHealth(EBodyPart.LeftLeg, false);
                        cur += ll.Current; max += ll.Maximum;
                        var rl = hc.GetBodyPartHealth(EBodyPart.RightLeg, false);
                        cur += rl.Current; max += rl.Maximum;
                        if (max > 0.01f) { hpCur = cur; hpMax = max; hpRatio = Mathf.Clamp01(cur / max); }
                    }
                }
            }
            catch { alive = false; }
            c.Alive = alive; c.HasHp = hasHp;
            c.ChestCur = chestCur; c.ChestMax = chestMax; c.ChestRatio = chestRatio;
            c.HeadCur = headCur; c.HeadMax = headMax; c.HeadRatio = headRatio;
            c.HpCur = hpCur; c.HpMax = hpMax; c.HpRatio = hpRatio;
        }

        static void RefreshCombat(IPlayer p, PlayerCache c)
        {
            var pl = c != null ? c.Pl : null;
            if (pl == null) return;
            try { c.IsSprinting = pl.IsSprintEnabled; } catch { }
            try
            {
                var pose = pl.Pose;
                bool prone = pose == EPlayerPose.Prone;
                try { prone = prone || pl.IsInPronePose; } catch { }
                c.IsProne = prone;
                c.IsCrouching = !prone && pose == EPlayerPose.Duck;
            }
            catch { }

            c.IsAiming = false;
            c.HasWeapon = false;
            c.WeaponName = "";
            c.WeaponAmmo = 0; c.WeaponAmmoMax = 0;
            try
            {
                var fc = pl.HandsController as Player.FirearmController;
                if (fc != null)
                {
                    bool aim = false;
                    try { aim = fc.IsAiming; } catch { }
                    try
                    {
                        var pwa = pl.ProceduralWeaponAnimation;
                        if (pwa != null) aim = aim || pwa.IsAiming;
                    }
                    catch { }
                    c.IsAiming = aim;

                    Weapon w = null;
                    try { w = fc.Weapon; } catch { }
                    if (w != null)
                    {
                        c.HasWeapon = true;
                        c.WeaponName = WeaponName(w);
                        int cur, max;
                        if (ReadAmmo(w, out cur, out max))
                        {
                            c.WeaponAmmo = cur;
                            c.WeaponAmmoMax = max;
                        }
                    }
                }
            }
            catch { }
            c.IsSearching = false; // 搜刮标记已移除，不再每轮枚举 SearchOperations
        }

        static void RefreshGear(PlayerCache c)
{
            if (c == null) return;
            float now = Time.unscaledTime;
            if (now < c.NextGear) return;
            c.NextGear = now + 1.0f;

            bool hasA = false, hasH = false;
            float ap = 0f, hp = 0f;
            int ac = 0, hc = 0;
            try
            {
                var pl = c.Pl;
                var profile = pl != null ? pl.Profile : null;
                var inv = profile != null ? profile.Inventory : null;
                var eq = inv != null ? inv.Equipment : null;
                if (eq != null)
                {
                    try
                    {
                        var slot = eq.GetSlot(EquipmentSlot.ArmorVest);
                        var item = slot != null ? slot.ContainedItem : null;
                        if (item != null)
                        {
                            hasA = true;
                            ReadArmor(item, out ap, out ac);
                        }
                    }
                    catch { }
                    try
                    {
                        var slot = eq.GetSlot(EquipmentSlot.Headwear);
                        var item = slot != null ? slot.ContainedItem : null;
                        if (item != null)
                        {
                            hasH = true;
                            ReadArmor(item, out hp, out hc);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            c.HasArmor = hasA; c.ArmorPct = ap; c.ArmorClass = ac;
            c.HasHelmet = hasH; c.HelmetPct = hp; c.HelmetClass = hc;
        }

        static void ReadArmor(Item item, out float pct, out int cls)
        {
            pct = 1f; cls = 0;
            try
            {
                var ac = item.GetItemComponent<ArmorComponent>();
                if (ac != null) cls = Convert.ToInt32(ac.ArmorClass);
            }
            catch { }
            try
            {
                var rc = item.GetItemComponent<RepairableComponent>();
                if (rc != null && rc.MaxDurability > 0.01f)
                    pct = Mathf.Clamp01(rc.Durability / rc.MaxDurability);
            }
            catch { }
        }

        static string WeaponName(Weapon weapon)
        {
            string tid = null;
            try { tid = weapon.TemplateId; } catch { }
            if (!string.IsNullOrEmpty(tid) && _weaponNames.TryGetValue(tid, out var cached)) return cached;
            string name = "";
            try
            {
                if (!string.IsNullOrEmpty(tid))
                {
                    try
                    {
                        string loc = LocalizationExtensions.Localized(tid + " ShortName", EStringCase.None);
                        if (!string.IsNullOrWhiteSpace(loc) && !loc.Contains("ShortName") && loc.Length < 40)
                            name = loc.Trim();
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(name))
                {
                    try { if (!string.IsNullOrWhiteSpace(weapon.ShortName)) name = weapon.ShortName.Trim(); } catch { }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(name)) name = "—";
            if (!string.IsNullOrEmpty(tid))
            {
                if (_weaponNames.Count > 256) _weaponNames.Clear();
                _weaponNames[tid] = name;
            }
            return name;
        }

        static bool ReadAmmo(Weapon weapon, out int cur, out int max)
        {
            cur = 0; max = 0;
            try
            {
                int reloadMode = (int)weapon.ReloadMode;
                if (reloadMode == 2)
                {
                    cur = Math.Max(0, weapon.ChamberAmmoCount);
                    max = weapon.Chambers != null ? Math.Max(0, weapon.Chambers.Length) : 0;
                }
                else
                {
                    var mag = weapon.GetCurrentMagazine();
                    int chamber = Math.Max(0, weapon.ChamberAmmoCount);
                    if (mag != null)
                    {
                        cur = Math.Max(0, mag.Count) + chamber;
                        max = mag.MaxCount > 0 ? mag.MaxCount : Math.Max(0, weapon.GetMaxMagazineCount());
                    }
                    else
                    {
                        cur = Math.Max(0, weapon.GetCurrentMagazineCount());
                        max = Math.Max(0, weapon.GetMaxMagazineCount());
                    }
                }
                return true;
            }
            catch { return false; }
        }

        static bool TryCamPos(out Vector3 p)
        {
            p = default;
            try
            {
                Camera cam = Camera.main;
                if (cam == null) return false;
                p = cam.transform.position;
                return true;
            }
            catch { return false; }
        }

        static bool CheckVisible(Vector3 camPos, Vector3 a, Vector3 b, Vector3 c)
        {
            int mask = 0;
            try { mask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.PlayerStaticDoorMask; }
            catch { mask = 0; }
            if (mask == 0) return true;
            try
            {
                if (!Physics.Linecast(camPos, a, mask)) return true;
                if (!Physics.Linecast(camPos, b, mask)) return true;
                if (!Physics.Linecast(camPos, c, mask)) return true;
            }
            catch { return true; }
            return false;
        }

        /// <summary>单点视线判定（与 CheckVisible 同一套碰撞 mask），供 ESP 骨骼逐关节遮挡分色用。</summary>
        public static bool IsPointVisible(Vector3 camPos, Vector3 p)
        {
            int mask = 0;
            try { mask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.PlayerStaticDoorMask; }
            catch { mask = 0; }
            if (mask == 0) return true;
            try { return !Physics.Linecast(camPos, p, mask); }
            catch { return true; }
        }

        // ---------- 暴力模式：考虑穿透的射击视线 ----------
        static readonly RaycastHit[] _lofHits = new RaycastHit[64];
        static int _lofLogLeft = 12;
        static float _lofLogNext;

        /// <summary>
        /// 射击视线判定：玻璃/铁丝网/格栅/布帘/纸板直接放行；木门/木板/薄厚金属/塑料等按
        /// BallisticCollider.PenetrationLevel 与当前子弹 PenetrationPower 比较；混凝土/石头/地面等硬物仍阻挡。
        /// </summary>
        public static bool HasLineOfFire(Vector3 camPos, Vector3 p, float ammoPen)
        {
            int mask = 0;
            try { mask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.PlayerStaticDoorMask; }
            catch { mask = 0; }
            if (mask == 0) return true;

            Vector3 d = p - camPos;
            float dist = d.magnitude;
            if (dist < 0.1f) return true;
            Vector3 dir = d / dist;

            int n;
            try { n = Physics.RaycastNonAlloc(camPos, dir, _lofHits, dist, mask, QueryTriggerInteraction.Ignore); }
            catch
            {
                try { return !Physics.Linecast(camPos, p, mask); } catch { return true; }
            }
            if (n <= 0) return true;

            for (int i = 1; i < n; i++)
            {
                RaycastHit key = _lofHits[i];
                int j = i - 1;
                while (j >= 0 && _lofHits[j].distance > key.distance)
                {
                    _lofHits[j + 1] = _lofHits[j];
                    j--;
                }
                _lofHits[j + 1] = key;
            }

            float pen = Mathf.Max(ammoPen, 1f);
            int passed = 0;
            int playerMask = 0;
            try { playerMask = LayersMaskController.PlayerMask; } catch { }

            for (int i = 0; i < n; i++)
            {
                RaycastHit h = _lofHits[i];
                Collider col = h.collider;
                if (col == null) continue;

                if (playerMask != 0)
                {
                    try { if ((playerMask & (1 << col.gameObject.layer)) != 0) continue; } catch { }
                }

                BallisticCollider bc = null;
                try { bc = col.GetComponentInParent<BallisticCollider>(); } catch { }
                MaterialType mat = MaterialType.None;
                float lvl = 0f;
                if (bc != null)
                {
                    try { mat = bc.TypeOfMaterial; } catch { }
                    try { lvl = bc.PenetrationLevel; } catch { }
                }

                EFT.Interactive.Door dr = null;
                try { dr = col.GetComponentInParent<EFT.Interactive.Door>(); } catch { }
                bool isDoor = dr != null;

                if (IsFreePassMaterial(mat))
                {
                    passed++;
                    if (passed > 4) return false;
                    continue;
                }

                if (bc == null || mat == MaterialType.None)
                {
                    string nm = ColliderNameChain(col);
                    if (LooksLikeGlassName(nm))
                    {
                        passed++;
                        if (passed > 4) return false;
                        continue;
                    }
                    if (isDoor)
                    {
                        bool breach = false;
                        try { breach = dr.CanBeBreached; } catch { }
                        float needDoor = breach ? 15f : 25f;
                        if (pen + 0.01f < needDoor) { LogBlocked(h, mat, lvl, pen, "门(无材质)"); return false; }
                        pen = Mathf.Max(1f, pen - needDoor * 0.45f) * 0.85f;
                        passed++;
                        if (passed > 4) return false;
                        continue;
                    }
                    LogBlocked(h, mat, lvl, pen, "无材质碰撞体");
                    return false;
                }

                float need = MaterialNeed(mat, lvl);
                if (isDoor)
                {
                    bool breach = false;
                    try { breach = dr.CanBeBreached; } catch { }
                    float cap = breach ? 22f : 35f;
                    if (need > cap) need = cap;
                }

                if (IsHardBlockMaterial(mat))
                {
                    // 硬物默认阻挡；只有预制体明确配置了较低穿透等级且子弹穿深明显足够时才放行
                    if (lvl <= 0.01f || lvl >= 60f || pen < lvl * 1.2f)
                    {
                        LogBlocked(h, mat, lvl, pen, "硬物");
                        return false;
                    }
                    pen = Mathf.Max(1f, pen - lvl * 0.65f) * 0.7f;
                    passed++;
                    if (passed > 4) return false;
                    continue;
                }

                if (pen + 0.01f < need)
                {
                    LogBlocked(h, mat, lvl, pen, "穿深不足");
                    return false;
                }

                pen = Mathf.Max(1f, pen - Mathf.Max(need * 0.45f, 3f)) * 0.85f;
                passed++;
                if (passed > 4) return false;
            }
            return true;
        }

        static bool IsFreePassMaterial(MaterialType m)
        {
            switch (m)
            {
                case MaterialType.Glass:
                case MaterialType.GlassShattered:
                case MaterialType.GlassVisor:
                case MaterialType.Chainfence:
                case MaterialType.Grate:
                case MaterialType.Fabric:
                case MaterialType.Cardboard:
                case MaterialType.GarbagePaper:
                case MaterialType.GrassHigh:
                case MaterialType.GrassLow:
                case MaterialType.Water:
                case MaterialType.WaterPuddle:
                case MaterialType.Swamp:
                case MaterialType.Snow:
                    return true;
                default:
                    return false;
            }
        }

        static bool IsHardBlockMaterial(MaterialType m)
        {
            switch (m)
            {
                case MaterialType.Asphalt:
                case MaterialType.Body:
                case MaterialType.Concrete:
                case MaterialType.Gravel:
                case MaterialType.Mud:
                case MaterialType.Pebbles:
                case MaterialType.Soil:
                case MaterialType.SoilForest:
                case MaterialType.Stone:
                case MaterialType.Tile:
                case MaterialType.BodyArmor:
                case MaterialType.Helmet:
                case MaterialType.HelmetRicochet:
                case MaterialType.MetalNoDecal:
                    return true;
                default:
                    return false;
            }
        }

        static float MaterialNeed(MaterialType m, float lvl)
        {
            float baseline;
            switch (m)
            {
                case MaterialType.Glass:
                case MaterialType.GlassShattered:
                case MaterialType.GlassVisor:
                case MaterialType.Chainfence:
                case MaterialType.Grate:
                case MaterialType.Fabric:
                case MaterialType.Cardboard:
                    return 0f;
                case MaterialType.GarbagePaper: baseline = 5f; break;
                case MaterialType.GenericSoft: baseline = 8f; break;
                case MaterialType.Plastic: baseline = 12f; break;
                case MaterialType.WoodThin: baseline = 15f; break;
                case MaterialType.Tyre:
                case MaterialType.Rubber: baseline = 16f; break;
                case MaterialType.GarbageMetal:
                case MaterialType.MetalThin: baseline = 20f; break;
                case MaterialType.WoodThick: baseline = 32f; break;
                case MaterialType.GenericHard: baseline = 40f; break;
                case MaterialType.MetalThick: baseline = 55f; break;
                default: baseline = 30f; break;
            }
            if (lvl > 0.01f && lvl <= 250f) return lvl;
            return baseline;
        }

        static string ColliderNameChain(Collider col)
        {
            try
            {
                string s = "";
                Transform t = col != null ? col.transform : null;
                for (int i = 0; t != null && i < 4; i++, t = t.parent)
                {
                    if (s.Length > 0) s += "|";
                    s += t.name;
                }
                return s.ToLowerInvariant();
            }
            catch { return ""; }
        }

        static bool LooksLikeGlassName(string nm)
        {
            if (string.IsNullOrEmpty(nm)) return false;
            return nm.Contains("glass") || nm.Contains("window") || nm.Contains("стекл") || nm.Contains("витрин");
        }

        static void LogBlocked(RaycastHit h, MaterialType mat, float lvl, float pen, string why)
        {
            try
            {
                float now = Time.unscaledTime;
                if (now < _lofLogNext || _lofLogLeft <= 0) return;
                _lofLogNext = now + 2f;
                _lofLogLeft--;
                string nm = h.collider != null ? ColliderNameChain(h.collider) : "?";
                Debug.Log("[Gamesense] Rage 阻挡原因=" + why + " 材质=" + mat + " 穿透等级=" + lvl.ToString("0.0")
                          + " 子弹穿深=" + pen.ToString("0") + " 碰撞体=" + nm);
            }
            catch { }
        }

        public static void EnsureCorpseScan()
        {
            if (!InRaid) return;
            float now = Time.unscaledTime;
            if (now - _corpseScanAt < CorpseInterval) return;
            _corpseScanAt = now;
            try
            {
                GameWorld cw = Singleton<GameWorld>.Instance;
                if (cw != null) ScanCorpses(cw);
            }
            catch { }
        }

        static void ScanCorpses(GameWorld w)
        {
            CorpseMarks.Clear();
            Vector3 camPos; bool hasCam = TryCamPos(out camPos);
            try
            {
                var list = w.LootList;
                if (list == null) return;
                int n = list.Count;
                for (int i = 0; i < n; i++)
                {
                    EFT.Interactive.Corpse c = null;
                    PlayerBody body = null;
                    try
                    {
                        var k = list[i];
                        if (k == null) continue;
                        c = k.TryCast<EFT.Interactive.Corpse>();
                        if (c == null) continue;
                        body = c.PlayerBody;
                    }
                    catch { continue; }
                    if (c == null) continue;

                    Vector3 pos;
                    try { pos = c.transform.position; } catch { continue; }
                    if (pos.sqrMagnitude < 0.01f) continue;

                    IntPtr cptr = IntPtr.Zero;
                    try { cptr = c.Pointer; } catch { }
                    CorpseCache cc = null;
                    if (cptr != IntPtr.Zero) _corpseCache.TryGetValue(cptr, out cc);
                    if (cc == null || cc.Body != body)
                    {
                        Vector3 bmin2 = pos - new Vector3(0.45f, 0.25f, 0.45f);
                        Vector3 bmax2 = pos + new Vector3(0.45f, 0.45f, 0.45f);
                        bool hasBounds2 = false;
                        try
                        {
                            if (body != null)
                            {
                                var smrs = body.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                                if (smrs != null)
                                {
                                    for (int j = 0; j < smrs.Length; j++)
                                    {
                                        var r = smrs[j];
                                        if (r == null) continue;
                                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                                        var b = r.bounds;
                                        if (b.size.sqrMagnitude < 0.0005f) continue;
                                        if (b.size.x > 3.2f || b.size.y > 3.2f || b.size.z > 3.2f) continue;
                                        if ((b.center - pos).sqrMagnitude > 6.25f) continue;
                                        if (!hasBounds2) { bmin2 = b.min; bmax2 = b.max; hasBounds2 = true; }
                                        else { bmin2 = Vector3.Min(bmin2, b.min); bmax2 = Vector3.Max(bmax2, b.max); }
                                    }
                                }
                            }
                        }
                        catch { }
                        cc = new CorpseCache { Body = body, BMin = bmin2, BMax = bmax2, HasBounds = hasBounds2, Role = "Other" };
                        try
                        {
                            string side = c.Side.ToString();
                            if (side.IndexOf("Usec", StringComparison.OrdinalIgnoreCase) >= 0) { cc.Kind = EspKind.PmcUsec; cc.Role = "USEC"; }
                            else if (side.IndexOf("Bear", StringComparison.OrdinalIgnoreCase) >= 0) { cc.Kind = EspKind.PmcBear; cc.Role = "BEAR"; }
                            else if (side.IndexOf("Savage", StringComparison.OrdinalIgnoreCase) >= 0) { cc.Kind = EspKind.Scav; cc.Role = "SCAV"; }
                            else { cc.Kind = EspKind.Other; cc.Role = side; }
                        }
                        catch { }
                        if (cptr != IntPtr.Zero) _corpseCache[cptr] = cc;
                    }
                    Vector3 bmin = cc.BMin, bmax = cc.BMax;
                    bool hasBounds = cc.HasBounds;

                    // 包围盒太扁就撑开一点，至少能画个可读的框
                    Vector3 ext = bmax - bmin;
                    if (ext.y < 0.35f) { bmax.y += 0.35f - ext.y; }
                    if (ext.x < 0.45f) { float e2 = (0.45f - ext.x) * 0.5f; bmin.x -= e2; bmax.x += e2; }
                    if (ext.z < 0.65f) { float e2 = (0.65f - ext.z) * 0.5f; bmin.z -= e2; bmax.z += e2; }

                    var cm = new CorpseMark
                    {
                        Raw = c,
                        Body = body,
                        Pos = pos,
                        BMin = bmin,
                        BMax = bmax,
                        HasBounds = hasBounds,
                        Dist = Vector3.Distance(MyPos, pos),
                        Visible = true,
                        Name = "",
                        Role = cc.Role ?? "Other",
                        Kind = cc.Kind,
                    };

                    if (hasCam)
                    {
                        Vector3 mid = (bmin + bmax) * 0.5f;
                        Vector3 top = new Vector3(mid.x, bmax.y - 0.1f, mid.z);
                        Vector3 bot = new Vector3(mid.x, bmin.y + 0.1f, mid.z);
                        cm.Visible = CheckVisible(camPos, mid, top, bot);
                    }

                    CorpseMarks.Add(cm);
                }
            }
            catch { }
        }

        static void ReadMeta(PlayerCache c, IPlayer p)
        {
            try { c.Nick = p.Profile != null ? (p.Profile.Nickname ?? "") : ""; } catch { }
            try
            {
                string role = p.Profile != null && p.Profile.Info != null && p.Profile.Info.Settings != null
                              ? p.Profile.Info.Settings.Role.ToString() : "";
                if (!string.IsNullOrEmpty(role))
                {
                    c.Role = role;
                    c.Kind = Classify(role);
                    c.MetaOk = true;
                }
            }
            catch { }
        }

        /// <summary>取玩家骨骼引用。PlayerBones 在具体类 Player 上，需要 TryCast。
        /// 48982 的 PlayerBones 实际含完整四肢/肩/大腿节点，网上旧说法（只有 5 个点）不对。</summary>
        static PlayerBoneRefs BindBones(IPlayer p, BifacialTransform root)
        {
            var br = new PlayerBoneRefs { Root = root };
            try
            {
                var pl = p.TryCast<Player>();
                var b = pl != null ? pl.PlayerBones : null;
                if (b == null) return br;

                try { br.Neck = b.Neck; } catch { }
                try { br.Spine1 = b.Spine1; } catch { }
                try { br.RootJoint = b.RootJoint; } catch { }
                try { br.LPalm = b.LeftPalm; } catch { }
                try { br.RPalm = b.RightPalm; } catch { }
                try { br.Head = b.Head; } catch { }
                try { br.Spine3 = b.Spine3; } catch { }
                try { br.Pelvis = b.Pelvis; } catch { }
                try { br.LShoulder = b.LeftShoulder; } catch { }
                try { br.RShoulder = b.RightShoulder; } catch { }
                try { br.LThigh1 = b.LeftThigh1; } catch { }
                try { br.LThigh2 = b.LeftThigh2; } catch { }
                try { br.RThigh1 = b.RightThigh1; } catch { }
                try { br.RThigh2 = b.RightThigh2; } catch { }

                Vector3 right = Vector3.right;
                Vector3 center = default;
                try { center = root.position; right = root.right; } catch { }

                // 上臂 / 前臂是数组（不保证 0=左、1=右），按在身体右方向上的投影分左右
                try
                {
                    var ua = b.Upperarms;
                    if (ua != null && ua.Length >= 2)
                    {
                        var t0 = ua[0]; var t1 = ua[1];
                        if (t0 != null && t1 != null)
                        {
                            Vector3 p0, p1;
                            if (TryPos(t0, out p0) && TryPos(t1, out p1))
                            {
                                if (Vector3.Dot(p0 - center, right) > Vector3.Dot(p1 - center, right))
                                { br.RUpperArm = t0; br.LUpperArm = t1; }
                                else
                                { br.LUpperArm = t0; br.RUpperArm = t1; }
                            }
                            else { br.LUpperArm = t0; br.RUpperArm = t1; }
                        }
                    }
                }
                catch { }

                try
                {
                    var fa = b.Forearms;
                    if (fa != null && fa.Length >= 2)
                    {
                        var t0 = fa[0]; var t1 = fa[1];
                        if (t0 != null && t1 != null)
                        {
                            Vector3 p0, p1;
                            if (TryPos(t0, out p0) && TryPos(t1, out p1))
                            {
                                if (Vector3.Dot(p0 - center, right) > Vector3.Dot(p1 - center, right))
                                { br.RForearm = t0; br.LForearm = t1; }
                                else
                                { br.LForearm = t0; br.RForearm = t1; }
                            }
                            else { br.LForearm = t0; br.RForearm = t1; }
                        }
                    }
                }
                catch { }

                br.HasFull = br.Neck != null && (br.Head != null || br.Pelvis != null)
                             && br.LUpperArm != null && br.RUpperArm != null
                             && br.LForearm != null && br.RForearm != null
                             && br.LPalm != null && br.RPalm != null;
            }
            catch { }
            br.Bound = true;
            return br;
        }

        static bool TryPos(Transform t, out Vector3 p)
        {
            p = default;
            if (t == null) return false;
            try
            {
                p = t.position;
                return p.sqrMagnitude > 0.0001f;
            }
            catch { return false; }
        }

        static bool Pos(BifacialTransform b, out Vector3 p)
        {
            p = default;
            if (b == null) return false;
            try
            {
                p = b.position;
                return p.sqrMagnitude > 0.0001f;
            }
            catch { return false; }
        }

        public static bool TryRoot(BifacialTransform t, out Vector3 p) => Pos(t, out p);
        public static bool TryHeadCenter(PlayerBoneRefs br, out Vector3 p)
        {
            p = default;
            if (br == null) return false;
            return Pos(br.Head, out p);
        }
        public static bool TryBone(Transform t, out Vector3 p) => TryPos(t, out p);
        public static bool TryBone(BifacialTransform b, out Vector3 p) => Pos(b, out p);

        /// <summary>
        /// 地上的战利品。LootItems 是"散落的物品"，不含保险箱 / 背包 / 尸体 ——
        /// 那几类走的是另一套容器集合，等做容器 ESP 时再接。
        ///
        /// 只保留渲染距离内的；带上本地化名称 / 总价 / 档位；按距离升序取最近 N 个，
        /// 不再把全图物品塞进来然后画列表最前面的 64 个（剩下的全是远处空气）。
        /// </summary>
        static void ScanLoot(GameWorld w)
        {
            Loot.Clear();
            float range = 60f;
            int maxMarks = 32;
            float minValue = 0f;
            try
            {
                range = Mathf.Clamp(GsVars.F("lLootDist", 60f), 5f, 200f);
                maxMarks = Mathf.Clamp((int)GsVars.F("lLootMax", 32f), 8, 64);
                minValue = Mathf.Max(0f, GsVars.F("lLootValuable", 0f)) * 1000f;
            }
            catch { }
            float rangeSq = range * range;
            Vector3 origin = MyPos;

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
                        float dx = pos.x - origin.x, dy = pos.y - origin.y, dz = pos.z - origin.z;
                        float sq = dx * dx + dy * dy + dz * dz;
                        if (sq > rangeSq) continue;

                        var item = li.Item;
                        if (item == null) continue;

                        string tid = null;
                        try { tid = item.StringTemplateId; } catch { }
                        string name = null;
                        if (string.IsNullOrEmpty(tid) || !_lootNames.TryGetValue(tid, out name))
                        {
                            name = ResolveName(item, tid);
                            if (!string.IsNullOrEmpty(tid)) _lootNames[tid] = name;
                        }

                        int count = 1;
                        try { int sc = item.StackObjectsCount; if (sc > 1) count = Math.Min(sc, 999); } catch { }

                        double unit = 0.0;
                        try { unit = GsItemTint.ItemFullPrice(item); } catch { }
                        double total = unit * count;
                        if (minValue > 0f && total < minValue) continue;

                        int tier = -1;
                        bool banned = false;
                        try { tier = GsItemTint.EspTier(item, out banned); } catch { }

                        int key = 0;
                        try { key = li.Pointer.GetHashCode(); } catch { }

                        Loot.Add(new LootMark
                        {
                            Pos = pos,
                            Dist = Mathf.Sqrt(sq),
                            Key = key,
                            Name = name ?? "",
                            Price = total,
                            Tier = (sbyte)tier,
                            Banned = banned,
                            Count = count,
                        });
                    }
                    catch { }
                }
            }
            catch { }

            if (Loot.Count > 1)
            {
                if (_lootCmp == null) _lootCmp = (a, b) => a.Dist.CompareTo(b.Dist);
                Loot.Sort(_lootCmp);
            }
            if (Loot.Count > maxMarks)
                Loot.RemoveRange(maxMarks, Loot.Count - maxMarks);
        }

        static string ResolveName(Item item, string tid)
        {
            string name = "";
            try
            {
                string key = item.Name;
                name = Localized(key);
                if (string.IsNullOrEmpty(name) || name.Length > 18)
                {
                    string sk = item.ShortName;
                    string sn = Localized(sk);
                    if (!string.IsNullOrEmpty(sn)) name = sn;
                    else if (string.IsNullOrEmpty(name)) name = !string.IsNullOrEmpty(key) ? key : (sk ?? "");
                }
            }
            catch { }
            if (string.IsNullOrEmpty(name)) name = tid ?? "物品";
            if (name.Length > 22) name = name.Substring(0, 22) + "…";
            return name;
        }

        static string Localized(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            try
            {
                string s = LocalizationExtensions.Localized(id, EStringCase.None);
                return string.IsNullOrEmpty(s) ? id : s;
            }
            catch { return id; }
        }

        /// <summary>role 是 WildSpawnType 的字符串形式。side 不能用来分阵营：
        /// 实测 Sandbox 里连 pmcBEAR / pmcUSEC 都报 Savage，只有玩家自己是 Bear。</summary>
        static EspKind Classify(string role)
        {
            if (string.IsNullOrEmpty(role)) return EspKind.Other;

            if (role.IndexOf("pmcBEAR", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.PmcBear;
            if (role.IndexOf("pmcUSEC", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.PmcUsec;
            if (role.IndexOf("gifter", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Gifter;

            // 先认特殊阵营，再认 Boss（Boss 名如 bossKilla / bossBully / bossGluhar / bossKnight...）
            if (role.IndexOf("pmcBot", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Raider;
            if (role.IndexOf("exUsec", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Rogue;
            if (role.IndexOf("boss", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Boss;
            if (role.IndexOf("follower", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Other;

            if (role.IndexOf("assault", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("marksman", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("sniper", StringComparison.OrdinalIgnoreCase) >= 0) return EspKind.Scav;
            return EspKind.Other;
        }
    }
}

#endif
