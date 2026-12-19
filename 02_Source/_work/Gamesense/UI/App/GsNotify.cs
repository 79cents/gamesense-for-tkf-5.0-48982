// GsNotify.cs — 通知 + 轻提示（统一右上角风格）
// 样式：右上角 280×72 卡片（G Logo + 标题 + 内容 + 底部 3px 倒计时条），右侧滑入 + 淡出
// 轻提示 Toast 不再显示在屏幕底部，统一复用同一套右上角卡片
// 对局内优化：紧凑半透明卡片、避开顶部 HUD、最多同时 2 条其余排队、去重、不拦截鼠标/键盘、不参与射线检测
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsNotify : MonoBehaviour
    {
        // ---------- 大厅卡片：与截图样式一致 ----------
        const float NW = 280f;
        const float NH = 72f;
        const float NGap = 8f;
        const float NEdge = 12f;      // top:12px / right:12px
        const float LogoX = 12f, LogoY = 14f, LogoSz = 44f;
        const float TxX = 68f;
        const float BarInset = 4f, BarH = 3f, BarBottom = 2f;

        // ---------- 对局内紧凑卡片：半透明、小尺寸、下移避开顶部 HUD ----------
        const float RW = 250f;
        const float RH = 56f;
        const float RGap = 6f;
        const float REdge = 12f;
        const float RTop = 56f;       // 顶部让出约 56px，避开局内右上角计时/网络信息
        const float RLogoX = 10f, RLogoY = 13f, RLogoSz = 30f;
        const float RTxX = 48f;

        const int MaxLobby = 4;       // 大厅最多同时显示 4 条
        const int MaxRaid = 2;        // 局内最多同时显示 2 条，避免遮挡视野
        const int MaxQueue = 4;       // 排队上限，超出丢最旧的排队项

        static GsNotify _inst;

        class Item
        {
            public GameObject Go;
            public RectTransform Rt;
            public Image BarFill;
            public CanvasGroup Cg;
            public string Title, Msg;
            public bool Raid;
            public float W, H;
            public float BarW, BarH;
            public float Elapsed, Dur;
            public float TargetY, CurY, SlideCur;
            public float AnimT;
            public int State;        // 0=滑入 1=停留 2=淡出
            public float FadeIn, FadeOut, SlideDist;
        }

        class Pending
        {
            public string Title, Msg;
            public float Dur;
            public bool Raid;
        }

        readonly List<Item> _items = new List<Item>();
        readonly List<Pending> _queue = new List<Pending>();
        RectTransform _layer;

        static GsNotify Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsNotify");
                    Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsNotify>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsNotifyCanvas", 9500, transform);
            // 纯显示层：关掉 GraphicRaycaster，绝不吃鼠标/输入事件
            var gr = cv.GetComponent<GraphicRaycaster>();
            if (gr != null) gr.enabled = false;
            _layer = (RectTransform)cv.transform;
        }

        // ---------------------------------------------------------------- 对外入口
        public static void Notify(string title, string msg, float dur = 3f)
        {
            Inst.Push(title ?? "", msg ?? "", dur);
        }

        /// <summary>轻提示：统一显示成右上角卡片（标题“提示”，正文为原消息）。</summary>
        public static void Toast(string msg, float dur = 2f)
        {
            if (string.IsNullOrEmpty(msg)) return;
            string clean = msg.Replace("\r", " ").Replace("\n", " ");
            string title = GsI18n.IsZh ? "提示" : "Notice";
            Inst.Push(title, clean, dur);
        }

        void Push(string title, string msg, float dur)
        {
            bool raid = false;
            try { raid = GsGame.InRaid; } catch { }
            dur = raid ? Mathf.Clamp(dur, 1.4f, 3.2f) : Mathf.Clamp(dur, 0.8f, 6f);

            // 去重：同一条还在显示/排队时，只重置倒计时，不堆一屏
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.State != 2 && it.Title == title && it.Msg == msg)
                {
                    it.Elapsed = 0f;
                    it.Dur = Mathf.Max(it.Dur, dur);
                    if (it.State == 1) UpdateBar(it, 1f);
                    return;
                }
            }
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Title == title && _queue[i].Msg == msg)
                {
                    _queue[i].Dur = Mathf.Max(_queue[i].Dur, dur);
                    return;
                }
            }

            var p = new Pending { Title = title, Msg = msg, Dur = dur, Raid = raid };
            int cap = raid ? MaxRaid : MaxLobby;
            if (ActiveCount() >= cap)
            {
                if (_queue.Count >= MaxQueue) _queue.RemoveAt(0);
                _queue.Add(p);
                return;
            }
            Create(p);
        }

        int ActiveCount()
        {
            int n = 0;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i] != null && _items[i].State != 2) n++;
            return n;
        }

        // ---------------------------------------------------------------- 建卡片
        void Create(Pending p)
        {
            var it = new Item
            {
                Title = p.Title,
                Msg = p.Msg,
                Raid = p.Raid,
                Dur = Mathf.Max(0.4f, p.Dur),
                W = p.Raid ? RW : NW,
                H = p.Raid ? RH : NH,
                FadeIn = p.Raid ? 0.26f : 0.34f,
                FadeOut = p.Raid ? 0.24f : 0.32f,
                SlideDist = p.Raid ? 170f : 300f
            };

            var rt = GsUI.Place(_layer, "notif", 0f, 0f, it.W, it.H);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            it.Rt = rt;
            it.Go = rt.gameObject;

            it.Cg = rt.gameObject.AddComponent<CanvasGroup>();
            it.Cg.blocksRaycasts = false;
            it.Cg.interactable = false;
            it.Cg.alpha = 0f;

            // 背景（局内半透明一点，透出背后画面，减少遮挡感）
            float bgA = p.Raid ? 0.88f : 1f;
            var bg = GsUI.Img(rt, "bg", new Color(8f / 255f, 9f / 255f, 16f / 255f, bgA));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var bd = GsUI.Img(rt, "bd", new Color(1f, 1f, 1f, p.Raid ? 0.05f : 0.03f));
            var drt = bd.rectTransform;
            drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;

            // Logo：黑底圆角 + G
            float lx = p.Raid ? RLogoX : LogoX;
            float ly = p.Raid ? RLogoY : LogoY;
            float ls = p.Raid ? RLogoSz : LogoSz;
            var logoGo = GsUI.Place(rt, "logo", lx, ly, ls, ls);
            var logoBg = logoGo.gameObject.AddComponent<Image>();
            logoBg.color = Color.black;
            logoBg.sprite = GsSprites.RoundRect(p.Raid ? 8 : 10); logoBg.type = Image.Type.Sliced;
            logoBg.raycastTarget = false;
            var logoTx = GsUI.TxtIn(logoGo, "g", "G", p.Raid ? 13f : 16f, Color.white, TextAlignmentOptions.Center);
            logoTx.characterSpacing = 0f;

            bool hasMsg = !string.IsNullOrEmpty(p.Msg);
            float tx = p.Raid ? RTxX : TxX;
            float rpad = 8f;

            if (p.Raid)
            {
                // 紧凑两行：标题 y8..25，内容 y25..41，进度条贴底
                if (hasMsg)
                {
                    GsUI.TxtIn(rt, "title", p.Title, 12f, Color.white, TextAlignmentOptions.Left,
                               tx, 8f, rpad, 31f);
                    GsUI.TxtIn(rt, "msg", p.Msg, 11.5f, GsTheme.TextDisabled, TextAlignmentOptions.Left,
                               tx, 25f, rpad, 15f);
                }
                else
                {
                    GsUI.TxtIn(rt, "title", p.Title, 12f, Color.white, TextAlignmentOptions.Left,
                               tx, 0f, rpad, 0f);
                }
            }
            else
            {
                // 大厅标准卡片：标题 y12..30，内容 y32..49；空内容时标题垂直居中
                if (hasMsg)
                {
                    GsUI.TxtIn(rt, "title", p.Title, 13f, Color.white, TextAlignmentOptions.Left,
                               tx, 12f, rpad, 42f);
                    GsUI.TxtIn(rt, "msg", p.Msg, 12f, GsTheme.TextDisabled, TextAlignmentOptions.Left,
                               tx, 32f, rpad, 23f);
                }
                else
                {
                    GsUI.TxtIn(rt, "title", p.Title, 13f, Color.white, TextAlignmentOptions.Left,
                               tx, 0f, rpad, 0f);
                }
            }

            // 倒计时条（贴底 2px，进度条样式与截图一致）
            float bi = BarInset;
            float bh = p.Raid ? 2.5f : BarH;
            float bb = BarBottom;
            float bw = it.W - bi * 2f;
            var barRt = GsUI.Place(rt, "bar", bi, it.H - bb - bh, bw, bh);
            var barBg = barRt.gameObject.AddComponent<Image>();
            barBg.color = new Color(30f / 255f, 35f / 255f, 50f / 255f, p.Raid ? 0.62f : 0.47f);
            barBg.sprite = GsSprites.RoundRect(2); barBg.type = Image.Type.Sliced;
            barBg.raycastTarget = false;
            var fillRt = GsUI.Place(barRt, "i", 0f, 0f, bw, bh);
            it.BarFill = fillRt.gameObject.AddComponent<Image>();
            it.BarFill.color = GsTheme.Accent;
            it.BarFill.sprite = GsSprites.RoundRect(2); it.BarFill.type = Image.Type.Sliced;
            it.BarFill.raycastTarget = false;
            it.BarW = bw;
            it.BarH = bh;
            UpdateBar(it, 1f);

            // 新的贴在顶部，其余往下顺移（Update 里平滑过渡）
            _items.Insert(0, it);
            RecalcTargets();
            it.CurY = it.TargetY;
            float edge = p.Raid ? REdge : NEdge;
            it.SlideCur = it.SlideDist;
            rt.anchoredPosition = new Vector2(-edge + it.SlideCur, it.CurY);
        }

        void RecalcTargets()
        {
            float yLobby = 0f, yRaid = 0f;
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it == null || it.State == 2) continue;
                if (it.Raid)
                {
                    it.TargetY = -(RTop + yRaid);
                    yRaid += it.H + RGap;
                }
                else
                {
                    it.TargetY = -(NEdge + yLobby);
                    yLobby += it.H + NGap;
                }
            }
        }

        void UpdateBar(Item it, float norm)
        {
            if (it == null || it.BarFill == null) return;
            it.BarFill.rectTransform.sizeDelta = new Vector2(it.BarW * Mathf.Clamp01(norm), it.BarH);
        }

        void Drain()
        {
            while (_queue.Count > 0)
            {
                var p = _queue[0];
                int cap = p.Raid ? MaxRaid : MaxLobby;
                if (ActiveCount() >= cap) break;
                _queue.RemoveAt(0);
                Create(p);
            }
        }

        // ---------------------------------------------------------------- 动画/计时
        void Update()
        {
            if (_items.Count == 0)
            {
                if (_queue.Count > 0) Drain();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            float spd = Mathf.Approximately(GsTween.Speed, 0f) ? 1f : GsTween.Speed;
            float adt = dt * spd;
            bool removed = false;

            for (int k = _items.Count - 1; k >= 0; k--)
            {
                var it = _items[k];
                if (it == null || it.Go == null) { _items.RemoveAt(k); removed = true; continue; }

                if (it.State == 0)
                {
                    it.AnimT += adt;
                    float t = it.FadeIn <= 0.0001f ? 1f : Mathf.Clamp01(it.AnimT / it.FadeIn);
                    float e = 1f - Mathf.Pow(1f - t, 3f);
                    it.Cg.alpha = e;
                    it.SlideCur = (1f - e) * it.SlideDist;
                    if (t >= 1f) { it.State = 1; it.AnimT = 0f; it.Cg.alpha = 1f; it.SlideCur = 0f; }
                }
                else if (it.State == 1)
                {
                    it.Elapsed += dt;
                    UpdateBar(it, 1f - it.Elapsed / it.Dur);
                    if (it.Elapsed >= it.Dur) { it.State = 2; it.AnimT = 0f; }
                }

                if (it.State == 2)
                {
                    it.AnimT += adt;
                    float t = it.FadeOut <= 0.0001f ? 1f : Mathf.Clamp01(it.AnimT / it.FadeOut);
                    float e = t * t;
                    it.Cg.alpha = 1f - e;
                    it.SlideCur = e * (it.Raid ? 18f : 48f);
                    if (t >= 1f)
                    {
                        Destroy(it.Go);
                        _items.RemoveAt(k);
                        removed = true;
                        continue;
                    }
                }

                // 列表变化时，其它卡片平滑挪到新位置
                float s = 1f - Mathf.Exp(-16f * adt);
                if (Mathf.Abs(it.CurY - it.TargetY) < 0.15f) it.CurY = it.TargetY;
                else it.CurY = Mathf.Lerp(it.CurY, it.TargetY, s);

                float edge = it.Raid ? REdge : NEdge;
                it.Rt.anchoredPosition = new Vector2(-edge + it.SlideCur, it.CurY);
            }

            if (removed)
            {
                RecalcTargets();
                Drain();
            }
        }
    }
}