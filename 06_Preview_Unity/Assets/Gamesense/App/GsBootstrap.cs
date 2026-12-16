// GsBootstrap.cs — 运行时入口：加载 schema → 起窗口；F12 呼出/收起（备用 Insert）
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsBootstrap
    {
        static GsWindow _win;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_win != null) return;
            var ta = Resources.Load<TextAsset>("ui_schema");
            if (ta == null)
            {
                Debug.LogError("[Gamesense] 找不到 Resources/ui_schema.json");
                return;
            }
            var schema = UiSchema.Load(ta);
            GsI18n.S = schema;
            GsI18n.Lang = PlayerPrefs.GetString("gs_lang", "en");   // 记住上次选的语言
            GsConfigIO.Load(GsConfigIO.DefaultName);                // 顶栏「保存」写下的值，开机先套回去
            _win = GsWindow.Create(schema);
            GsEsp.Init();                                          // ESP 画布：独立 Canvas，order 7000
            // 驱动器不能挂在窗口物体上：窗口 SetActive(false) 之后它的 Update 也停了，
            // 再按 Insert 就永远呼不回来。单独挂一个常驻空节点。
            var drv = new GameObject("~GsDriver");
            UnityEngine.Object.DontDestroyOnLoad(drv);
            drv.AddComponent<GsDriver>();
            var hot = GsHotkeys.Inst;              // 绑定按键的运行时派发（菜单关着也生效）
            Debug.Log("[Gamesense] UI 就绪：" + schema.Pages.Count + " 页 / " + schema.Tabs.Count + " tab");

            // 启动动画：独立 Canvas（order 9000，压在菜单 8000 之上），播完自毁
            GsSplash.Play();
        }

        public static GsWindow Window => _win;
    }

    public class GsDriver : MonoBehaviour
    {
        void Start()
        {
            Debug.Log("[Gamesense] Driver 已挂载，呼出键：F12（备用 Insert）");
        }

        void Update()
        {
            // 数据层每帧都在跑，内部按 0.1 秒节流；
            // 编辑器里是空桩，不影响预览工程的运行
            GsWorld.Tick(Time.unscaledTime);

            // 启动动画期间一概不响应，否则 F12 会在动画上面把菜单翻出来
            if (GsSplash.IsPlaying) return;

            if (Input.GetKeyDown(KeyCode.F12) || Input.GetKeyDown(KeyCode.Insert))
            {
                var w = GsWindow.Instance;
                if (w == null)
                {
                    Debug.LogWarning("[Gamesense] 收到呼出键，但窗口实例为空（Boot 没跑完？）");
                }
                else
                {
                    Debug.Log("[Gamesense] 呼出键命中 -> " + (w.Visible ? "收起" : "呼出"));
                    w.Toggle();
                }
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (GsCtxMenu.IsCapturing) return;                              // 右键小菜单正在等按键
                if (Time.unscaledTime - GsKeybinds.LastEscAt < 0.05f) return;   // Esc 刚被快捷键窗口用来取消等待
                if (GsItemBrowser.IsOpen) { GsItemBrowser.Hide(); return; }    // 物品浏览窗层序最高，先关它
                if (GsPopup.IsOpen) { GsPopup.Hide(); return; }
                if (GsCtxMenu.IsOpen) { GsCtxMenu.Hide(); return; }
                if (GsKeybinds.IsOpen) { GsKeybinds.Hide(); return; }
                if (GsSettings.IsOpen) { GsSettings.Hide(); return; }
                if (GsGearPop.IsOpen) { GsGearPop.Hide(); return; }
                if (GsAxisPop.IsOpen) { GsAxisPop.Hide(); return; }   // 之前漏了，Esc 关不掉轴弹窗
                if (GsEspPreview.CloseTopLayer()) return;             // ESP 预览侧窗的齿轮/帮助/管理面板
                var w = GsWindow.Instance;
                if (w != null && w.Visible) w.SetVisible(false);
            }
        }

        void LateUpdate()
        {
            if (GsEsp.Ready) GsEsp.Draw();

            var w = GsWindow.Instance;

            // 菜单没开时每帧兜底把 EventSystem 还给游戏：
            // 某次收起没收干净的话，游戏 UI 拿不到鼠标位置，仓库拖不动、右键菜单掉到 (0,0)
            if (w == null || !w.Visible) { GsUI.SleepEventSystem(); return; }

            // EFT 的 CursorController 每帧都会把光标锁回准星。只在开窗那一刻设一次会被它盖掉，
            // 表现就是菜单弹出来了、鼠标却拖不动点不着。所以在帧末持续压住，直到窗口关闭。
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
        }
    }
}
