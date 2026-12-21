using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using TacticalMapMFD.Api;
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
    /// GPS MFD panel: save, list, slew/goto, and clear coordinate targets with JSON persistence.
    /// </summary>
    internal static class GpsPanel
    {
        private const int MaxVisibleRows = 7;

        private static readonly List<GpsWaypointData> _waypoints = new List<GpsWaypointData>();
        private static bool _loaded;
        private static int _pageOffset;
        private static MFDScreen _screen;
        private static RectTransform _listContainer;
        private static TextMeshProUGUI _statusLabel;
        private static float _innerWidth = 316f;
        private static bool _mapPickActive;
        private static Image _mapPickFrame;
        private static TextMeshProUGUI _mapPickLabel;
        private static MfdControlStyleSpec _mapPickStyle;

        public static bool IsMapPickActive => _mapPickActive && DynamicMap.mapMaximized;

        public static void CompleteMapPick(GlobalPosition gp)
        {
            _mapPickActive = false;
            AddTarget(gp, $"PT-{_waypoints.Count + 1:00}");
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

        public static void AddTarget(GlobalPosition pos, string label = null)
        {
            EnsureLoaded();
            Vector3 v = pos.AsVector3();
            string name = string.IsNullOrWhiteSpace(label) ? $"WP-{_waypoints.Count + 1:00}" : label.Trim().ToUpperInvariant();
            if (name.Length > 10) name = name.Substring(0, 10);

            _waypoints.Add(new GpsWaypointData { Name = name, X = v.x, Y = v.y, Z = v.z });
            SaveStore();
            RebuildList();
        }

        public static void ClearAll()
        {
            EnsureLoaded();
            _waypoints.Clear();
            _pageOffset = 0;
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
                    AddTarget(ac.GlobalPosition(), $"AC-{_waypoints.Count + 1:00}");
            });
            AddBtn(panel, "save_tgt", "SAVE TGT", "laser", pad + halfW + 6f, y, halfW, 24f, SaveCurrentTarget);
            y -= 30f;

            _mapPickStyle = MfdTheme.GetControl("hud_follow");
            var pickBtn = MfdJsonFormRenderer.CreatePresetButton(panel, "Btn_GPS_map_pick", "MAP PICK", _mapPickStyle, false, out _mapPickFrame, out _mapPickLabel);
            PlaceTop((RectTransform)pickBtn.transform, pad, y, halfW, 24f);
            pickBtn.onClick.AddListener(() =>
            {
                _mapPickActive = !_mapPickActive;
                MfdTooltip.Attach(pickBtn.gameObject, "Arm map pick mode: click any location on the map to save its coordinates.");
            RefreshMapPickButton();
            });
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
                AddTarget(tgpPos, $"TGP-{_waypoints.Count + 1:00}");
                return;
            }

            var map = SceneSingleton<DynamicMap>.i;
            if (map != null && map.selectedIcons != null && map.selectedIcons.Count > 0)
            {
                if (map.selectedIcons[0] is UnitMapIcon umi && umi.unit != null)
                {
                    AddTarget(umi.unit.GlobalPosition(), umi.unit.unitName);
                    return;
                }
            }

            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
                AddTarget(ac.GlobalPosition(), $"WP-{_waypoints.Count + 1:00}");
        }

        private static void RebuildList()
        {
            if (_listContainer == null) return;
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

                string label = $"{idx + 1:00} {wp.Name} ({wp.X / 1000f:F1},{wp.Z / 1000f:F1})";
                var txt = MfdUi.NativeLabel(rowRt, $"RowTxt_{idx}", label, 9.5f, FontStyles.Normal, TextAlignmentOptions.Left, MfdTheme.Ink);
                PlaceTop(txt.rectTransform, 6f, 0f, w - 122f, rowH);

                // TGT (designate GPS coordinate as SPI target — even without a Unit)
                AddBtn(_listContainer, $"tgt_{idx}", "TGT", "laser", w - 114f, y, 38f, rowH, () =>
                {
                    GlobalPosition gp = new GlobalPosition(wp.X, wp.Y, wp.Z);
                    TgpPanel.SetDesignatedSpi(gp, wp.Name);
                    if (TgpPanel.IsActive)
                        TgpPanel.SlewToGlobalPosition(gp);
                    else
                        SceneSingleton<DynamicMap>.i?.SetMapTarget(gp);
                });

                // GOTO / SLEW
                AddBtn(_listContainer, $"go_{idx}", "GO", "map_toggle", w - 72f, y, 34f, rowH, () =>
                {
                    GlobalPosition gp = new GlobalPosition(wp.X, wp.Y, wp.Z);
                    if (TgpPanel.IsActive)
                        TgpPanel.SlewToGlobalPosition(gp);
                    else
                        SceneSingleton<DynamicMap>.i?.SetMapTarget(gp);
                });

                // DEL
                AddBtn(_listContainer, $"del_{idx}", "X", "clear_targets", w - 34f, y, 34f, rowH, () =>
                {
                    if (idx >= 0 && idx < _waypoints.Count)
                    {
                        _waypoints.RemoveAt(idx);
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

        private static string GetTooltip(string id)
        {
            if (id.StartsWith("tgt_")) return "Designate this GPS coordinate as active SPI for laser/optical munitions.";
            if (id.StartsWith("go_")) return "Center the map (or slew TGP if active) on this saved coordinate.";
            if (id.StartsWith("del_")) return "Delete this saved GPS target.";
            return id switch
            {
                "save_here" => "Save your aircraft's current position as a GPS target.",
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
}
