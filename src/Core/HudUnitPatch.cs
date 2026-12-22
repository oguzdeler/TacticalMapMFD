using HarmonyLib;
using UnityEngine;

namespace TacticalMapMFD.Core
{
    public enum HudAltitudeUnit
    {
        Meters,
        Feet
    }

    public enum HudDistanceUnit
    {
        Kilometers,
        NauticalMiles,
        Miles
    }

    public enum HudSpeedUnit
    {
        Kph,
        Knots,
        Mph,
        MetersPerSecond
    }

    /// <summary>
    /// Overrides Nuclear Option's UnitConverter formatting independently for altitude,
    /// distance, and speed so pilots can mix units (e.g. ft / nm / kt, m / km / m/s, ft / mi / mph)
    /// directly from the HUD OPTIONS panel.
    /// </summary>
    internal static class HudUnitPatch
    {
        public static HudAltitudeUnit AltitudeUnit = HudAltitudeUnit.Meters;
        public static HudDistanceUnit DistanceUnit = HudDistanceUnit.Kilometers;
        public static HudSpeedUnit SpeedUnit = HudSpeedUnit.Kph;

        public static void SyncFromSettings(Settings cfg)
        {
            if (cfg == null) return;
            AltitudeUnit = cfg.AltitudeUnit.Value;
            DistanceUnit = cfg.DistanceUnit.Value;
            SpeedUnit = cfg.SpeedUnit.Value;
        }
    }

    [HarmonyPatch(typeof(UnitConverter), nameof(UnitConverter.AltitudeReading))]
    internal static class PatchUnitAltitude
    {
        private static bool Prefix(float altitude, ref string __result)
        {
            switch (HudUnitPatch.AltitudeUnit)
            {
                case HudAltitudeUnit.Feet:
                    __result = $"{altitude * 3.28084f:F0}ft";
                    return false;
                default:
                    __result = Mathf.Abs(altitude) < 10f ? $"{altitude:F1}m" : $"{altitude:F0}m";
                    return false;
            }
        }
    }

    [HarmonyPatch(typeof(UnitConverter), nameof(UnitConverter.DistanceReading))]
    internal static class PatchUnitDistance
    {
        private static bool Prefix(float distance, ref string __result)
        {
            switch (HudUnitPatch.DistanceUnit)
            {
                case HudDistanceUnit.NauticalMiles:
                {
                    float yd = distance * 1.09361f;
                    __result = yd < 1000f ? $"{yd:F0}yd" : $"{distance * 0.000539957f:F1}nm";
                    return false;
                }
                case HudDistanceUnit.Miles:
                {
                    float ft = distance * 3.28084f;
                    __result = ft < 1000f ? $"{ft:F0}ft" : $"{distance * 0.000621371f:F1}mi";
                    return false;
                }
                default:
                    if (distance > 10000f) __result = $"{distance * 0.001f:F0}km";
                    else if (distance > 1000f) __result = $"{distance * 0.001f:F1}km";
                    else __result = $"{distance:F0}m";
                    return false;
            }
        }
    }

    [HarmonyPatch(typeof(UnitConverter), nameof(UnitConverter.SpeedReading))]
    internal static class PatchUnitSpeed
    {
        private static bool Prefix(float speed, ref string __result)
        {
            __result = FormatSpeed(speed);
            return false;
        }

        internal static string FormatSpeed(float speed)
        {
            switch (HudUnitPatch.SpeedUnit)
            {
                case HudSpeedUnit.Knots:
                    return $"{speed * 1.94384f:F0}kt";
                case HudSpeedUnit.Mph:
                    return $"{speed * 2.23694f:F0}mph";
                case HudSpeedUnit.MetersPerSecond:
                    return $"{speed:F0}m/s";
                default:
                    return $"{speed * 3.6f:F0}km/h";
            }
        }
    }

    [HarmonyPatch(typeof(UnitConverter), nameof(UnitConverter.SpeedReadingGround))]
    internal static class PatchUnitSpeedGround
    {
        private static bool Prefix(float speed, ref string __result)
        {
            __result = PatchUnitSpeed.FormatSpeed(speed);
            return false;
        }
    }
}
