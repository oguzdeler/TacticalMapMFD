using BepInEx.Configuration;
using TacticalMapMFD.Core;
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

        // 6. Map Keyboard & HOTAS Navigation
        public readonly ConfigEntry<bool> EnableMapKeyboardHotasNav;
        public readonly ConfigEntry<KeyCode> NavUpKey;
        public readonly ConfigEntry<KeyCode> NavDownKey;
        public readonly ConfigEntry<KeyCode> NavLeftKey;
        public readonly ConfigEntry<KeyCode> NavRightKey;
        public readonly ConfigEntry<KeyCode> NavSelectKey;
        public readonly ConfigEntry<string> HotasNavHorizontalAxis;
        public readonly ConfigEntry<string> HotasNavVerticalAxis;
        public readonly ConfigEntry<float> HotasNavDeadzone;
        public readonly ConfigEntry<float> HotasNavRepeatDelay;
        public readonly ConfigEntry<KeyCode> HotasAreaSelectKey;
        public readonly ConfigEntry<string> HotasAreaSelectButton;

        // 7. TGP & GPS
        public readonly ConfigEntry<float> TgpSlewSpeedMouse;
        public readonly ConfigEntry<float> TgpSlewSpeedHotas;
        public readonly ConfigEntry<string> TgpHotasHorizontalAxis;
        public readonly ConfigEntry<string> TgpHotasVerticalAxis;
        public readonly ConfigEntry<KeyCode> TgpLockKey;
        public readonly ConfigEntry<string> TgpLockButton;

        // 8. NAV Landing Overlay
        public readonly ConfigEntry<bool> EnableNavOverlay;
        public readonly ConfigEntry<float> NavGlideSlopeDegrees;
        public readonly ConfigEntry<float> NavShortFieldLengthMeters;

        // 9. HUD Units
        public readonly ConfigEntry<HudAltitudeUnit> AltitudeUnit;
        public readonly ConfigEntry<HudDistanceUnit> DistanceUnit;
        public readonly ConfigEntry<HudSpeedUnit> SpeedUnit;

        // 10. MFD Panel Order
        public readonly ConfigEntry<string> PanelOrder;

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

            const string mapNav = "6. Map Keyboard & HOTAS";
            EnableMapKeyboardHotasNav = cfg.Bind(mapNav, "Enable Keyboard/HOTAS Map Nav", true,
                "Allow arrow keys and configured HOTAS axes to step focus between visible map icons in any direction (including diagonals).");
            NavUpKey = cfg.Bind(mapNav, "Nav Up Key", KeyCode.UpArrow,
                "Keyboard key to move map focus up (or expand HOTAS box select up).");
            NavDownKey = cfg.Bind(mapNav, "Nav Down Key", KeyCode.DownArrow,
                "Keyboard key to move map focus down (or expand HOTAS box select down).");
            NavLeftKey = cfg.Bind(mapNav, "Nav Left Key", KeyCode.LeftArrow,
                "Keyboard key to move map focus left (or expand HOTAS box select left).");
            NavRightKey = cfg.Bind(mapNav, "Nav Right Key", KeyCode.RightArrow,
                "Keyboard key to move map focus right (or expand HOTAS box select right).");
            NavSelectKey = cfg.Bind(mapNav, "Nav Select Key", KeyCode.Return,
                "Keyboard key to select/target the currently focused map icon.");
            HotasNavHorizontalAxis = cfg.Bind(mapNav, "HOTAS Nav Horizontal Axis", "",
                "Optional Rewired action name or Unity Input axis name for horizontal map navigation/box-select (supports analog/hat angles).");
            HotasNavVerticalAxis = cfg.Bind(mapNav, "HOTAS Nav Vertical Axis", "",
                "Optional Rewired action name or Unity Input axis name for vertical map navigation/box-select (supports analog/hat angles).");
            HotasNavDeadzone = cfg.Bind(mapNav, "HOTAS Nav Deadzone", 0.35f,
                new ConfigDescription("Minimum magnitude for HOTAS axis/hat input to step focus.",
                    new AcceptableValueRange<float>(0.1f, 0.9f)));
            HotasNavRepeatDelay = cfg.Bind(mapNav, "HOTAS Nav Repeat Delay", 0.22f,
                new ConfigDescription("Seconds between repeated focus steps when holding a direction.",
                    new AcceptableValueRange<float>(0.08f, 0.8f)));
            HotasAreaSelectKey = cfg.Bind(mapNav, "HOTAS Area Select Key", KeyCode.None,
                "Hold this key (or joystick button KeyCode) and move with nav keys/HOTAS axes to drag and commit a map area selection box.");
            HotasAreaSelectButton = cfg.Bind(mapNav, "HOTAS Area Select Rewired Button", "",
                "Optional Rewired button name held to perform map area selection via keyboard/HOTAS.");

            const string tgp = "7. TGP & GPS";
            TgpSlewSpeedMouse = cfg.Bind(tgp, "TGP Mouse Slew Speed", 0.14f,
                new ConfigDescription("Mouse right-drag slew sensitivity scaled by current TGP FOV.",
                    new AcceptableValueRange<float>(0.02f, 0.6f)));
            TgpSlewSpeedHotas = cfg.Bind(tgp, "TGP HOTAS Slew Speed", 1.1f,
                new ConfigDescription("Arrow-key / HOTAS axis slew speed scaled by current TGP FOV.",
                    new AcceptableValueRange<float>(0.1f, 4.0f)));
            TgpHotasHorizontalAxis = cfg.Bind(tgp, "TGP HOTAS Horizontal Axis", "",
                "Optional Rewired or Unity axis name for TGP horizontal slew (falls back to Map Nav Horizontal Axis when empty).");
            TgpHotasVerticalAxis = cfg.Bind(tgp, "TGP HOTAS Vertical Axis", "",
                "Optional Rewired or Unity axis name for TGP vertical slew (falls back to Map Nav Vertical Axis when empty).");
            TgpLockKey = cfg.Bind(tgp, "TGP Lock Key", KeyCode.Space,
                "Short press toggles POINT <-> AREA (POINT auto-enables Designation & Laser; AREA stops both). Hold to Boresight.");
            TgpLockButton = cfg.Bind(tgp, "TGP Lock Rewired Button", "",
                "Optional Rewired button name: short press toggles POINT <-> AREA (POINT auto-enables Designation & Laser; AREA stops both), hold to Boresight.");

            const string navOvr = "8. NAV Landing Overlay";
            EnableNavOverlay = cfg.Bind(navOvr, "Enable NAV HUD Overlay", true,
                "Display enhanced NAV landing guidance overlay (compass line-up bug, localizer/glideslope scales with diamonds, weight-adjusted TGT speed, TGT sink rate, and airfield callouts).");
            NavGlideSlopeDegrees = cfg.Bind(navOvr, "Glide Slope Angle (deg)", 3.0f,
                new ConfigDescription("Target glide slope angle in degrees for fixed-wing runway approaches.",
                    new AcceptableValueRange<float>(2.0f, 6.0f)));
            NavShortFieldLengthMeters = cfg.Bind(navOvr, "Short Field Threshold (m)", 900f,
                new ConfigDescription("Runway length threshold below which the SHORT FIELD callout is shown.",
                    new AcceptableValueRange<float>(300f, 2000f)));

            const string units = "9. HUD Units";
            AltitudeUnit = cfg.Bind(units, "Altitude Unit", HudAltitudeUnit.Meters,
                "Unit used for altitude readouts (Meters or Feet).");
            DistanceUnit = cfg.Bind(units, "Distance Unit", HudDistanceUnit.Kilometers,
                "Unit used for distance/range readouts (Kilometers, NauticalMiles, or Miles).");
            SpeedUnit = cfg.Bind(units, "Speed Unit", HudSpeedUnit.Kph,
                "Unit used for speed readouts (Kph, Knots, Mph, or MetersPerSecond).");

            const string layout = "10. MFD Panel Order";
            PanelOrder = cfg.Bind(layout, "Core Panel Order", "WPN,TGP,GPS,NAV",
                "Comma-separated order for Tactical Map MFD's own panels (WPN, TGP, GPS, NAV). Panels fill alternating Left -> Right -> Left -> Right after vanilla buttons. Compatibility/API panels always load last.");

            HudUnitPatch.SyncFromSettings(this);

            // Live updates for Configuration Manager (F1)
            TerrainMode.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            TerrainBrightness.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            TerrainContrast.SettingChanged += (_, __) => TerrainPalette.ForceReapply();
            ShowAllFactionBases.SettingChanged += (_, __) =>
            {
                MapAirbasesFeature.ApplyToLiveMap();
                MfdMapShell.RequestImmediateRefresh();
            };
            AltitudeUnit.SettingChanged += (_, __) => { HudUnitPatch.AltitudeUnit = AltitudeUnit.Value; MfdMapShell.RequestImmediateRefresh(); };
            DistanceUnit.SettingChanged += (_, __) => { HudUnitPatch.DistanceUnit = DistanceUnit.Value; MfdMapShell.RequestImmediateRefresh(); };
            SpeedUnit.SettingChanged += (_, __) => { HudUnitPatch.SpeedUnit = SpeedUnit.Value; MfdMapShell.RequestImmediateRefresh(); };
            PanelOrder.SettingChanged += (_, __) => MfdMapShell.RequestPanelReinstall();
        }
    }
}
