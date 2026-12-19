// GsPointerModule.cs — 只认鼠标的输入模块
//
// 为什么不用 StandaloneInputModule：
//   它每帧要读 InputManager 里的 Horizontal / Vertical / Submit / Cancel 四个轴。
//   EFT 换过 inputmanager.asset，这几个轴要么不存在、要么被改名，
//   GetAxisRaw("Horizontal") 一旦抛 ArgumentException，Process() 就断在半路，
//   整个 uGUI 派发链停摆 —— 表现就是「菜单能弹出来，鼠标却点不着任何东西」。
//   这里完全跳过轴名和按钮名，只读 Input.mousePosition / GetMouseButton / mouseScrollDelta。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Gamesense.UI
{
    public class GsPointerModule : BaseInputModule
    {
        PointerEventData _data;
        GameObject _hover;                       // 当前悬停
        GameObject _pressed;                     // 本帧按下的目标，用来判定点击是否同元素
        int _pressBtn;
        Vector2 _lastPos = new Vector2(-999f, -999f);
        // RaycastAll / FindFirstRaycast 在 interop 下要的是 Il2Cpp 的 List，托管 List 传不进去；
        // Unity 编辑器里反过来，只认托管 List，所以两边分开声明
#if UNITY_EDITOR
        readonly List<RaycastResult> _hits = new List<RaycastResult>();
#else
        readonly Il2CppSystem.Collections.Generic.List<RaycastResult> _hits
            = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
#endif

        public override bool IsModuleSupported() => true;
        public override bool ShouldActivateModule() => enabled && gameObject.activeInHierarchy;

        public override void ActivateModule()
        {
            base.ActivateModule();
            _hover = null;
            _pressed = null;
        }

        public override void DeactivateModule()
        {
            base.DeactivateModule();
            _hover = null;
            _pressed = null;
        }

        public override void Process()
        {
            if (eventSystem == null) return;
            if (!eventSystem.isActiveAndEnabled) return;

            // 先把鼠标坐标同步过来。菜单虽然收起了，但只要还有别的东西在读
            // EventSystem.current 的输入模块（EFT 的右键菜单就是），
            // 拿到的必须是实时坐标，不能是上次开菜单时留下的旧值。
            Vector2 pos = Input.mousePosition;
            if (_data == null) _data = new PointerEventData(eventSystem);
            _data.position = pos;

            // 菜单没开就只同步坐标、不派发。
            // 否则每帧一次整屏 RaycastAll + ExecuteEvents 会把游戏 UI 的拖拽和右键吃掉。
            var win = GsWindow.Instance;
            if (win == null || !win.Visible) return;

            Vector2 prev = _lastPos;
            bool moved = (pos - prev).sqrMagnitude > 0.01f;
            _lastPos = pos;
            _data.delta = moved ? pos - prev : Vector2.zero;
            _data.scrollDelta = Input.mouseScrollDelta;
            _data.useDragThreshold = false;

            _hits.Clear();
            eventSystem.RaycastAll(_data, _hits);
            var cur = FindFirstRaycast(_hits);
            _data.pointerCurrentRaycast = cur;
            var target = cur.gameObject;

            // ---- 悬停进入 / 离开 / 移动 ----
            if (_hover != target)
            {
                if (_hover != null)
                    ExecuteEvents.ExecuteHierarchy(_hover, _data, ExecuteEvents.pointerExitHandler);
                _hover = target;
                if (_hover != null)
                    ExecuteEvents.ExecuteHierarchy(_hover, _data, ExecuteEvents.pointerEnterHandler);
            }
            if (_hover != null)
                ExecuteEvents.ExecuteHierarchy(_hover, _data, ExecuteEvents.pointerMoveHandler);

            // ---- 滚轮 ----
            if (_hover != null && Mathf.Abs(_data.scrollDelta.y) > 0.01f)
                ExecuteEvents.ExecuteHierarchy(_hover, _data, ExecuteEvents.scrollHandler);

            // ---- 三个键分开走，PointerEventData.button 决定控件怎么响应 ----
            HandleButton(PointerEventData.InputButton.Left);
            HandleButton(PointerEventData.InputButton.Right);
            HandleButton(PointerEventData.InputButton.Middle);

            // ---- 拖拽：滑条 / 滚动区 / 窗口标题栏都靠它 ----
            if (_pressed != null && Input.GetMouseButton(_pressBtn))
                ExecuteEvents.ExecuteHierarchy(_pressed, _data, ExecuteEvents.dragHandler);

            // ---- 选中控件的键盘输入（搜索框 / 数量框等 TMP_InputField）----
            // StandaloneInputModule 每帧都会给 currentSelectedGameObject 发 updateSelected，
            // TMP_InputField.OnUpdateSelected 靠它读取 Event.PopEvent 里的键盘事件；
            // 自己的模块原来没发这一步，输入框点进去也打不了字。
            var sel = eventSystem.currentSelectedGameObject;
            if (sel != null && sel.activeInHierarchy)
                ExecuteEvents.Execute(sel, new BaseEventData(eventSystem), ExecuteEvents.updateSelectedHandler);
        }

        void HandleButton(PointerEventData.InputButton btn)
        {
            int idx = (int)btn;
            _data.button = btn;

            bool down = Input.GetMouseButtonDown(idx);
            bool up = Input.GetMouseButtonUp(idx);
            if (!down && !up) return;

            var under = _data.pointerCurrentRaycast.gameObject;

            if (down)
            {
                _pressed = under;
                _pressBtn = idx;
                if (under == null) return;
                _data.pointerPress = ExecuteEvents.GetEventHandler<IPointerDownHandler>(under);
                _data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(under);
                // 只有左键才改变选中对象（跟原生一致）：点按钮/空白处会取消输入框选中，
                // 点输入框自身则选中它；右键留给菜单，不要把输入焦点清掉。
                if (btn == PointerEventData.InputButton.Left)
                    eventSystem.SetSelectedGameObject(ExecuteEvents.GetEventHandler<ISelectHandler>(under));
                ExecuteEvents.ExecuteHierarchy(under, _data, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.ExecuteHierarchy(under, _data, ExecuteEvents.initializePotentialDrag);
                ExecuteEvents.ExecuteHierarchy(under, _data, ExecuteEvents.beginDragHandler);
                return;
            }

            // up
            var hitTarget = under != null ? under : _pressed;
            if (hitTarget != null)
                ExecuteEvents.ExecuteHierarchy(hitTarget, _data, ExecuteEvents.pointerUpHandler);

            if (_pressed != null)
            {
                // 只有「按下」和「抬起」落在同一个元素上才算点击，跟原生行为一致
                if (under == _pressed)
                {
                    var click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(_pressed);
                    if (click != null) ExecuteEvents.Execute(click, _data, ExecuteEvents.pointerClickHandler);
                }
                ExecuteEvents.ExecuteHierarchy(_pressed, _data, ExecuteEvents.endDragHandler);
                ExecuteEvents.ExecuteHierarchy(_pressed, _data, ExecuteEvents.dropHandler);
            }

            _pressed = null;
            _data.pointerPress = null;
            _data.pointerDrag = null;
            // 不能在这里清空选中对象：鼠标抬起会紧接着把刚点中的 TMP_InputField 取消激活，
            // 表现为输入框点得进去但马上失焦、一个字都改不了。
        }
    }
}
