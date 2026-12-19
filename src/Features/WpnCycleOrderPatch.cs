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
    /// Universal reload/resupply compatibility for jettisoned weapons and pods/tubes.
    /// Works with vanilla Rearm, Ace Combat Style Reloads, Airborne Resupply, and any mod
    /// that reloads stations through WeaponStation.Rearm or WeaponStation.SetAmmoLevel:
    ///   - Prefix restores hidden pod capsules (mass/drag/RCS/active state) and weapon.enabled.
    ///   - Postfix syncs weaponIndex to the first loaded mount so reloaded stores are always fireable.
    /// </summary>
    [HarmonyPatch(typeof(WeaponStation))]
    internal static class WpnRearmPodPatch
    {
        [HarmonyPatch("Rearm", typeof(int))]
        [HarmonyPrefix]
        private static void RearmPrefix(WeaponStation __instance)
        {
            WpnPanel.RestoreJettisonedPodsForStation(__instance);
        }

        [HarmonyPatch("Rearm", typeof(int))]
        [HarmonyPostfix]
        private static void RearmPostfix(WeaponStation __instance)
        {
            WpnPanel.SyncWeaponIndex(__instance);
        }

        [HarmonyPatch("SetAmmoLevel", typeof(float))]
        [HarmonyPrefix]
        private static void SetAmmoLevelPrefix(WeaponStation __instance)
        {
            WpnPanel.RestoreJettisonedPodsForStation(__instance);
        }

        [HarmonyPatch("SetAmmoLevel", typeof(float))]
        [HarmonyPostfix]
        private static void SetAmmoLevelPostfix(WeaponStation __instance)
        {
            WpnPanel.SyncWeaponIndex(__instance);
        }
    }
}
