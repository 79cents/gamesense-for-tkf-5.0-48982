using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    /// <summary>跳蚤实时行情：配置推给服务端、立即同步、查看状态。</summary>
    public static class GsFleaLive
    {
        static string L(string en, string zh) => GsI18n.IsZh ? zh : en;
        static string Lang => GsI18n.IsZh ? "zh" : "en";
        static bool _busy;

        static void Toast(string s, float sec = 2.6f) => GsNotify.Toast((s ?? "").Replace("\r", " ").Replace("\n", " "), sec);

        static string ModeArg()
        {
            int i = GsVars.I("flLiveMode", 0);
            return i == 1 ? "regular" : "pve";
        }

        public static void OnRowChanged(RowDef r)
        {
            if (r == null) return;
            if (r.Key != "flLiveOn" && r.Key != "flLiveMode" && r.Key != "flBuyFir") return;
            if (_busy) return;
            _busy = true;
            try
            {
                if (r.Key == "flBuyFir") { PushBuyFir(r); return; }

                bool enabled = GsVars.B("flLiveOn", false);
                string body = "{\"enabled\":" + (enabled ? "true" : "false") +
                              ",\"mode\":\"" + ModeArg() + "\",\"lang\":\"" + Lang + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/config", body, out resp, out err))
                {
                    Toast(GsServerClient.Describe(err), 3.8f);
                    return;
                }
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                string msg = GsJson.Str(d, "message", "");
                if (string.IsNullOrEmpty(msg)) msg = L("Saved", "已保存");
                Toast(msg);
            }
            catch (Exception e)
            {
                Toast(L("Flea live config failed: ", "跳蚤行情设置失败：") + e.Message, 3f);
            }
            finally { _busy = false; }
        }

        /// <summary>把某个开关的界面状态和 schema 值一起改掉（失败回滚用）。</summary>
        static void SetSwitch(string key, bool v)
        {
            var row = GsVars.Get(key);
            if (row != null) { row.On = v; row.Value = v; }
            var e = GsHotkeys.Find(key);
            if (e != null && e.Sw != null) e.Sw.SetSilent(v);
        }

        /// <summary>跳蚤购买物标 FiR：推给服务端；失败就把开关拨回去，不留下假状态。</summary>
        static void PushBuyFir(RowDef r)
        {
            bool want = r.On;
            string body = "{\"enabled\":" + (want ? "true" : "false") + ",\"lang\":\"" + Lang + "\"}";
            string resp, err;
            if (!GsServerClient.Post("/gamesense/purchase/fir", body, out resp, out err))
            {
                SetSwitch("flBuyFir", !want);
                Toast(GsServerClient.Describe(err), 3.8f);
                return;
            }

            var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
            bool ok = GsJson.Bool(d, "ok", false);
            bool active = GsJson.Bool(d, "active", want);
            SetSwitch("flBuyFir", active);
            string msg = GsJson.Str(d, "message", "");
            if (string.IsNullOrEmpty(msg))
                msg = ok ? L("Saved", "已保存") : L("Failed", "设置失败");
            Toast(msg, 3.4f);
        }

        public static void Sync()
        {
            if (_busy) { Toast(L("Please wait…", "请稍候…"), 1.5f); return; }
            _busy = true;
            try
            {
                string body = "{\"lang\":\"" + Lang + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/sync", body, out resp, out err))
                {
                    Toast(GsServerClient.Describe(err), 3.8f);
                    return;
                }
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                bool ok = GsJson.Bool(d, "ok", false);
                string msg = GsJson.Str(d, "message", "");
                if (string.IsNullOrEmpty(msg))
                    msg = ok ? L("Flea prices synced", "跳蚤行情同步完成") : L("Flea sync failed", "跳蚤行情同步失败");
                Toast(msg, ok ? 3.2f : 3.8f);
            }
            catch (Exception e)
            {
                Toast(L("Flea live sync failed: ", "跳蚤行情同步失败：") + e.Message, 3.4f);
            }
            finally { _busy = false; }
        }

        public static void Status()
        {
            try
            {
                string body = "{\"lang\":\"" + Lang + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/status", body, out resp, out err))
                {
                    Toast(GsServerClient.Describe(err), 3.8f);
                    return;
                }
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                if (d == null) { Toast(L("Invalid server response", "服务端返回异常"), 2.8f); return; }
                bool enabled = GsJson.Bool(d, "enabled", false);
                bool live = GsJson.Bool(d, "marketLive", false);
                bool hasSnap = GsJson.Bool(d, "hasSnapshot", false);
                int snap = GsJson.Int(d, "snapshotCount", 0);
                int cover = GsJson.Int(d, "liveCover", 0);
                string mode = GsJson.Str(d, "mode", "pve");
                string last = GsJson.Str(d, "lastSyncTime", "");
                if (string.IsNullOrEmpty(last)) last = L("never", "从未");
                string msg = L("Flea live: ", "跳蚤行情：") +
                    (enabled ? L("enabled", "已启用") : L("disabled", "未启用")) + " · " +
                    (live ? L("live prices", "实时价生效中") : L("vanilla", "原版价")) + " · " +
                    (mode == "regular" ? "PVP" : "PVE") + " · " +
                    L("snapshot ", "快照 ") + snap + " · " +
                    L("cover ", "覆盖 ") + cover + " · " +
                    L("last sync ", "最近同步 ") + last;
                Toast(msg, 4.2f);
            }
            catch (Exception e)
            {
                Toast(L("Flea status failed: ", "读取跳蚤状态失败：") + e.Message, 3f);
            }
        }

        /// <summary>进入杂项页时从服务端回填开关/数据源状态；服务端缺失时静默跳过。</summary>
        public static void RefreshFromServer()
        {
            try
            {
                string body = "{\"lang\":\"" + Lang + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/status", body, out resp, out err)) return;
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                if (d == null) return;

                bool enabled = GsJson.Bool(d, "enabled", false);
                int idx = GsJson.Str(d, "mode", "pve") == "regular" ? 1 : 0;

                var swRow = GsVars.Get("flLiveOn");
                if (swRow != null) { swRow.On = enabled; swRow.Value = enabled; }
                var swEntry = GsHotkeys.Find("flLiveOn");
                if (swEntry != null && swEntry.Sw != null) swEntry.Sw.SetSilent(enabled);

                var cbRow = GsVars.Get("flLiveMode");
                if (cbRow != null) cbRow.Idx = idx;
                var cbEntry = GsHotkeys.Find("flLiveMode");
                if (cbEntry != null && cbEntry.Cb != null) { cbEntry.Cb.Idx = idx; cbEntry.Cb.Refresh(); }

                // 跳蚤购买物标 FiR：以服务端实际生效值为准（可能上次开着没关）
                bool buyFirActive = GsJson.Bool(d, "buyFirActive", GsJson.Bool(d, "buyFir", false));
                SetSwitch("flBuyFir", buyFirActive);
            }
            catch { /* 状态回填失败不影响界面使用 */ }
        }
    }
}