// GsEase.cs — 缓动曲线。CSS 里写的 cubic-bezier(.22,1,.36,1) 就是 OutQuint
namespace Gamesense.UI
{
    public static class GsEase
    {
        public static float OutQuint(float t) { t = 1f - t; return 1f - t * t * t * t * t; }
        public static float OutCubic(float t) { t = 1f - t; return 1f - t * t * t; }
        public static float OutQuad(float t) { return 1f - (1f - t) * (1f - t); }
        public static float Linear(float t) { return t; }
        public static float InOutQuad(float t) => t < 0.5f ? 2f * t * t : 1f - (1f - t) * (1f - t) * 2f * 0.5f;
    }
}
