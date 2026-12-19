using BepInEx.Configuration;
using TacticalMapMFD.Features;
using TacticalMapMFD.UI;
using UnityEngine;

namespace TacticalMapMFD
{
    public enum TerrainPreset
    {
        Vanilla,
        TacticalCartographic,
        NightMfd,
        HighContrast
    }

    /// <summary>
    /// BepInEx Configuration Manager settings for Tactical Map MFD.
    /// Every setting here is actively read and/or live-applied on change.
    /// </summary>
    internal sealed class Settings
    {
        // 1. Terrain Visualization
        public readonly ConfigEntry<TerrainPreset> TerrainMode;
        public readonly ConfigEntry<float> TerrainBrightness;
        public readonly ConfigEntry<float> TerrainContrast;

        // 2. Selection & Input Routing
        public readonly ConfigEntry<bool> FixBaseSelectionConflict;
        public readonly ConfigEntry<float> AirbasePriorityRadius;
        public readonly ConfigEntry<bool> EnableRegionSelect;
        public readonly ConfigEntry<KeyCode> RegionSelectModifier;

        // 3. Navigation & Landing Guidance
        public readonly ConfigEntry<bool> AlwaysShowLandingGuidance;

        // 4. Base Visibility
        public readonly ConfigEntry<bool> ShowAllFactionBases;

        // 5. Controls & Compatibility
        public readonly ConfigEntry<bool> EnableMouseWheelZoomFallback;
        public readonly ConfigEntry<float> MouseDragPanSpeed;

        public Settings(ConfigFile cfg)
        {
            const string terrain = "1. Terrain Visualization";
            TerrainMode = cfg.Bind(terrain, "Terrain Preset", TerrainPreset.TacticalCartographic,
                "Cartographic color grading preset applied non-destructively to the tactical map texture.");
            TerrainBrightness = cfg.Bind(terrain, "Terrain Brightness", 0.95f,
                new ConfigDescription("Brightness multiplier for processed terrain textures.",
                    new AcceptableValueRange<float>(0.4f, 1.5f)));
            TerrainContrast = cfg.Bind(terrain, "Terrain Contrast", 1.12f,
                new ConfigDescription("Contrast multiplier separating water, lowlands, hills, and highlands.",
                    new AcceptableValueRange<float>(0.6f, 1.8f)));

            const string sel = "2. Selection & Input";
            FixBaseSelectionConflict = cfg.Bind(sel, "Fix Base Selection Conflict", true,
                "Prevent clicking an airbase from targeting a unit inside it, and keep airbase icons clickable after selection.");
            AirbasePriorityRadius = cfg.Bind(sel, "Airbase Priority Radius", 34f,
                new ConfigDescription("Screen-pixel radius around an airbase icon where base selection takes priority over unit targeting.",
                    new AcceptableValueRange<float>(16f, 80f)));
            EnableRegionSelect = cfg.Bind(sel, "Enable ALT+Drag Region Select", true,
                "Hold the modifier key and drag with the left mouse button to select multiple units in a rectangle.");
            RegionSelectModifier = cfg.Bind(sel, "Region Select Modifier Key", KeyCode.LeftAlt,
                "Modifier key held while dragging to draw a region selection box (RightAlt is also accepted when LeftAlt is set).");

            const string nav = "3. Navigation & Landing";
            AlwaysShowLandingGuidance = cfg.Bind(nav, "Independent Landing Guidance", false,
                "Display runway borders, glideslope, and approach guidance regardless of landing gear state. Automatically resets to AUTO when landing gear is toggled.");

            const string bases = "4. Bases";
            ShowAllFactionBases = cfg.Bind(bases, "Show All Bases", false,
                "Include non-friendly bases where applicable for situational awareness.");

            const string compat = "5. Controls & Compatibility";
            EnableMouseWheelZoomFallback = cfg.Bind(compat, "Mouse Wheel Zoom Fallback", false,
                "Enable direct mouse-wheel zoom on the maximized map when Rewired binds do not zoom. Leave false if using BigMapZoomStandalone.");
            MouseDragPanSpeed = cfg.Bind(compat, "Mouse Drag Pan Speed", 10f,
                new ConfigDescription("Sensitivity for direct left-drag panning fallback when enabled.",
                    new AcceptableValueRange<float>(1f, 40f)));

            // Live updates for Configuration Manager (F1)
            TerrainMode.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            TerrainBrightness.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            TerrainContrast.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            ShowAllFactionBases.SettingChanged += (_, __) =>
            {
                Features.MapAirbasesFeature.ApplyToLiveMap();
                MfdMapShell.RequestImmediateRefresh();
            };
        }
    }
}
