using System;

namespace Afareet.Race.AI
{
    /// <summary>
    /// Flat (XZ-plane) 2D vector for the pure AI policies. X is world X,
    /// Z is world Z; Y (height) is deliberately ignored so every policy in
    /// this folder is testable without UnityEngine types. The thin adapter
    /// (<see cref="AiOpponentDriver"/>) converts Vector3 &lt;-&gt; AiVec2.
    /// Lateral offsets everywhere in this folder are metres to the RIGHT
    /// of the direction of travel (positive = right, negative = left).
    /// </summary>
    public readonly struct AiVec2
    {
        public float X { get; }
        public float Z { get; }

        public AiVec2(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float Length => (float)Math.Sqrt(X * X + Z * Z);

        public AiVec2 Normalized
        {
            get
            {
                var length = Length;
                return length <= 0.0001f ? new AiVec2(0f, 1f) : new AiVec2(X / length, Z / length);
            }
        }

        /// <summary>Right-hand direction for a forward tangent: forward
        /// (0,1) -&gt; right (1,0); forward (1,0) -&gt; right (0,-1).</summary>
        public AiVec2 Right => new AiVec2(Z, -X);

        public static AiVec2 operator +(AiVec2 a, AiVec2 b) => new AiVec2(a.X + b.X, a.Z + b.Z);
        public static AiVec2 operator -(AiVec2 a, AiVec2 b) => new AiVec2(a.X - b.X, a.Z - b.Z);
        public static AiVec2 operator *(AiVec2 a, float scale) => new AiVec2(a.X * scale, a.Z * scale);

        public static float Dot(AiVec2 a, AiVec2 b) => a.X * b.X + a.Z * b.Z;

        /// <summary>Y component of the 3D cross product a x b in XZ space.
        /// Positive when b turns RIGHT of a, negative when b turns LEFT.
        /// (Forward (0,1) to right (1,0) gives +1; to left (-1,0) gives -1.)</summary>
        public static float CrossY(AiVec2 a, AiVec2 b) => a.Z * b.X - a.X * b.Z;

        public bool IsFinite => AiMath.IsFinite(X) && AiMath.IsFinite(Z);
    }

    /// <summary>Small deterministic math helpers shared by the AI policies.
    /// No UnityEngine, no System.Random: identical inputs always produce
    /// identical outputs, which is what makes the EditMode tests stable.</summary>
    public static class AiMath
    {
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>Returns value when finite, otherwise the fallback.</summary>
        public static float Sanitize(float value, float fallback) => IsFinite(value) ? value : fallback;

        public static float Clamp(float value, float min, float max)
        {
            value = Sanitize(value, min);
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static float Clamp01(float value) => Clamp(value, 0f, 1f);

        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);

        public static float SmoothStep01(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Moves current toward target by at most maxDelta (never overshoots).</summary>
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (maxDelta < 0f) maxDelta = 0f;
            if (target > current) return Math.Min(current + maxDelta, target);
            return Math.Max(current - maxDelta, target);
        }

        /// <summary>
        /// Deterministic hash to [0,1) from a seed and a salt (splitmix-style
        /// integer mixing). Used for personality jitter, mistake scheduling
        /// and launch reactions so a given rival behaves the same every run
        /// and every test, while different rivals/seeds diverge.
        /// </summary>
        public static float Hash01(int seed, int salt)
        {
            unchecked
            {
                var z = (uint)(seed * 0x9E3779B1u + salt * 0x85EBCA6Bu + 0x27D4EB2Fu);
                z = (z ^ (z >> 16)) * 0x21F0AAADu;
                z = (z ^ (z >> 15)) * 0x735A2D97u;
                z ^= z >> 15;
                return (z >> 8) / 16777216f; // top 24 bits -> [0,1)
            }
        }

        /// <summary>Wrap an index into [0,count). Count must be positive.</summary>
        public static int WrapIndex(int index, int count)
        {
            var value = index % count;
            return value < 0 ? value + count : value;
        }
    }
}
