using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using Rewired;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    [Serializable]
    internal sealed class GpsWaypointData
    {
        public string Name;
        public float X;
        public float Y;
        public float Z;
    }

    [Serializable]
    internal sealed class GpsWaypointStore
    {
        public List<GpsWaypointData> Waypoints = new List<GpsWaypointData>();
    }

    /// <summary>
    /// GPS MFD panel: save, list, display on map, designate/override SPI, slew/goto, and clear
    /// coordinate targets with ground-altitude sampling and JSON persistence.
    /// </summary>
    internal static class GpsPanel
    {
        private const int MaxVisibleRows = 7;
        private const int MaxNameLength = 24;

        private static readonly List<GpsWaypointData> _waypoints = new List<GpsWaypointData>();
        private static readonly Vector3[] _mapCorners = new Vector3[4];
        private static bool _loaded;
        private static int _nextSequence = 1;
        private static int _pageOffset;
        private static MFDScreen _screen;
        private static RectTransform _listContainer;
        private static TextMeshProUGUI _statusLabel;
        private static TMP_InputField _activeRenameInput;
        private static bool _keyboardLocked;
        private static float _innerWidth = 316f;
        private static bool _mapPickActive;

        public static bool IsRenaming => _activeRenameInput != null && _activeRenameInput.isFocused;

        private static void SetKeyboardLock(bool locked)
        {
            if (_keyboardLocked == locked) return;
            _keyboardLocked = locked;
            try
            {
                var player = ReInput.players?.GetPlayer(0);
                if (player != null)
                {
                    foreach (ControllerMap m in player.controllers.maps.GetAllMaps(ControllerType.Keyboard))
                        m.enabled = !locked;
                }
                GameplayUI.AllowPauseKeybind = !locked;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[GPS] Failed to toggle keyboard lock ({locked}): {ex.Message}");
            }
        }
        private static Image _mapPickFrame;
        private static TextMeshProUGUI _mapPickLabel;
        private static MfdControlStyleSpec _mapPickStyle;

        // Map overlay resources
        private static Texture2D _whiteTex;
        private static GUIStyle _markerLabelStyle;
        private static GUIContent _labelContent = new GUIContent();

        public static bool IsMapPickActive => _mapPickActive && DynamicMap.mapMaximized;

        /// <summary>
        /// DynamicMap.TryGetCursorCoordinates always returns y = 0.
        /// Sample the actual terrain/surface elevation at (gp.x, gp.z) so GPS and TGP SPI
        /// targeting always uses accurate ground/sea altitude.
        /// </summary>
        public static GlobalPosition ResolveAltitude(GlobalPosition gp)
        {
            Vector3 localXZ = new GlobalPosition(gp.x, 0f, gp.z).ToLocalPosition();
            float seaY = Datum.LocalSeaY;
            float bestLocalY = seaY;
            bool foundSurface = false;

            Ray downRay = new Ray(new Vector3(localXZ.x, seaY + 15000f, localXZ.z), Vector3.down);
            if (Physics.Raycast(downRay, out RaycastHit hit, 20000f, PhysicsLayers.Everything))
            {
                bestLocalY = Mathf.Max(seaY, hit.point.y);
                foundSurface = true;
            }

            if (!foundSurface)
            {
                var terrain = Terrain.activeTerrain;
                if (terrain != null)
                {
                    float th = terrain.SampleHeight(new Vector3(localXZ.x, 0f, localXZ.z)) + terrain.transform.position.y;
                    bestLocalY = Mathf.Max(seaY, th);
                }
            }

            Vector3 resolvedLocal = new Vector3(localXZ.x, bestLocalY, localXZ.z);
            return resolvedLocal.ToGlobalPosition();
        }

        public static void CompleteMapPick(GlobalPosition gp)
        {
            _mapPickActive = false;
            GlobalPosition resolved = ResolveAltitude(gp);
            AddNumberedTarget(resolved, "PT");
            RefreshMapPickButton();
        }

        private static void RefreshMapPickButton()
        {
            if (_mapPickFrame == null || _mapPickLabel == null || _mapPickStyle == null) return;
            _mapPickLabel.text = _mapPickActive ? "CLICK MAP..." : "MAP PICK";
            _mapPickFrame.color = MfdTheme.SoftenBorder(
                _mapPickActive ? _mapPickStyle.ColorEnabled : _mapPickStyle.ColorDisabled,
                _mapPickActive ? 0.95f : 0.55f);
            _mapPickLabel.color = _mapPickActive ? _mapPickStyle.ColorEnabled : _mapPickStyle.ColorDisabled;
        }

        private static string StorePath =>
            Path.Combine(Paths.PluginPath, "TacticalMapMFD", "tacticalmap_gps_targets.json");

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (File.Exists(StorePath))
                {
                    string json = File.ReadAllText(StorePath);
                    var store = JsonUtility.FromJson<GpsWaypointStore>(json);
                    if (store?.Waypoints != null)
                    {
                        _waypoints.Clear();
                        _waypoints.AddRange(store.Waypoints);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[GPS] Failed to load GPS targets: {ex.Message}");
            }

            ReseedSequence();
        }

        public static void SyncAllMarkers()
        {
            EnsureLoaded();
            if (!MultiplayerGuard.CanUseGpsTargeting) return;
            foreach (var wp in _waypoints)
            {
                if (wp == null || string.IsNullOrWhiteSpace(wp.Name)) continue;
                SpiMarkerUnit.EnsureGpsMarker(wp.Name, GetWaypointPosition(wp));
            }
        }

        private static void ReseedSequence()
        {
            int max = _waypoints.Count;
            foreach (var wp in _waypoints)
            {
                if (string.IsNullOrEmpty(wp?.Name)) continue;
                int dash = wp.Name.LastIndexOf('-');
                if (dash >= 0 && dash + 1 < wp.Name.Length)
                {
                    if (int.TryParse(wp.Name.Substring(dash + 1), out int n) && n > max)
                        max = n;
                }
            }
            _nextSequence = max + 1;
        }

        private static void SaveStore()
        {
            try
            {
                string dir = Path.GetDirectoryName(StorePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                var store = new GpsWaypointStore { Waypoints = new List<GpsWaypointData>(_waypoints) };
                File.WriteAllText(StorePath, JsonUtility.ToJson(store, true));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[GPS] Failed to save GPS targets: {ex.Message}");
            }
        }

        private static string GetPlayerTag()
        {
            string raw = null;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
            {
                if (ac.Player != null)
                {
                    var pName = ac.Player.GetPlayerName();
                    if (pName != null && !string.IsNullOrWhiteSpace(pName.RawSteamName))
                        raw = pName.RawSteamName;
                }
                if (string.IsNullOrWhiteSpace(raw) && !string.IsNullOrWhiteSpace(ac.unitName))
                    raw = ac.unitName;
            }
            if (string.IsNullOrWhiteSpace(raw)) return "PLT";

            var sb = new System.Text.StringBuilder(6);
            foreach (char c in raw.ToUpperInvariant())
            {
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    if (sb.Length >= 6) break;
                }
            }
            return sb.Length > 0 ? sb.ToString() : "PLT";
        }

        private static bool IsNameTaken(string candidate, int excludeIndex = -1)
        {
            for (int i = 0; i < _waypoints.Count; i++)
            {
                if (i == excludeIndex) continue;
                var wp = _waypoints[i];
                if (wp != null && string.Equals(wp.Name, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string EnsureUniqueName(string candidate, int excludeIndex = -1)
        {
            string clean = string.IsNullOrWhiteSpace(candidate) ? $"{GetPlayerTag()}-PT" : candidate.Trim().ToUpperInvariant();
            if (clean.Length > MaxNameLength) clean = clean.Substring(0, MaxNameLength);
            if (!IsNameTaken(clean, excludeIndex)) return clean;

            int suffix = 2;
            while (suffix < 1000)
            {
                string tail = $"-{suffix}";
                int maxBase = Mathf.Max(1, MaxNameLength - tail.Length);
                string basePart = clean.Length > maxBase ? clean.Substring(0, maxBase) : clean;
                string attempt = basePart + tail;
                if (!IsNameTaken(attempt, excludeIndex)) return attempt;
                suffix++;
            }
            return clean;
        }

        public static string AddNumberedTarget(GlobalPosition pos, string prefix)
        {
            EnsureLoaded();
            string cleanPrefix = string.IsNullOrWhiteSpace(prefix) ? "PT" : prefix.Trim().ToUpperInvariant().Replace(' ', '-');
            string playerTag = GetPlayerTag();
            string numbered = $"{playerTag}-{cleanPrefix}-{_nextSequence:00}";
            _nextSequence++;
            return AddTarget(pos, numbered, autoNumberGeneric: false);
        }

        public static string AddTarget(GlobalPosition pos, string label = null, bool autoNumberGeneric = true)
        {
            EnsureLoaded();

            // Sample real terrain altitude if caller passed y ~= 0 (e.g. from map coordinates)
            if (Mathf.Abs(pos.y) < 0.05f)
                pos = ResolveAltitude(pos);

            Vector3 v = pos.AsVector3();
            string raw = string.IsNullOrWhiteSpace(label) ? $"{GetPlayerTag()}-PT-{_nextSequence++:00}" : label.Trim().ToUpperInvariant();

            if (autoNumberGeneric && (raw == "TGP PT" || raw == "TGP-PT" || raw == "PT" || raw == "WP"))
            {
                raw = $"{GetPlayerTag()}-{raw.Replace(' ', '-')}-{_nextSequence:00}";
                _nextSequence++;
            }

            raw = EnsureUniqueName(raw);

            _waypoints.Add(new GpsWaypointData { Name = raw, X = v.x, Y = v.y, Z = v.z });
            SpiMarkerUnit.EnsureGpsMarker(raw, pos);
            SaveStore();
            RebuildList();
            return raw;
        }

        public static void ClearAll()
        {
            EnsureLoaded();
            SpiMarkerUnit.ClearAllGpsMarkers();
            _waypoints.Clear();
            _pageOffset = 0;
            _nextSequence = 1;
            SaveStore();
            RebuildList();
        }

        public static void Build(MFDScreen screen)
        {
            if (!MfdUi.PrepareNativePanel(screen, out RectTransform panel, out Vector2 size)) return;
            EnsureLoaded();
            _screen = screen;

            float pad = 12f;
            float w = size.x;
            float innerW = w - pad * 2f;
            _innerWidth = innerW;
            float y = -10f;

            var title = MfdUi.NativeLabel(panel, "GpsTitle", "GPS TARGETS", 14f, FontStyles.Bold, TextAlignmentOptions.Center, MfdTheme.InkBright);
            PlaceTop(title.rectTransform, pad, y, innerW, 22f);
            MfdUi.AddDivider(panel, "GpsDivider", -36f, innerW);
            y = -44f;

            float halfW = (innerW - 6f) * 0.5f;
            AddBtn(panel, "save_here", "SAVE HERE", "map_toggle", pad, y, halfW, 24f, () =>
            {
                if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
                    AddNumberedTarget(ac.GlobalPosition(), "AC");
            });
            AddBtn(panel, "save_tgt", "SAVE TGT", "laser", pad + halfW + 6f, y, halfW, 24f, SaveCurrentTarget);
            y -= 30f;

            _mapPickStyle = MfdTheme.GetControl("hud_follow");
            var pickBtn = MfdJsonFormRenderer.CreatePresetButton(panel, "Btn_GPS_map_pick", "MAP PICK", _mapPickStyle, false, out _mapPickFrame, out _mapPickLabel);
            PlaceTop((RectTransform)pickBtn.transform, pad, y, halfW, 24f);
            pickBtn.onClick.AddListener(() =>
            {
                _mapPickActive = !_mapPickActive;
                RefreshMapPickButton();
            });
            MfdTooltip.Attach(pickBtn.gameObject, "Arm map pick mode: click any location on the map to save its coordinates.");
            RefreshMapPickButton();
            AddBtn(panel, "clear_all", "CLEAR ALL", "clear_targets", pad + halfW + 6f, y, halfW, 24f, ClearAll);
            y -= 30f;

            // Container for rows
            var listGo = new GameObject("GpsListContainer", typeof(RectTransform));
            listGo.layer = panel.gameObject.layer;
            listGo.transform.SetParent(panel, false);
            _listContainer = (RectTransform)listGo.transform;
            PlaceTop(_listContainer, pad, y, innerW, MaxVisibleRows * 30f);

            y -= MaxVisibleRows * 30f + 4f;

            // Paging buttons
            AddBtn(panel, "prev_pg", "< PREV", "default", pad, y, halfW, 22f, () =>
            {
                _pageOffset = Mathf.Max(0, _pageOffset - MaxVisibleRows);
                RebuildList();
            });
            AddBtn(panel, "next_pg", "NEXT >", "default", pad + halfW + 6f, y, halfW, 22f, () =>
            {
                if (_pageOffset + MaxVisibleRows < _waypoints.Count)
                {
                    _pageOffset += MaxVisibleRows;
                    RebuildList();
                }
            });
            y -= 26f;

            _statusLabel = MfdUi.NativeLabel(panel, "GpsStatus", "0 TARGETS SAVED", 10.5f, FontStyles.Normal, TextAlignmentOptions.Center, MfdTheme.InkDim);
            PlaceTop(_statusLabel.rectTransform, pad, y, innerW, 18f);

            RebuildList();
        }

        private static void SaveCurrentTarget()
        {
            if (TgpPanel.TryGetLockedPosition(out GlobalPosition tgpPos))
            {
                AddNumberedTarget(tgpPos, "TGP-PT");
                return;
            }

            var map = SceneSingleton<DynamicMap>.i;
            if (map != null && map.selectedIcons != null && map.selectedIcons.Count > 0)
            {
                if (map.selectedIcons[0] is UnitMapIcon umi && umi.unit != null)
                {
                    AddTarget(umi.unit.GlobalPosition(), umi.unit.unitName, autoNumberGeneric: false);
                    return;
                }
            }

            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
                AddNumberedTarget(ac.GlobalPosition(), "WP");
        }

        private static GlobalPosition GetWaypointPosition(GpsWaypointData wp)
        {
            GlobalPosition gp = new GlobalPosition(wp.X, wp.Y, wp.Z);
            if (Mathf.Abs(wp.Y) < 0.05f)
            {
                GlobalPosition resolved = ResolveAltitude(gp);
                if (Mathf.Abs(resolved.y - wp.Y) > 0.05f)
                {
                    wp.Y = resolved.y;
                    SaveStore();
                }
                return resolved;
            }
            return gp;
        }

        private static void RebuildList()
        {
            if (_listContainer == null) return;
            if (_activeRenameInput != null)
            {
                _activeRenameInput = null;
                SetKeyboardLock(false);
            }
            for (int i = _listContainer.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_listContainer.GetChild(i).gameObject);

            float w = _innerWidth > 40f ? _innerWidth : 280f;
            float rowH = 26f;
            float gap = 4f;

            int shown = 0;
            for (int i = _pageOffset; i < _waypoints.Count && shown < MaxVisibleRows; i++)
            {
                int idx = i;
                var wp = _waypoints[idx];
                float y = -shown * (rowH + gap);

                // Native dark translucent row backdrop + hollow border (matches WpnPanel rows)
                var rowGo = new GameObject($"GpsRow_{idx}", typeof(RectTransform));
                rowGo.layer = _listContainer.gameObject.layer;
                rowGo.transform.SetParent(_listContainer, false);
                var rowRt = (RectTransform)rowGo.transform;
                PlaceTop(rowRt, 0f, y, w, rowH);
                var rowBg = rowGo.AddComponent<Image>();
                rowBg.sprite = MfdTheme.ButtonFillSprite;
                rowBg.type = Image.Type.Sliced;
                rowBg.color = new Color(0.05f, 0.06f, 0.06f, 0.65f);
                rowBg.raycastTarget = false;

                var frameGo = new GameObject("Frame", typeof(RectTransform));
                frameGo.layer = rowGo.layer;
                frameGo.transform.SetParent(rowGo.transform, false);
                var fRt = (RectTransform)frameGo.transform;
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = Vector2.one;
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;
                var fImg = frameGo.AddComponent<Image>();
                fImg.sprite = MfdTheme.ButtonFrameSprite;
                fImg.type = Image.Type.Sliced;
                fImg.color = MfdTheme.SectionBorder;
                fImg.raycastTarget = false;

                // Index prefix (e.g. "01 ")
                var idxTxt = MfdUi.NativeLabel(rowRt, $"RowIdx_{idx}", $"{idx + 1:00}", 9.5f, FontStyles.Bold, TextAlignmentOptions.Left, MfdTheme.InkDim);
                PlaceTop(idxTxt.rectTransform, 5f, 0f, 18f, rowH);

                // Inline editable unique target name
                var inputGo = new GameObject($"RowNameInput_{idx}", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
                inputGo.layer = rowGo.layer;
                inputGo.transform.SetParent(rowRt, false);
                var inputRt = (RectTransform)inputGo.transform;
                PlaceTop(inputRt, 23f, -2f, w - 140f, rowH - 4f);
                var inputBg = inputGo.GetComponent<Image>();
                inputBg.color = new Color(0.02f, 0.04f, 0.03f, 0.45f);

                var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
                textArea.layer = rowGo.layer;
                textArea.transform.SetParent(inputRt, false);
                var taRt = (RectTransform)textArea.transform;
                taRt.anchorMin = Vector2.zero;
                taRt.anchorMax = Vector2.one;
                taRt.offsetMin = new Vector2(3f, 0f);
                taRt.offsetMax = new Vector2(-3f, 0f);

                var textComp = MfdUi.NativeLabel(taRt, "Text", wp.Name, 9.5f, FontStyles.Normal, TextAlignmentOptions.Left, MfdTheme.Ink);
                var textRt = textComp.rectTransform;
                textRt.anchorMin = Vector2.zero;
                textRt.anchorMax = Vector2.one;
                textRt.offsetMin = Vector2.zero;
                textRt.offsetMax = Vector2.zero;

                var input = inputGo.GetComponent<TMP_InputField>();
                input.textViewport = taRt;
                input.textComponent = textComp;
                input.characterLimit = MaxNameLength;
                input.lineType = TMP_InputField.LineType.SingleLine;
                input.text = wp.Name;
                bool submitted = false;
                input.onSelect.AddListener(_ =>
                {
                    submitted = false;
                    _activeRenameInput = input;
                    SetKeyboardLock(true);
                });
                input.onSubmit.AddListener(newVal =>
                {
                    submitted = true;
                    if (_activeRenameInput == input)
                    {
                        _activeRenameInput = null;
                        SetKeyboardLock(false);
                    }
                    if (idx < 0 || idx >= _waypoints.Count) return;
                    string trimmed = (newVal ?? "").Trim().ToUpperInvariant();
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        input.text = wp.Name;
                        return;
                    }
                    if (string.Equals(trimmed, wp.Name, StringComparison.Ordinal))
                        return;
                    if (IsNameTaken(trimmed, excludeIndex: idx))
                    {
                        input.text = wp.Name;
                        if (_statusLabel != null) _statusLabel.text = $"DUPLICATE NAME: {trimmed}";
                        return;
                    }
                    string oldName = wp.Name;
                    wp.Name = trimmed;
                    SpiMarkerUnit.RenameGpsMarker(oldName, trimmed);
                    SaveStore();
                    if (_statusLabel != null) _statusLabel.text = $"RENAMED TO {trimmed}";
                });
                input.onEndEdit.AddListener(_ =>
                {
                    if (_activeRenameInput == input)
                    {
                        _activeRenameInput = null;
                        SetKeyboardLock(false);
                    }
                    // Only Enter (onSubmit) commits; Esc or clicking away cancels and reverts
                    if (!submitted)
                        input.text = wp.Name;
                    submitted = false;
                });
                MfdTooltip.Attach(inputGo, "Click to rename target (Enter saves, Esc cancels; must be unique).");

                // TGT (adds GPS target to WeaponManager targetList without clearing other targets; blocked if TGP holds exclusive lock)
                AddBtn(_listContainer, $"tgt_{idx}", "TGT", "laser", w - 114f, y, 38f, rowH, () =>
                {
                    if (!MultiplayerGuard.CanUseGpsTargeting)
                    {
                        if (_statusLabel != null) _statusLabel.text = "GPS TGT LOCKED (MP NO HOST MOD)";
                        return;
                    }
                    GlobalPosition gp = GetWaypointPosition(wp);
                    if (SpiMarkerUnit.SelectGpsMarker(wp.Name, gp))
                    {
                        if (_statusLabel != null) _statusLabel.text = $"ADDED TGT: {wp.Name}";
                    }
                });

                // GOTO / SLEW
                AddBtn(_listContainer, $"go_{idx}", "GO", "map_toggle", w - 72f, y, 34f, rowH, () =>
                {
                    GlobalPosition gp = GetWaypointPosition(wp);
                    if (TgpPanel.IsActive)
                        TgpPanel.SlewToGlobalPosition(gp);
                    else
                        SceneSingleton<DynamicMap>.i?.SetMapTarget(gp);
                });

                // DEL (removes only this waypoint's own marker — never retargets munitions on other GPS targets)
                AddBtn(_listContainer, $"del_{idx}", "X", "clear_targets", w - 34f, y, 34f, rowH, () =>
                {
                    if (idx >= 0 && idx < _waypoints.Count)
                    {
                        string removedName = _waypoints[idx].Name;
                        _waypoints.RemoveAt(idx);
                        SpiMarkerUnit.RemoveGpsMarker(removedName);
                        if (_pageOffset >= _waypoints.Count && _pageOffset > 0)
                            _pageOffset = Mathf.Max(0, _pageOffset - MaxVisibleRows);
                        SaveStore();
                        RebuildList();
                    }
                });

                shown++;
            }

            if (_statusLabel != null)
                _statusLabel.text = $"{_waypoints.Count} TARGET(S) SAVED";
        }

        /// <summary>
        /// Draws saved GPS targets directly onto the maximized tactical map with their
        /// index and short name (e.g. "01 PT-01", "02 TGP-PT-01").
        /// </summary>
        public static void DrawMapOverlay()
        {
            if (MfdMapShell.IsCorePanelOverridden("GPS")) return;
            if (!DynamicMap.mapMaximized || TgpPanel.IsActive || GameplayUI.GameIsPaused) return;
            EnsureLoaded();
            if (_waypoints.Count == 0) return;

            var map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.mapImage == null || map.mapDimension <= 1f) return;

            Rect clip = GetMapViewportRect(map);
            if (clip.width < 50f || clip.height < 50f) return;

            EnsureGuiResources();

            Transform mapImgTf = map.mapImage.transform;
            Vector3 mapOrigin = mapImgTf.position;
            float scale = (900f * mapImgTf.lossyScale.x) / map.mapDimension;
            float rotRad = mapImgTf.eulerAngles.z * Mathf.Deg2Rad;
            float cosR = Mathf.Cos(rotRad);
            float sinR = Mathf.Sin(rotRad);

            Color prev = GUI.color;
            Color amber = new Color(1f, 0.84f, 0.22f, 0.96f);
            Color activeGreen = new Color(0.32f, 1f, 0.56f, 0.98f);
            Color stripBg = new Color(0.02f, 0.04f, 0.05f, 0.72f);

            string activeSpiLabel = TgpPanel.HasDesignatedSpi ? TgpPanel.DesignatedSpiLabel : null;

            for (int i = 0; i < _waypoints.Count; i++)
            {
                var wp = _waypoints[i];
                float wx = wp.X * scale;
                float wz = wp.Z * scale;
                float rx = wx * cosR - wz * sinR;
                float ry = wx * sinR + wz * cosR;

                float sx = mapOrigin.x + rx;
                float sy = Screen.height - (mapOrigin.y + ry);

                if (sx < clip.x + 4f || sx > clip.xMax - 4f || sy < clip.y + 4f || sy > clip.yMax - 4f)
                    continue;

                bool isSpi = activeSpiLabel != null && string.Equals(activeSpiLabel, wp.Name, StringComparison.OrdinalIgnoreCase);
                Color col = isSpi ? activeGreen : amber;

                // Diamond marker
                GUI.color = col;
                Matrix4x4 m = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, new Vector2(sx, sy));
                GUI.DrawTexture(new Rect(sx - 5f, sy - 5f, 10f, 10f), _whiteTex);
                GUI.matrix = m;

                // Inner dark dot
                GUI.color = stripBg;
                GUI.DrawTexture(new Rect(sx - 2f, sy - 2f, 4f, 4f), _whiteTex);

                // Dark-backed label: "01 TGP-PT-01" or "01 PT-01"
                string tag = $"{i + 1:00} {wp.Name}";
                _labelContent.text = tag;
                Vector2 sz = _markerLabelStyle.CalcSize(_labelContent);
                float lx = sx + 8f;
                float ly = sy - sz.y * 0.5f;
                if (lx + sz.x + 6f > clip.xMax - 2f)
                    lx = sx - sz.x - 14f;

                Rect bgRect = new Rect(lx, ly, sz.x + 6f, sz.y + 2f);
                GUI.color = stripBg;
                GUI.DrawTexture(bgRect, _whiteTex);
                GUI.color = col;
                GUI.Label(new Rect(lx + 3f, ly + 1f, sz.x + 2f, sz.y), _labelContent, _markerLabelStyle);
            }

            GUI.color = prev;
        }

        private static Rect GetMapViewportRect(DynamicMap map)
        {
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
                    return new Rect(xMin, Screen.height - yMax, xMax - xMin, yMax - yMin);
                }
            }
            catch { }
            return Rect.zero;
        }

        private static void EnsureGuiResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_markerLabelStyle == null)
            {
                _markerLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = Color.white }
                };
            }
        }

        public static void Cleanup()
        {
            if (_activeRenameInput != null || _keyboardLocked)
            {
                _activeRenameInput = null;
                SetKeyboardLock(false);
            }
            if (_whiteTex != null)
            {
                UnityEngine.Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
        }

        private static string GetTooltip(string id)
        {
            if (id.StartsWith("tgt_")) return "Designate this GPS coordinate as active SPI (overrides any current target).";
            if (id.StartsWith("go_")) return "Center the map (or slew TGP if active) on this saved coordinate.";
            if (id.StartsWith("del_")) return "Delete this saved GPS target.";
            return id switch
            {
                "save_here" => "Save your aircraft's current position as a numbered GPS target.",
                "save_tgt" => "Save the active TGP SPI or selected map unit coordinates.",
                "clear_all" => "Remove all saved GPS targets.",
                "prev_pg" => "Show the previous page of saved GPS targets.",
                "next_pg" => "Show the next page of saved GPS targets.",
                _ => null
            };
        }

        private static void AddBtn(RectTransform parent, string id, string label, string preset, float x, float y, float w, float h, Action onClick)
        {
            var style = MfdTheme.GetControl(preset);
            var btn = MfdJsonFormRenderer.CreatePresetButton(parent, "Btn_GPS_" + id, label, style, false, out _, out _);
            PlaceTop((RectTransform)btn.transform, x, y, w, h);
            btn.onClick.AddListener(() => onClick?.Invoke());
            MfdTooltip.Attach(btn.gameObject, GetTooltip(id));
        }

        private static void PlaceTop(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }

    /// <summary>Prevent chat (T) from opening while typing a GPS target name.</summary>
    [HarmonyPatch(typeof(ChatBox), nameof(ChatBox.Open))]
    internal static class PatchChatBoxBlockDuringGpsRename
    {
        private static bool Prefix()
        {
            return !GpsPanel.IsRenaming;
        }
    }
}
