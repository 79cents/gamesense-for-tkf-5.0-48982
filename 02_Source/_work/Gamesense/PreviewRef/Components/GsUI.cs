using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>悬停高亮：鼠标进入把 target 染成 hover 色，离开还原。挂在带 Image 的可点元素上。</summary>
    public class GsHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image Target;
        public Color Normal = Color.white;
        public Color Hover = Color.white;
        public bool UseAlpha = true;

        public void OnPointerEnter(PointerEventData e) { if (Target != null) Target.color = Hover; }
        public void OnPointerExit(PointerEventData e) { if (Target != null) Target.color = Normal; }

        public static GsHover Attach(Image img, Color normal, Color hover)
        {
            var h = img.gameObject.AddComponent<GsHover>();
            h.Target = img;
            h.Normal = normal;
            h.Hover = hover;
            return h;
        }
    }

    /// <summary>轻量 Toast：底部居中短暂提示，预览占位反馈（真实版可换通知条）。</summary>
    public class GsToast : MonoBehaviour
    {
        private static GsToast _inst;
        private TMP_Text _label;
        private CanvasGroup _cg;
        private Coroutine _cur;

        public static void Init(Transform parent)
        {
            var go = new GameObject("Toast");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0, 28);
            rt.sizeDelta = new Vector2(360, 34);
            var cg = go.AddComponent<CanvasGroup>();
            cg.alpha = 0;
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.09f, 0.13f, 0.95f);
            bg.raycastTarget = false;
            _inst = go.AddComponent<GsToast>();
            _inst._cg = cg;
            var txtGo = new GameObject("Txt");
            txtGo.transform.SetParent(go.transform, false);
            var tr = txtGo.AddComponent<RectTransform>();
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(12, 0); tr.offsetMax = new Vector2(-12, 0);
            var t = txtGo.AddComponent<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.Center;
            t.fontSize = 13;
            t.color = PreviewTheme.Text;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            if (UiFactory.CjkFont != null) t.font = UiFactory.CjkFont;
            _inst._label = t;
        }

        public static void Show(string msg) { if (_inst != null) _inst.Run(msg); }

        private void Run(string msg)
        {
            if (_cur != null) StopCoroutine(_cur);
            _cur = StartCoroutine(Co(msg));
        }

        private IEnumerator Co(string msg)
        {
            _label.text = msg;
            float t = 0;
            while (t < 0.15f) { t += Time.deltaTime; _cg.alpha = Mathf.Lerp(0, 1, t / 0.15f); yield return null; }
            yield return new WaitForSeconds(1.1f);
            t = 0;
            while (t < 0.25f) { t += Time.deltaTime; _cg.alpha = Mathf.Lerp(1, 0, t / 0.25f); yield return null; }
            _cg.alpha = 0;
        }
    }
}
