using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirage;
using TacticalMapMFD.Core;
using UnityEngine;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Manages separate, local-only, invisible, friendly-faction marker Units so Nuclear Option's
    /// native HUD, LaserDesignator, WeaponManager, and DynamicMap handle GPS and TGP targets
    /// independently without fake HUD overlays or Mirage network traffic:
    ///   - GPS markers: one persistent Unit per saved GPS waypoint (unique PersistentID each).
    ///     Selecting a GPS target ADDS it to WeaponManager.targetList without clearing others.
    ///     Deleting one GPS target destroys only that marker and never retargets munitions on others.
    ///   - TGP marker: one dedicated per-player Unit that requires active TGP designation.
    ///     When active, it is the SOLE target in WeaponManager.targetList and blocks secondary targets.
    ///     Resets automatically on aircraft respawn while GPS markers stay intact.
    /// </summary>
    internal static class SpiMarkerUnit
    {
        private sealed class MarkerInstance
        {
            public string Label;
            public GlobalPosition Position;
            public GameObject Go;
            public Unit Unit;
            public UnitDefinition Def;
            public PersistentID Id;
        }

        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Unit, UnitMapIcon>> IconLookupRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Unit, UnitMapIcon>>("iconLookup");

        private static readonly FieldInfo VisibilityField = AccessTools.Field(typeof(Unit), "visibility");

        private static uint _nextSyntheticId = 0xF0000001u;
        private static readonly Dictionary<string, MarkerInstance> _gpsMarkers =
            new Dictionary<string, MarkerInstance>(StringComparer.OrdinalIgnoreCase);
        private static MarkerInstance _tgpMarker;
        private static Aircraft _lastAircraft;

        // Distinct procedural icons for GPS (amber diamond + dot) and TGP (cyan reticle square + ticks)
        private static Texture2D _gpsIconTex;
        private static Sprite _gpsIconSprite;
        private static Texture2D _tgpIconTex;
        private static Sprite _tgpIconSprite;
        private static GUIStyle _hudLabelStyle;
        private static GUIContent _hudContent = new GUIContent();
        private static readonly Vector3[] _mapCorners = new Vector3[4];

        private const float MarkerGroundLiftMeters = 1.5f;

        public static bool HasActiveTgpMarker => _tgpMarker != null && _tgpMarker.Unit != null && _tgpMarker.Go != null;
        public static Unit ActiveTgpUnit => _tgpMarker?.Unit;

        public static bool IsMarkerUnit(Unit u)
        {
            if (u == null) return false;
            if (_tgpMarker != null && _tgpMarker.Unit == u) return true;
            foreach (var kv in _gpsMarkers)
            {
                if (kv.Value != null && kv.Value.Unit == u) return true;
            }
            return false;
        }

        public static bool TryGetMarkerColor(Unit u, out Color color)
        {
            if (u != null)
            {
                if (_tgpMarker != null && _tgpMarker.Unit == u)
                {
                    color = new Color(0.20f, 0.94f, 1.0f, 1f); // Cyan TGP
                    return true;
                }
                foreach (var kv in _gpsMarkers)
                {
                    if (kv.Value != null && kv.Value.Unit == u)
                    {
                        color = new Color(1f, 0.84f, 0.22f, 1f); // Amber GPS
                        return true;
                    }
                }
            }
            color = Color.white;
            return false;
        }

        public static Sprite GetMarkerSprite(Unit u)
        {
            if (u == null) return null;
            EnsureIconResources();
            if (_tgpMarker != null && _tgpMarker.Unit == u) return _tgpIconSprite;
            foreach (var kv in _gpsMarkers)
            {
                if (kv.Value != null && kv.Value.Unit == u) return _gpsIconSprite;
            }
            return null;
        }

        /// <summary>
        /// Detects local aircraft respawn/change. Resets ONLY TGP designation and TGP marker;
        /// keeps all saved GPS markers intact and re-binds their faction HQ if needed.
        /// </summary>
        public static void CheckAircraftChanged()
        {
            Aircraft current = null;
            GameManager.GetLocalAircraft(out current);

            if (current == _lastAircraft) return;
            _lastAircraft = current;

            // TGP always resets on respawn
            if (TgpPanel.HasDesignatedSpi || HasActiveTgpMarker)
            {
                ClearTgpMarker();
                TgpPanel.ResetOnRespawn();
            }

            // Keep all GPS markers intact; re-bind their HQ to the new aircraft's friendly HQ
            if (current != null && current.NetworkHQ != null)
            {
                foreach (var kv in _gpsMarkers)
                {
                    var m = kv.Value;
                    if (m?.Unit != null)
                        m.Unit.HQ = new NetworkBehaviorSyncvar(current.NetworkHQ);
                }
                GpsPanel.SyncAllMarkers();
            }
        }

        // ==================== TGP EXCLUSIVE MARKER ====================

        public static void SetOrMoveTgpMarker(GlobalPosition pos, string label)
        {
            if (!MultiplayerGuard.CanUseTgpDesignation) return;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.NetworkHQ == null)
                return;

            string safeLabel = string.IsNullOrWhiteSpace(label) ? "TGP-PT" : label.Trim();
            Vector3 liftedPos = pos.ToLocalPosition() + Vector3.up * MarkerGroundLiftMeters;

            if (_tgpMarker == null || _tgpMarker.Unit == null || _tgpMarker.Go == null || _tgpMarker.Unit.NetworkHQ != ac.NetworkHQ)
            {
                ClearTgpMarker();
                _tgpMarker = CreateMarkerInstance(ac, pos, liftedPos, safeLabel, isTgp: true);
                if (_tgpMarker == null) return;
            }
            else
            {
                _tgpMarker.Position = pos;
                _tgpMarker.Go.transform.position = liftedPos;
                if (!string.Equals(_tgpMarker.Label, safeLabel, StringComparison.Ordinal))
                    RenameInstance(_tgpMarker, safeLabel);
            }

            // TGP designation becomes the SOLE target in WeaponManager.targetList
            if (ac.weaponManager != null)
            {
                var list = ac.weaponManager.GetTargetList();
                if (list.Count != 1 || list[0] != _tgpMarker.Unit)
                {
                    ac.weaponManager.ClearTargetList();
                    ac.weaponManager.AddTargetList(_tgpMarker.Unit);
                }
            }
        }

        public static void UpdateTgpPosition(GlobalPosition pos)
        {
            if (_tgpMarker == null || _tgpMarker.Go == null || _tgpMarker.Unit == null) return;
            _tgpMarker.Position = pos;
            _tgpMarker.Go.transform.position = pos.ToLocalPosition() + Vector3.up * MarkerGroundLiftMeters;
        }

        public static void ClearTgpMarker()
        {
            if (_tgpMarker == null) return;
            var inst = _tgpMarker;
            _tgpMarker = null;
            DestroyMarkerInstance(inst);
        }

        // ==================== GPS INDEPENDENT MARKERS ====================

        public static void EnsureGpsMarker(string name, GlobalPosition pos)
        {
            if (!MultiplayerGuard.CanUseGpsTargeting) return;
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.NetworkHQ == null)
                return;

            string key = name.Trim();
            Vector3 liftedPos = pos.ToLocalPosition() + Vector3.up * MarkerGroundLiftMeters;

            if (_gpsMarkers.TryGetValue(key, out var existing) && existing?.Unit != null && existing.Go != null)
            {
                existing.Position = pos;
                existing.Go.transform.position = liftedPos;
                if (existing.Unit.NetworkHQ != ac.NetworkHQ)
                    existing.Unit.HQ = new NetworkBehaviorSyncvar(ac.NetworkHQ);
                return;
            }

            var created = CreateMarkerInstance(ac, pos, liftedPos, key, isTgp: false);
            if (created != null)
                _gpsMarkers[key] = created;
        }

        public static bool SelectGpsMarker(string name, GlobalPosition pos)
        {
            if (!MultiplayerGuard.CanUseGpsTargeting) return false;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.NetworkHQ == null)
                return false;

            EnsureGpsMarker(name, pos);
            if (!_gpsMarkers.TryGetValue(name.Trim(), out var inst) || inst?.Unit == null)
                return false;

            if (ac.weaponManager != null && !ac.weaponManager.CheckIsTarget(inst.Unit))
            {
                // ADD to targetList without clearing existing targets (behaves like a normal static ground unit)
                ac.weaponManager.AddTargetList(inst.Unit);
            }
            return true;
        }

        public static void RenameGpsMarker(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;
            string oldKey = oldName.Trim();
            string newKey = newName.Trim();
            if (!_gpsMarkers.TryGetValue(oldKey, out var inst)) return;

            _gpsMarkers.Remove(oldKey);
            RenameInstance(inst, newKey);
            _gpsMarkers[newKey] = inst;
        }

        public static void RemoveGpsMarker(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            string key = name.Trim();
            if (!_gpsMarkers.TryGetValue(key, out var inst)) return;

            _gpsMarkers.Remove(key);
            DestroyMarkerInstance(inst);
        }

        public static void ClearAllGpsMarkers()
        {
            foreach (var kv in _gpsMarkers)
                DestroyMarkerInstance(kv.Value);
            _gpsMarkers.Clear();
        }

        public static void ClearAll()
        {
            ClearTgpMarker();
            ClearAllGpsMarkers();
            _lastAircraft = null;

            if (_gpsIconSprite != null) { UnityEngine.Object.Destroy(_gpsIconSprite); _gpsIconSprite = null; }
            if (_gpsIconTex != null) { UnityEngine.Object.Destroy(_gpsIconTex); _gpsIconTex = null; }
            if (_tgpIconSprite != null) { UnityEngine.Object.Destroy(_tgpIconSprite); _tgpIconSprite = null; }
            if (_tgpIconTex != null) { UnityEngine.Object.Destroy(_tgpIconTex); _tgpIconTex = null; }
        }

        private static void EnsureIconResources()
        {
            if (_gpsIconTex == null)
            {
                // 32x32 hollow amber diamond with inner dot (distinct GPS target icon)
                const int s = 32;
                _gpsIconTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                Color clear = new Color(0f, 0f, 0f, 0f);
                Color amber = new Color(1f, 0.84f, 0.22f, 1f);
                Color outline = new Color(0f, 0f, 0f, 0.7f);
                float c = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = Mathf.Abs(x - c) + Mathf.Abs(y - c);
                        if (d <= 2.4f)
                            _gpsIconTex.SetPixel(x, y, amber);
                        else if (d >= 10.5f && d <= 13.0f)
                            _gpsIconTex.SetPixel(x, y, amber);
                        else if (d >= 9.3f && d <= 14.2f)
                            _gpsIconTex.SetPixel(x, y, outline);
                        else
                            _gpsIconTex.SetPixel(x, y, clear);
                    }
                }
                _gpsIconTex.Apply();
                _gpsIconSprite = Sprite.Create(_gpsIconTex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            }

            if (_tgpIconTex == null)
            {
                // 32x32 cyan targeting reticle square with outer crosshair ticks (distinct TGP target icon)
                const int s = 32;
                _tgpIconTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                Color clear = new Color(0f, 0f, 0f, 0f);
                Color cyan = new Color(0.20f, 0.94f, 1.0f, 1f);
                Color outline = new Color(0f, 0f, 0f, 0.7f);
                float c = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float dx = Mathf.Abs(x - c);
                        float dy = Mathf.Abs(y - c);
                        bool boxEdge = (Mathf.Abs(dx - 8f) <= 1.6f && dy <= 9.6f) || (Mathf.Abs(dy - 8f) <= 1.6f && dx <= 9.6f);
                        bool tick = (dx <= 1.5f && dy >= 9.5f && dy <= 15.0f) || (dy <= 1.5f && dx >= 9.5f && dx <= 15.0f);
                        bool dot = dx <= 2.0f && dy <= 2.0f;
                        bool boxOutline = (Mathf.Abs(dx - 8f) <= 2.6f && dy <= 10.6f) || (Mathf.Abs(dy - 8f) <= 2.6f && dx <= 10.6f);
                        if (boxEdge || tick || dot)
                            _tgpIconTex.SetPixel(x, y, cyan);
                        else if (boxOutline)
                            _tgpIconTex.SetPixel(x, y, outline);
                        else
                            _tgpIconTex.SetPixel(x, y, clear);
                    }
                }
                _tgpIconTex.Apply();
                _tgpIconSprite = Sprite.Create(_tgpIconTex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            }

            // Texture2D / Sprite creation stays strictly free of GUI.skin calls so it is safe outside OnGUI.
        }

        private static void EnsureGuiStyle()
        {
            if (_hudLabelStyle == null)
            {
                _hudLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    normal = { textColor = Color.white }
                };
            }
        }

        /// <summary>
        /// Draws distinct icons on the 3D HUD for GPS targets (amber diamond) and the active TGP target
        /// (cyan reticle square) even when they are NOT currently selected in WeaponManager.targetList.
        /// Minimal by design: native HUD handles distance/range/CCRP/SHOOT when selected.
        /// </summary>
        public static void DrawHudMarkers()
        {
            if (DynamicMap.mapMaximized || GameplayUI.GameIsPaused) return;
            if (_gpsMarkers.Count == 0 && !HasActiveTgpMarker) return;

            Camera cam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            if (cam == null) return;

            EnsureIconResources();
            EnsureGuiStyle();
            Color prev = GUI.color;

            if (MultiplayerGuard.CanUseGpsTargeting && _gpsIconTex != null)
            {
                Color amber = new Color(1f, 0.84f, 0.22f, 0.92f);
                foreach (var kv in _gpsMarkers)
                {
                    var inst = kv.Value;
                    if (inst?.Go == null) continue;
                    DrawSingleHudMarker(cam, inst.Go.transform.position, _gpsIconTex, inst.Label, amber, 22f);
                }
            }

            if (MultiplayerGuard.CanUseTgpDesignation && HasActiveTgpMarker && _tgpIconTex != null)
            {
                Color cyan = new Color(0.20f, 0.94f, 1.0f, 0.96f);
                DrawSingleHudMarker(cam, _tgpMarker.Go.transform.position, _tgpIconTex, _tgpMarker.Label, cyan, 26f);
            }

            GUI.color = prev;
        }

        /// <summary>Draws the active TGP designation reticle and label onto the maximized tactical map.</summary>
        public static void DrawMapOverlay()
        {
            if (!DynamicMap.mapMaximized || TgpPanel.IsActive || GameplayUI.GameIsPaused) return;
            if (!MultiplayerGuard.CanUseTgpDesignation || !HasActiveTgpMarker) return;

            var map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.mapImage == null || map.mapDimension <= 1f) return;

            Rect clip = Rect.zero;
            try
            {
                RectTransform bg = MapAccess.BackgroundRectTransform(map);
                if (bg != null)
                {
                    bg.GetWorldCorners(_mapCorners);
                    float xMin = Mathf.Min(_mapCorners[0].x, _mapCorners[2].x);
                    float xMax = Mathf.Max(_mapCorners[0].x, _mapCorners[2].x);
                    float yMin = Mathf.Min(_mapCorners[0].y, _mapCorners[2].y);
                    float yMax = Mathf.Max(_mapCorners[0].y, _mapCorners[2].y);
                    clip = new Rect(xMin, Screen.height - yMax, xMax - xMin, yMax - yMin);
                }
            }
            catch { }
            if (clip.width < 50f || clip.height < 50f) return;

            EnsureIconResources();
            EnsureGuiStyle();
            if (_tgpIconTex == null) return;

            Transform mapImgTf = map.mapImage.transform;
            Vector3 mapOrigin = mapImgTf.position;
            float scale = (900f * mapImgTf.lossyScale.x) / map.mapDimension;
            float rotRad = mapImgTf.eulerAngles.z * Mathf.Deg2Rad;
            float cosR = Mathf.Cos(rotRad);
            float sinR = Mathf.Sin(rotRad);

            Vector3 gp = _tgpMarker.Position.AsVector3();
            float wx = gp.x * scale;
            float wz = gp.z * scale;
            float rx = wx * cosR - wz * sinR;
            float ry = wx * sinR + wz * cosR;

            float sx = mapOrigin.x + rx;
            float sy = Screen.height - (mapOrigin.y + ry);
            if (sx < clip.x + 4f || sx > clip.xMax - 4f || sy < clip.y + 4f || sy > clip.yMax - 4f)
                return;

            Color prev = GUI.color;
            Color cyan = new Color(0.20f, 0.94f, 1.0f, 0.98f);
            const float size = 24f;
            GUI.color = cyan;
            GUI.DrawTexture(new Rect(sx - size * 0.5f, sy - size * 0.5f, size, size), _tgpIconTex);

            if (!string.IsNullOrEmpty(_tgpMarker.Label))
            {
                _hudContent.text = _tgpMarker.Label;
                GUI.color = new Color(0f, 0f, 0f, 0.78f);
                GUI.Label(new Rect(sx - 69f, sy + size * 0.5f + 1f, 140f, 16f), _hudContent, _hudLabelStyle);
                GUI.color = cyan;
                GUI.Label(new Rect(sx - 70f, sy + size * 0.5f, 140f, 16f), _hudContent, _hudLabelStyle);
            }

            GUI.color = prev;
        }

        private static void DrawSingleHudMarker(Camera cam, Vector3 worldPos, Texture2D tex, string label, Color color, float size)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0.1f) return;

            float sx = sp.x;
            float sy = Screen.height - sp.y;
            if (sx < -40f || sx > Screen.width + 40f || sy < -40f || sy > Screen.height + 40f)
                return;

            GUI.color = color;
            GUI.DrawTexture(new Rect(sx - size * 0.5f, sy - size * 0.5f, size, size), tex);

            if (!string.IsNullOrEmpty(label))
            {
                _hudContent.text = label;
                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.Label(new Rect(sx - 69f, sy + size * 0.5f + 1f, 140f, 16f), _hudContent, _hudLabelStyle);
                GUI.color = color;
                GUI.Label(new Rect(sx - 70f, sy + size * 0.5f, 140f, 16f), _hudContent, _hudLabelStyle);
            }
        }

        // ==================== INTERNAL CREATION / CLEANUP ====================

        private static void RenameInstance(MarkerInstance inst, string newLabel)
        {
            if (inst == null) return;
            inst.Label = newLabel;
            if (inst.Unit != null) inst.Unit.unitName = newLabel;
            if (inst.Def != null)
            {
                inst.Def.unitName = newLabel;
                inst.Def.code = newLabel;
            }
            if (inst.Go != null) inst.Go.name = $"TacticalMapMFD_Marker_{newLabel}";

            var map = SceneSingleton<DynamicMap>.i;
            if (map != null && inst.Unit != null)
            {
                var lookup = IconLookupRef(map);
                if (lookup != null && lookup.TryGetValue(inst.Unit, out var icon) && icon != null)
                    icon.gameObject.name = $"{newLabel}[{inst.Unit.persistentID}]";
            }
        }

        private static MarkerInstance CreateMarkerInstance(Aircraft ac, GlobalPosition pos, Vector3 liftedPos, string label, bool isTgp)
        {
            MarkerInstance inst = null;
            try
            {
                EnsureIconResources();
                UnitDefinition def = BuildMarkerDefinition(label, isTgp);
                PersistentID id = new PersistentID { Id = _nextSyntheticId++ };

                var go = new GameObject($"TacticalMapMFD_{(isTgp ? "TGP" : "GPS")}_{label}");
                go.SetActive(false);
                go.transform.position = liftedPos;
                go.transform.rotation = Quaternion.identity;

                var netId = go.AddComponent<NetworkIdentity>();

                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.detectCollisions = false;

                var unit = go.AddComponent<Unit>();
                unit.definition = def;
                unit.persistentID = id;
                unit.unitName = label;
                unit.disabled = false;
                // Slightly larger maxRadius & non-zero visibility so LaserDesignator.LaseTargets()
                // passes Unit.LineOfSight(origin, 1000f) cleanly whenever the marker is in range.
                unit.maxRadius = 2.5f;
                unit.SetRB(rb);
                unit.HQ = new NetworkBehaviorSyncvar(ac.NetworkHQ);

                if (VisibilityField != null)
                    VisibilityField.SetValue(unit, 100f);

                var identityProp = typeof(NetworkBehaviour).GetProperty("Identity");
                if (identityProp != null && identityProp.CanWrite)
                    identityProp.SetValue(unit, netId);

                StripVisualsAndCollisions(go);

                go.SetActive(true);

                // Re-apply visibility after Awake in case Awake overwrote it
                if (VisibilityField != null)
                    VisibilityField.SetValue(unit, 100f);

                inst = new MarkerInstance
                {
                    Label = label,
                    Position = pos,
                    Go = go,
                    Unit = unit,
                    Def = def,
                    Id = id
                };

                UnitRegistry.persistentUnitLookup[id] = new PersistentUnit(unit, id);
                if (ac.NetworkHQ != null && ac.NetworkHQ.factionUnits != null && !ac.NetworkHQ.factionUnits.Contains(id))
                    ac.NetworkHQ.factionUnits.Add(id);
                SceneSingleton<DynamicMap>.i?.AddIcon(unit);

                Plugin.Log?.LogInfo($"[SPI] Created {(isTgp ? "TGP" : "GPS")} friendly marker '{label}' (id={id.Id}).");
                return inst;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[SPI] Failed to create {(isTgp ? "TGP" : "GPS")} marker '{label}': {ex.Message}");
                if (inst != null) DestroyMarkerInstance(inst);
                return null;
            }
        }

        private static UnitDefinition BuildMarkerDefinition(string label, bool isTgp)
        {
            UnitDefinition source = FindPreferredTemplateDefinition();
            UnitDefinition def = source != null
                ? UnityEngine.Object.Instantiate(source)
                : ScriptableObject.CreateInstance<UnitDefinition>();

            def.name = $"TacticalMapMFD_SpiDef_{label}";
            def.unitName = label;
            def.bogeyName = label;
            def.code = label;
            // Inherit the template's Encyclopedia LookupIndex so serialization never throws
            // "was not in Encyclopedia lookup" without mutating Encyclopedia.i.IndexLookup.
            if (source is INetworkDefinition srcNet && def is INetworkDefinition dstNet)
                dstNet.LookupIndex = srcNet.LookupIndex;
            def.radarSize = 0f;
            // Non-zero visibleRange (100f * 1000f magnification = 100km) lets LaserDesignator.LaseTargets()
            // pass Unit.LineOfSight while the unit itself has zero renderers/colliders.
            def.visibleRange = 100f;
            def.iconRange = 200000f;
            def.captureStrength = 0f;
            def.captureDefense = 0f;
            def.mapIcon = isTgp ? _tgpIconSprite : _gpsIconSprite;
            def.mapIconSize = isTgp ? 2.0f : 1.6f;
            def.mapOrient = false;
            return def;
        }

        private static UnitDefinition FindPreferredTemplateDefinition()
        {
            var enc = Encyclopedia.i;
            if (enc == null) return null;

            if (enc.missiles != null)
            {
                foreach (var m in enc.missiles)
                {
                    if (m == null) continue;
                    string key = (m.unitName ?? "") + " " + (m.code ?? "") + " " + (m.jsonKey ?? "");
                    if (key.IndexOf("GS25", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        key.IndexOf("GS-25", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        key.IndexOf("bomblet", StringComparison.OrdinalIgnoreCase) >= 0)
                        return m;
                }
                foreach (var m in enc.missiles)
                    if (m != null && m.mapIcon != null) return m;
            }
            if (enc.vehicles != null)
            {
                foreach (var v in enc.vehicles)
                    if (v != null && v.mapIcon != null) return v;
            }
            return null;
        }

        private static void StripVisualsAndCollisions(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var p in go.GetComponentsInChildren<ParticleSystem>(true)) p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static void DestroyMarkerInstance(MarkerInstance inst)
        {
            if (inst == null) return;

            if (inst.Unit != null)
            {
                if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && ac.weaponManager != null)
                {
                    if (ac.weaponManager.CheckIsTarget(inst.Unit))
                        ac.weaponManager.RemoveTargetList(inst.Unit);
                }

                var map = SceneSingleton<DynamicMap>.i;
                if (map != null)
                {
                    var lookup = IconLookupRef(map);
                    if (lookup != null && lookup.TryGetValue(inst.Unit, out var icon) && icon != null)
                    {
                        map.RemoveIcon(icon);
                        UnityEngine.Object.Destroy(icon.gameObject);
                    }
                }
            }

            if (inst.Id.IsValid)
            {
                if (inst.Unit?.NetworkHQ?.factionUnits != null)
                    inst.Unit.NetworkHQ.factionUnits.Remove(inst.Id);
                UnitRegistry.persistentUnitLookup.Remove(inst.Id);
            }

            if (inst.Go != null) UnityEngine.Object.Destroy(inst.Go);
            if (inst.Def != null) UnityEngine.Object.Destroy(inst.Def);
        }
    }

    /// <summary>
    /// Selected targets always have priority: even when TGP is active and lasing,
    /// players remain free to select GPS or native targets for their own munitions
    /// (enabling buddy-lasing workflows).
    /// </summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.AddTargetList))]
    internal static class PatchWeaponManagerExclusiveTgp
    {
        private static bool Prefix(Unit target)
        {
            return true;
        }
    }

    /// <summary>
    /// Ensure friendly GPS and TGP marker units are always selectable on the tactical map
    /// regardless of active faction or unit-type exclusion filters.
    /// </summary>
    [HarmonyPatch(typeof(TargetListSelector), nameof(TargetListSelector.CheckExclusions))]
    internal static class PatchTargetListSelectorAllowMarkers
    {
        private static bool Prefix(Unit u, ref bool __result)
        {
            if (!SpiMarkerUnit.IsMarkerUnit(u)) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>
    /// Keep distinct GPS (amber) and TGP (cyan) map icon colors instead of overwriting with friendly blue.
    /// </summary>
    [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.UpdateColor))]
    internal static class PatchUnitMapIconMarkerColor
    {
        private static readonly AccessTools.FieldRef<MapIcon, UnityEngine.UI.Image> IconImageRef =
            AccessTools.FieldRefAccess<MapIcon, UnityEngine.UI.Image>("iconImage");

        private static void Postfix(UnitMapIcon __instance)
        {
            if (__instance == null || __instance.unit == null) return;
            if (SpiMarkerUnit.TryGetMarkerColor(__instance.unit, out Color c))
            {
                var img = IconImageRef(__instance);
                if (img != null)
                {
                    var sprite = SpiMarkerUnit.GetMarkerSprite(__instance.unit);
                    if (sprite != null && img.sprite != sprite)
                        img.sprite = sprite;
                    img.color = c;
                }
            }
        }
    }

    /// <summary>
    /// Gate lasing of mod GPS/TGP marker units strictly on TGP laser state:
    /// - Laser OFF: never lased, even if in range.
    /// - Laser ON + in range: always passes LineOfSight so terrain occlusion does not mark it "not lased".
    /// </summary>
    [HarmonyPatch(typeof(Unit), nameof(Unit.LineOfSight))]
    internal static class PatchUnitLineOfSightForMarkerLaser
    {
        private static bool Prefix(Unit __instance, ref bool __result)
        {
            if (!SpiMarkerUnit.IsMarkerUnit(__instance)) return true;
            __result = MultiplayerGuard.CanUseLaser && TgpPanel.IsLaserActive;
            return false;
        }
    }
}
