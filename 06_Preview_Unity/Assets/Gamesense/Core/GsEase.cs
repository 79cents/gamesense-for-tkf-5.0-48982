using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// CSS cubic-bezier 精确求值：先用 Newton 迭代解 x(u)=t，再取 y(u)。
    /// 与浏览器 animation-timing-function 逐帧一致，不用 OutQuint 近似
    /// （近似曲线前 15% 能看出区别）。
    /// </summary>
    public static class GsEase
    {
        public readonly struct Bezier
        {
            public readonly float X1, Y1, X2, Y2;
            public Bezier(float x1, float y1, float x2, float y2) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; }
        }

        /// <summary>--ease-out-quint: cubic-bezier(.22,1,.36,1)</summary>
        public static readonly Bezier OutQuint = new Bezier(0.22f, 1f, 0.36f, 1f);

        private static float C(float a, float b, float u) => 3f * a * u * (1f - u) * (1f - u) + 3f * b * u * u * (1f - u) + u * u * u;

        private static float D(float a, float b, float u) => 3f * a * (1f - 4f * u + 3f * u * u) + 3f * b * (2f * u - 3f * u * u) + 3f * u * u;

        public static float Eval(Bezier b, float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;

            // Newton-Raphson：解 x(u) = t
            float u = t;
            for (int i = 0; i < 8; i++)
            {
                float x = C(b.X1, b.X2, u) - t;
                if (Mathf.Abs(x) < 1e-5f) break;
                float d = D(b.X1, b.X2, u);
                if (Mathf.Abs(d) < 1e-6f) break;
                u -= x / d;
                u = Mathf.Clamp01(u);
            }
            // 兜底二分（Newton 在极陡曲线上可能不收敛）
            if (Mathf.Abs(C(b.X1, b.X2, u) - t) > 1e-3f)
            {
                float lo = 0f, hi = 1f;
                for (int i = 0; i < 24; i++)
                {
                    u = (lo + hi) * 0.5f;
                    if (C(b.X1, b.X2, u) < t) lo = u; else hi = u;
                }
            }
            return C(b.Y1, b.Y2, u);
        }

        public static float OutQuint01(float t) => Eval(OutQuint, t);
    }
}
