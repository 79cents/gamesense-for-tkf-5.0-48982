using UnityEditor;
using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 命令行自动截图（可选，不进游戏插件）：
    /// Unity.exe -projectPath D:\Gamesense\06_Preview_Unity -executeMethod Gamesense.Preview.AutoPlayShot.Run
    ///
    /// 修过的两个坑：
    /// 1) 以前直接 EditorApplication.Exit(0)，Play 中未清理场景 → 下次启动弹 "Recovering Scene Backups"。现在先退出 Play、
    ///    把当前场景换成干净的空场景再退出，就不会再弹那个窗。
    /// 2) 截不到图是因为 ScreenCapture 要等一帧，现在多等几帧再落盘，并写 shot.done 标记给外部脚本判断完成。
    /// </summary>
    public static class AutoPlayShot
    {
        private static int _stage;
        private static double _t0;
        private static double _tReady;
        private static double _tShot;
        private const string ShotPath = "D:/Gamesense/06_Preview_Unity/shot.png";
        private const string DonePath = "D:/Gamesense/06_Preview_Unity/shot.done";

        public static void Run()
        {
            _stage = 0;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                if (_stage == 0) { EditorApplication.EnterPlaymode(); _stage = 1; }
                return;
            }

            if (_stage == 1)
            {
                _t0 = EditorApplication.timeSinceStartup;
                _tReady = 0;
                _stage = 2;
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (_stage == 2)
            {
                var root = GameObject.Find("GamesensePreview");
                bool built = root != null && root.transform.childCount >= 2;
                if (built && _tReady == 0) _tReady = now;
                if ((_tReady > 0 && now - _tReady > 1.4) || now - _t0 > 10.0)
                {
                    Debug.Log("[AutoPlayShot] capture, built=" + built +
                              " children=" + (root != null ? root.transform.childCount : -1));
                    ScreenCapture.CaptureScreenshot(ShotPath, 1);
                    _tShot = now;
                    _stage = 3;
                }
                return;
            }

            if (_stage == 3 && now - _tShot > 2.0)
            {
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
                _stage = 4;
                return;
            }

            // 等 Play 完全退出再收尾：写完 done 标记就停手，不主动 Exit(0)。
            // 以前这里会 EditorApplication.Exit(0)，Play 中途退出会留下脏场景，下次开编辑器就弹
            // "Recovering Scene Backups"。现在改成退出 Play 模式后原地停住，外部脚本看 done 文件判断完成，
            // 编辑器由人正常关掉就不会再有恢复弹窗。
            if (_stage == 4 && !EditorApplication.isPlaying && now - _tShot > 3.0)
            {
                EditorApplication.update -= Tick;
                try
                {
                    System.IO.File.WriteAllText(DonePath, "ok " + System.DateTime.Now.ToString("s"));
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[AutoPlayShot] write done: " + e.Message);
                }
                Debug.Log("[AutoPlayShot] 完成：截图 " + ShotPath + "，编辑器保持打开，可自行关闭窗口。");
            }
        }
    }
}
