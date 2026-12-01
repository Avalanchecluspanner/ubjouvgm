using UnityEngine;

namespace Carl.Core
{
    public static class MathUtil
    {
        /// <summary>Frame-rate independent exponential smoothing.</summary>
        public static float Damp(float current, float target, float lambda, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-lambda * dt));

        public static Vector3 Damp(Vector3 current, Vector3 target, float lambda, float dt) =>
            Vector3.Lerp(current, target, 1f - Mathf.Exp(-lambda * dt));

        public static Quaternion Damp(Quaternion current, Quaternion target, float lambda, float dt) =>
            Quaternion.Slerp(current, target, 1f - Mathf.Exp(-lambda * dt));

        public static float DampAngle(float current, float target, float lambda, float dt) =>
            Mathf.LerpAngle(current, target, 1f - Mathf.Exp(-lambda * dt));

        public static float Remap(float value, float inMin, float inMax, float outMin, float outMax) =>
            Mathf.Lerp(outMin, outMax, Mathf.InverseLerp(inMin, inMax, value));

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public static Vector3 FlatNormalized(Vector3 v)
        {
            v.y = 0f;
            float m = v.magnitude;
            return m > 1e-5f ? v / m : Vector3.forward;
        }

        /// <summary>Any unit vector perpendicular to <paramref name="v"/>.</summary>
        public static Vector3 AnyPerpendicular(Vector3 v)
        {
            Vector3 c = Mathf.Abs(v.y) < 0.95f ? Vector3.Cross(v, Vector3.up) : Vector3.Cross(v, Vector3.right);
            return c.normalized;
        }

        /// <summary>Critically/under-damped spring step for a scalar (semi-implicit Euler).</summary>
        public static void Spring(ref float value, ref float velocity, float target, float frequency, float damping, float dt)
        {
            float omega = frequency * 2f * Mathf.PI;
            float accel = omega * omega * (target - value) - 2f * damping * omega * velocity;
            velocity += accel * dt;
            value += velocity * dt;
        }

        public static void Spring(ref Vector3 value, ref Vector3 velocity, Vector3 target, float frequency, float damping, float dt)
        {
            float omega = frequency * 2f * Mathf.PI;
            Vector3 accel = omega * omega * (target - value) - 2f * damping * omega * velocity;
            velocity += accel * dt;
            value += velocity * dt;
        }

        /// <summary>Closest distance between a ray segment and a line segment; returns squared distance.</summary>
        public static float SegmentSegmentDistanceSq(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            if (a <= 1e-9f && e <= 1e-9f) { s = t = 0f; return r.sqrMagnitude; }
            if (a <= 1e-9f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-9f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > 1e-9f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            Vector3 c1 = p1 + d1 * s, c2 = p2 + d2 * t;
            return (c1 - c2).sqrMagnitude;
        }

        /// <summary>Intersects a segment with an axis-aligned ellipsoid at the origin (given radii). Returns entry parameter in [0,1].</summary>
        public static bool SegmentEllipsoid(Vector3 from, Vector3 to, Vector3 radii, out float tEnter, out float tExit)
        {
            Vector3 inv = new Vector3(1f / radii.x, 1f / radii.y, 1f / radii.z);
            Vector3 o = Vector3.Scale(from, inv);
            Vector3 d = Vector3.Scale(to - from, inv);
            float a = Vector3.Dot(d, d);
            float b = 2f * Vector3.Dot(o, d);
            float c = Vector3.Dot(o, o) - 1f;
            tEnter = tExit = 0f;
            if (a < 1e-12f) return c <= 0f;
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return false;
            float sq = Mathf.Sqrt(disc);
            tEnter = (-b - sq) / (2f * a);
            tExit = (-b + sq) / (2f * a);
            if (tExit < 0f || tEnter > 1f) return false;
            tEnter = Mathf.Max(0f, tEnter);
            tExit = Mathf.Min(1f, tExit);
            return true;
        }
    }
}
