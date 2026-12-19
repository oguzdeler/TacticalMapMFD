using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Non-destructively transforms Nuclear Option's green-tinted tactical map image into a
    /// restrained military cartographic palette. Processed once per map load or preset change
    /// (zero per-frame cost).
    ///
    /// Note: DynamicMap.LoadMapImage applies ColorTheme.MapBackground (green) directly to
    /// Image.color. We set Image.color to white while a custom preset is active and restore
    /// both the original sprite and color when set to Vanilla or unloaded.
    /// </summary>
    internal static class TerrainPalette
    {
        private static Sprite _originalSprite;
        private static Color _originalColor = Color.white;
        private static bool _hasOriginalColor;
        private static Image _targetImage;
        private static Texture2D _processedTex;
        private static Sprite _processedSprite;

        private static TerrainPreset _appliedPreset = TerrainPreset.Vanilla;
        private static float _appliedBrightness = -1f;
        private static float _appliedContrast = -1f;
        private static bool _hasApplied;

        public static void EnsureApplied(DynamicMap map)
        {
            if (map == null || map.mapImage == null) return;
            Image img = map.mapImage.GetComponent<Image>();
            if (img == null || img.sprite == null) return;

            if (_targetImage != img || (img.sprite != _processedSprite && img.sprite != _originalSprite))
            {
                CleanupProcessed();
                _targetImage = img;
                _originalSprite = img.sprite;
                _originalColor = img.color;
                _hasOriginalColor = true;
                _hasApplied = false;
            }

            TerrainPreset desired = Plugin.Cfg.TerrainMode.Value;
            float brightness = Plugin.Cfg.TerrainBrightness.Value;
            float contrast = Plugin.Cfg.TerrainContrast.Value;

            if (_hasApplied &&
                _appliedPreset == desired &&
                Mathf.Approximately(_appliedBrightness, brightness) &&
                Mathf.Approximately(_appliedContrast, contrast))
            {
                // Ensure the game theme doesn't silently re-apply green tint over our graded sprite
                if (desired != TerrainPreset.Vanilla && img.color != Color.white)
                    img.color = Color.white;
                return;
            }

            if (desired == TerrainPreset.Vanilla)
            {
                RestoreOriginal();
                _appliedPreset = desired;
                _appliedBrightness = brightness;
                _appliedContrast = contrast;
                _hasApplied = true;
                return;
            }

            try
            {
                ApplyPreset(desired, brightness, contrast);
                _targetImage.color = Color.white;
                _appliedPreset = desired;
                _appliedBrightness = brightness;
                _appliedContrast = contrast;
                _hasApplied = true;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"TerrainPalette failed: {ex.Message}");
                RestoreOriginal();
                _hasApplied = true;
            }
        }

        public static void ForceReapply()
        {
            _hasApplied = false;
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null) EnsureApplied(map);
        }

        public static void CyclePreset()
        {
            TerrainPreset next = Plugin.Cfg.TerrainMode.Value switch
            {
                TerrainPreset.Vanilla => TerrainPreset.TacticalCartographic,
                TerrainPreset.TacticalCartographic => TerrainPreset.NightMfd,
                TerrainPreset.NightMfd => TerrainPreset.HighContrast,
                _ => TerrainPreset.Vanilla
            };
            Plugin.Cfg.TerrainMode.Value = next;
            ForceReapply();
        }

        public static string GetPresetShortName(TerrainPreset preset) => preset switch
        {
            TerrainPreset.TacticalCartographic => "CARTO",
            TerrainPreset.NightMfd => "NIGHT",
            TerrainPreset.HighContrast => "HI-CON",
            _ => "VANILLA"
        };

        public static void RestoreOriginal()
        {
            if (_targetImage != null)
            {
                if (_originalSprite != null)
                    _targetImage.sprite = _originalSprite;
                if (_hasOriginalColor)
                    _targetImage.color = _originalColor;
            }
            CleanupProcessed();
        }

        private static void CleanupProcessed()
        {
            if (_processedSprite != null)
            {
                UnityEngine.Object.Destroy(_processedSprite);
                _processedSprite = null;
            }
            if (_processedTex != null)
            {
                UnityEngine.Object.Destroy(_processedTex);
                _processedTex = null;
            }
        }

        private static void ApplyPreset(TerrainPreset preset, float brightness, float contrast)
        {
            if (_targetImage == null || _originalSprite == null || _originalSprite.texture == null)
                return;

            Texture2D src = _originalSprite.texture;
            int w = src.width;
            int h = src.height;

            const int maxDim = 2048;
            int outW = w;
            int outH = h;
            if (w > maxDim || h > maxDim)
            {
                float scale = (float)maxDim / Mathf.Max(w, h);
                outW = Mathf.Max(64, Mathf.RoundToInt(w * scale));
                outH = Mathf.Max(64, Mathf.RoundToInt(h * scale));
            }

            // Copy via temporary RenderTexture so non-readable compressed textures work cleanly
            RenderTexture rt = RenderTexture.GetTemporary(outW, outH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;

            Texture2D readable = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, outW, outH), 0, 0, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = readable.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                float r = p.r / 255f;
                float g = p.g / 255f;
                float b = p.b / 255f;

                Color graded = GradePixel(r, g, b, preset);

                graded.r = Mathf.Clamp01(((graded.r - 0.5f) * contrast + 0.5f) * brightness);
                graded.g = Mathf.Clamp01(((graded.g - 0.5f) * contrast + 0.5f) * brightness);
                graded.b = Mathf.Clamp01(((graded.b - 0.5f) * contrast + 0.5f) * brightness);

                pixels[i] = new Color32(
                    (byte)(graded.r * 255f),
                    (byte)(graded.g * 255f),
                    (byte)(graded.b * 255f),
                    p.a);
            }

            readable.SetPixels32(pixels);
            readable.Apply(false, true);

            CleanupProcessed();
            _processedTex = readable;
            Rect spriteRect = new Rect(0, 0, outW, outH);
            Vector2 pivot = new Vector2(0.5f, 0.5f);
            float ppu = _originalSprite.pixelsPerUnit * ((float)outW / Mathf.Max(1, w));
            _processedSprite = Sprite.Create(_processedTex, spriteRect, pivot, ppu);
            _targetImage.sprite = _processedSprite;

            Plugin.Log?.LogInfo($"[Terrain] Applied preset '{preset}' ({outW}x{outH}), color tint cleared to white.");
        }

        private static Color GradePixel(float r, float g, float b, TerrainPreset preset)
        {
            float lum = 0.299f * r + 0.587f * g + 0.114f * b;

            // The game's raw map image uses luminance & subtle hue variation for land vs water/roads.
            bool isWater = (b > g * 1.02f && b > r * 1.12f) || lum < 0.09f;
            float greenExcess = g - Mathf.Max(r, b);

            if (preset == TerrainPreset.TacticalCartographic)
            {
                if (isWater)
                {
                    float t = Mathf.Clamp01(lum * 3.5f);
                    return Color.Lerp(
                        new Color(0.10f, 0.18f, 0.26f), // deep slate-blue sea
                        new Color(0.18f, 0.30f, 0.39f), // coastal shelf
                        t);
                }

                // Cartographic hypsometric tint: muted olive lowlands -> warm khaki-sand -> stone peaks
                if (lum < 0.28f)
                {
                    float t = Mathf.InverseLerp(0.08f, 0.28f, lum);
                    return Color.Lerp(
                        new Color(0.19f, 0.23f, 0.18f),
                        new Color(0.30f, 0.34f, 0.26f),
                        t);
                }
                if (lum < 0.55f)
                {
                    float t = Mathf.InverseLerp(0.28f, 0.55f, lum);
                    Color low = greenExcess > 0.04f
                        ? new Color(0.31f, 0.36f, 0.25f) // muted sage-olive
                        : new Color(0.38f, 0.36f, 0.29f); // dry tan plain
                    Color mid = new Color(0.50f, 0.45f, 0.35f); // warm cartographic ochre
                    return Color.Lerp(low, mid, t);
                }
                else
                {
                    float t = Mathf.InverseLerp(0.55f, 0.92f, lum);
                    return Color.Lerp(
                        new Color(0.50f, 0.45f, 0.35f),
                        new Color(0.68f, 0.65f, 0.60f), // pale ridge/peak highlight
                        t);
                }
            }
            else if (preset == TerrainPreset.NightMfd)
            {
                if (isWater)
                    return Color.Lerp(new Color(0.04f, 0.07f, 0.11f), new Color(0.08f, 0.14f, 0.19f), Mathf.Clamp01(lum * 3.0f));
                float t = Mathf.Clamp01(lum * 1.15f);
                return Color.Lerp(new Color(0.12f, 0.14f, 0.15f), new Color(0.32f, 0.35f, 0.32f), t);
            }
            else // HighContrast
            {
                if (isWater)
                    return Color.Lerp(new Color(0.06f, 0.16f, 0.29f), new Color(0.16f, 0.36f, 0.49f), Mathf.Clamp01(lum * 3.0f));
                if (lum < 0.35f)
                    return Color.Lerp(new Color(0.18f, 0.24f, 0.18f), new Color(0.40f, 0.42f, 0.31f), Mathf.InverseLerp(0.0f, 0.35f, lum));
                if (lum < 0.65f)
                    return Color.Lerp(new Color(0.40f, 0.42f, 0.31f), new Color(0.60f, 0.53f, 0.37f), Mathf.InverseLerp(0.35f, 0.65f, lum));
                return Color.Lerp(new Color(0.60f, 0.53f, 0.37f), new Color(0.78f, 0.76f, 0.71f), Mathf.InverseLerp(0.65f, 1.0f, lum));
            }
        }
    }

    [HarmonyPatch(typeof(DynamicMap), "LoadMapImage")]
    internal static class PatchLoadMapImage
    {
        private static void Postfix()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null) TerrainPalette.EnsureApplied(map);
        }
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Maximize))]
    internal static class PatchDynamicMapMaximizeTerrain
    {
        private static void Postfix(DynamicMap __instance)
        {
            TerrainPalette.EnsureApplied(__instance);
        }
    }
}
