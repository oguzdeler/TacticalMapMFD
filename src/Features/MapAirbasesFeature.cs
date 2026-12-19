// Based on NoMapAirbases by NiJeTi (https://github.com/NiJeTi/NoMapAirbases),
// forked at https://github.com/oguzdeler/NoMapAirbases — adapted with author permission
// and gated on TacticalMapMFD's 'ALL BASES' toggle (Plugin.Cfg.ShowAllFactionBases).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using UnityEngine;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Shows airbases on the maximized tactical map while flying and displays facility status
    /// counts (HPAD, REV, HGR-M, HGR-H / SHP) in airbase and carrier tooltips when 'ALL BASES'
    /// is enabled.
    /// Adapted from NiJeTi/NoMapAirbases (https://github.com/NiJeTi/NoMapAirbases).
    /// </summary>
    internal static class MapAirbasesFeature
    {
        private static readonly MethodInfo ShowAirbasesMethod = AccessTools.Method(typeof(DynamicMap), "ShowAirbases");
        private static readonly MethodInfo HideAirbasesMethod = AccessTools.Method(typeof(DynamicMap), "HideAirbases");
        private static readonly MethodInfo ShouldShowAirbaseMethod = AccessTools.Method(typeof(DynamicMap), "ShouldShowAirbase");

        public static void ApplyToLiveMap()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null || !DynamicMap.mapMaximized) return;

            try
            {
                if (Plugin.Cfg.ShowAllFactionBases.Value && GameManager.GetLocalAircraft(out _))
                {
                    ShowAirbasesMethod?.Invoke(map, null);
                }
                else
                {
                    bool shouldShow = ShouldShowAirbaseMethod != null && (bool)ShouldShowAirbaseMethod.Invoke(map, null);
                    if (shouldShow)
                        ShowAirbasesMethod?.Invoke(map, null);
                    else
                        HideAirbasesMethod?.Invoke(map, null);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[AllBases] Failed applying live airbase visibility: {ex.Message}");
            }
        }
    }

    // Adapted from NoMapAirbases (https://github.com/NiJeTi/NoMapAirbases) — DynamicMap_Maximize
    [HarmonyPatch(typeof(DynamicMap), "Maximize")]
    internal static class DynamicMapMaximizeAirbasesPatch
    {
        private static readonly MethodInfo ShowAirbasesMethod = AccessTools.Method(typeof(DynamicMap), "ShowAirbases");

        private static void Postfix(DynamicMap __instance)
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.ShowAllFactionBases.Value) return;
            if (!GameManager.GetLocalAircraft(out _)) return;

            ShowAirbasesMethod?.Invoke(__instance, null);
        }
    }

    // Adapted from NoMapAirbases (https://github.com/NiJeTi/NoMapAirbases) — MapToolTip_RefreshAirbase
    [HarmonyPatch]
    internal static class MapToolTipRefreshAirbasePatch
    {
        private static readonly string[] AirbaseRows = { "HPAD", "REV", "HGR-M", "HGR-H" };
        private static readonly string[] CarrierRows = { "SHP" };

        private static readonly MethodInfo RefreshAirbaseTooltip = AccessTools.Method(typeof(MapToolTip), "RefreshAirbaseTooltip");
        private static readonly MethodInfo RefreshCarrierTooltip = AccessTools.Method(typeof(MapToolTip), "RefreshCarrierTooltip");
        private static readonly FieldInfo ListToolTips = AccessTools.Field(typeof(MapToolTip), "listToolTips");
        private static readonly FieldInfo ValueField = AccessTools.Field(AccessTools.TypeByName("TooltipItem"), "value");
        private static readonly PropertyInfo TextProp = ValueField != null ? AccessTools.Property(ValueField.FieldType, "text") : null;
        private static readonly MethodInfo SetColorMethod = AccessTools.Method(AccessTools.TypeByName("TooltipItem"), "SetColor");
        private static readonly PropertyInfo HangarsProp = AccessTools.Property(typeof(Airbase), "hangars");
        private static readonly FieldInfo AttachedUnitField = AccessTools.Field(typeof(Hangar), "attachedUnit");

        private static IEnumerable<MethodBase> TargetMethods()
        {
            if (RefreshAirbaseTooltip != null) yield return RefreshAirbaseTooltip;
            if (RefreshCarrierTooltip != null) yield return RefreshCarrierTooltip;
        }

        private static void Postfix(MapToolTip __instance, Airbase airbase, MethodBase __originalMethod)
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.ShowAllFactionBases.Value) return;
            if (__instance == null || airbase == null || ListToolTips == null || HangarsProp == null || AttachedUnitField == null) return;

            string[] codes = __originalMethod == RefreshAirbaseTooltip ? AirbaseRows : CarrierRows;
            int[] total = new int[codes.Length];
            int[] working = new int[codes.Length];
            bool airbaseDisabled = airbase.disabled;

            var hangarsObj = HangarsProp.GetValue(airbase) as IEnumerable;
            if (hangarsObj != null)
            {
                foreach (object hObj in hangarsObj)
                {
                    if (!(hObj is Hangar hangar)) continue;
                    var attached = AttachedUnitField.GetValue(hangar) as Unit;
                    string code = attached?.definition?.code;
                    if (string.IsNullOrEmpty(code)) continue;

                    int row = Array.IndexOf(codes, code);
                    if (row < 0) continue;

                    total[row]++;
                    if (!airbaseDisabled && !hangar.Disabled)
                        working[row]++;
                }
            }

            if (!(ListToolTips.GetValue(__instance) is IList items)) return;

            for (int i = 0; i < codes.Length && i < items.Count; i++)
            {
                var item = items[i] as Component;
                if (item == null) continue;

                if (total[i] == 0)
                {
                    item.gameObject.SetActive(false);
                    continue;
                }

                item.gameObject.SetActive(true);
                if (ValueField != null && TextProp != null)
                {
                    object valObj = ValueField.GetValue(item);
                    if (valObj != null)
                        TextProp.SetValue(valObj, $"{working[i]}/{total[i]}");
                }

                SetColorMethod?.Invoke(item, new object[] { RowColor(working[i], total[i]) });
            }
        }

        private static Color RowColor(int working, int total)
        {
            if (working == total) return Color.white;
            if (working == 0) return Color.grey;
            return ThemeManager.Active != null && ThemeManager.Active.ColorTheme != null
                ? ThemeManager.Active.ColorTheme.Warning
                : Color.yellow;
        }
    }
}
