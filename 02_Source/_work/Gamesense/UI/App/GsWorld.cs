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
        public byte Kind;       // 0=散落物品 1=任务道具 2=未搜索容器
        public Transform Target; // 用于遮挡检测时排除自身模型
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
using EFT.Vehicle;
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
        // 实际蒙皮骨架（来自 PlayerBody.SkeletonRootJoint.Bones / BifacialTransform.Original）
        // 索引与 GsEsp 20 关节拓扑一致；1=头中心 2=颈 3=胸 4=胃 5=骨盆，6-8 左臂 9-11 右臂，
        // 12-14 左腿 15-17 右腿，18-19 左右肩；0 为空（头顶由构建时按头部尺寸计算）。
        public Transform[] J;
        // 模型内部骨架与轮廓：脚踝终点（小腿末端）、身体/头部渲染器、渲染层
        public Transform LAnkle, RAnkle;
        public Renderer[] BodyRnds, HeadRnds;
        public int RenderLayer;
        public bool ModelBound;
        public int ActiveSig;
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
        public int Key;         // LootItem / LootableContainer 实例指针哈希，用于标签/可见性缓存
        public string Name;
        public double Price;    // 整堆总价（单件跳蚤价 × 数量）
        public sbyte Tier;      // 0..5，按 GsItemTint 同规则分档；-1=无价格
        public bool Banned;     // 跳蚤禁售
        public int Count;       // 堆叠数量
        public byte Kind;       // 0=散落物品 1=任务道具 2=未搜索容器
        public Transform Target; // 用于遮挡检测时排除自身模型
    }

    public static class GsWorld
    {
        public const float Interval = 0.1f;
        public const float LootInterval = 0.25f;
        public const float CorpseInterval = 0.25f;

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

        /// <summary>BTR 装甲车/车内乘客保护：自瞄和暴力都不把 BTR 里的人（含车载机枪手）当目标。
        /// 玩家在 BTR 里时 BtrState 不为 Outside；同时用 BTRVehicle.IsPassenger 兜底，
        /// 以及 BtrController.BotShooterBtr 的车载机枪手。</summary>
        public static bool IsBtrProtected(IPlayer p)
        {
            if (p == null) return false;
            try { if (p.BtrState != EPlayerBtrState.Outside) return true; } catch { }
            try
            {
                var ctl = BtrController.Instance;
                if (ctl == null) return false;
                var bv = ctl.BtrVehicle;
                if (bv != null)
                {
                    BTRPassenger dummy;
                    if (bv.IsPassenger(p, out dummy)) return true;
                }
                var shooter = ctl.BotShooterBtr;
                if (shooter != null)
                {
                    var sp = shooter.GetPlayer;
                    if (sp != null)
                    {
                        try { if (sp.Pointer == p.Pointer) return true; } catch { }
                        try
                        {
                            string a = sp.ProfileId, b = p.ProfileId;
                            if (!string.IsNullOrEmpty(a) && a == b) return true;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        static float _nextLoot;
        class CorpseCache
        {
            public PlayerBody Body;
            public SkinnedMeshRenderer[] Smrs;   // 缓存渲染器引用，四分频刷新包围盒时不重复 GetComponentsInChildren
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
            public float NextHp, NextCombat, NextVis, NextGear, NextModel;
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

        // 物品标记「仅可见」：只由墙体/地形/关闭的门遮挡，忽略家具/容器/物品模型；带短暂保持避免频闪。
        struct LootVisState { public float NextCheck, HideAt; public bool Visible; }
        static readonly Dictionary<int, LootVisState> _lootVisCache = new Dictionary<int, LootVisState>(128);
        static readonly RaycastHit[] _lootVisHits = new RaycastHit[48];
        static readonly List<EFT.Interactive.LootableContainer> _containerCache = new List<EFT.Interactive.LootableContainer>(128);
        static float _nextContainerScan;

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
                    _lootVisCache.Clear();
                    _containerCache.Clear();
                    _nextContainerScan = 0f;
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
                // 每秒重绑一次：模型换 LOD 后，当前启用的 SkinnedMeshRenderer 可能换成另一批
            // bones；跟着当前激活渲染器刷新关节和包围盒，骨骼/方框才不会在某个距离段突然偏移。
                e.Bones = c.Bones;
                if (c.Bones != null && c.Pl != null && now >= c.NextModel)
                {
                    c.NextModel = now + 1.0f;
                    try { BindModel(c.Pl, c.Bones); } catch { }
                }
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

        /// <summary>
        /// 物品标记「仅可见」：只看墙/建筑结构/地形/关闭的门。
        /// 家具、电脑、椅子、箱子、物品自身模型、人物、玻璃窗都不算遮挡；带 0.18s 保持避免频闪。
        /// </summary>
        public static bool IsLootMarkerVisible(int key, Transform target, Vector3 camPos, Vector3 point)
        {
            float now = Time.unscaledTime;
            LootVisState st;
            if (!_lootVisCache.TryGetValue(key, out st)) st.Visible = true;
            if (now >= st.NextCheck)
            {
                st.NextCheck = now + 0.08f;
                bool blocked = IsBlockedByWall(camPos, target, point);
                if (!blocked)
                {
                    st.Visible = true;
                    st.HideAt = 0f;
                }
                else if (!st.Visible)
                {
                    st.HideAt = 0f;
                }
                else if (st.HideAt <= 0f)
                {
                    st.HideAt = now + 0.18f;
                }
                else if (now >= st.HideAt)
                {
                    st.Visible = false;
                    st.HideAt = 0f;
                }
            }
            else if (st.Visible && st.HideAt > 0f && now >= st.HideAt)
            {
                st.Visible = false;
                st.HideAt = 0f;
            }
            _lootVisCache[key] = st;
            return st.Visible;
        }

        static bool IsBlockedByWall(Vector3 camPos, Transform target, Vector3 point)
        {
            int mask = 0;
            try { mask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.PlayerStaticDoorMask; }
            catch { mask = 0; }
            if (mask == 0) return false;
            Vector3 d = point - camPos;
            float dist = d.magnitude;
            if (dist < 0.2f) return false;
            int n;
            try { n = Physics.RaycastNonAlloc(camPos, d / dist, _lootVisHits, dist, mask, QueryTriggerInteraction.Ignore); }
            catch { return false; }
            for (int i = 0; i < n; i++)
            {
                var h = _lootVisHits[i];
                if (h.collider == null) continue;
                if (h.distance >= dist - 0.15f) continue;
                if (IsWallCollider(h.collider, target)) return true;
            }
            return false;
        }

        static bool IsUnderTransform(Transform t, Transform root)
        {
            if (t == null || root == null) return false;
            for (int i = 0; i < 16 && t != null; i++)
            {
                if (t == root) return true;
                t = t.parent;
            }
            return false;
        }

        static bool IsWallCollider(Collider col, Transform target)
        {
            if (col == null) return false;
            if (target != null && IsUnderTransform(col.transform, target)) return false;
            // 容器、掉落物、尸体、人物、带刚体的动态模型都不算墙
            try { if (col.GetComponentInParent<EFT.Interactive.LootableContainer>() != null) return false; } catch { }
            try { if (col.GetComponentInParent<EFT.Interactive.LootItem>() != null) return false; } catch { }
            try { if (col.GetComponentInParent<Player>() != null) return false; } catch { }
            try { if (col.attachedRigidbody != null) return false; } catch { }
            try { if (col.GetType().Name == "TerrainCollider") return true; } catch { }

            EFT.Interactive.Door dr = null;
            try { dr = col.GetComponentInParent<EFT.Interactive.Door>(); } catch { }
            BallisticCollider bc = null;
            try { bc = col.GetComponentInParent<BallisticCollider>(); } catch { }
            MaterialType mat = MaterialType.None;
            if (bc != null) { try { mat = bc.TypeOfMaterial; } catch { } }
            if (mat != MaterialType.None)
            {
                if (IsFreePassMaterial(mat)) return false;
            }
            else if (LooksLikeGlassName(ColliderNameChain(col)))
            {
                return false;
            }
            if (dr != null)
            {
                bool open = false;
                try { open = (dr.DoorState & EFT.Interactive.EDoorState.Open) != 0; } catch { }
                return !open;
            }
            // 椅子/电脑/桌子这类小模型碰撞体尺寸很小，不算墙；墙体/楼板/柱子通常至少 1.8m 跨度。
            // 没有 BallisticCollider 的大块建筑碰撞体也按尺寸视为墙体，避免某些地图穿墙。
            Bounds b = col.bounds;
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim < 1.8f) return false;
            return true;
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
                        cc = new CorpseCache { Body = body, Role = "Other" };
                        if (body != null)
                        {
                            try { cc.Smrs = body.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true); }
                            catch { cc.Smrs = null; }
                        }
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

                    // 每次扫描都按当前尸体姿态重算包围盒：尸体倒地/翻滚后缓存会过期，旧框就会漂移
                    Vector3 bmin2 = pos - new Vector3(0.45f, 0.25f, 0.45f);
                    Vector3 bmax2 = pos + new Vector3(0.45f, 0.45f, 0.45f);
                    bool hasBounds2 = false;
                    try
                    {
                        var smrs = cc.Smrs;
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
                    catch { }
                    if (hasBounds2)
                    {
                        cc.BMin = bmin2; cc.BMax = bmax2; cc.HasBounds = true;
                    }
                    else if (cc.HasBounds)
                    {
                        bmin2 = cc.BMin; bmax2 = cc.BMax;
                    }
                    else
                    {
                        cc.BMin = bmin2; cc.BMax = bmax2;
                    }
                    Vector3 bmin = bmin2, bmax = bmax2;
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
                BuildJointCache(br);
                BindModel(pl, br);
            }
            catch { }
            br.Bound = true;
            return br;
        }

        static bool _modelDiagLogged;

        /// <summary>从 PlayerBody 的内部骨骼表读脚踝终点，并缓存身体/头部 LOD 渲染器。
        /// SkeletonRootJoint.Bones 是 Diz.Skinning.Skeleton 的完整骨骼字典；BodySkins 只含身体皮肤，
        /// 不含武器/背包/护甲，正好用来做贴合模型的方框轮廓。</summary>
        static readonly List<Renderer> _bindBody = new List<Renderer>(12);
        static readonly List<Renderer> _bindHead = new List<Renderer>(4);

        static int ActiveRendererSig(Renderer[] arr)
        {
            if (arr == null) return 0;
            int sig = 17, n = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                var r = arr[i];
                if (r == null) continue;
                bool on = false;
                try { on = r.enabled && r.gameObject != null && r.gameObject.activeInHierarchy; } catch { }
                if (!on) continue;
                n++;
                sig = sig * 31 + r.GetInstanceID();
            }
            return n > 0 ? sig : 0;
        }

        static void BindModel(Player pl, PlayerBoneRefs br)
        {
            if (pl == null || br == null) return;

            // 上次绑定后如果当前激活的 LOD 渲染器没变，直接跳过整套骨骼名扫描：
            // 之前每秒把 6 个渲染器、上百根骨骼的名字全部 NormBone/Classify 一遍，纯浪费 CPU 和 GC。
            if (br.ModelBound && br.BodyRnds != null && br.BodyRnds.Length > 0)
            {
                int curSig = ActiveRendererSig(br.BodyRnds);
                if (curSig != 0 && curSig == br.ActiveSig) return;
            }

            PlayerBody body = null;
            try { body = pl.PlayerBody; } catch { }
            if (body == null) return;
            try { if (body.gameObject != null) br.RenderLayer = body.gameObject.layer; } catch { }

            // 先收集身体渲染器，骨骼优先从这些 SkinnedMeshRenderer.bones 绑定：
            // renderer.bones 就是 Unity 当前真正拿来蒙皮显示这具模型的 Transform，
            // 比 SkeletonRootJoint.Bones 字典更可靠（字典有时会是 imitation/旧骨架，开镜边缘会整体偏一截）。
            var bodyList = _bindBody;
            var headList = _bindHead;
            bodyList.Clear();
            headList.Clear();
            try
            {
                var skins = body.BodySkins;
                if (skins != null)
                {
                    foreach (var kv in skins)
                    {
                        EBodyModelPart part;
                        try { part = kv.Key; } catch { continue; }
                        if (part == EBodyModelPart.DogTag || part == EBodyModelPart.Voice) continue;
                        var skin = kv.Value;
                        if (skin == null) continue;
                        try
                        {
                            var lods = skin._lods;
                            if (lods != null)
                            {
                                for (int i = 0; i < lods.Length; i++)
                                {
                                    var l = lods[i];
                                    if (l == null) continue;
                                    SkinnedMeshRenderer sr = null;
                                    try { sr = l.SkinnedMeshRenderer; } catch { }
                                    if (sr == null) continue;
                                    bodyList.Add(sr);
                                    if (part == EBodyModelPart.Head) headList.Add(sr);
                                }
                            }
                        }
                        catch { }
                        if (part == EBodyModelPart.Head && headList.Count == 0)
                        {
                            try
                            {
                                var enu = skin.GetRenderers();
                                if (enu != null)
                                    foreach (var r in enu)
                                    {
                                        if (r == null) continue;
                                        bodyList.Add(r);
                                        headList.Add(r);
                                    }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            if (bodyList.Count == 0)
            {
                try
                {
                    var arr = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var r = arr[i];
                            if (r == null || r.gameObject == null) continue;
                            string nm = "";
                            try { nm = r.gameObject.name ?? ""; } catch { }
                            if (nm == "GsChamsOverlay") continue;
                            bodyList.Add(r);
                            bool isHead = nm.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!isHead)
                            {
                                try
                                {
                                    var bn = r.bones;
                                    if (bn != null)
                                        for (int j = 0; j < bn.Length; j++)
                                        {
                                            var bt = bn[j];
                                            if (bt != null && !string.IsNullOrEmpty(bt.name) &&
                                                bt.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0)
                                            { isHead = true; break; }
                                        }
                                }
                                catch { }
                            }
                            if (isHead) headList.Add(r);
                        }
                    }
                }
                catch { }
            }

            // 从可见模型的 SkinnedMeshRenderer.bones 绑定关节（当前 LOD 优先），
            // 保证世界空间骨骼用的就是驱动这具身体蒙皮的同一批 Transform。
            int boneSrcRenderer = 0, boneSrcDict = 0;
            try
            {
                var best = new Transform[20];
                var bestScore = new int[20];
                for (int i = 0; i < 20; i++) bestScore[i] = -1;
                var bestFromRenderer = new bool[20];

                for (int pass = 0; pass < 2; pass++)
                {
                    for (int ri = 0; ri < bodyList.Count; ri++)
                    {
                        var r = bodyList[ri];
                        if (r == null) continue;
                        bool active = false;
                        try { active = r.enabled && r.gameObject.activeInHierarchy; } catch { }
                        if ((pass == 0) != active) continue;
                        SkinnedMeshRenderer sr = null;
                        try { sr = r.TryCast<SkinnedMeshRenderer>(); } catch { }
                        if (sr == null) continue;
                        Transform[] bones = null;
                        try { bones = sr.bones; } catch { }
                        if (bones == null) continue;
                        for (int bi = 0; bi < bones.Length; bi++)
                        {
                            var t = bones[bi];
                            if (t == null) continue;
                            string nm = "";
                            try { nm = t.name ?? ""; } catch { }
                            if (string.IsNullOrEmpty(nm)) continue;
                            int idx, score;
                            if (!ClassifyBone(NormBone(nm), out idx, out score)) continue;
                            if (idx <= 0 || idx >= 20) continue;
                            // 当前 LOD 的关节优先；同分不覆盖，避免被非激活 LOD 抢走
                            if (score > bestScore[idx])
                            {
                                bestScore[idx] = score;
                                best[idx] = t;
                                bestFromRenderer[idx] = true;
                            }
                        }
                    }
                }

                // 渲染器里没找到的关节，再从 SkeletonRootJoint 字典补齐
                try
                {
                    var skAll = body.SkeletonRootJoint;
                    var dictAll = skAll != null ? skAll.Bones : null;
                    if (dictAll != null)
                    {
                        foreach (var kv in dictAll)
                        {
                            string raw = kv.Key;
                            var t = kv.Value;
                            if (string.IsNullOrEmpty(raw) || t == null) continue;
                            string nm = "";
                            try { nm = t.name ?? ""; } catch { }
                            if (string.IsNullOrEmpty(nm)) nm = raw;
                            int idx, score;
                            if (!ClassifyBone(NormBone(nm), out idx, out score)) continue;
                            if (idx <= 0 || idx >= 20) continue;
                            if (best[idx] == null)
                            {
                                best[idx] = t;
                                bestScore[idx] = score;
                            }
                        }
                    }
                }
                catch { }

                if (br.J == null) br.J = new Transform[20];
                for (int i = 1; i < 20; i++)
                {
                    if (best[i] == null) continue;
                    br.J[i] = best[i];
                    if (bestFromRenderer[i]) boneSrcRenderer++; else boneSrcDict++;
                }
                br.LAnkle = best[14];
                br.RAnkle = best[17];
            }
            catch { }

            if (bodyList.Count > 0)
            {
                br.BodyRnds = bodyList.ToArray();
                br.HeadRnds = headList.Count > 0 ? headList.ToArray() : null;
                br.ModelBound = true;
                br.ActiveSig = ActiveRendererSig(br.BodyRnds);
                // 世界空间骨骼/描边要和 Chams 用同一渲染层（实际身体渲染器的层），
                // 不能用 PlayerBody 根节点层：两者在 EFT 里可能不同，导致倍镜相机只画 Chams 不画骨骼。
                try
                {
                    for (int i = 0; i < br.BodyRnds.Length; i++)
                    {
                        var rr = br.BodyRnds[i];
                        if (rr != null && rr.gameObject != null)
                        { br.RenderLayer = rr.gameObject.layer; break; }
                    }
                }
                catch { }
            }
            if (!_modelDiagLogged && (br.BodyRnds != null || br.LAnkle != null || br.RAnkle != null))
            {
                _modelDiagLogged = true;
                string lf = br.LAnkle != null ? br.LAnkle.name : "none";
                string rf = br.RAnkle != null ? br.RAnkle.name : "none";
                try
                {
                    int jn = 0;
                    if (br.J != null) for (int i = 1; i < br.J.Length; i++) if (br.J[i] != null) jn++;
                    string hb = "none";
                    Bounds hbb;
                    if (TryGetHeadBounds(br, out hbb)) hb = hbb.size.x.ToString("0.00") + "x" + hbb.size.y.ToString("0.00") + "x" + hbb.size.z.ToString("0.00");
                    Debug.Log("[Gamesense] ESP 模型绑定: footL=" + lf + " footR=" + rf
                              + " bodyRnds=" + (br.BodyRnds != null ? br.BodyRnds.Length : 0)
                              + " headRnds=" + (br.HeadRnds != null ? br.HeadRnds.Length : 0)
                              + " layer=" + br.RenderLayer + " joints=" + jn + " headB=" + hb
                              + " boneSrc=rnd" + boneSrcRenderer + "/dict" + boneSrcDict);
                }
                catch { }
            }
        }

        static Transform Orig(BifacialTransform b)
        {
            if (b == null) return null;
            try { return b.Original; } catch { return null; }
        }

        static Transform Coalesce(Transform a, Transform b)
        {
            return a != null ? a : b;
        }

        /// <summary>把 PlayerBones 的引用缓存成统一 Transform[]（Bifacial 一律走 Original，
        /// 避免读到第一人称 imitation 坐标导致骨骼整体缩小/上移）。</summary>
        static void BuildJointCache(PlayerBoneRefs br)
        {
            if (br == null) return;
            var j = new Transform[20];
            j[1] = Orig(br.Head);
            j[2] = br.Neck;
            j[3] = Orig(br.Spine3);
            j[4] = br.Spine1;
            j[5] = Coalesce(Orig(br.Pelvis), br.RootJoint);
            j[6] = br.LUpperArm;
            j[7] = br.LForearm;
            j[8] = br.LPalm;
            j[9] = br.RUpperArm;
            j[10] = br.RForearm;
            j[11] = br.RPalm;
            j[12] = Orig(br.LThigh1);
            j[13] = Orig(br.LThigh2);
            j[14] = br.LAnkle;
            j[15] = Orig(br.RThigh1);
            j[16] = Orig(br.RThigh2);
            j[17] = br.RAnkle;
            j[18] = Orig(br.LShoulder);
            j[19] = Orig(br.RShoulder);
            br.J = j;
        }

        /// <summary>按归一化骨骼名归类到 20 关节拓扑（1..19）。分数越高越优先，
        /// 排除 IK / Twist / 碰撞体等辅助骨，避免关节跳到辅助节点上。</summary>
        static bool ClassifyBone(string k, out int idx, out int score)
        {
            idx = -1; score = -1;
            if (string.IsNullOrEmpty(k)) return false;
            if (k.Contains("twist") || k.Contains("ik") || k.Contains("target")
                || k.Contains("effector") || k.Contains("collider") || k.Contains("weapon")
                || k.Contains("camera") || k.Contains("helmet") || k.Contains("armor"))
                return false;

            string exact = null;
            if (k.Contains("head") && !k.Contains("neck")) exact = "head";
            else if (k.Contains("neck")) exact = "neck";
            else if (k.Contains("spine3")) exact = "spine3";
            else if (k.Contains("spine1")) exact = "spine1";
            else if (k.Contains("pelvis")) exact = "pelvis";
            else if (k.Contains("lupperarm")) exact = "lupperarm";
            else if (k.Contains("rupperarm")) exact = "rupperarm";
            else if (k.Contains("lforearm")) exact = "lforearm";
            else if (k.Contains("rforearm")) exact = "rforearm";
            else if (k.Contains("lpalm") || k.EndsWith("lhand")) exact = "lpalm";
            else if (k.Contains("rpalm") || k.EndsWith("rhand")) exact = "rpalm";
            else if (k.Contains("lthigh1")) exact = "lthigh1";
            else if (k.Contains("rthigh1")) exact = "rthigh1";
            else if (k.Contains("lcalf") || k.Contains("lshin") || k.Contains("lthigh2")) exact = "lcalf";
            else if (k.Contains("rcalf") || k.Contains("rshin") || k.Contains("rthigh2")) exact = "rcalf";
            else if (k.Contains("lfoot") || k.Contains("lankle")) exact = "lfoot";
            else if (k.Contains("rfoot") || k.Contains("rankle")) exact = "rfoot";
            else if (k.Contains("lcollarbone") || k.Contains("lshoulder")) exact = "lshoulder";
            else if (k.Contains("rcollarbone") || k.Contains("rshoulder")) exact = "rshoulder";
            if (exact == null) return false;

            score = 80 - Mathf.Min(40, k.Length);
            if (k.StartsWith("basehuman")) score += 30;

            switch (exact)
            {
                case "head": idx = 1; break;
                case "neck": idx = 2; break;
                case "spine3": idx = 3; break;
                case "spine1": idx = 4; break;
                case "pelvis": idx = 5; break;
                case "lupperarm": idx = 6; break;
                case "lforearm": idx = 7; if (k.Contains("forearm1") || k.EndsWith("forearm")) score += 10; break;
                case "lpalm": idx = 8; break;
                case "rupperarm": idx = 9; break;
                case "rforearm": idx = 10; if (k.Contains("forearm1") || k.EndsWith("forearm")) score += 10; break;
                case "rpalm": idx = 11; break;
                case "lthigh1": idx = 12; break;
                case "lcalf": idx = 13; break;
                case "lfoot": idx = 14; break;
                case "rthigh1": idx = 15; break;
                case "rcalf": idx = 16; break;
                case "rfoot": idx = 17; break;
                case "lshoulder": idx = 18; break;
                case "rshoulder": idx = 19; break;
                default: return false;
            }
            return true;
        }

        static string NormBone(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        // 脚/踝/趾骨骼匹配：优先 LeftFoot / RightFoot（Unity 脚骨通常落在踝关节），
        // 排除 IK/碰撞体/效目标等辅助节点，避免把脚趾或 IK 目标当成小腿终点。
        static int FootScore(string k, bool left)
        {
            if (string.IsNullOrEmpty(k)) return -1;
            bool side = left ? (k.StartsWith("left") || k.StartsWith("l"))
                             : (k.StartsWith("right") || k.StartsWith("r"));
            if (!side) return -1;
            if (k.IndexOf("ik", StringComparison.Ordinal) >= 0
                || k.IndexOf("target", StringComparison.Ordinal) >= 0
                || k.IndexOf("effector", StringComparison.Ordinal) >= 0
                || k.IndexOf("collider", StringComparison.Ordinal) >= 0)
                return -1;
            bool foot = k.IndexOf("foot", StringComparison.Ordinal) >= 0;
            bool ankle = k.IndexOf("ankle", StringComparison.Ordinal) >= 0;
            bool toe = k.IndexOf("toe", StringComparison.Ordinal) >= 0;
            if (!foot && !ankle && !toe) return -1;
            if (k == "lfoot" || k == "leftfoot" || k == "rfoot" || k == "rightfoot") return 100;
            if (k == "lankle" || k == "leftankle" || k == "rankle" || k == "rightankle") return 95;
            if (foot && !toe) return 80;
            if (ankle) return 75;
            if (toe) return 25;
            return -1;
        }

        static Bounds UnionEnabledBounds(Renderer[] arr, bool any, out bool ok)
        {
            ok = false;
            Bounds u = default;
            if (arr == null) return u;
            for (int i = 0; i < arr.Length; i++)
            {
                var r = arr[i];
                if (r == null) continue;
                try
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds;
                    float ext = b.extents.x + b.extents.y + b.extents.z;
                    if (ext < 0.05f || float.IsNaN(ext) || float.IsInfinity(ext)) continue;
                    if (!ok) { u = b; ok = true; }
                    else u.Encapsulate(b);
                }
                catch { }
            }
            return u;
        }

        public static bool TryGetBodyBounds(PlayerBoneRefs br, out Vector3 bmin, out Vector3 bmax)
        {
            bmin = default; bmax = default;
            if (br == null || br.BodyRnds == null) return false;
            bool ok;
            var b = UnionEnabledBounds(br.BodyRnds, true, out ok);
            if (!ok) return false;
            bmin = b.min; bmax = b.max;
            return true;
        }

        public static bool TryGetHeadBounds(PlayerBoneRefs br, out Bounds b)
        {
            b = default;
            if (br == null || br.HeadRnds == null) return false;
            bool ok;
            b = UnionEnabledBounds(br.HeadRnds, true, out ok);
            return ok;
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
            // 关键：BifacialTransform.position 可能返回 imitation（第一人称）坐标，
            // 和第三人称画面里的实际蒙皮骨架不一致；.Original 才是驱动模型的 Transform。
            try
            {
                var o = b.Original;
                if (o != null)
                {
                    p = o.position;
                    if (p.sqrMagnitude > 0.0001f) return true;
                }
            }
            catch { }
            try
            {
                p = b.position;
                return p.sqrMagnitude > 0.0001f;
            }
            catch { return false; }
        }

        public static bool TryRoot(BifacialTransform t, out Vector3 p) => Pos(t, out p);
        public static bool TryBoneRight(BifacialTransform b, out Vector3 r)
        {
            r = Vector3.right;
            if (b == null) return false;
            try
            {
                var o = b.Original;
                if (o != null) { r = o.right; return true; }
            }
            catch { }
            try { r = b.right; return true; } catch { return false; }
        }
        public static bool TryBoneAxes(BifacialTransform b, out Vector3 right, out Vector3 forward)
        {
            right = Vector3.right; forward = Vector3.forward;
            if (b == null) return false;
            try
            {
                var o = b.Original;
                if (o != null) { right = o.right; forward = o.forward; return true; }
            }
            catch { }
            try { right = b.right; forward = b.forward; return true; } catch { return false; }
        }
        public static bool TryHeadCenter(PlayerBoneRefs br, out Vector3 p)
        {
            p = default;
            if (br == null) return false;
            if (br.J != null && br.J[1] != null && TryPos(br.J[1], out p)) return true;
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
                if (items != null)
                {
                    int n = items.Count;
                    for (int i = 0; i < n; i++)
                    {
                        try
                        {
                            // LootItems 是 EFT 自己的 DictionaryListHydra<int, LootItem>，
                            // 不是 List —— 没有索引器，只能走 GetByIndex
                            var li = items.GetByIndex(i);
                            if (li == null) continue;
                            if (li is EFT.Interactive.Corpse) continue; // 尸体走独立 eCorpse 系统
                            var t = li.transform;
                            if (t == null) continue;
                            Vector3 pos = t.position;
                            float dx = pos.x - origin.x, dy = pos.y - origin.y, dz = pos.z - origin.z;
                            float sq = dx * dx + dy * dy + dz * dz;
                            if (sq > rangeSq) continue;

                            // 只标真实可互动的对象：ObservedLootItem（可直接拾取的散落物）或任务道具
                            bool isQuest = false;
                            bool observed = false;
                            try { observed = li is EFT.Interactive.ObservedLootItem; } catch { }
                            try { if (w.QuestItemsList != null && w.QuestItemsList.Contains(li)) isQuest = true; } catch { }
                            if (!observed && !isQuest) continue;

                            try { if (!li.gameObject.activeInHierarchy || !li.isActiveAndEnabled) continue; } catch { }

                            var item = li.Item;
                            if (item == null) continue;
                            if (!isQuest)
                            {
                                try { if (item.QuestItem) isQuest = true; } catch { }
                            }
                            try
                            {
                                if (li.PerformPickUpValidation)
                                {
                                    string pid = _me != null ? _me.ProfileId : null;
                                    if (!string.IsNullOrEmpty(pid) && !li.IsValidForProfile(pid)) continue;
                                }
                            }
                            catch { }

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
                            // 任务道具不受最低价值过滤影响
                            if (!isQuest && minValue > 0f && total < minValue) continue;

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
                                Kind = (byte)(isQuest ? 1 : 0),
                                Target = t,
                            });
                        }
                        catch { }
                    }
                }
            }
            catch { }

            try { ScanLootContainers(w, rangeSq, origin); } catch { }

            if (Loot.Count > 1)
            {
                if (_lootCmp == null) _lootCmp = (a, b) => a.Dist.CompareTo(b.Dist);
                Loot.Sort(_lootCmp);
            }
            if (Loot.Count > maxMarks)
                Loot.RemoveRange(maxMarks, Loot.Count - maxMarks);
            if (_lootVisCache.Count > 512) _lootVisCache.Clear();
        }

        static IPlayerSearchController ResolveSearchController()
        {
            try { return _me != null ? _me.SearchController : null; }
            catch { return null; }
        }

        // 容器：只标「未搜索完且里面还有物品」的可互动容器，跳过已搜空/已完全搜过的。
        static void ScanLootContainers(GameWorld w, float rangeSq, Vector3 origin)
        {
            float now = Time.unscaledTime;
            if (now >= _nextContainerScan)
            {
                _nextContainerScan = now + 10.0f;
                _containerCache.Clear();
                try
                {
                    var arr = UnityEngine.Object.FindObjectsOfType<EFT.Interactive.LootableContainer>();
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                            if (arr[i] != null) _containerCache.Add(arr[i]);
                    }
                }
                catch { }
            }

            var psc = ResolveSearchController();
            for (int i = 0; i < _containerCache.Count; i++)
            {
                try
                {
                    var c = _containerCache[i];
                    if (c == null) continue;
                    try { if (!c.isActiveAndEnabled) continue; } catch { }
                    var t = c.transform;
                    if (t == null) continue;
                    Vector3 pos = t.position;
                    float dx = pos.x - origin.x, dy = pos.y - origin.y, dz = pos.z - origin.z;
                    float sq = dx * dx + dy * dy + dz * dz;
                    if (sq > rangeSq) continue;

                    var owner = c.ItemOwner;
                    if (owner == null) continue;
                    SearchableItem root = null;
                    try
                    {
                        root = owner.RootItem as SearchableItem;
                        if (root == null) root = owner.RootItem.TryCast<SearchableItem>();
                    }
                    catch { }
                    if (root == null) continue;
                    if (!ContainerNeedsMark(root, psc)) continue;
                    if (CountContainerItems(root) <= 0) continue;

                    string cname = "";
                    try { cname = owner.ContainerName; } catch { }
                    if (string.IsNullOrEmpty(cname)) cname = GsI18n.IsZh ? "容器" : "Container";

                    int key = 0;
                    try { key = c.Pointer.GetHashCode(); } catch { }
                    Loot.Add(new LootMark
                    {
                        Pos = pos,
                        Dist = Mathf.Sqrt(sq),
                        Key = key,
                        Name = cname,
                        Price = 0.0,
                        Tier = -1,
                        Banned = false,
                        Count = 1,
                        Kind = 2,
                        Target = t,
                    });
                }
                catch { }
            }
        }

        static bool ContainerNeedsMark(SearchableItem root, IPlayerSearchController psc)
        {
            try
            {
                if (psc != null)
                {
                    if (psc.IsSearched(root)) return psc.ContainsUnknownItems(root);
                    return true;
                }
            }
            catch { }
            try { return !root.IsSearched; }
            catch { return true; }
        }

        static int CountContainerItems(SearchableItem root)
        {
            int count = 0;
            try
            {
                var grids = root.Grids;
                if (grids != null)
                {
                    for (int g = 0; g < grids.Length; g++)
                    {
                        var grid = grids[g];
                        if (grid == null) continue;
                        var its = grid.Items;
                        if (its == null) continue;
                        foreach (var it in its)
                            if (it != null) count++;
                    }
                }
            }
            catch { }
            return count;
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
