using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Generates a deterministic 256x256 procedural tactical LED spotlight cookie
    /// with a bright center hot-spot, subtle optic corona ring, and smooth zero-border edge falloff.
    /// </summary>
    public static class CoopFlashlightCookieFactory
    {
        public const int CookieResolution = 256;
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

            float edgeT = r / EdgeCutoffRadius;
            float baseSpill = 0.5f * (1f + Mathf.Cos(edgeT * Mathf.PI));
            baseSpill = Mathf.Pow(Mathf.Clamp01(baseSpill), 1.35f);

            float coreT = Mathf.Clamp01(r / 0.36f);
            float hotCore = 0.80f * Mathf.Pow(0.5f * (1f + Mathf.Cos(coreT * Mathf.PI)), 1.55f);

            float ringDelta = Mathf.Abs(r - CoronaRingRadius);
            float corona = 0f;
            if (ringDelta < 0.16f)
            {
                float ringT = ringDelta / 0.16f;
                corona = 0.03f * 0.5f * (1f + Mathf.Cos(ringT * Mathf.PI));
            }

            float fadeOut = 1f;
            if (r > 0.76f)
            {
                float f = (r - 0.76f) / (EdgeCutoffRadius - 0.76f);
                fadeOut = 0.5f * (1f + Mathf.Cos(Mathf.Clamp01(f) * Mathf.PI));
            }

            return Mathf.Clamp01((baseSpill * 0.56f + hotCore + corona) * fadeOut);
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

                for (int x = 0; x < CookieResolution; x++)
                {
                    float nx = x * invHalf - 1f;
                    float radius = Mathf.Sqrt(nx * nx + ny * ny);
                    float intensity = EvaluateRadialIntensity(radius);
                    byte value = (byte)Mathf.RoundToInt(intensity * 255f);
                    pixels[rowOffset + x] = new Color32(value, value, value, value);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return texture;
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
