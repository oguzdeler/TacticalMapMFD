using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TacticalMapMFD.Core
{
    /// <summary>
    /// Cached Harmony field-ref accessors into DynamicMap so hot paths avoid per-frame reflection.
    /// </summary>
    internal static class MapAccess
    {
        public static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Unit, UnitMapIcon>> UnitIcons =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Unit, UnitMapIcon>>("iconLookup");

        public static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> AirbaseIcons =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>>("airbaseIconLookup");

        public static readonly AccessTools.FieldRef<DynamicMap, RectTransform> MapRectTransform =
            AccessTools.FieldRefAccess<DynamicMap, RectTransform>("mapRectTransform");

        public static readonly AccessTools.FieldRef<DynamicMap, RectTransform> BackgroundRectTransform =
            AccessTools.FieldRefAccess<DynamicMap, RectTransform>("backgroundRectTransform");

        public static readonly AccessTools.FieldRef<DynamicMap, Vector2> PositionOffset =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("positionOffset");

        public static readonly AccessTools.FieldRef<DynamicMap, Vector2> StationaryOffset =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("stationaryOffset");

        public static readonly AccessTools.FieldRef<DynamicMap, bool> FollowingCamera =
            AccessTools.FieldRefAccess<DynamicMap, bool>("followingCamera");

        public static readonly FieldInfo OnMapChangedField =
            AccessTools.Field(typeof(DynamicMap), "onMapChanged");

        public static void InvokeMapChanged(DynamicMap map)
        {
            if (map == null) return;
            map.mapLastUpdated = 0f;
            (OnMapChangedField?.GetValue(map) as Action)?.Invoke();
        }
    }
}
