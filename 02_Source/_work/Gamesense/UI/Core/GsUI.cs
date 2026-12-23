// GsUI.cs — uGUI 的通用搭建工具。坐标约定：父级左上角为原点，x 向右，y 向下（跟 CSS 一致）
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsUI
    {
        // ---------- 基本节点 ----------
        // IL2CPP interop 里 GameObject(string, params Type[]) 的参数类型是
        // Il2CppReferenceArray<Il2CppSystem.Type>，传不了 System.Type[]，
        // 所以一律先建空物体再逐个 AddComponent（泛型 AddComponent 是 interop 提供的）。
        public static RectTransform Rect(Transform p, string n)
        {
            var go = new GameObject(n);
            go.AddComponent<RectTransform>();
            go.transform.SetParent(p, false);
            var rt = (RectTransform)go.transform;
            rt.localScale = Vector3.one;
            return rt;
        }

        /// 左上锚点定位
        public static RectTransform Place(Transform p, string n, float x, float y, float w, float h)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// 四边内缩
        public static RectTransform Fill(Transform p, string n, float l, float t, float r, float b)
        {
            var rt = Rect(p, n);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// 水平撑满、顶部固定高度
        public static RectTransform Band(Transform p, string n, float top, float h, float l = 0f, float r = 0f)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(l, -(top + h));
            rt.offsetMax = new Vector2(-r, -top);
            return rt;
        }

        /// 贴底撑满
        public static RectTransform BandBottom(Transform p, string n, float bottom, float h, float l = 0f, float r = 0f)
        {
            var rt = Rect(p, n);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(l, bottom);
            rt.offsetMax = new Vector2(-r, bottom + h);
            return rt;
        }

        // ---------- 图形 ----------
        public static Image Img(Transform p, string n, Color c)
        {
            var rt = Rect(p, n);
            // 默认铺满父容器。RectTransform 新建出来是 100x100 居中，
            // 漏设锚点就会在界面正中出现一块 100x100 的实色方块。
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        public static Image Img(Transform p, string n, float x, float y, float w, float h, Color c)
        {
            var img = Img(p, n, c);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return img;
        }

        public static Image Panel(Transform p, string n, float x, float y, float w, float h, Color fill, int radius, Color? border = null, float bw = 1f)
        {
            var holder = Place(p, n, x, y, w, h);
            if (border.HasValue)
            {
                var b = Img(holder, "bd", border.Value);
                var brt = b.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                b.sprite = GsSprites.RoundRect(radius);
                b.type = Image.Type.Sliced;
            }
            var f = Img(holder, "bg", fill);
            var frt = f.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            if (border.HasValue && bw > 0f)
            {
                frt.offsetMin = new Vector2(bw, bw);
                frt.offsetMax = new Vector2(-bw, -bw);
            }
            else
            {
                frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            }
            f.sprite = GsSprites.RoundRect(radius);
            f.type = Image.Type.Sliced;
            return f;
        }

        public static void Radius(Image img, int r)
        {
            if (img == null) return;
            img.sprite = GsSprites.RoundRect(r);
            img.type = Image.Type.Sliced;
        }

        // ---------- 文字 ----------
        public static TextMeshProUGUI Txt(Transform p, string n, string s, float size, Color c,
                                          TextAlignmentOptions al = TextAlignmentOptions.Left)
        {
            var rt = Rect(p, n);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = GsFonts.Main;
            t.text = GsFonts.Sanitize(s);
            t.fontSize = size;
            t.color = c;
            t.alignment = al;
            t.raycastTarget = false;
            t.richText = true;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.extraPadding = false;
            return t;
        }

        public static TextMeshProUGUI Txt(Transform p, string n, float x, float y, float w, float h,
                                          string s, float size, Color c,
                                          TextAlignmentOptions al = TextAlignmentOptions.Left)
        {
            var t = Txt(p, n, s, size, c, al);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return t;
        }

        public static TextMeshProUGUI TxtIn(RectTransform host, string n, string s, float size, Color c,
                                            TextAlignmentOptions al = TextAlignmentOptions.Left,
                                            float l = 0f, float t = 0f, float r = 0f, float b = 0f)
        {
            var rt = Fill(host, n, l, t, r, b);
            var tx = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.text = GsFonts.Sanitize(s);
            tx.fontSize = size;
            tx.color = c;
            tx.alignment = al;
            tx.raycastTarget = false;
            tx.richText = true;
            tx.enableWordWrapping = false;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            return tx;
        }

        // ---------- 交互 ----------
        public static GsPointer Pointer(Graphic g)
        {
            if (g == null) return null;
            g.raycastTarget = true;
            var p = g.gameObject.GetComponent<GsPointer>();
            if (p == null) p = g.gameObject.AddComponent<GsPointer>();
            return p;
        }

        public static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            var c = g.color; c.a = a; g.color = c;
        }

        // ---------- Canvas ----------
        // ---------- 全局菜单缩放 ----------
        // 之前「菜单缩放」只改主窗那个 Canvas，设置窗 / 下拉 / 功能简介 / ESP 预览
        // 全都留在 100%，于是主窗放大到 120% 之后，靠窗口右缘定位的 ESP 预览会钻到窗口下面。
        // 改成所有画布登记在一起，一次全改。
        static readonly System.Collections.Generic.List<CanvasScaler> _scalers
            = new System.Collections.Generic.List<CanvasScaler>();

        public static float UiScale { get; private set; } = 1f;

        public static void SetUiScale(float s)
        {
            s = Mathf.Clamp(s, 0.5f, 2f);
            bool changed = Mathf.Abs(s - UiScale) > 0.0001f;
            UiScale = s;
            if (!changed) return;             // 没变就别折腾 CanvasScaler，免得每开一次设置面板抖一下
            _scalers.RemoveAll(x => x == null);
            for (int i = 0; i < _scalers.Count; i++)
            {
                var sc = _scalers[i];
                if (sc == null) continue;
                sc.scaleFactor = UiScale;
                // 逼 CanvasScaler 当帧重新 Handle 一次，不然同一帧里算位置读到的还是旧 lossyScale
                sc.enabled = false;
                sc.enabled = true;
            }
        }

        public static Canvas MakeCanvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            if (parent != null) go.transform.SetParent(parent, false);
            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = order;
            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = UiScale;
            sc.referencePixelsPerUnit = 100f;
            go.AddComponent<GraphicRaycaster>();
            _scalers.Add(sc);
            // AddComponent 时 CanvasScaler 已经用默认 scaleFactor=1 跑过一次 OnEnable；
            // 这里改完 UiScale 必须立刻再 Handle 一次，否则新画布的 localScale / 画布尺寸
            // 要等到帧末才刷新。首次打开右键菜单、齿轮弹层、下拉、设置窗这类延迟创建的浮层时，
            // 同一帧里按屏幕坐标定位会拿 scale=1 去算（菜单缩放到 150% 时直接偏 1.5 倍），
            // 第二次再开画布已经刷新过才变准。和 SetUiScale 同一套强制刷新写法。
            sc.enabled = false;
            sc.enabled = true;
            return cv;
        }

        static EventSystem _es;

        /// <summary>自己的 EventSystem，菜单可见时抢成 current。</summary>
        public static EventSystem OwnEventSystem => _es;

        /// <summary>
        /// 保证 uGUI 有一个「真的在派发事件」的 EventSystem。
        /// EFT 进图后会把自带的 EventSystem 关掉（战局里不需要鼠标 UI），
        /// EventSystem.current 变成 null，所有 uGUI 事件从那一刻起没人派发 ——
        /// 菜单照样弹得出来，但鼠标点不着任何东西。
        /// 所以这里建的是常驻的一份，并且换成 GsPointerModule 接管鼠标：
        /// StandaloneInputModule 每帧要读 EFT 改过的 Horizontal / Submit 等轴，
        /// 轴名一旦对不上就抛异常、派发链整条断掉。
        /// </summary>
        public static void EnsureEventSystem()
        {
            if (_es == null)
            {
                var go = new GameObject("GsEventSystem");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _es = go.AddComponent<EventSystem>();
                go.AddComponent<GsPointerModule>();
            }
            if (!_es.gameObject.activeSelf) _es.gameObject.SetActive(true);
            if (!_es.enabled) _es.enabled = true;
        }

        /// <summary>把 EventSystem.current 抢到我们自己这份上。</summary>
        public static void ClaimEventSystem()
        {
            EnsureEventSystem();
            var cur = EventSystem.current;
            if (cur != null && cur != _es) _prevEs = cur;
            if (cur != _es)
            {
                try { EventSystem.current = _es; } catch { /* setter 不可写就靠重新启用的顺序 */ }
            }
        }

        static EventSystem _prevEs;

        /// <summary>菜单收起后把派发权还给游戏那一份（它要是已经被停掉就不用还）。</summary>
        public static void ReleaseEventSystem()
        {
            var p = _prevEs;
            _prevEs = null;
            if (p == null || p == _es) return;
            // 场景切换后旧的那份可能被 EFT 停用了，这里顺手叫醒它，
            // 否则 current 会落空，仓库 / 背包 / 右键菜单全拿不到鼠标。
            if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
            if (!p.enabled) p.enabled = true;
            if (!p.gameObject.activeInHierarchy) return;
            try { EventSystem.current = p; } catch { }
        }

        /// <summary>
        /// 菜单收起后把自己的 EventSystem 整个停掉。
        ///
        /// 为什么必须停、不能只靠 ReleaseEventSystem 还 current：
        ///   EventSystem.Update() 对所有「活着」的 EventSystem 都会跑，不止 current 那一个。
        ///   我们这份常驻激活的话，GsPointerModule.Process() 每帧还是会 RaycastAll 整屏，
        ///   然后对命中的游戏 UI 逐个 ExecuteEvents —— 仓库格子拖不动、背包右键菜单位置跑到 (0,0)，
        ///   就是这个抢先派发造成的。停掉 GameObject 才真正让它闭嘴。
        /// </summary>
        public static void SleepEventSystem()
        {
            if (_es == null) return;

            // 先把 current 让出去：SetActive(false) 触发 OnDisable 会把 current 置空，
            // 场景里要是还有游戏自己的 EventSystem，得让它重新顶上，否则游戏 UI 一起哑掉。
            if (EventSystem.current == _es)
            {
                // 必须把「未激活」的也算进来：EFT 进图时会把自带的那份停掉，
                // 回到藏身处它往往还没重新启用。只找 isActiveAndEnabled 的话一个都找不到，
                // current 就被留成 null —— 仓库拖不动、右键菜单固定跑到 (0,0) 就是这么来的。
                EventSystem fallback = null;
                var all = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        var e = all[i];
                        if (e != null && e != _es) { fallback = e; break; }
                    }
                }
                if (fallback != null)
                {
                    // 找到之后先把它叫醒，再交给 current；不叫醒等于交了一份哑的
                    if (!fallback.gameObject.activeSelf) fallback.gameObject.SetActive(true);
                    if (!fallback.enabled) fallback.enabled = true;
                }
                try { EventSystem.current = fallback; } catch { }
            }

            if (_es.gameObject.activeSelf) _es.gameObject.SetActive(false);
        }

        // ---------- 浮层定位 ----------
        /// <summary>
        /// 取 RectTransform 的四个世界角。0 左下 / 1 左上 / 2 右上 / 3 右下。
        /// 不能用 RectTransform.GetWorldCorners：IL2CPP interop 把它的参数类型编成了
        /// Il2CppStructArray&lt;Vector3&gt;，从 Vector3[] 传进去只是把数据拷到 native 侧，
        /// 调用结束后不会回写托管数组 —— 读出来永远是四个 (0,0,0)，
        /// 于是所有「贴着某个控件弹出的浮层」都会被算到屏幕左下角去。
        /// 这里改用 localToWorldMatrix（返回值类型，安全）+ rect（返回值类型，安全）手算，
        /// 全程走托管路径，不经过任何 out 数组。
        /// </summary>
        public static void WorldCorners(RectTransform rt, Vector3[] out4)
        {
            if (out4 == null || out4.Length < 4) return;
            if (rt == null)
            {
                for (int i = 0; i < 4; i++) out4[i] = Vector3.zero;
                return;
            }
            var m = rt.localToWorldMatrix;
            var r = rt.rect;                       // 原点在 pivot 的本地矩形
            out4[0] = m.MultiplyPoint3x4(new Vector3(r.xMin, r.yMin, 0f));   // 左下
            out4[1] = m.MultiplyPoint3x4(new Vector3(r.xMin, r.yMax, 0f));   // 左上
            out4[2] = m.MultiplyPoint3x4(new Vector3(r.xMax, r.yMax, 0f));   // 右上
            out4[3] = m.MultiplyPoint3x4(new Vector3(r.xMax, r.yMin, 0f));   // 右下
        }

        /// <summary>
        /// 浮层定位用的坐标范围，返回**屏幕像素**。
        /// 关键：ScreenSpaceOverlay 下元素的 `position`（世界坐标）就等于屏幕像素，
        /// 不管 CanvasScaler.scaleFactor 是多少 —— 因为 Canvas 的 localScale 会把缩放补回来。
        /// 所以 `GetWorldCorners` 拿到的角、`Input.mousePosition`、`Screen.width` 是同一套单位；
        /// 而 `sizeDelta` / `anchoredPosition` 是画布本地单位，和它差一个 lossyScale，
        /// 两边混算时必须显式乘上缩放。参数只为保持调用点签名一致。
        /// </summary>
        public static Vector2 CanvasSize(RectTransform canvasRoot)
        {
            return new Vector2(Screen.width, Screen.height);
        }

        /// 画布本地单位 → 屏幕像素的比例（= CanvasScaler.scaleFactor）。
        /// 直接用登记过的 UiScale，而不是读 lossyScale：CanvasScaler 改完 scaleFactor 之后，
        /// Canvas 根节点的 localScale 要等到 willRenderCanvases 才刷新，同一帧里 lossyScale
        /// 还是旧值 —— 拿旧缩放去换算新位置，浮层就会落到错误的地方（开设置面板就跑偏）。
        public static float ScaleOf(Transform any)
        {
            return UiScale > 0.0001f ? UiScale : 1f;
        }

        // ---------- 工具 ----------
        static int _uidSeq;
        /// 补间用的唯一键（GetInstanceID 在 Unity 6.5 已废弃）
        public static int NextUid() => ++_uidSeq;

        /// 估算一段文字在给定字号下的像素宽：CJK 按全角、西文按半角。
        /// 用来给 note / desc 算换行行数，之前统一按 0.55 倍算，中文会少算一半导致文字被裁。
        public static float TextW(string s, float fs)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x2E80 && c <= 0x9FFF) w += fs;          // 汉字
                else if (c >= 0x3000 && c <= 0x303F) w += fs;     // 中文标点
                else if (c >= 0xFF01 && c <= 0xFF60) w += fs;     // 全角
                else if (c == ' ') w += fs * 0.26f;
                else if (c >= 'A' && c <= 'Z') w += fs * 0.60f;
                else if (c >= '0' && c <= '9') w += fs * 0.55f;
                else w += fs * 0.50f;
            }
            return w;
        }

        /// 锁卡提示条的高度（含 margin-bottom）。GSRowFactory 建行和 CardFactory 算卡高必须用同一个值
        public static float NoteH(string text, float w)
        {
            if (string.IsNullOrEmpty(text)) return 20f;
            float avail = Mathf.Max(40f, w - GsTheme.LockNotePadH * 2f - 2f);
            float tw = TextW(text, GsTheme.FsLockNote);
            int lines = Mathf.Max(1, Mathf.CeilToInt(tw / avail));
            return GsTheme.LockNotePadV * 2f
                 + lines * GsTheme.FsLockNote * GsTheme.LockNoteLh
                 + GsTheme.LockNoteMb + 2f;
        }

        /// 卡底说明文字的高度（CSS line-height 1.55）
        public static float DescH(string text, float w)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float avail = Mathf.Max(40f, w);
            float tw = TextW(text, GsTheme.FsDesc);
            int lines = Mathf.Max(1, Mathf.CeilToInt(tw / avail));
            return lines * GsTheme.FsDesc * 1.55f + 6f;
        }

        public static string Ellipsis(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max) return s;
            return s.Substring(0, Mathf.Max(0, max - 1)) + "…";
        }

        public static void DestroyChildren(Transform t)
        {
            if (t == null) return;
            // Object.Destroy 要到帧末才真正消失，同一帧里"清空 + 重建"会让旧节点
            // 继续渲染一帧，叠在新内容上就是一块多余的底。先 SetActive(false) 立刻移出渲染。
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i);
                if (c == null) continue;
                c.gameObject.SetActive(false);
                c.SetParent(null, false);
                UnityEngine.Object.Destroy(c.gameObject);
            }
        }
    }

    /// 行级右键处理器。行内任何控件收到右键，都会沿父链找到它，
    /// 这样右键点开关/滑条/下拉也能出快捷键窗口，而不是当成左键使。
    public class GsRowRightClick : MonoBehaviour
    {
        public Action<PointerEventData> OnRight;
    }

    /// 指针事件汇总，替代一堆小脚本
    public class GsPointer : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public Action Enter, Exit;
        public Action<PointerEventData> ClickE, DownE, UpE, BeginDragE, DragE, EndDragE, WheelE;
        public Action<PointerEventData> RightE;
        public bool Raycast = true;

        const PointerEventData.InputButton LB = PointerEventData.InputButton.Left;

        public void OnPointerEnter(PointerEventData e) { if (Raycast) Enter?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { if (Raycast) Exit?.Invoke(); }

        public void OnPointerClick(PointerEventData e)
        {
            if (!Raycast) return;
            // 右键绝不落到左键逻辑：控件自己声明了 RightE（改键胶囊）优先走自己，再问行级处理器
            if (e.button != LB)
            {
                if (RightE != null) { RightE.Invoke(e); return; }
                var row = GetComponentInParent<GsRowRightClick>();
                if (row != null && row.OnRight != null) { row.OnRight(e); return; }
                return;
            }
            ClickE?.Invoke(e);
        }

        // 按下/抬起只认左键，否则右键按在滑条上会直接开始拖
        public void OnPointerDown(PointerEventData e) { if (Raycast && e.button == LB) DownE?.Invoke(e); }
        public void OnPointerUp(PointerEventData e) { if (Raycast && e.button == LB) UpE?.Invoke(e); }
        public void OnBeginDrag(PointerEventData e) { if (Raycast) BeginDragE?.Invoke(e); }
        public void OnDrag(PointerEventData e) { if (Raycast) DragE?.Invoke(e); }
        public void OnEndDrag(PointerEventData e) { if (Raycast) EndDragE?.Invoke(e); }
        public void OnScroll(PointerEventData e)
        {
            if (!Raycast) return;
            if (WheelE != null) { WheelE(e); return; }
            // GsPointer 自己就是射线命中的第一个 IScrollHandler，Unity 不会再往上冒泡，
            // 必须手动转给父级滚动区，否则挂了 GsPointer 的控件上滚轮全废
            var gs = GetComponentInParent<GsScroll>();
            if (gs != null) { gs.Wheel(e.scrollDelta.y); return; }
            var sr = GetComponentInParent<ScrollRect>();
            if (sr != null && sr.isActiveAndEnabled) sr.OnScroll(e);
        }
    }

    /// 行级搜索过滤：顶栏搜索框输入时按功能名筛行（对应 CSS .row.filtered）
    public class GsRowFilter : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<GsRowFilter> All
            = new System.Collections.Generic.List<GsRowFilter>();

        public string Text = "";

        /// <summary>一行参与搜索匹配的全部文本：行名（中/英/原文/key）+ 所属卡片标题。</summary>
        public static string TextFor(RowDef r, CardDef card)
        {
            if (r == null) return "";
            string s = GsI18n.SearchText(r.Key, r.Text);
            if (card != null) s += "\n" + GsI18n.SearchText(card.Title, card.TitleText);
            return s;
        }

        public static bool Match(string text, string q)
        {
            if (string.IsNullOrEmpty(q)) return true;
            return (text ?? "").IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // 注意：不能在 OnDisable 里注销。搜索把行 SetActive(false) 之后，
        // 再清空搜索词时要能把它重新打开——所以只在真正销毁时移除。
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDestroy() { All.Remove(this); }
    }
}
