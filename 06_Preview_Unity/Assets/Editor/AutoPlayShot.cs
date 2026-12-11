using UnityEditor;
using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 命令行图形自动截图：Unity.exe -projectPath ... -executeMethod AutoPlayShot.Run
    /// 进入 Play，等待渲染后 CaptureScreenshot 存盘，退出并关闭编辑器。
    /// 仅预览台用，不进游戏插件。
    /// </summary>
    public static class AutoPlayShot
    {
        private static int _stage;
        private static double _t0;
        private const string ShotPath = "D:/Gamesense/06_Preview_Unity/shot.png";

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
                // 等待进入 Play；若未进入则重试一次
                if (_stage == 0) { EditorApplication.EnterPlaymode(); _stage = 1; }
                return;
            }

            if (_stage == 1) { _t0 = EditorApplication.timeSinceStartup; _stage = 2; return; }

            // Play 中等待渲染稳定
            if (_stage == 2 && EditorApplication.timeSinceStartup - _t0 > 3.0)
            {
                ScreenCapture.CaptureScreenshot(ShotPath, 1);
                _stage = 3;
            }
            else if (_stage == 3 && EditorApplication.timeSinceStartup - _t0 > 5.0)
            {
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
                EditorApplication.Exit(0);
            }
        }
    }
}
