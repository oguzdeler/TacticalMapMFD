using HarmonyLib;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Overrides WeaponManager.NextWeaponStation / PreviousWeaponStation cycling order
    /// when the player has reordered or skipped stations in the WPN panel.
    /// Does NOT alter physical hardpoints, aircraft.weaponStations, or station.Number.
    /// </summary>
    [HarmonyPatch(typeof(WeaponManager))]
    internal static class WpnCycleOrderPatch
    {
        [HarmonyPatch("NextWeaponStation")]
        [HarmonyPrefix]
        private static bool NextWeaponStationPrefix(WeaponManager __instance)
        {
            return !WpnPanel.TryCycleCustomOrder(__instance, +1);
        }

        [HarmonyPatch("PreviousWeaponStation")]
        [HarmonyPrefix]
        private static bool PreviousWeaponStationPrefix(WeaponManager __instance)
        {
            return !WpnPanel.TryCycleCustomOrder(__instance, -1);
        }
    }

    /// <summary>
    /// Restores any jettisoned pod/tube capsules when a station is rearmed so resupply
    /// stays fully functional for AGR-18, AGR-24, jammer pods, and modded tubed weapons.
    /// </summary>
    [HarmonyPatch(typeof(WeaponStation), "Rearm")]
    internal static class WpnRearmPodPatch
    {
        private static void Prefix(WeaponStation __instance)
        {
            WpnPanel.RestoreJettisonedPodsForStation(__instance);
        }
    }
}
