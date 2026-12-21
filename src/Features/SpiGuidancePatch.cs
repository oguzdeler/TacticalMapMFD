using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Guides laser- and optical-seeking munitions fired by the player aircraft toward the
    /// active TGP/GPS designated SPI coordinate when no game Unit is locked (or while the
    /// TGP laser designator is armed for laser-guided munitions).
    /// </summary>
    internal static class SpiGuidancePatch
    {
        private static readonly FieldInfo MissileField = AccessTools.Field(typeof(MissileSeeker), "missile");
        private static readonly FieldInfo TargetUnitField = AccessTools.Field(typeof(MissileSeeker), "targetUnit");
        private static readonly FieldInfo LaserKnownPosField = AccessTools.Field(typeof(LaserSeeker), "knownPos");
        private static readonly FieldInfo OpticalKnownPosField = AccessTools.Field(typeof(OpticalSeeker), "knownPos");

        public static void ApplySpiGuidance(MissileSeeker seeker, bool isLaser)
        {
            if (seeker == null || !TgpPanel.HasDesignatedSpi) return;
            if (!GameManager.GetLocalAircraft(out Aircraft localAc) || localAc == null) return;

            var missile = MissileField?.GetValue(seeker) as Missile;
            if (missile == null || missile.owner != localAc) return;

            var targetUnit = TargetUnitField?.GetValue(seeker) as Unit;
            bool shouldGuide = isLaser
                ? (TgpPanel.IsLaserActive || targetUnit == null || targetUnit.disabled)
                : (targetUnit == null || targetUnit.disabled);

            if (!shouldGuide) return;

            GlobalPosition spi = TgpPanel.DesignatedSpi;
            if (isLaser && LaserKnownPosField != null)
                LaserKnownPosField.SetValue(seeker, spi);
            else if (!isLaser && OpticalKnownPosField != null && seeker is OpticalSeeker)
                OpticalKnownPosField.SetValue(seeker, spi);

            missile.SetAimpoint(spi, Vector3.zero);
        }
    }

    [HarmonyPatch(typeof(LaserSeeker), nameof(LaserSeeker.Seek))]
    internal static class PatchLaserSeekerSpi
    {
        private static void Postfix(LaserSeeker __instance)
            => SpiGuidancePatch.ApplySpiGuidance(__instance, isLaser: true);
    }

    [HarmonyPatch(typeof(OpticalSeeker), nameof(OpticalSeeker.Seek))]
    internal static class PatchOpticalSeekerSpi
    {
        private static void Postfix(OpticalSeeker __instance)
            => SpiGuidancePatch.ApplySpiGuidance(__instance, isLaser: false);
    }
}
