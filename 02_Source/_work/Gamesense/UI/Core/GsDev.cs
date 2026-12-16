// GsDev.cs — 开发期开关
namespace Gamesense.UI
{
    public static class GsDev
    {
        /// 未实现功能灰显。
        /// 打开时：schema 里没标 "ready": true 的行一律调暗 + 不可交互，一眼能看出哪些已经做完。
        /// 某个功能接上之后，给那一行（或整张卡）加 "ready": true 就自动亮起来，不用碰代码。
        public static bool TodoMode = true;
    }
}
