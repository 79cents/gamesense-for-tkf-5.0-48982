using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 画布自适应：直接控制 Canvas.scaleFactor（不再依赖 CanvasScaler，避免被它每帧覆盖）。
    /// 缩放基准取「窗口 + 侧窗 + 间距」的总宽，保证侧窗出现时整组也能完整落在视口里。
    /// 设置面板里的 Menu Scale 叠加在这之上。
    /// </summary>
    public class GsCanvasFit : MonoBehaviour
    {
        public static float UserScale = 1f;

        /// <summary>窗口 830 + 侧窗 300 + 间距 18。</summary>
        public const float ContentW = 1148f;
        public const float ContentH = 580f;

        private Canvas _canvas;
        private int _w, _h;
        private float _applied = -1f;

        private void Awake()
        {
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            Apply();
        }

        private void Update()
        {
            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
                if (_canvas == null) return;
                Apply();
                return;
            }
            if (Screen.width != _w || Screen.height != _h || !Mathf.Approximately(_applied, Target())) Apply();
        }

        private static float Target()
        {
            float fit = Mathf.Min(1f, (Screen.width - 16f) / ContentW, (Screen.height - 16f) / ContentH);
            return Mathf.Max(0.3f, fit) * Mathf.Clamp(UserScale, 0.5f, 2f);
        }

        private void Apply()
        {
            _w = Screen.width;
            _h = Screen.height;
            _applied = Target();
            if (_canvas != null) _canvas.scaleFactor = _applied;
        }
    }
}
