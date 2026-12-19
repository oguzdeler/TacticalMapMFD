using HarmonyLib;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Overrides WeaponManager.NextWeaponStation / PreviousWeaponStation cycling order
    /// when the player has reordered stations in the WPN panel.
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
}
