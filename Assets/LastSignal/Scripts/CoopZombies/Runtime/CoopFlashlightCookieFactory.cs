using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Generates a deterministic 512x512 procedural tactical LED spotlight cookie
    /// with a multi-zone parabolic reflector profile, subtle bezel diffraction harmonics,
    /// and a 2-pixel zero-bleed border.
    /// </summary>
    public static class CoopFlashlightCookieFactory
    {
        public const int CookieResolution = 512;
        public const float HotCoreRadius = 0.28f;
        public const float CoronaRingRadius = 0.62f;
        public const float EdgeCutoffRadius = 0.96f;

        public static float EvaluateRadialIntensity(float normalizedRadius)
        {
            if (float.IsNaN(normalizedRadius) || float.IsInfinity(normalizedRadius))
                return 0f;

            float r = Mathf.Abs(normalizedRadius);
            if (r >= EdgeCutoffRadius)
                return 0f;

            float coreT = Mathf.Clamp01(r / 0.34f);
            float hotCore = 0.60f * Mathf.Pow(0.5f * (1f + Mathf.Cos(coreT * Mathf.PI)), 1.55f);

            float primaryCorona = EvaluateRingPulse(r, 0.34f, 0.09f, 0.12f);

            float spillT = Mathf.Clamp01(r / 0.94f);
            float wideSpill = 0.62f * Mathf.Pow(0.5f * (1f + Mathf.Cos(spillT * Mathf.PI)), 0.75f);

            float bezelRing = EvaluateRingPulse(r, 0.66f, 0.11f, 0.06f);

            float outerFade = 1f;
            if (r > 0.78f)
            {
                float f = Mathf.Clamp01((r - 0.78f) / (EdgeCutoffRadius - 0.78f));
                outerFade = 0.5f * (1f + Mathf.Cos(f * Mathf.PI));
            }

            return Mathf.Clamp01((hotCore + primaryCorona + wideSpill + bezelRing) * outerFade);
        }

        public static float EvaluateAngularLensModulation(float normalizedRadius, float angleRadians)
        {
            if (float.IsNaN(normalizedRadius) || float.IsInfinity(normalizedRadius)
                || float.IsNaN(angleRadians) || float.IsInfinity(angleRadians))
                return 1f;

            float r = Mathf.Abs(normalizedRadius);
            if (r <= 0.14f || r >= 0.94f)
                return 1f;

            float innerMask = SmoothRange(r, 0.14f, 0.32f);
            float outerMask = 1f - SmoothRange(r, 0.78f, 0.94f);
            float radialMask = innerMask * outerMask;

            float harmonic =
                0.55f * Mathf.Cos(angleRadians * 6f + 0.4f) +
                0.30f * Mathf.Sin(angleRadians * 10f - 0.9f) +
                0.15f * Mathf.Cos(angleRadians * 14f + 1.7f);

            return 1f + harmonic * 0.035f * radialMask;
        }

        public static float EvaluatePixelIntensity(float nx, float ny)
        {
            if (float.IsNaN(nx) || float.IsInfinity(nx) || float.IsNaN(ny) || float.IsInfinity(ny))
                return 0f;

            float radius = Mathf.Sqrt(nx * nx + ny * ny);
            float radial = EvaluateRadialIntensity(radius);
            if (radial <= 0f)
                return 0f;

            float angle = Mathf.Atan2(ny, nx);
            return Mathf.Clamp01(radial * EvaluateAngularLensModulation(radius, angle));
        }

        public static Texture2D CreateTacticalCookie()
        {
            var texture = new Texture2D(CookieResolution, CookieResolution, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "S034D_TacticalFlashlightCookie",
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 1
            };

            var pixels = new Color32[CookieResolution * CookieResolution];
            float invHalf = 2f / (CookieResolution - 1);

            for (int y = 0; y < CookieResolution; y++)
            {
                float ny = y * invHalf - 1f;
                int rowOffset = y * CookieResolution;
                bool borderRow = y <= 1 || y >= CookieResolution - 2;

                for (int x = 0; x < CookieResolution; x++)
                {
                    if (borderRow || x <= 1 || x >= CookieResolution - 2)
                    {
                        pixels[rowOffset + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float nx = x * invHalf - 1f;
                    float intensity = EvaluatePixelIntensity(nx, ny);
                    byte value = (byte)Mathf.RoundToInt(intensity * 255f);
                    pixels[rowOffset + x] = new Color32(value, value, value, value);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return texture;
        }

        private static float EvaluateRingPulse(float r, float center, float halfWidth, float amplitude)
        {
            float d = Mathf.Abs(r - center);
            if (d >= halfWidth || halfWidth <= 0f)
                return 0f;

            float t = d / halfWidth;
            return amplitude * 0.5f * (1f + Mathf.Cos(t * Mathf.PI));
        }

        private static float SmoothRange(float value, float edge0, float edge1)
        {
            if (edge1 <= edge0)
                return value >= edge1 ? 1f : 0f;

            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public static void DestroyCookie(ref Texture2D cookie)
        {
            if (cookie == null)
                return;

            if (Application.isPlaying)
                Object.Destroy(cookie);
            else
                Object.DestroyImmediate(cookie);

            cookie = null;
        }
    }
}
