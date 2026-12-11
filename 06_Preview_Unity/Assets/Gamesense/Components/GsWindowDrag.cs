using UnityEngine;
using UnityEngine.EventSystems;

namespace Gamesense.Preview
{
    /// <summary>
    /// 主菜单拖动：抓侧栏品牌区 / 顶栏空白处拖整窗（对应 HTML 的 bindMenuDrag 绑定 .brand 与 .topbar）。
    /// 按钮上挂了 GsDragBlocker 吞掉拖动事件，所以从按钮上按下不会拖着窗口跑，和浏览器行为一致。
    /// </summary>
    public class GsWindowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private Vector2 _startPos;
        private Vector2 _startPointer;

        public void OnBeginDrag(PointerEventData e)
        {
            var win = PreviewBootstrap.Window;
            if (win == null) return;
            _startPos = win.anchoredPosition;
            _startPointer = e.position;
            GsCombo.Close();
            GsPalette.Close();
            GsGearPanel.Close();
        }

        public void OnDrag(PointerEventData e)
        {
            var win = PreviewBootstrap.Window;
            if (win == null) return;
            float z = Mathf.Max(0.01f, PreviewBootstrap.CanvasScale);
            var want = _startPos + (e.position - _startPointer) / z;
            win.anchoredPosition = PreviewBootstrap.ClampWindow(want);
            // 侧窗与设置窗按同样间距跟着主菜单走
            EspPreview.Reposition();
            SettingsOverlay.Reposition();
        }

        public void OnEndDrag(PointerEventData e)
        {
            var win = PreviewBootstrap.Window;
            if (win == null) return;
            PreviewBootstrap.CommitDrag(win.anchoredPosition);
        }
    }

    /// <summary>
    /// 空拖拽实现：挂到按钮/可点区域上，指针从这儿按下时 drag 事件停在本节点，
    /// 不会再冒泡到 GsWindowDrag 把窗口拖走。
    /// </summary>
    public class GsDragBlocker : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e) { }
        public void OnEndDrag(PointerEventData e) { }
    }

    /// <summary>设置窗单独拖动：只挪自己，不带动主菜单（抓标题条空白处）。</summary>
    public class GsSettingsDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private Vector2 _startPos;
        private Vector2 _startPointer;

        public void OnBeginDrag(PointerEventData e)
        {
            var rt = SettingsOverlay.Rect;
            if (rt == null) return;
            _startPos = rt.anchoredPosition;
            _startPointer = e.position;
            GsCombo.Close();
            GsPalette.Close();
            GsGearPanel.Close();
        }

        public void OnDrag(PointerEventData e)
        {
            var rt = SettingsOverlay.Rect;
            if (rt == null) return;
            float z = Mathf.Max(0.01f, PreviewBootstrap.CanvasScale);
            SettingsOverlay.SetUserPos(_startPos + (e.position - _startPointer) / z);
        }

        public void OnEndDrag(PointerEventData e) { }
    }
}
