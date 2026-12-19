// GsTweaks.cs — 杂项 · 微调（2026-12-19 新建）
//
// 移植 LostMod「移除灌木减速」（BushSlowdownFeature）：
//   穿灌木 / 水面时的减速和打断奔跑，来自 EFT.Interactive.ObstacleCollider.OnTriggerEnter(Collider)：
//   _hasSwampSpeedLimit 的障碍物在玩家碰进来时会往身上挂减速/禁跑状态。
//   这里挂前缀：开关开着、障碍带 _hasSwampSpeedLimit、碰进来的碰撞体挂在本地玩家身上 → 直接跳过原逻辑。
//   只拦「本地玩家自己」的碰撞，人机照原版；关掉开关立刻恢复原版（前缀放行）。
//   不监听进入后已生效的减速——开关切换对已踩进去的障碍下次进出再生效（LostMod 同款说明）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsTweaks
    {
        public static void Install(object harmony) { }
    }
}
#else
using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsTweaks
    {
        static bool _warned;

        static bool BushOn => GsVars.B("bushOn", false);

        public static void Install(Harmony h)
        {
            if (h == null) return;
            try
            {
                var m = AccessTools.Method(typeof(ObstacleCollider), "OnTriggerEnter", new[] { typeof(Collider) });
                if (m == null)
                {
                    Debug.LogWarning("[Gamesense] 找不到 ObstacleCollider.OnTriggerEnter(Collider)，移除灌木减速挂不上");
                    return;
                }
                var pre = typeof(GsTweaks).GetMethod(nameof(OnTriggerEnterPre), BindingFlags.Static | BindingFlags.NonPublic);
                h.Patch(m, prefix: new HarmonyMethod(pre));
                Debug.Log("[Gamesense] 移除灌木减速补丁已挂（ObstacleCollider.OnTriggerEnter）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 移除灌木减速补丁失败：" + e.Message);
            }
        }

        static bool OnTriggerEnterPre(ObstacleCollider __instance, Collider col)
        {
            try
            {
                if (!BushOn) return true;
                if (__instance == null || !__instance._hasSwampSpeedLimit) return true;

                var gw = Singleton<GameWorld>.Instance;
                var me = gw != null ? gw.MainPlayer : null;
                if (me == null || col == null) return true;
                if (!col.transform.IsChildOf(me.transform)) return true;   // 人机 / 其它物体照原版
                return false;                                              // 本地玩家：跳过整段障碍触发
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[Gamesense] 移除灌木减速前缀异常（首次告警，后续静默放行原版）：" + e.Message);
                }
                return true;
            }
        }
    }
}
#endif