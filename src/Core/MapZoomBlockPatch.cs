using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TacticalMapMFD.Core
{
    /// <summary>
    /// Prevents the "Zoom View" input axis from zooming external Chase and Orbit cameras
    /// while the maximized tactical map is open (vanilla CameraCockpitState already guards this).
    /// </summary>
    internal static class MapZoomBlockPatch
    {
        private static readonly MethodInfo GetAxisMethod =
            AccessTools.Method(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis), new[] { typeof(string) });

        private static readonly MethodInfo FilteredGetAxisMethod =
            AccessTools.Method(typeof(MapZoomBlockPatch), nameof(GetAxisBlockedWhenMapOpen));

        public static float GetAxisBlockedWhenMapOpen(Rewired.Player player, string actionName)
        {
            if (DynamicMap.mapMaximized && (actionName == "Zoom View" || actionName == "FOV"))
                return 0f;
            return player != null ? player.GetAxis(actionName) : 0f;
        }

        public static IEnumerable<CodeInstruction> TranspileBlockZoom(IEnumerable<CodeInstruction> instructions)
        {
            int patched = 0;
            foreach (var ins in instructions)
            {
                if ((ins.opcode == OpCodes.Call || ins.opcode == OpCodes.Callvirt)
                    && ins.operand is MethodInfo mi && mi == GetAxisMethod)
                {
                    patched++;
                    yield return new CodeInstruction(OpCodes.Call, FilteredGetAxisMethod)
                        .WithLabels(ins.labels)
                        .WithBlocks(ins.blocks);
                }
                else
                {
                    yield return ins;
                }
            }
            if (patched > 0)
                Plugin.Log?.LogInfo($"[ZOOM] Guarded {patched} camera GetAxis call(s) against map-open zoom leak.");
        }
    }

    [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.UpdateState))]
    internal static class PatchCameraChaseStateZoomBlock
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => MapZoomBlockPatch.TranspileBlockZoom(instructions);
    }

    [HarmonyPatch(typeof(CameraOrbitState), "Inputs")]
    internal static class PatchCameraOrbitStateZoomBlock
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => MapZoomBlockPatch.TranspileBlockZoom(instructions);
    }
}
