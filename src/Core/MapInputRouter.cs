using System;
using System.Collections.Generic;
using HarmonyLib;
using TacticalMapMFD.Api;
using TacticalMapMFD.Features;
using TacticalMapMFD.UI;
using UnityEngine;

namespace TacticalMapMFD.Core
{
    /// <summary>
    /// Explicit interaction-mode and input-routing layer for the tactical map.
    /// Separates UI control clicks, airbase selection, ALT+drag region selection,
    /// and individual unit targeting so they never compete with each other.
    /// </summary>
    public static class MapInputRouter
    {
        public static MapInteractionMode CurrentMode { get; private set; } = MapInteractionMode.Normal;

        /// <summary>True when our MFD bezel or drawer owns pointer input.</summary>
        internal static bool PointerOverMfdUi { get; set; }

        /// <summary>True while a mouse drag started on our MFD UI.</summary>
        internal static bool DragStartedOnMfdUi { get; set; }

        /// <summary>True when the cursor is currently inside an airbase icon's priority footprint.</summary>
        public static bool IsPointerOverAirbase(out AirbaseMapIcon airbaseIcon)
        {
            airbaseIcon = null;
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null || !DynamicMap.mapMaximized) return false;

            Dictionary<Airbase, AirbaseMapIcon> dict;
            try { dict = MapAccess.AirbaseIcons(map); }
            catch { return false; }
            if (dict == null || dict.Count == 0) return false;

            float radius = Plugin.Cfg != null ? Plugin.Cfg.AirbasePriorityRadius.Value : 34f;
            float bestDistSq = radius * radius;
            Vector3 mouse = Input.mousePosition;

            foreach (var kv in dict)
            {
                AirbaseMapIcon icon = kv.Value;
                if (icon == null || !icon.gameObject.activeInHierarchy) continue;

                Vector3 pos = icon.transform.position;
                float dx = mouse.x - pos.x;
                float dy = mouse.y - pos.y;
                float dSq = dx * dx + dy * dy;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    airbaseIcon = icon;
                }
            }
            return airbaseIcon != null;
        }

        internal static void Update()
        {
            if (!DynamicMap.mapMaximized)
            {
                CurrentMode = MapInteractionMode.Normal;
                PointerOverMfdUi = false;
                DragStartedOnMfdUi = false;
                return;
            }

            if (Input.GetMouseButtonDown(0))
                DragStartedOnMfdUi = PointerOverMfdUi;
            if (!Input.GetMouseButton(0))
                DragStartedOnMfdUi = false;

            if (RegionSelector.IsDragging)
            {
                CurrentMode = MapInteractionMode.RegionSelect;
            }
            else if (PointerOverMfdUi || DragStartedOnMfdUi)
            {
                CurrentMode = MapInteractionMode.UiControl;
            }
            else if (IsPointerOverAirbase(out _))
            {
                CurrentMode = MapInteractionMode.BaseSelection;
            }
            else
            {
                CurrentMode = MapInteractionMode.Normal;
            }
        }

        internal static bool ShouldBlockUnitTargeting()
        {
            if (TgpPanel.IsActive) return true;
            if (GpsPanel.IsMapPickActive) return true;
            if (MapNavInput.IsBoxSelecting) return true;
            if (CurrentMode == MapInteractionMode.RegionSelect) return true;
            if (CurrentMode == MapInteractionMode.UiControl) return true;
            if (Plugin.Cfg != null && Plugin.Cfg.FixBaseSelectionConflict.Value && IsPointerOverAirbase(out _)) return true;
            return false;
        }
    }

    /// <summary>
    /// Root-cause fix #1: DynamicMap.SelectFromMap() scans ONLY iconLookup within a 100 px radius,
    /// completely ignoring airbase icons and custom MFD panels. Blocking it here prevents
    /// clicking an airbase (or dragging a region / clicking MFD controls) from targeting a unit.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), "SelectFromMap")]
    internal static class PatchSelectFromMap
    {
        private static bool Prefix()
        {
            if (!DynamicMap.mapMaximized) return true;
            if (MapInputRouter.ShouldBlockUnitTargeting())
                return false;

            return true;
        }
    }

    /// <summary>
    /// While TGP is active over the map viewport, report cursor as NOT over the map
    /// so neither vanilla map handlers nor external mods (e.g. autopilot RMB waypoints)
    /// intercept RMB/LMB clicks intended for the targeting pod.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.IsCursorInMapRectangle))]
    internal static class PatchIsCursorInMapRectangle
    {
        private static bool Prefix(ref bool __result)
        {
            if (TgpPanel.IsActive)
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Root-cause fix #2: Vanilla AirbaseMapIcon.ClickIcon sets iconImage.raycastTarget = false
    /// after clicking it once, preventing clean re-selection and letting underlying units catch clicks.
    /// Re-enabling raycastTarget keeps airbase icons responsive as first-class selectable targets.
    /// </summary>
    [HarmonyPatch(typeof(AirbaseMapIcon), nameof(AirbaseMapIcon.ClickIcon))]
    internal static class PatchAirbaseClickIcon
    {
        private static void Postfix(AirbaseMapIcon __instance)
        {
            if (__instance == null) return;
            if (Plugin.Cfg != null && Plugin.Cfg.FixBaseSelectionConflict.Value && __instance.iconImage != null)
            {
                __instance.iconImage.raycastTarget = true;
            }

            if (__instance.airbase != null)
                TacticalMapApi.NotifyBaseSelected(__instance.airbase);
        }
    }

    /// <summary>
    /// Notify API listeners when a unit is clicked/selected on the map.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.SelectIcon), new[] { typeof(Unit) })]
    internal static class PatchSelectUnitIcon
    {
        private static void Postfix(Unit unit)
        {
            if (unit != null)
                TacticalMapApi.NotifyUnitSelected(unit);
        }
    }

    /// <summary>
    /// Optional fallback for mouse-wheel zoom and left-drag pan when Rewired binds return 0.
    /// Disabled by default for zoom so it never fights BigMapZoomStandalone.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), "MapControls")]
    internal static class PatchMapControlsFallback
    {
        private const float ZoomPerNotch = 0.15f;

        private static bool Prefix()
        {
            // While TGP viewport is active over the map, TGP owns all input.
            if (TgpPanel.IsActive)
                return false;

            // GPS MAP PICK mode: next left-click on the map saves coordinates into GPS list.
            if (GpsPanel.IsMapPickActive && Input.GetMouseButtonDown(0) && !MapInputRouter.PointerOverMfdUi)
            {
                var map = SceneSingleton<DynamicMap>.i;
                if (map != null && map.TryGetCursorCoordinates(out GlobalPosition gp))
                    GpsPanel.CompleteMapPick(gp);
                return false;
            }

            // Block vanilla map panning/click handling whenever ALT+LMB or HOTAS region select is active.
            bool altLmbHeld = Plugin.Cfg != null && Plugin.Cfg.EnableRegionSelect.Value
                && RegionSelector.ModifierHeld()
                && (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0))
                && !MapInputRouter.PointerOverMfdUi;

            if (RegionSelector.IsDragging || MapNavInput.IsBoxSelecting || altLmbHeld)
                return false;

            return true;
        }

        private static void Postfix(DynamicMap __instance)
        {
            if (__instance == null || !DynamicMap.mapMaximized || TgpPanel.IsActive) return;
            if (!Plugin.Cfg.EnableMouseWheelZoomFallback.Value) return;
            if (GameManager.playerInput == null || GameManager.gameState == GameState.Editor) return;
            if (MapInputRouter.PointerOverMfdUi || RegionSelector.IsDragging) return;

            var player = GameManager.playerInput;
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.001f && Mathf.Abs(player.GetAxis("Zoom View")) < 0.001f && __instance.mapScaleCenter != null)
            {
                float zoom = Mathf.Clamp(__instance.GetZoomLevel() * (1f + ZoomPerNotch * scroll), 1f, 40f);
                __instance.SetZoomLevel(zoom);
            }

            if (Input.GetMouseButton(0) && !MapInputRouter.DragStartedOnMfdUi &&
                !RegionSelector.ModifierHeld() &&
                Mathf.Abs(player.GetAxis("Pan View")) < 0.001f &&
                Mathf.Abs(player.GetAxis("Tilt View")) < 0.001f)
            {
                Vector2 d = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
                if (d.sqrMagnitude > 0.0001f)
                {
                    float k = Plugin.Cfg.MouseDragPanSpeed.Value / Mathf.Max(__instance.GetZoomLevel(), 0.01f);
                    MapAccess.PositionOffset(__instance) += new Vector2(-d.x * k, -d.y * k);
                    MapAccess.InvokeMapChanged(__instance);
                }
            }
        }
    }
}
