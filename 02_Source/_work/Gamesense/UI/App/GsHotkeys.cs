// GsHotkeys.cs — 绑定真的能触发，对应 index.html 的 fireBind（3574 行）
//   tab 类：按下就当点了一下这一行
//   toggle：按一下写目标值，再按一下还原
//   hold  ：按住写目标值，松开还原
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gamesense.UI
{
    public class GsHotkeys : MonoBehaviour
    {
        public class Entry
        {
            public RowKind Kind;
            public GsSwitch Sw;
            public TMP_Text Label;  // 开关行标签：程序回填时同步灰/白字
            public GsSlider Sl;
            public GsCombo Cb;
            public Action OnTab;
            public RowDef Row;      // 写回数据模型，否则热键改了值、右键编辑器里还是旧值
        }

        static readonly Dictionary<string, Entry> Map = new Dictionary<string, Entry>();
        readonly Dictionary<string, object> _held = new Dictionary<string, object>();

        static GsHotkeys _inst;

        public static GsHotkeys Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsHotkeys");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsHotkeys>();
                }
                return _inst;
            }
        }

        /// 页面重建前必须清掉：Map 是静态的，旧 Entry 会指向已经销毁的控件
        public static void Clear()
        {
            Map.Clear();
            if (_inst != null) _inst._held.Clear();
        }

        public static void Register(string key, Entry e)
        {
            if (string.IsNullOrEmpty(key) || e == null) return;
            Map[key] = e;
        }

        /// <summary>程序回填开关：row + 开关 + 标签颜色一起同步，别让文字还停在旧态。</summary>
        public static void SyncSwitch(string key, bool v)
        {
            var row = GsVars.Get(key);
            if (row != null) { row.On = v; row.Value = v; }
            var e = Find(key);
            if (e == null) return;
            if (e.Sw != null) {
                e.Sw.SetSilent(v);
                if (e.Row != null) { e.Row.On = v; e.Row.Value = v; }
            }
            if (e.Label != null) e.Label.color = v ? GsTheme.Text : GsTheme.TextDisabled;
        }

        public static Entry Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Entry e;
            return Map.TryGetValue(key, out e) ? e : null;
        }

        public static KeyCode ParseKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return KeyCode.None;
            switch (s)
            {
                case "MouseLeft": return KeyCode.Mouse0;
                case "MouseRight": return KeyCode.Mouse1;
                case "MouseMiddle": return KeyCode.Mouse2;
                case "Del": return KeyCode.Delete;
                case "Ins": return KeyCode.Insert;
                case "PgUp": return KeyCode.PageUp;
                case "PgDn": return KeyCode.PageDown;
                case "Up": return KeyCode.UpArrow;
                case "Down": return KeyCode.DownArrow;
                case "Left": return KeyCode.LeftArrow;
                case "Right": return KeyCode.RightArrow;
                case "Enter": return KeyCode.Return;
            }
            KeyCode k;
            return Enum.TryParse(s, out k) ? k : KeyCode.None;
        }

        void Update()
        {
            // 正在绑键 / 列表开着的时候不要触发功能
            if (GsCtxMenu.IsCapturing || GsCtxMenu.IsOpen || GsKeybinds.IsOpen || GsKeyCap.IsCapturing) return;
            if (GsKeybinds.Binds.Count == 0) return;

            var list = GsKeybinds.Binds;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b == null || string.IsNullOrEmpty(b.Key)) continue;
                KeyCode kc = b.Code != KeyCode.None ? b.Code : ParseKey(b.Key);
                if (kc == KeyCode.None) continue;

                bool down, up;
                if (kc >= KeyCode.Mouse0 && kc <= KeyCode.Mouse6)
                {
                    int mi = kc - KeyCode.Mouse0;
                    down = Input.GetMouseButtonDown(mi);
                    up = Input.GetMouseButtonUp(mi);
                    // 鼠标按在菜单上不算热键，否则点任意按钮都会连带触发绑在这个键上的功能
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (down && es != null && es.IsPointerOverGameObject()) down = false;
                }
                else
                {
                    down = Input.GetKeyDown(kc);
                    up = Input.GetKeyUp(kc);
                }
                if (down) Fire(b, true);
                else if (up) Fire(b, false);
            }
        }

        void Fire(KbBind b, bool down)
        {
            Entry e;
            if (!Map.TryGetValue(b.FuncKey, out e) || e == null) return;

            // tab 类：按一下等于点这一行
            bool isTab = e.Sw == null && e.Sl == null && e.Cb == null;
            if (isTab)
            {
                if (down && e.OnTab != null) e.OnTab();
                return;
            }

            string hk = b.FuncKey + "#" + b.Key;
            if (!b.Hold)
            {
                if (!down) return;
                object saved;
                if (_held.TryGetValue(hk, out saved))
                {
                    Write(e, saved);
                    _held.Remove(hk);
                }
                else
                {
                    _held[hk] = Read(e);
                    Write(e, Target(b, e));
                }
            }
            else
            {
                if (down)
                {
                    if (_held.ContainsKey(hk)) return;
                    _held[hk] = Read(e);
                    Write(e, Target(b, e));
                }
                else if (_held.ContainsKey(hk))
                {
                    Write(e, _held[hk]);
                    _held.Remove(hk);
                }
            }
        }

        static object Read(Entry e)
        {
            if (e.Sw != null) return e.Sw.Value;
            if (e.Sl != null) return e.Sl.Val;
            if (e.Cb != null) return e.Cb.Multi ? new List<bool>(e.Cb.Checked) : (object)e.Cb.Idx;
            return null;
        }

        static void Write(Entry e, object v)
        {
            if (v == null) return;
            try
            {
                if (e.Sw != null)
                {
                    bool nv = Convert.ToBoolean(v);
                    var cb = e.Sw.Changed;
                    e.Sw.Set(nv, true);
                    if (e.Row != null) { e.Row.On = nv; e.Row.Value = nv; }
                    if (e.Label != null) e.Label.color = nv ? GsTheme.Text : GsTheme.TextDisabled;
                    // 热键拨开关要和鼠标点开关走同一条回调（页面互斥锁定、功能模块同步、自动保存）
                    cb?.Invoke(nv);
                }
                else if (e.Sl != null)
                {
                    e.Sl.SetValue(Convert.ToSingle(v), true);
                    if (e.Row != null) e.Row.Val = e.Sl.Val;
                }
                else if (e.Cb != null)
                {
                    if (v is List<bool>)
                    {
                        var src = (List<bool>)v;
                        e.Cb.Checked.Clear();
                        for (int i = 0; i < src.Count; i++) e.Cb.Checked.Add(src[i]);
                        e.Cb.Refresh();
                        if (e.Row != null) e.Row.Checked = e.Cb.Checked;
                        if (e.Cb.OnMultiChanged != null) e.Cb.OnMultiChanged();
                    }
                    else
                    {
                        int idx = Convert.ToInt32(v);
                        if (idx >= 0 && idx < e.Cb.Opts.Count)
                        {
                            e.Cb.Idx = idx;
                            if (e.Row != null) e.Row.Idx = idx;
                            e.Cb.Refresh();
                            if (e.Cb.OnIndex != null) e.Cb.OnIndex(idx);
                        }
                    }
                }
            }
            catch { /* 值类型对不上就跳过，不让热键把界面搞崩 */ }
        }

        static object Target(KbBind b, Entry e)
        {
            if (e.Sw != null) return b.NewVal;
            if (e.Sl != null) return b.Num;
            if (e.Cb != null)
            {
                if (e.Cb.Multi) return b.Checks != null ? b.Checks : new List<bool>(e.Cb.Checked);
                return b.Opt >= 0 ? b.Opt : e.Cb.Idx;
            }
            return null;
        }
    }
}
