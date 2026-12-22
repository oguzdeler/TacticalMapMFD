using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TacticalMapMFD.Core;
using UnityEngine;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Guides Air-to-Ground laser- and optical-seeking munitions fired by the player aircraft
    /// toward the active TGP/GPS designated SPI coordinate:
    ///   - A2A munitions are strictly excluded.
    ///   - Multiplayer fairness rules disable lasing in MP and disable client SPI guidance.
    ///   - Laser seekers follow the live SPI ONLY while the TGP laser designator is armed &amp; in range.
    ///   - Optical seekers snapshot the SPI once at launch (fire-and-forget) so changing the
    ///     designated target later never redirects already-fired optical munitions.
    /// </summary>
    internal static class SpiGuidancePatch
    {
        private static readonly FieldInfo MissileField = AccessTools.Field(typeof(MissileSeeker), "missile");
        private static readonly FieldInfo TargetUnitField = AccessTools.Field(typeof(MissileSeeker), "targetUnit");
        private static readonly FieldInfo LaserKnownPosField = AccessTools.Field(typeof(LaserSeeker), "knownPos");
        private static readonly FieldInfo OpticalKnownPosField = AccessTools.Field(typeof(OpticalSeeker), "knownPos");

        private static readonly Dictionary<int, GlobalPosition> _opticalSnapshots = new Dictionary<int, GlobalPosition>(32);
        private static readonly HashSet<int> _opticalSeenNoSpi = new HashSet<int>();
        private static float _nextPruneTime;

        public static void ApplySpiGuidance(MissileSeeker seeker, bool isLaser)
        {
            if (seeker == null) return;
            if (!MultiplayerGuard.CanUseTgpDesignation) return;
            if (!GameManager.GetLocalAircraft(out Aircraft localAc) || localAc == null) return;

            var missile = MissileField?.GetValue(seeker) as Missile;
            if (missile == null || missile.owner != localAc) return;

            // Air-to-Ground munitions ONLY (block A2A weapons)
            if (!MultiplayerGuard.IsAirToGroundWeapon(missile.GetWeaponInfo()))
                return;

            if (Time.unscaledTime >= _nextPruneTime)
            {
                _nextPruneTime = Time.unscaledTime + 15f;
                if (_opticalSnapshots.Count > 64) _opticalSnapshots.Clear();
                if (_opticalSeenNoSpi.Count > 128) _opticalSeenNoSpi.Clear();
            }

            if (isLaser)
            {
                // Selected targets always have priority (buddy-lasing workflow):
                // If this missile already has a targetUnit assigned that is NOT the active TGP marker,
                // never hijack it onto the TGP laser.
                var laserTargetUnit = TargetUnitField?.GetValue(seeker) as Unit;
                if (laserTargetUnit != null && !laserTargetUnit.disabled && laserTargetUnit != SpiMarkerUnit.ActiveTgpUnit)
                    return;

                // Disable lasing in multiplayer; only guide when laser is actively ON and in aircraft pod range.
                if (!MultiplayerGuard.CanUseLaser || !TgpPanel.IsLaserActive || !TgpPanel.IsLaserInRange || !TgpPanel.HasDesignatedSpi)
                    return;

                GlobalPosition spi = TgpPanel.DesignatedSpi;
                if (LaserKnownPosField != null)
                    LaserKnownPosField.SetValue(seeker, spi);
                missile.SetAimpoint(spi, Vector3.zero);
                return;
            }

            // Optical munitions: snapshot once at launch (fire-and-forget), never redirect mid-flight.
            var targetUnit = TargetUnitField?.GetValue(seeker) as Unit;
            if (targetUnit != null && !targetUnit.disabled)
                return;

            int id = missile.GetInstanceID();
            if (!_opticalSnapshots.TryGetValue(id, out GlobalPosition lockedPos))
            {
                if (_opticalSeenNoSpi.Contains(id))
                    return;

                if (!TgpPanel.HasDesignatedSpi)
                {
                    _opticalSeenNoSpi.Add(id);
                    return;
                }

                lockedPos = TgpPanel.DesignatedSpi;
                _opticalSnapshots[id] = lockedPos;
            }

            if (OpticalKnownPosField != null && seeker is OpticalSeeker)
                OpticalKnownPosField.SetValue(seeker, lockedPos);
            missile.SetAimpoint(lockedPos, Vector3.zero);
        }

        public static void ClearCache()
        {
            _opticalSnapshots.Clear();
            _opticalSeenNoSpi.Clear();
        }
    }

    [HarmonyPatch(typeof(LaserSeeker), nameof(LaserSeeker.Seek))]
    internal static class PatchLaserSeekerSpi
    {
        private static void Postfix(LaserSeeker __instance)
        {
            SpiGuidancePatch.ApplySpiGuidance(__instance, isLaser: true);
        }
    }

    [HarmonyPatch(typeof(OpticalSeeker), nameof(OpticalSeeker.Seek))]
    internal static class PatchOpticalSeekerSpi
    {
        private static void Postfix(OpticalSeeker __instance)
        {
            SpiGuidancePatch.ApplySpiGuidance(__instance, isLaser: false);
        }
    }
}
