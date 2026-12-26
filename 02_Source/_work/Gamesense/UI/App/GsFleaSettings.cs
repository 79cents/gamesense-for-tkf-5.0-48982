using System;
using System.Globalization;
using UnityEngine;

namespace Gamesense.UI
{
    /// <summary>跳蚤设置（杂项 → 跳蚤市场）：总开关 + 市场等级 / 黑名单 / 买卖等级 / 弹药限制 / 挂单名额 / 价格护栏，推给服务端 /gamesense/flea/settings。</summary>
    public static class GsFleaSettings
    {
        static string L(string en, string zh) => GsI18n.IsZh ? zh : en;
        static string Lang => GsI18n.IsZh ? "zh" : "en";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static bool _busy;
        static bool _pending;

        const float LimitMinM = 1f, LimitMaxM = 500f, LimitDefM = 100f;

        static readonly string[] SwitchKeys =
            { "fsOn", "fsMarket", "fsBlacklist", "fsLevels", "fsAmmo", "fsSlots", "fsGuard" };

        // 服务端最近一次确认的设置（推送失败时回滚界面用）
        static bool _hasLast;
        static bool _lOn, _lMarket = true, _lBlacklist = true, _lLevels = true, _lAmmo = true, _lSlots, _lGuard = true;
        static float _lLimitM = LimitDefM;

        static bool Mine(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key == "fsGuardLimit") return true;
            for (int i = 0; i < SwitchKeys.Length; i++)
                if (SwitchKeys[i] == key) return true;
            return false;
        }

        static void Toast(string s, float sec = 2.8f)
            => GsNotify.Toast((s ?? "").Replace("\r", " ").Replace("\n", " "), sec);

        static string B(bool b) => b ? "true" : "false";

        static string BuildBody()
        {
            int million = Mathf.RoundToInt(GsVars.F("fsGuardLimit", LimitDefM));
            if (million < (int)LimitMinM) million = (int)LimitMinM;
            if (million > (int)LimitMaxM) million = (int)LimitMaxM;
            long limitRub = (long)million * 1000000L;
            return "{\"enabled\":" + B(GsVars.B("fsOn", false)) +
                   ",\"unlockMarket\":" + B(GsVars.B("fsMarket", true)) +
                   ",\"unlockBlacklist\":" + B(GsVars.B("fsBlacklist", true)) +
                   ",\"unlockLevels\":" + B(GsVars.B("fsLevels", true)) +
                   ",\"unlockAmmo\":" + B(GsVars.B("fsAmmo", true)) +
                   ",\"offerSlots\":" + B(GsVars.B("fsSlots", false)) +
                   ",\"priceGuard\":" + B(GsVars.B("fsGuard", true)) +
                   ",\"priceGuardLimit\":" + limitRub.ToString(Inv) +
                   ",\"lang\":\"" + Lang + "\"}";
        }

        public static void OnRowChanged(RowDef r)
        {
            if (r == null || !Mine(r.Key)) return;
            if (_busy) { _pending = true; return; }
            PushCurrent();
        }

        /// <summary>把当前界面状态推给服务端；请求期间又有改动则记 pending，完成后按最新界面再推一次，不丢操作。</summary>
        static void PushCurrent()
        {
            _busy = true;
            try
            {
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/settings", BuildBody(), out resp, out err))
                {
                    if (_pending) return;
                    RenderLast();
                    Toast(GsServerClient.Describe(err), 3.8f);
                    return;
                }
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                if (_pending) return; // 丢弃过期响应，马上推最新界面状态
                if (d == null) { RenderLast(); Toast(L("Invalid server response", "服务端返回异常"), 2.8f); return; }

                bool ok = GsJson.Bool(d, "ok", false);
                var s = GsJson.Obj(d.ContainsKey("settings") ? d["settings"] : null);
                if (s != null) ApplyView(s); else RenderLast();
                string msg = GsJson.Str(d, "message", "");
                if (string.IsNullOrEmpty(msg)) msg = ok ? L("Saved", "已保存") : L("Failed", "设置失败");
                Toast(msg, 3.8f);
            }
            catch (Exception e)
            {
                if (_pending) return;
                RenderLast();
                Toast(L("Flea settings failed: ", "跳蚤设置失败：") + e.Message, 3.2f);
            }
            finally
            {
                _busy = false;
                if (_pending)
                {
                    _pending = false;
                    PushCurrent();
                }
            }
        }

        /// <summary>进入杂项页时从服务端回填；服务端缺失或旧版没有该字段时静默跳过。</summary>
        public static void RefreshFromServer()
        {
            try
            {
                string resp, err;
                if (!GsServerClient.Post("/gamesense/flea/settings", "{\"lang\":\"" + Lang + "\"}", out resp, out err)) return;
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                if (d == null) return;
                var s = GsJson.Obj(d.ContainsKey("settings") ? d["settings"] : null);
                if (s != null) ApplyView(s);
            }
            catch { /* 回填失败不影响界面使用 */ }
        }

        /// <summary>把服务端 JSON 里的 settings 套回界面，同时记成「最近确认值」。</summary>
        static void ApplyView(System.Collections.Generic.Dictionary<string, object> s)
        {
            if (s == null) return;
            _lOn = GsJson.Bool(s, "enabled", false);
            _lMarket = GsJson.Bool(s, "unlockMarket", true);
            _lBlacklist = GsJson.Bool(s, "unlockBlacklist", true);
            _lLevels = GsJson.Bool(s, "unlockLevels", true);
            _lAmmo = GsJson.Bool(s, "unlockAmmo", true);
            _lSlots = GsJson.Bool(s, "offerSlots", false);
            _lGuard = GsJson.Bool(s, "priceGuard", true);
            int limitRub = GsJson.Int(s, "priceGuardLimit", (int)(LimitDefM * 1000000f));
            _lLimitM = Mathf.Clamp(limitRub / 1000000f, LimitMinM, LimitMaxM);
            _hasLast = true;
            RenderLast();
        }

        /// <summary>把界面恢复到最近一次服务端确认的取值。</summary>
        static void RenderLast()
        {
            if (!_hasLast) return;
            SetSwitch("fsOn", _lOn);
            SetSwitch("fsMarket", _lMarket);
            SetSwitch("fsBlacklist", _lBlacklist);
            SetSwitch("fsLevels", _lLevels);
            SetSwitch("fsAmmo", _lAmmo);
            SetSwitch("fsSlots", _lSlots);
            SetSwitch("fsGuard", _lGuard);
            SetSlider("fsGuardLimit", _lLimitM);
        }

        static void SetSwitch(string key, bool v)
        {
            GsHotkeys.SyncSwitch(key, v);
        }

        static void SetSlider(string key, float v)
        {
            var row = GsVars.Get(key);
            if (row != null) row.Val = v;
            var e = GsHotkeys.Find(key);
            if (e != null && e.Sl != null) e.Sl.SetValue(v, false);
        }
    }
}