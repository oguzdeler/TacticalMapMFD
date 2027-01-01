using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TacticalMapMFD.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Allows landing guidance (runway borders, glideslope line, approach aim point) to display
    /// independently of landing gear deployment state, preserving 100% of vanilla runway math,
    /// aircraft flight physics, and actual gear state.
    ///
    /// Automatically switches LDG Guide back to AUTO whenever the player toggles their gear.
    /// </summary>
    internal static class NavLandingGuidance
    {
        public static readonly FieldInfo GearDeployedField =
            AccessTools.Field(typeof(Aircraft), "gearDeployed");

        public static readonly MethodInfo EffectiveGearMethod =
            AccessTools.Method(typeof(NavLandingGuidance), nameof(ShouldShowGuidanceForGear));

        private static int _totalPatchedCount;
        private static bool _loggedPatchSummary;

        public static bool ShouldShowGuidanceForGear(Aircraft aircraft)
        {
            if (aircraft == null) return false;
            if (MfdMapShell.IsCorePanelOverridden("NAV")) return aircraft.gearDeployed;
            return aircraft.gearDeployed || Plugin.Cfg.AlwaysShowLandingGuidance.Value;
        }

        public static IEnumerable<CodeInstruction> TranspileGearCheck(IEnumerable<CodeInstruction> instructions)
        {
            int replaced = 0;
            foreach (var ins in instructions)
            {
                if (ins.opcode == OpCodes.Ldfld && ins.operand is FieldInfo fi && fi == GearDeployedField)
                {
                    replaced++;
                    yield return new CodeInstruction(OpCodes.Call, EffectiveGearMethod)
                        .WithLabels(ins.labels)
                        .WithBlocks(ins.blocks);
                }
                else
                {
                    yield return ins;
                }
            }

            _totalPatchedCount += replaced;
            if (!_loggedPatchSummary && _totalPatchedCount > 0)
            {
                _loggedPatchSummary = true;
                Plugin.Log?.LogInfo($"[NAV] Landing-guidance gear check patch active (initial: {replaced}).");
            }
        }
    }

    /// <summary>
    /// When the player toggles landing gear on their own aircraft, reset LDG GUIDE back to AUTO.
    /// </summary>
    [HarmonyPatch(typeof(Aircraft), "SetGear", new[] { typeof(bool) })]
    internal static class PatchAircraftSetGearReset
    {
        private static void Postfix(Aircraft __instance)
        {
            if (__instance == null || MfdMapShell.IsCorePanelOverridden("NAV")) return;
            if (!GameManager.GetLocalAircraft(out Aircraft localAc) || localAc != __instance)
                return;

            if (Plugin.Cfg.AlwaysShowLandingGuidance.Value)
            {
                Plugin.Cfg.AlwaysShowLandingGuidance.Value = false;
                MfdMapShell.RequestImmediateRefresh();
                Plugin.Log?.LogInfo("[NAV] Landing gear toggled; LDG GUIDE reset to AUTO.");
            }
        }
    }

    [HarmonyPatch(typeof(AirbaseOverlay), "UpdateNearestAirbase")]
    internal static class PatchAirbaseOverlayUpdate
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => NavLandingGuidance.TranspileGearCheck(instructions);
    }

    [HarmonyPatch(typeof(AirbaseOverlay), "LateUpdate")]
    internal static class PatchAirbaseOverlayLateUpdate
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => NavLandingGuidance.TranspileGearCheck(instructions);
    }

    [HarmonyPatch(typeof(PhysicalAirbaseOverlay), "UpdateNearestAirbase")]
    internal static class PatchPhysicalAirbaseOverlayUpdate
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => NavLandingGuidance.TranspileGearCheck(instructions);
    }

    [HarmonyPatch(typeof(PhysicalAirbaseOverlay), "LateUpdate")]
    internal static class PatchPhysicalAirbaseOverlayLateUpdate
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => NavLandingGuidance.TranspileGearCheck(instructions);
    }
}
