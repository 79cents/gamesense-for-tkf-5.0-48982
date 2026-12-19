// GsHudPos.cs — 可拖动 HUD 的自定义位置存储与拖拽
//
// 每个 HUD 用一个 key（fps / ammoHud / raidValue）记录归一化坐标（0~1），
// 存在配置目录 hud_positions.txt，换分辨率也能保持在屏幕内的相对位置。
// 只有鼠标可用（菜单打开或游戏内光标可见）且没有弹层时才允许拖动，避免战斗误触。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsHudPos
    {
        public static Vector2 Get(string key, Vector2 def) { return def; }
        public static void Set(string key, Vector2 v) { }
        public static void Save(string key) { }
        public static bool ModalOpen() { return false; }
        public static void HandleDrag(string key, RectTransform target, RectTransform root, float pw, float ph) { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsHudPos
    {
        static readonly Dictionary<string, Vector2> _pos = new Dictionary<string, Vector2>();
        static readonly Dictionary<string, bool> _dragActive = new Dictionary<string, bool>();
        static readonly Dictionary<string, Vector2> _dragGrab = new Dictionary<string, Vector2>();
        static readonly Dictionary<string, Vector2> _dragStart = new Dictionary<string, Vector2>();
        static bool _loaded;

        static string FilePath { get { return Path.Combine(GsConfigIO.Dir, "hud_positions.txt"); } }

        static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq).Trim();
                    string[] parts = ln.Substring(eq + 1).Split(',');
                    if (parts.Length < 2) continue;
                    float x, y;
                    if (!float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)) continue;
                    if (!float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)) continue;
                    _pos[k] = new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
                }
            }
            catch { }
        }

        public static Vector2 Get(string key, Vector2 def)
        {
            EnsureLoaded();
            Vector2 v;
            return _pos.TryGetValue(key, out v) ? v : def;
        }

        public static void Set(string key, Vector2 v)
        {
            EnsureLoaded();
            _pos[key] = new Vector2(Mathf.Clamp01(v.x), Mathf.Clamp01(v.y));
        }

        public static void Save(string key)
        {
            EnsureLoaded();
            try
            {
                Directory.CreateDirectory(GsConfigIO.Dir);
                var sb = new System.Text.StringBuilder();
                foreach (var kv in _pos)
                {
                    sb.Append(kv.Key).Append('=')
                      .Append(kv.Value.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                      .Append(kv.Value.y.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                }
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public static bool ModalOpen()
        {
            try
            {
                return GsSettings.IsOpen || GsKeybinds.IsOpen || GsCtxMenu.IsOpen || GsItemBrowser.IsOpen
                       || GsGearPop.IsOpen || GsAxisPop.IsOpen || GsPopup.IsOpen;
            }
            catch { return false; }
        }

        static bool CanDrag()
        {
            try
            {
                var win = GsWindow.Instance;
                bool menuVisible = win != null && win.Visible;
                bool modal = ModalOpen();
                if (modal) return false;
                if (menuVisible) return true;
                return Cursor.visible && Cursor.lockState != CursorLockMode.Locked;
            }
            catch { return false; }
        }

        /// <summary>
        /// 自定义位置模式下每帧调用：鼠标左键按住目标拖动，按屏幕尺寸钳制，松手保存。
        /// target 必须是左下角锚点/轴心；root 为其所在 Canvas 的根 RectTransform。
        /// </summary>
        public static void HandleDrag(string key, RectTransform target, RectTransform root, float pw, float ph)
        {
            if (target == null) return;
            bool active;
            _dragActive.TryGetValue(key, out active);

            if (!CanDrag())
            {
                if (active)
                {
                    _dragActive[key] = false;
                    Save(key);
                }
                return;
            }

            try
            {
                if (!active)
                {
                    if (Input.GetMouseButtonDown(0)
                        && RectTransformUtility.RectangleContainsScreenPoint(target, Input.mousePosition, null))
                    {
                        _dragActive[key] = true;
                        _dragGrab[key] = Input.mousePosition;
                        _dragStart[key] = target.anchoredPosition;
                    }
                    return;
                }

                if (!Input.GetMouseButton(0))
                {
                    _dragActive[key] = false;
                    Save(key);
                    return;
                }

                float scale = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
                Vector2 grab;
                Vector2 start;
                _dragGrab.TryGetValue(key, out grab);
                _dragStart.TryGetValue(key, out start);
                Vector2 delta = ((Vector2)Input.mousePosition - grab) / scale;

                float w = root != null ? root.rect.width : Screen.width / scale;
                float h = root != null ? root.rect.height : Screen.height / scale;
                if (w <= 0f) w = Screen.width / scale;
                if (h <= 0f) h = Screen.height / scale;
                float maxX = Mathf.Max(0f, w - pw);
                float maxY = Mathf.Max(0f, h - ph);
                float x = Mathf.Clamp(start.x + delta.x, 0f, maxX);
                float y = Mathf.Clamp(start.y + delta.y, 0f, maxY);
                target.anchoredPosition = new Vector2(x, y);
                Set(key, new Vector2(maxX > 0.001f ? x / maxX : 0f, maxY > 0.001f ? y / maxY : 0f));
            }
            catch { }
        }
    }
}
#endif