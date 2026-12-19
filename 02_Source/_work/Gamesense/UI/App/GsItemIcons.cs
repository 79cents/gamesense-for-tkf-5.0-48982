// GsItemIcons.cs — 物品浏览用真实物品图标加载器
// 走游戏原生 ItemViewFactory.LoadItemIcon（与背包/装填 HUD 同一套图标渲染，异步出图），
// 只为当前可见的十几行走廊按需创建 Item；带 LRU 缓存、每帧限流、失败回退首字母块。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsItemIcons
    {
        public static int Version => 0;
        public static bool TryGet(string tpl, out UnityEngine.Sprite sp) { sp = null; return false; }
        public static void Request(string tpl) { }
        public static void Tick(float dt) { }
        public static void Reset() { }
    }
}
#else
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsItemIcons
    {
        class PendingIcon
        {
            public ItemIcon Icon;
            public Item Item;          // 保住 Item 引用，防止渲染中途被回收
            public float Start;
        }

        const int MaxCache = 160;       // 最多留 160 个图标（滚动很远时淘汰最早的）
        const int MaxPending = 4;       // 同时在渲染的图标上限，避免一次卡顿
        const int StartsPerTick = 2;    // 每帧最多新起 2 个
        const float Timeout = 6f;

        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        static readonly LinkedList<string> _lru = new LinkedList<string>();
        static readonly Dictionary<string, PendingIcon> _pending = new Dictionary<string, PendingIcon>(StringComparer.Ordinal);
        static readonly Queue<string> _queue = new Queue<string>();
        static readonly HashSet<string> _queued = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<string> _failed = new HashSet<string>(StringComparer.Ordinal);
        static readonly List<string> _tmp = new List<string>();
        static bool _warned;

        /// 每出一个新图标（或标记失败）递增，UI 轮询这个值刷新图标显示
        public static int Version { get; private set; }

        public static bool TryGet(string tpl, out Sprite sp)
        {
            sp = null;
            if (string.IsNullOrEmpty(tpl)) return false;
            if (!_cache.TryGetValue(tpl, out sp)) return false;
            var node = _lru.Find(tpl);
            if (node != null) { _lru.Remove(node); _lru.AddLast(node); }
            return sp != null;
        }

        public static void Request(string tpl)
        {
            if (string.IsNullOrEmpty(tpl)) return;
            if (_cache.ContainsKey(tpl) || _failed.Contains(tpl) || _pending.ContainsKey(tpl) || _queued.Contains(tpl)) return;
            _queue.Enqueue(tpl);
            _queued.Add(tpl);
        }

        public static void Tick(float dt)
        {
            // 1) 轮询正在生成的图标
            if (_pending.Count > 0)
            {
                _tmp.Clear();
                foreach (var kv in _pending) _tmp.Add(kv.Key);
                for (int i = 0; i < _tmp.Count; i++)
                {
                    string tpl = _tmp[i];
                    if (!_pending.TryGetValue(tpl, out var pe) || pe == null) continue;
                    Sprite sp = null;
                    try { if (pe.Icon != null) sp = pe.Icon.Sprite; } catch { }
                    if (sp != null)
                    {
                        Put(tpl, sp);
                        _pending.Remove(tpl);
                    }
                    else if (Time.unscaledTime - pe.Start > Timeout)
                    {
                        _failed.Add(tpl);
                        _pending.Remove(tpl);
                        Version++;
                    }
                }
            }

            // 2) 限流启动队列里的请求
            if (_queue.Count > 0)
            {
                bool factoryReady = false;
                try { factoryReady = Singleton<ItemFactory>.Instantiated; } catch { }
                if (factoryReady)
                {
                    int started = 0;
                    while (_queue.Count > 0 && started < StartsPerTick && _pending.Count < MaxPending)
                    {
                        string tpl = _queue.Dequeue();
                        _queued.Remove(tpl);
                        if (string.IsNullOrEmpty(tpl) || _cache.ContainsKey(tpl) || _failed.Contains(tpl) || _pending.ContainsKey(tpl)) continue;
                        if (StartOne(tpl)) started++;
                    }
                }
            }
        }

        static bool StartOne(string tpl)
        {
            try
            {
                var factory = Singleton<ItemFactory>.Instance;
                if (factory == null) { _failed.Add(tpl); Version++; return false; }
                string id = Guid.NewGuid().ToString("N").Substring(0, 24);
                Item item = factory.CreateItem(id, tpl, null);
                if (item == null)
                {
                    _failed.Add(tpl); Version++;
                    if (!_warned) { _warned = true; Debug.LogWarning("[Gamesense] 物品图标：CreateItem 返回空，回退字母块 tpl=" + tpl); }
                    return false;
                }
                ItemIcon icon = ItemViewFactory.LoadItemIcon(item);
                if (icon == null)
                {
                    _failed.Add(tpl); Version++;
                    return false;
                }
                _pending[tpl] = new PendingIcon { Icon = icon, Item = item, Start = Time.unscaledTime };
                return true;
            }
            catch (Exception e)
            {
                _failed.Add(tpl); Version++;
                if (!_warned) { _warned = true; Debug.LogWarning("[Gamesense] 物品图标加载失败，回退字母块：" + e.Message); }
                return false;
            }
        }

        static void Put(string tpl, Sprite sp)
        {
            _cache[tpl] = sp;
            var node = _lru.Find(tpl);
            if (node != null) _lru.Remove(node);
            _lru.AddLast(tpl);
            while (_lru.Count > MaxCache)
            {
                var first = _lru.First;
                if (first == null) break;
                _cache.Remove(first.Value);
                _lru.RemoveFirst();
            }
            Version++;
        }

        public static void Reset()
        {
            _cache.Clear();
            _lru.Clear();
            _pending.Clear();
            _queue.Clear();
            _queued.Clear();
            _failed.Clear();
            Version++;
        }
    }
}
#endif
