using HarmonyLib;
using TacticalMapMFD.Features;
using UnityEngine;

namespace TacticalMapMFD.Core
{
    /// <summary>
    /// Isolated workarounds for confirmed bugs in the vanilla Nuclear Option client.
    /// Each block is tagged with the date it was added, what it fixes, potential side
    /// effects after a game update, and when it can be safely deleted.
    /// </summary>
    internal static class VanillaWorkarounds
    {
        // =====================================================================
        // WORKAROUND: TargetListSelector.DeselectAll() leaves stale rows / icons
        // Added: 2026-12-19
        //
        // Cause in vanilla Assembly-CSharp.dll:
        //   1. When CombatHUD.aircraft != null, TargetListSelector.DeselectAll()
        //      calls CombatHUD.DeselectAll(), which returns early without clearing
        //      DynamicMap.selectedIcons if CombatHUD.targetList.Count == 0.
        //   2. Even when targetList.Count > 0, CombatHUD.DeselectAll() calls
        //      DynamicMap.DeselectAllIcons() rather than DynamicMap.UnselectAll(),
        //      so DynamicMap.onAllDeselected never fires and TargetListSelector.RemoveAll()
        //      never clears the UI rows in listItems.
        //
        // What this patch does:
        //   After TargetListSelector.DeselectAll() runs, if DynamicMap still has
        //   selected icons or TargetListSelector still has leftover UI rows, it
        //   calls DynamicMap.UnselectAll() and TargetListSelector.RemoveAll() so
        //   CLEAR TARGETS reliably empties both the map selection and the TGT list.
        //
        // Risk on future game updates:
        //   Low; if the game later triggers custom logic inside DeselectAll(),
        //   calling UnselectAll() also clears waypoints on the map (matching the
        //   vanilla non-aircraft DeselectAll() path).
        //
        // DELETE WHEN GAME UPDATE FIXES THIS ISSUE:
        //   Remove this patch once CombatHUD.DeselectAll() clears DynamicMap
        //   selections regardless of targetList.Count and invokes onAllDeselected.
        // =====================================================================
        [HarmonyPatch(typeof(TargetListSelector), nameof(TargetListSelector.DeselectAll))]
        internal static class PatchTargetListDeselectAll
        {
            private static void Postfix(TargetListSelector __instance)
            {
                if (__instance == null) return;

                var map = SceneSingleton<DynamicMap>.i;
                if (map != null && map.selectedIcons != null && map.selectedIcons.Count > 0)
                {
                    map.UnselectAll();
                }

                __instance.RemoveAll();
            }
        }

        // Clear TGP/GPS designated SPI when the player cancels all targets (e.g. hold Mouse 5).
        [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.DeselectAll))]
        internal static class PatchCombatHudDeselectAllSpi
        {
            private static void Postfix()
            {
                if (TgpPanel.HasDesignatedSpi)
                    TgpPanel.ClearDesignatedSpi();
            }
        }

        // Reset HUD targetDesignator diamond & TGP fog state whenever the tactical map closes.
        [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Minimize))]
        internal static class PatchDynamicMapMinimizeResetDiamond
        {
            private static void Postfix()
            {
                RenderSettings.fog = true;
                TgpPanel.OnMapClosed();
                if (!TgpPanel.HasDesignatedSpi)
                    SpiVanillaHudPatch.ResetTargetDesignator();
            }
        }
    }
}
