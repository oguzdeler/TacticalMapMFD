using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.UI
{
    /// <summary>
    /// Captured TextMeshPro typography settings from a live vanilla control.
    /// </summary>
    internal sealed class MfdTextStyleSpec
    {
        public TMP_FontAsset Font;
        public Material FontMaterial;
        public FontStyles FontStyle = FontStyles.Bold;
        public float FontSize = 12f;
        public bool EnableAutoSizing;
        public float FontSizeMin = 8f;
        public float FontSizeMax = 18f;
        public float CharacterSpacing;
        public Color Color = new Color(0.45f, 0.92f, 0.56f, 1f);

        public void ApplyTo(TMP_Text dst, Color? colorOverride = null)
        {
            if (dst == null) return;
            if (Font != null) dst.font = Font;
            if (FontMaterial != null) dst.fontSharedMaterial = FontMaterial;
            dst.fontStyle = FontStyle;
            dst.fontSize = FontSize;
            dst.enableAutoSizing = EnableAutoSizing;
            dst.fontSizeMin = FontSizeMin;
            dst.fontSizeMax = FontSizeMax;
            dst.characterSpacing = CharacterSpacing;
            dst.color = colorOverride ?? Color;
        }

        public static MfdTextStyleSpec FromTmp(TMP_Text src, float maxFontSize = 14f)
        {
            if (src == null) return new MfdTextStyleSpec();
            float rawSize = src.fontSize;
            float scaleY = 1f;
            if (src.transform != null)
            {
                float sy = Mathf.Abs(src.transform.lossyScale.y);
                if (sy > 0.01f && sy < 10f) scaleY = sy;
            }
            // If a vanilla TMP lives under a scaled container, don't blindly blow up font size on our 1.0-scale controls.
            float effective = Mathf.Clamp(rawSize, 8f, maxFontSize);
            return new MfdTextStyleSpec
            {
                Font = src.font,
                FontMaterial = src.fontSharedMaterial,
                FontStyle = src.fontStyle,
                FontSize = effective,
                EnableAutoSizing = true,
                FontSizeMin = Mathf.Min(8f, effective),
                FontSizeMax = effective,
                CharacterSpacing = src.characterSpacing,
                Color = src.color
            };
        }

        public MfdTextStyleSpec Clone()
        {
            return new MfdTextStyleSpec
            {
                Font = Font,
                FontMaterial = FontMaterial,
                FontStyle = FontStyle,
                FontSize = FontSize,
                EnableAutoSizing = EnableAutoSizing,
                FontSizeMin = FontSizeMin,
                FontSizeMax = FontSizeMax,
                CharacterSpacing = CharacterSpacing,
                Color = Color
            };
        }
    }

    /// <summary>
    /// Complete style properties for a vanilla button/toggle/checkbox control,
    /// including enabled (on), disabled (off), passive (idle), and hover/focus states.
    /// </summary>
    internal sealed class MfdControlStyleSpec
    {
        public string PresetKey = "default";
        public Vector2 SizeDelta = new Vector2(88f, 28f);

        // Background (shared dark fill across vanilla buttons)
        public Sprite BgSprite;
        public Image.Type BgType = Image.Type.Sliced;
        public Color BgColor = new Color(0.05f, 0.06f, 0.06f, 0.65f);
        public Material BgMaterial;

        // Border / frame graphic (the element whose color changes with state).
        // Vanilla buttons can use either a hollow frame sprite or a filled sprite behind an inner mask;
        // UseHollowEdgeBorder ensures our standardized renderer ALWAYS draws crisp hollow edges
        // and NEVER paints the button interior solid green/yellow/gray.
        public Sprite FrameSprite;
        public Image.Type FrameType = Image.Type.Sliced;
        public Material FrameMaterial;
        public float BorderThickness = 1.5f;
        public bool UseHollowEdgeBorder = true;

        // State colors
        public Color ColorEnabled = new Color(0.45f, 0.92f, 0.56f, 1f);
        public Color ColorDisabled = new Color(0.42f, 0.46f, 0.44f, 0.85f);
        public Color ColorPassive = new Color(0.42f, 0.46f, 0.44f, 0.85f);
        public Color ColorHover = new Color(0.65f, 1.00f, 0.74f, 1f);

        // Typography
        public MfdTextStyleSpec Text = new MfdTextStyleSpec();

        // Optional source prefab reference for exact visual cloning (e.g. TMP_Dropdown)
        public GameObject SourceObject;
    }

    /// <summary>
    /// Style properties for a vanilla MFD panel (displayPanel).
    /// </summary>
    internal sealed class MfdPanelStyleSpec
    {
        public Vector2 SizeDelta = new Vector2(360f, 480f);
        public Sprite BgSprite;
        public Image.Type BgType = Image.Type.Sliced;
        public Color BgColor = new Color(0.07f, 0.09f, 0.09f, 0.90f);
        public Material BgMaterial;
        public Color BorderColor = new Color(0.45f, 0.92f, 0.56f, 1f);
        public MfdTextStyleSpec TitleText = new MfdTextStyleSpec { FontSize = 16f };
        public MfdTextStyleSpec SectionLabelText = new MfdTextStyleSpec { FontSize = 12f };
    }

    /// <summary>
    /// Style properties for a VirtualMFD left/right bezel button that toggles a panel.
    /// </summary>
    internal sealed class MfdBezelButtonStyleSpec
    {
        public Vector2 SizeDelta = new Vector2(52f, 44f);
        public Selectable.Transition Transition = Selectable.Transition.ColorTint;
        public ColorBlock Colors;
        public Sprite BgSprite;
        public Color BgColor = new Color(0.14f, 0.17f, 0.18f, 0.92f);
        public Sprite HighlightSprite;
        public Color HighlightColorOn = new Color(0.45f, 0.92f, 0.56f, 1f);
        public Color HighlightColorOff = new Color(0.45f, 0.92f, 0.56f, 0f);
        public MfdTextStyleSpec Text = new MfdTextStyleSpec();
    }

    /// <summary>
    /// Style properties for a JSON slider control derived from captured native MFD colors.
    /// </summary>
    internal sealed class MfdSliderStyleSpec
    {
        public float Height = 20f;
        public Color TrackColor = new Color(0.28f, 0.32f, 0.30f, 0.70f);
        public Color FillColor = new Color(0.45f, 0.92f, 0.56f, 1f);
        public Color HandleColor = new Color(0.45f, 0.92f, 0.56f, 1f);
        public Vector2 HandleSize = new Vector2(8f, 18f);
        public MfdTextStyleSpec ValueText = new MfdTextStyleSpec();
    }

    /// <summary>
    /// Style properties for a native TMP_Dropdown ("select") captured from InfoPanel_Faction.
    /// </summary>
    internal sealed class MfdSelectStyleSpec
    {
        public Vector2 SizeDelta = new Vector2(180f, 28f);
        public TMP_Dropdown SourceDropdown;
        public Sprite BgSprite;
        public Image.Type BgType = Image.Type.Sliced;
        public Color BgColor = new Color(0.06f, 0.06f, 0.06f, 0.55f);
        public Color BorderColor = new Color(0.45f, 0.92f, 0.56f, 1f);
        public MfdTextStyleSpec CaptionText = new MfdTextStyleSpec();
        public MfdTextStyleSpec ItemText = new MfdTextStyleSpec();
    }

    /// <summary>
    /// Live runtime theme registry populated directly from Nuclear Option's own UI objects:
    ///   - VirtualMFD bezel buttons &amp; MFDScreen panels
    ///   - MapOptions &amp; MapOptions_ToggleButton
    ///   - TargetListSelector (toggleLaser, toggleFollowHUD, toggleFactionItems, resetButton*, clearButton*)
    ///   - HUDOptions &amp; HUDOptions_ToggleButton
    ///   - InfoPanel_Faction (currentDisplayDropdown)
    /// Minimal safe fallbacks exist strictly for before those singletons finish initializing.
    /// </summary>
    internal static class MfdTheme
    {
        // Backward-compatible minimal color accessors (updated automatically when CaptureFromLiveUi runs)
        public static Color PanelBg = new Color(0.06f, 0.08f, 0.08f, 0.88f);
        public static Color PanelOuterBorder = new Color(0.42f, 0.48f, 0.46f, 0.52f);
        public static Color SectionBorder = new Color(0.45f, 0.88f, 0.56f, 0.62f);
        public static Color InputBorder = new Color(0.46f, 0.54f, 0.50f, 0.55f);
        public static Color Ink = new Color(0.45f, 0.92f, 0.56f, 1f);
        public static Color InkBright = new Color(0.65f, 1.00f, 0.74f, 1f);
        public static Color InkDim = new Color(0.44f, 0.48f, 0.46f, 0.80f);
        public static Color BorderActive = new Color(0.46f, 0.90f, 0.58f, 0.90f);
        public static Color BorderDim = new Color(0.44f, 0.48f, 0.46f, 0.60f);
        public static Color DividerLine = new Color(0.45f, 0.88f, 0.56f, 0.42f);
        public static Color ButtonOnBg = new Color(0.05f, 0.06f, 0.06f, 0.58f);
        public static Color ButtonOffBg = new Color(0.05f, 0.06f, 0.06f, 0.58f);

        public static MfdPanelStyleSpec Panel { get; private set; } = new MfdPanelStyleSpec();
        public static MfdBezelButtonStyleSpec BezelButton { get; private set; } = new MfdBezelButtonStyleSpec();
        public static MfdSelectStyleSpec Select { get; private set; } = new MfdSelectStyleSpec();
        public static MfdSliderStyleSpec Slider { get; private set; } = new MfdSliderStyleSpec();

        public static readonly Dictionary<string, MfdControlStyleSpec> Presets =
            new Dictionary<string, MfdControlStyleSpec>(StringComparer.OrdinalIgnoreCase);

        // Cached smooth 9-sliced procedural sprites matching Nuclear Option's native MFD finish
        private static Sprite _panelGradientSprite;
        private static Sprite _buttonFillSprite;
        private static Sprite _buttonFrameSprite;

        public static Sprite PanelGradientSprite => _panelGradientSprite != null ? _panelGradientSprite : (_panelGradientSprite = BuildPanelGradientSprite());
        public static Sprite ButtonFillSprite => _buttonFillSprite != null ? _buttonFillSprite : (_buttonFillSprite = BuildButtonFillSprite());
        public static Sprite ButtonFrameSprite => _buttonFrameSprite != null ? _buttonFrameSprite : (_buttonFrameSprite = BuildButtonFrameSprite());

        /// <summary>
        /// Gently softens raw neon RGB values so borders blend like Nuclear Option's native phosphor UI.
        /// </summary>
        public static Color SoftenBorder(Color c, float alpha = 0.86f)
        {
            // Desaturate extreme pure primary hues slightly toward the soft native MFD look
            float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            float r = Mathf.Lerp(c.r, lum + 0.04f, 0.16f);
            float g = Mathf.Lerp(c.g, lum + 0.04f, 0.16f);
            float b = Mathf.Lerp(c.b, lum + 0.04f, 0.16f);
            return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), alpha);
        }

        /// <summary>
        /// Applies the smooth frosted vertical-gradient backdrop and subtle muted bevel border
        /// matching MAP OPTIONS, TARGET SELECTION, HUD OPTIONS, and MISSION INFO.
        /// </summary>
        public static void ApplySmoothPanelBackdrop(RectTransform dp)
        {
            if (dp == null) return;
            var img = dp.GetComponent<Image>() ?? dp.gameObject.AddComponent<Image>();
            img.enabled = true;
            img.sprite = PanelGradientSprite;
            img.type = Image.Type.Sliced;
            img.material = null;
            img.color = Color.white;
            img.raycastTarget = true;

            // Subtle soft outer frame instead of a harsh bright green wireframe box
            var frameGo = new GameObject("OuterFrame", typeof(RectTransform));
            frameGo.layer = dp.gameObject.layer;
            frameGo.transform.SetParent(dp, false);
            var frt = (RectTransform)frameGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fImg = frameGo.AddComponent<Image>();
            fImg.sprite = ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = PanelOuterBorder;
            fImg.raycastTarget = false;
        }

        private static Sprite BuildPanelGradientSprite()
        {
            const int w = 32;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / (h - 1); // 0 = bottom, 1 = top
                // Subtle frosted cool-slate sheen at top fading into deep translucent dark base
                float sheen = Mathf.Pow(t, 1.35f);
                float r = Mathf.Lerp(0.03f, 0.14f, sheen);
                float g = Mathf.Lerp(0.04f, 0.17f, sheen);
                float b = Mathf.Lerp(0.045f, 0.18f, sheen);
                float a = Mathf.Lerp(0.84f, 0.78f, sheen);
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = new Color(r, g, b, a);
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(4, 16, 4, 16));
        }

        private static Sprite BuildButtonFillSprite()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float t = (float)y / (size - 1);
                float v = Mathf.Lerp(0.035f, 0.095f, t);
                float a = Mathf.Lerp(0.68f, 0.54f, t);
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = new Color(v, v + 0.008f, v + 0.008f, a);
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(4, 4, 4, 4));
        }

        private static Sprite BuildButtonFrameSprite()
        {
            const int size = 32;
            const float radius = 2.6f;
            const float thickness = 1.65f;
            const float aa = 0.85f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            Vector2 half = new Vector2(size * 0.5f, size * 0.5f);
            Vector2 innerHalf = half - new Vector2(radius + 0.5f, radius + 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - half;
                    Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - innerHalf;
                    float dist = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude
                                 + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;

                    // Antialiased hollow ring along dist in [-thickness, 0]
                    float outer = 1f - Mathf.Clamp01((dist + aa * 0.5f) / aa);
                    float inner = Mathf.Clamp01((dist + thickness + aa * 0.5f) / aa);
                    float a = Mathf.Clamp01(outer * inner);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(6, 6, 6, 6));
        }

        public static bool HasCapturedMapOptions { get; private set; }
        public static bool HasCapturedTargetSelector { get; private set; }
        public static bool HasCapturedHudOptions { get; private set; }
        public static bool HasCapturedSelect { get; private set; }
        public static bool HasCapturedBezel { get; private set; }

        public static void ResetCaptureFlags()
        {
            HasCapturedMapOptions = false;
            HasCapturedTargetSelector = false;
            HasCapturedHudOptions = false;
            HasCapturedSelect = false;
            HasCapturedBezel = false;
        }

        public static MfdControlStyleSpec GetControl(string presetKey)
        {
            if (!string.IsNullOrEmpty(presetKey) && Presets.TryGetValue(presetKey, out var found))
                return found;
            if (Presets.TryGetValue("default", out var def))
                return def;
            if (Presets.TryGetValue("map_toggle", out var mt))
                return mt;
            return new MfdControlStyleSpec();
        }

        public static void CaptureFromLiveUi(VirtualMFD mfd = null)
        {
            if (!HasCapturedBezel && mfd != null)
                CaptureBezel(mfd);

            if (!HasCapturedMapOptions)
                CaptureMapOptions();

            if (!HasCapturedTargetSelector)
                CaptureTargetSelector();

            if (!HasCapturedHudOptions)
                CaptureHudOptions();

            if (!HasCapturedSelect)
                CaptureFactionSelect();
        }

        private static void CaptureBezel(VirtualMFD mfd)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var leftBtns = typeof(VirtualMFD).GetField("leftButtons", flags)?.GetValue(mfd) as List<Button>;
            var leftScreens = typeof(VirtualMFD).GetField("leftScreens", flags)?.GetValue(mfd) as List<MFDScreen>;
            Button btn = leftBtns?.FirstOrDefault(b => b != null);
            if (btn == null) return;

            var rt = btn.transform as RectTransform;
            var img = btn.targetGraphic as Image;
            var tmp = btn.GetComponentInChildren<TMP_Text>(true);
            var screen = leftScreens?.FirstOrDefault(s => s != null && s.highlight != null);

            BezelButton = new MfdBezelButtonStyleSpec
            {
                SizeDelta = rt != null ? rt.sizeDelta : BezelButton.SizeDelta,
                Transition = btn.transition,
                Colors = btn.colors,
                BgSprite = img != null ? img.sprite : null,
                BgColor = img != null ? img.color : BezelButton.BgColor,
                HighlightSprite = screen != null && screen.highlight != null ? screen.highlight.sprite : null,
                HighlightColorOn = screen != null && screen.highlight != null ? screen.highlight.color : Ink,
                Text = MfdTextStyleSpec.FromTmp(tmp)
            };
            HasCapturedBezel = true;
        }

        private static void CaptureMapOptions()
        {
            var mapOpts = SceneSingleton<MapOptions>.i;
            if (mapOpts == null || mapOpts.screen == null || mapOpts.screen.displayPanel == null) return;

            Transform panel = mapOpts.screen.displayPanel.transform;
            var sampleBtn = panel.GetComponentInChildren<MapOptions_ToggleButton>(true);
            if (sampleBtn == null) return;

            var spec = ExtractToggleButtonSpec(sampleBtn, "map_toggle");
            Presets["map_toggle"] = spec;
            Presets["default"] = spec;
            Presets["checkbox"] = spec;

            // Update live color accessors from actual vanilla control, keeping panel/divider borders soft & muted
            Ink = spec.ColorEnabled;
            InkBright = spec.ColorHover;
            InkDim = spec.ColorDisabled;
            BorderActive = SoftenBorder(spec.ColorEnabled, 0.88f);
            BorderDim = SoftenBorder(spec.ColorDisabled, 0.58f);
            DividerLine = SoftenBorder(spec.ColorEnabled, 0.40f);
            SectionBorder = SoftenBorder(spec.ColorEnabled, 0.58f);
            PanelOuterBorder = new Color(0.42f, 0.48f, 0.46f, 0.50f);
            InputBorder = new Color(0.46f, 0.54f, 0.50f, 0.55f);
            ButtonOnBg = spec.BgColor;
            ButtonOffBg = spec.BgColor;

            // Capture panel background and title/section label typography
            var panelRt = panel as RectTransform;
            var panelImg = panel.GetComponent<Image>();
            var allTmps = panel.GetComponentsInChildren<TextMeshProUGUI>(true);
            var sectionLbl = allTmps.FirstOrDefault(t => t != null &&
                (string.Equals(t.text?.Trim(), "MARKERS", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(t.text?.Trim(), "TOOLTIP", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(t.text?.Trim(), "ICONS", StringComparison.OrdinalIgnoreCase)));
            var titleLbl = allTmps.FirstOrDefault(t => t != null &&
                t.text != null && t.text.IndexOf("OPTIONS", StringComparison.OrdinalIgnoreCase) >= 0);

            Panel = new MfdPanelStyleSpec
            {
                SizeDelta = panelRt != null ? panelRt.sizeDelta : Panel.SizeDelta,
                BgSprite = panelImg != null ? panelImg.sprite : null,
                BgType = panelImg != null ? panelImg.type : Image.Type.Sliced,
                BgColor = panelImg != null ? panelImg.color : PanelBg,
                BgMaterial = panelImg != null ? panelImg.material : null,
                BorderColor = sectionLbl != null ? sectionLbl.color : spec.ColorEnabled,
                TitleText = titleLbl != null ? MfdTextStyleSpec.FromTmp(titleLbl) : spec.Text.Clone(),
                SectionLabelText = sectionLbl != null ? MfdTextStyleSpec.FromTmp(sectionLbl) : spec.Text.Clone()
            };
            if (panelImg != null) PanelBg = panelImg.color;

            Slider = new MfdSliderStyleSpec
            {
                TrackColor = new Color(spec.ColorDisabled.r, spec.ColorDisabled.g, spec.ColorDisabled.b, 0.55f),
                FillColor = spec.ColorEnabled,
                HandleColor = spec.ColorEnabled,
                ValueText = spec.Text.Clone()
            };

            HasCapturedMapOptions = true;
        }

        private static void CaptureTargetSelector()
        {
            var tls = SceneSingleton<TargetListSelector>.i;
            if (tls == null) return;

            if (tls.toggleLaser != null)
                Presets["laser"] = ExtractToggleButtonSpec(tls.toggleLaser, "laser");

            if (tls.toggleFollowHUD != null)
                Presets["hud_follow"] = ExtractToggleButtonSpec(tls.toggleFollowHUD, "hud_follow");

            if (tls.toggleFactionItems != null)
            {
                if (tls.toggleFactionItems.Count > 0 && tls.toggleFactionItems[0] != null)
                    Presets["friendly"] = ExtractToggleButtonSpec(tls.toggleFactionItems[0], "friendly");
                if (tls.toggleFactionItems.Count > 1 && tls.toggleFactionItems[1] != null)
                    Presets["enemy"] = ExtractToggleButtonSpec(tls.toggleFactionItems[1], "enemy");
            }

            // Capture exact RESET FILTER and CLEAR TARGETS action button properties from TargetListSelector private fields
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type t = typeof(TargetListSelector);

            var resetImg = t.GetField("resetButtonImage", flags)?.GetValue(tls) as Image;
            var resetLbl = t.GetField("resetButtonLabel", flags)?.GetValue(tls) as TextMeshProUGUI;
            var resetColObj = t.GetField("resetColor", flags)?.GetValue(tls);
            if (resetImg != null || resetLbl != null)
                Presets["reset_filter"] = ExtractActionButtonSpec("reset_filter", resetImg, resetLbl, resetColObj is Color rc ? rc : Ink);

            var clearImg = t.GetField("clearButtonImage", flags)?.GetValue(tls) as Image;
            var clearLbl = t.GetField("clearButtonLabel", flags)?.GetValue(tls) as TextMeshProUGUI;
            var clearColObj = t.GetField("clearColor", flags)?.GetValue(tls);
            if (clearImg != null || clearLbl != null)
                Presets["clear_targets"] = ExtractActionButtonSpec("clear_targets", clearImg, clearLbl, clearColObj is Color cc ? cc : Ink);

            HasCapturedTargetSelector = true;
        }

        private static void CaptureHudOptions()
        {
            var hudOpts = SceneSingleton<HUDOptions>.i;
            if (hudOpts == null || hudOpts.screen == null || hudOpts.screen.displayPanel == null) return;

            var sampleBtn = hudOpts.screen.displayPanel.GetComponentInChildren<HUDOptions_ToggleButton>(true);
            if (sampleBtn == null) return;

            Presets["hud_toggle"] = ExtractToggleButtonSpec(sampleBtn, "hud_toggle");
            HasCapturedHudOptions = true;
        }

        private static void CaptureFactionSelect()
        {
            var factionPanels = UnityEngine.Object.FindObjectsByType<InfoPanel_Faction>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (factionPanels == null || factionPanels.Length == 0) return;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var ddField = typeof(InfoPanel_Faction).GetField("currentDisplayDropdown", flags);

            foreach (var fp in factionPanels)
            {
                if (fp == null) continue;
                var dd = ddField?.GetValue(fp) as TMP_Dropdown;
                if (dd == null) continue;

                var rt = dd.transform as RectTransform;
                var bgImg = dd.targetGraphic as Image ?? dd.GetComponent<Image>();
                Select = new MfdSelectStyleSpec
                {
                    SourceDropdown = dd,
                    SizeDelta = rt != null ? rt.sizeDelta : Select.SizeDelta,
                    BgSprite = bgImg != null ? bgImg.sprite : null,
                    BgType = bgImg != null ? bgImg.type : Image.Type.Sliced,
                    BgColor = bgImg != null ? bgImg.color : ButtonOffBg,
                    BorderColor = dd.captionText != null ? dd.captionText.color : Ink,
                    CaptionText = MfdTextStyleSpec.FromTmp(dd.captionText),
                    ItemText = MfdTextStyleSpec.FromTmp(dd.itemText)
                };
                HasCapturedSelect = true;
                break;
            }
        }

        private static MfdControlStyleSpec ExtractToggleButtonSpec(Component toggleComp, string presetKey)
        {
            var spec = new MfdControlStyleSpec
            {
                PresetKey = presetKey,
                SourceObject = toggleComp != null ? toggleComp.gameObject : null
            };
            if (toggleComp == null) return spec;

            var rt = toggleComp.transform as RectTransform;
            if (rt != null) spec.SizeDelta = rt.sizeDelta;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = toggleComp.GetType();

            var frameImg = t.GetField("image", flags)?.GetValue(toggleComp) as Image;
            var labelTmp = t.GetField("label", flags)?.GetValue(toggleComp) as TextMeshProUGUI;
            var onObj = t.GetField("colorIsOn", flags)?.GetValue(toggleComp);
            var offObj = t.GetField("colorIsOff", flags)?.GetValue(toggleComp);

            if (onObj is Color cOn) spec.ColorEnabled = cOn;
            if (offObj is Color cOff)
            {
                spec.ColorDisabled = cOff;
                spec.ColorPassive = cOff;
            }
            spec.ColorHover = spec.ColorEnabled;

            if (frameImg != null)
            {
                spec.FrameSprite = frameImg.sprite;
                spec.FrameType = frameImg.type;
                spec.FrameMaterial = frameImg.material;
            }

            // Root background image (distinct from frame if button uses a child border)
            var rootImg = toggleComp.GetComponent<Image>();
            if (rootImg != null && rootImg != frameImg)
            {
                spec.BgSprite = rootImg.sprite;
                spec.BgType = rootImg.type;
                spec.BgColor = rootImg.color;
                spec.BgMaterial = rootImg.material;
            }
            else
            {
                spec.BgColor = ButtonOffBg;
            }

            if (labelTmp != null)
                spec.Text = MfdTextStyleSpec.FromTmp(labelTmp);

            return spec;
        }

        private static MfdControlStyleSpec ExtractActionButtonSpec(string presetKey, Image frameOrBgImg, TextMeshProUGUI labelTmp, Color primaryColor)
        {
            var spec = new MfdControlStyleSpec
            {
                PresetKey = presetKey,
                ColorEnabled = primaryColor,
                ColorDisabled = InkDim,
                ColorPassive = primaryColor,
                ColorHover = primaryColor,
                SourceObject = frameOrBgImg != null ? frameOrBgImg.gameObject : null
            };

            if (frameOrBgImg != null)
            {
                var rt = frameOrBgImg.transform as RectTransform;
                if (rt != null) spec.SizeDelta = rt.sizeDelta;
                spec.FrameSprite = frameOrBgImg.sprite;
                spec.FrameType = frameOrBgImg.type;
                spec.FrameMaterial = frameOrBgImg.material;
            }

            var rootImg = frameOrBgImg != null ? frameOrBgImg.transform.parent?.GetComponent<Image>() : null;
            if (rootImg != null && rootImg != frameOrBgImg)
            {
                spec.BgSprite = rootImg.sprite;
                spec.BgType = rootImg.type;
                spec.BgColor = rootImg.color;
                spec.BgMaterial = rootImg.material;
            }
            else
            {
                spec.BgColor = ButtonOffBg;
            }

            if (labelTmp != null)
            {
                spec.Text = MfdTextStyleSpec.FromTmp(labelTmp);
                spec.Text.Color = primaryColor;
            }

            return spec;
        }
    }
}
