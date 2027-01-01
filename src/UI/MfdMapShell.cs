using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TacticalMapMFD.Api;
using TacticalMapMFD.Compat;
using TacticalMapMFD.Core;
using TacticalMapMFD.Features;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.UI
{
    /// <summary>
    /// Clones Nuclear Option's native UI objects and drives ALL mod UI controls through the unified
    /// JSON form standard (<see cref="MfdJsonFormRenderer"/> + <see cref="MfdTheme"/>):
    ///   - TGT panel:   'BOX' toggle button in the empty slot between ENEMY and LASER (JSON-defined, 'laser' preset).
    ///   - MAP panel:   'TERRAIN' (VAN/CARTO/NIGHT/HI-CON) &amp; 'MAP MOD' (BASE FIX/ALL BASES) (JSON-defined, 'map_toggle' preset).
    ///   - HUD panel:   'LDG GUIDE' toggle inside an expanded HUD OPTIONS panel (JSON-defined, 'hud_toggle' preset).
    ///   - TEST panel:  new cloned PALA MFDScreen (vertically centered, native background) with JSON Select + 3 Buttons
    ///                  ('laser' preset, 'reset_filter' preset, and 'default' preset).
    /// </summary>
    internal static class MfdMapShell
    {
        private static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> LeftButtonsRef =
            AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("leftButtons");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> RightButtonsRef =
            AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("rightButtons");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> LeftScreensRef =
            AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("leftScreens");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> RightScreensRef =
            AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("rightScreens");

        private sealed class ClonedMfdEntry
        {
            public string Id;
            public string ShortName;
            public bool IsLeft;
            public int SlotIndex;
            public Button Button;
            public MFDScreen Screen;
            public MfdPageRegistration ExternalPage;
        }

        private static VirtualMFD _mfd;
        private static bool _needsInstall;
        private static bool _tgtInjected;
        private static bool _mapInjected;
        private static bool _hudInjected;
        private static bool _eventsSubscribed;
        private static float _nextRefreshTime;
        private static bool _nextSlotIsLeft = true;

        private static readonly Dictionary<string, ClonedMfdEntry> _entries = new Dictionary<string, ClonedMfdEntry>();
        private static readonly HashSet<Button> _hookedButtons = new HashSet<Button>();
        private static readonly Dictionary<string, MfdRenderedControl> _controls = new Dictionary<string, MfdRenderedControl>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _overriddenCorePanels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // ==================== JSON DEFINITIONS FOR ALL MOD UI ====================

        private const string TgtBoxJson = @"{
            ""formId"": ""tacticalmap.tgt"",
            ""target"": ""tgt"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""box"", ""type"": ""toggle"", ""label"": ""BOX"", ""stylePreset"": ""laser"", ""onClick"": ""toggle_region_select"", ""onDraw"": ""draw_box"" }
            ]
        }";

        private const string MapTerrainJson = @"{
            ""formId"": ""tacticalmap.map.terrain"",
            ""target"": ""map"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""terrain_van"",    ""type"": ""toggle"", ""label"": ""VAN"",    ""stylePreset"": ""map_toggle"", ""onClick"": ""set_terrain"", ""payload"": ""Vanilla"" },
                { ""id"": ""terrain_carto"",  ""type"": ""toggle"", ""label"": ""CARTO"",  ""stylePreset"": ""map_toggle"", ""onClick"": ""set_terrain"", ""payload"": ""TacticalCartographic"" },
                { ""id"": ""terrain_night"",  ""type"": ""toggle"", ""label"": ""NIGHT"",  ""stylePreset"": ""map_toggle"", ""onClick"": ""set_terrain"", ""payload"": ""NightMfd"" },
                { ""id"": ""terrain_hicon"",  ""type"": ""toggle"", ""label"": ""HI-CON"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_terrain"", ""payload"": ""HighContrast"" }
            ]
        }";

        private const string MapModJson = @"{
            ""formId"": ""tacticalmap.map.mod"",
            ""target"": ""map"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""base_fix"",  ""type"": ""toggle"", ""label"": ""BASE FIX"",  ""stylePreset"": ""map_toggle"", ""onClick"": ""toggle_base_fix"" },
                { ""id"": ""all_bases"", ""type"": ""toggle"", ""label"": ""ALL BASES"", ""stylePreset"": ""map_toggle"", ""onClick"": ""toggle_all_bases"" }
            ]
        }";

        private const string HudAltUnitsJson = @"{
            ""formId"": ""tacticalmap.hud.alt"",
            ""target"": ""hud"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""alt_m"",  ""type"": ""toggle"", ""label"": ""M"",  ""stylePreset"": ""map_toggle"", ""onClick"": ""set_alt_unit"", ""payload"": ""Meters"" },
                { ""id"": ""alt_ft"", ""type"": ""toggle"", ""label"": ""FT"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_alt_unit"", ""payload"": ""Feet"" }
            ]
        }";

        private const string HudDistUnitsJson = @"{
            ""formId"": ""tacticalmap.hud.dist"",
            ""target"": ""hud"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""dist_km"", ""type"": ""toggle"", ""label"": ""KM"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_dist_unit"", ""payload"": ""Kilometers"" },
                { ""id"": ""dist_nm"", ""type"": ""toggle"", ""label"": ""NM"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_dist_unit"", ""payload"": ""NauticalMiles"" },
                { ""id"": ""dist_mi"", ""type"": ""toggle"", ""label"": ""MI"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_dist_unit"", ""payload"": ""Miles"" }
            ]
        }";

        private const string HudSpeedUnitsJson = @"{
            ""formId"": ""tacticalmap.hud.spd"",
            ""target"": ""hud"",
            ""clearContainer"": true,
            ""fields"": [
                { ""id"": ""spd_kph"", ""type"": ""toggle"", ""label"": ""KPH"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_spd_unit"", ""payload"": ""Kph"" },
                { ""id"": ""spd_kt"",  ""type"": ""toggle"", ""label"": ""KT"",  ""stylePreset"": ""map_toggle"", ""onClick"": ""set_spd_unit"", ""payload"": ""Knots"" },
                { ""id"": ""spd_mph"", ""type"": ""toggle"", ""label"": ""MPH"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_spd_unit"", ""payload"": ""Mph"" },
                { ""id"": ""spd_ms"",  ""type"": ""toggle"", ""label"": ""M/S"", ""stylePreset"": ""map_toggle"", ""onClick"": ""set_spd_unit"", ""payload"": ""MetersPerSecond"" }
            ]
        }";



        internal static void OnVirtualMfdReady(VirtualMFD mfd)
        {
            if (mfd == null) return;
            if (_mfd != mfd)
            {
                CleanupEntries();
                _mfd = mfd;
                MfdTheme.ResetCaptureFlags();
            }
            _needsInstall = true;
            TacticalMapApi.OnRegistrationsChanged -= OnApiChanged;
            TacticalMapApi.OnRegistrationsChanged += OnApiChanged;
            EnsureEventSubscription();
        }

        private static void EnsureEventSubscription()
        {
            if (_eventsSubscribed) return;
            _eventsSubscribed = true;
            TacticalMapApi.OnFormEvent += HandleFormEvent;
        }

        private static void HandleFormEvent(MfdFormEvent evt)
        {
            if (evt.EventType != "onClick" && evt.EventType != "onChange") return;

            switch (evt.EventName)
            {
                case "toggle_region_select":
                    Plugin.Cfg.EnableRegionSelect.Value = !Plugin.Cfg.EnableRegionSelect.Value;
                    RefreshInjectedStates();
                    break;

                case "set_terrain":
                    if (Enum.TryParse(evt.Payload, true, out TerrainPreset preset))
                    {
                        Plugin.Cfg.TerrainMode.Value = preset;
                        RefreshInjectedStates();
                    }
                    break;

                case "toggle_base_fix":
                    Plugin.Cfg.FixBaseSelectionConflict.Value = !Plugin.Cfg.FixBaseSelectionConflict.Value;
                    RefreshInjectedStates();
                    break;

                case "toggle_all_bases":
                    Plugin.Cfg.ShowAllFactionBases.Value = !Plugin.Cfg.ShowAllFactionBases.Value;
                    MapAirbasesFeature.ApplyToLiveMap();
                    RefreshInjectedStates();
                    break;

                case "set_alt_unit":
                    if (Enum.TryParse(evt.Payload, true, out HudAltitudeUnit altU))
                    {
                        Plugin.Cfg.AltitudeUnit.Value = altU;
                        HudUnitPatch.AltitudeUnit = altU;
                        Plugin.Instance?.Config?.Save();
                        RefreshInjectedStates();
                    }
                    break;

                case "set_dist_unit":
                    if (Enum.TryParse(evt.Payload, true, out HudDistanceUnit distU))
                    {
                        Plugin.Cfg.DistanceUnit.Value = distU;
                        HudUnitPatch.DistanceUnit = distU;
                        Plugin.Instance?.Config?.Save();
                        RefreshInjectedStates();
                    }
                    break;

                case "set_spd_unit":
                    if (Enum.TryParse(evt.Payload, true, out HudSpeedUnit spdU))
                    {
                        Plugin.Cfg.SpeedUnit.Value = spdU;
                        HudUnitPatch.SpeedUnit = spdU;
                        Plugin.Instance?.Config?.Save();
                        RefreshInjectedStates();
                    }
                    break;
            }
        }

        private static readonly string[] DefaultCorePanelOrder = { "WPN", "TGP", "GPS", "NAV" };

        internal static bool IsCorePanelOverridden(string coreKey)
        {
            return !string.IsNullOrEmpty(coreKey) && _overriddenCorePanels.Contains(coreKey);
        }

        private static void RefreshOverriddenCorePanels()
        {
            _overriddenCorePanels.Clear();
            foreach (var page in TacticalMapApi.RegisteredPages)
            {
                if (page == null) continue;
                foreach (string coreKey in DefaultCorePanelOrder)
                {
                    if (string.Equals(page.TabLabel?.Trim(), coreKey, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(page.Id?.Trim(), coreKey, StringComparison.OrdinalIgnoreCase))
                    {
                        _overriddenCorePanels.Add(coreKey);
                    }
                }
            }
        }

        private static void OnApiChanged()
        {
            var prev = new HashSet<string>(_overriddenCorePanels, StringComparer.OrdinalIgnoreCase);
            RefreshOverriddenCorePanels();
            bool overrideChanged = !prev.SetEquals(_overriddenCorePanels);
            if (overrideChanged && _entries.Count > 0)
                RequestPanelReinstall();
            else
                _needsInstall = true;
        }

        internal static void RequestImmediateRefresh() => _nextRefreshTime = 0f;

        internal static void RequestPanelReinstall()
        {
            CleanupEntries();
            _needsInstall = true;
            _nextRefreshTime = 0f;
        }

        private static List<string> ParseCorePanelOrder()
        {
            var result = new List<string>(DefaultCorePanelOrder.Length);
            string raw = Plugin.Cfg?.PanelOrder?.Value;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var parts = raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    string key = p.Trim().ToUpperInvariant();
                    if (Array.IndexOf(DefaultCorePanelOrder, key) >= 0 && !result.Contains(key))
                        result.Add(key);
                }
            }
            foreach (var fallback in DefaultCorePanelOrder)
            {
                if (!result.Contains(fallback))
                    result.Add(fallback);
            }
            return result;
        }

        internal static bool RenderJsonIntoContainer(RectTransform container, string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            MfdTheme.CaptureFromLiveUi(_mfd);

            if (container == null)
            {
                var def = MfdJsonFormParser.Parse(json);
                if (def == null || string.IsNullOrEmpty(def.target)) return false;
                if (_entries.TryGetValue(def.target, out var e) && e.Screen?.displayPanel != null)
                    container = e.Screen.displayPanel.transform as RectTransform;
            }

            if (container == null) return false;
            return MfdJsonFormRenderer.Render(container, json);
        }

        public static void OpenPageById(string pageId)
        {
            if (_mfd == null || string.IsNullOrEmpty(pageId)) return;
            if (!_entries.TryGetValue(pageId, out var entry) || entry.Button == null) return;

            if (entry.IsLeft) _mfd.PressLeftButton(entry.Button);
            else _mfd.PressRightButton(entry.Button);
            _nextRefreshTime = 0f;
        }

        public static void LateUpdate()
        {
            if (!DynamicMap.mapMaximized || GameplayUI.GameIsPaused || GameManager.gameState == GameState.Editor)
                return;

            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;

            EnsureMapVisible(map);

            if (_mfd == null)
            {
                var found = UnityEngine.Object.FindFirstObjectByType<VirtualMFD>(FindObjectsInactive.Include);
                if (found != null) OnVirtualMfdReady(found);
            }

            EnsureEventSubscription();
            MfdTheme.CaptureFromLiveUi(_mfd);

            // Inject JSON-driven controls into TGT, MAP, and HUD once each singleton is ready
            if (!_tgtInjected) TryInjectTgtBoxButton();
            if (!_mapInjected) TryInjectMapOptionsButtons();
            if (!_hudInjected) TryInjectHudUnitsRow();
            // LDG GUIDE removed from HUD OPTIONS; controlled from NAV panel

            if (_mfd != null && _needsInstall && MfdTheme.HasCapturedTargetSelector)
            {
                _needsInstall = false;
                RefreshOverriddenCorePanels();

                // 1. TacticalMapMFD's own panels in user-configured F1 order (after vanilla, before compatibility panels)
                // Skip any core panel overridden by a patched compatibility mod (e.g., Short Final registering 'NAV').
                foreach (string panelKey in ParseCorePanelOrder())
                {
                    if (IsCorePanelOverridden(panelKey))
                    {
                        Plugin.Log?.LogInfo($"[{panelKey}] Disabled built-in '{panelKey}' panel and features (overridden by compatibility mod).");
                        continue;
                    }

                    switch (panelKey)
                    {
                        case "WPN":
                            InstallWpnPanel(_mfd);
                            break;
                        case "TGP":
                            InstallClonedPalaPanel(_mfd, "tgp", "TGP", "TacticalMapMFD_TgpScreen", TgpPanel.Build, "[TGP]");
                            break;
                        case "GPS":
                            InstallClonedPalaPanel(_mfd, "gps", "GPS", "TacticalMapMFD_GpsScreen", GpsPanel.Build, "[GPS]");
                            break;
                        case "NAV":
                            InstallClonedPalaPanel(_mfd, "nav", "NAV", "TacticalMapMFD_NavScreen", NavPanel.Build, "[NAV]");
                            break;
                    }
                }

                // 2. Compatibility & external API panels (always last)
                InstallAutopilotCompatPanel(_mfd);
                if (TemplateCompat.Enabled)
                    InstallTemplateCompatPanel(_mfd);
                InstallExternalPages(_mfd);
            }

            TemplateCompat.LateUpdate();
            NoAutopilotCompat.LateUpdate();

            if (Time.unscaledTime >= _nextRefreshTime)
            {
                _nextRefreshTime = Time.unscaledTime + 0.25f;
                RefreshInjectedStates();
                TerrainPalette.EnsureApplied(map);
            }
        }

        private static float _nextMapVisLogTime;

        /// <summary>
        /// Self-healing guard: if F1 / Configuration Manager or a camera switch leaves
        /// DynamicMap invisible while DynamicMap.mapMaximized is still true, restore the
        /// canvas/background/image visibility immediately and log the culprit once.
        /// </summary>
        private static void EnsureMapVisible(DynamicMap map)
        {
            bool logNow = Time.unscaledTime >= _nextMapVisLogTime;
            bool restored = false;

            if (!map.gameObject.activeSelf)
            {
                map.gameObject.SetActive(true);
                restored = true;
                if (logNow) Plugin.Log?.LogWarning("[Map] Restored DynamicMap.gameObject.activeSelf while mapMaximized was true.");
            }
            if (map.maximizedMapCanvas != null)
            {
                if (!map.maximizedMapCanvas.gameObject.activeSelf)
                {
                    map.maximizedMapCanvas.gameObject.SetActive(true);
                    restored = true;
                    if (logNow) Plugin.Log?.LogWarning("[Map] Restored maximizedMapCanvas.gameObject.activeSelf while mapMaximized was true.");
                }
                if (!map.maximizedMapCanvas.enabled)
                {
                    map.maximizedMapCanvas.enabled = true;
                    restored = true;
                    if (logNow) Plugin.Log?.LogWarning("[Map] Restored maximizedMapCanvas.enabled while mapMaximized was true.");
                }
            }
            if (map.mapBackground != null && !map.mapBackground.enabled)
            {
                map.mapBackground.enabled = true;
                restored = true;
                if (logNow) Plugin.Log?.LogWarning("[Map] Restored mapBackground.enabled while mapMaximized was true.");
            }
            if (map.mapImage != null)
            {
                if (!map.mapImage.activeSelf)
                {
                    map.mapImage.SetActive(true);
                    restored = true;
                    if (logNow) Plugin.Log?.LogWarning("[Map] Restored mapImage.activeSelf while mapMaximized was true.");
                }
                var img = map.mapImage.GetComponent<Image>();
                if (img != null)
                {
                    if (!img.enabled)
                    {
                        img.enabled = true;
                        restored = true;
                        if (logNow) Plugin.Log?.LogWarning("[Map] Restored mapImage Image.enabled while mapMaximized was true.");
                    }
                    if (img.color.a < 0.05f)
                    {
                        var c = img.color;
                        c.a = 1f;
                        img.color = c;
                        restored = true;
                        if (logNow) Plugin.Log?.LogWarning("[Map] Restored mapImage Image.color.a while mapMaximized was true.");
                    }
                }
            }

            if (restored && logNow)
                _nextMapVisLogTime = Time.unscaledTime + 5f;
        }

        // ==================== 1. TGT PANEL: 'BOX' (JSON-DRIVEN) ====================
        private static void TryInjectTgtBoxButton()
        {
            var tls = SceneSingleton<TargetListSelector>.i;
            if (tls == null || tls.toggleLaser == null || tls.toggleFactionItems == null || tls.toggleFactionItems.Count < 2)
                return;

            Transform parent = tls.toggleLaser.transform.parent;
            if (parent == null) return;

            if (parent.Find("TacticalMapMFD_BoxToggle") != null)
            {
                _tgtInjected = true;
                return;
            }

            MfdTheme.CaptureFromLiveUi(_mfd);

            // Host container exactly between ENEMY and LASER
            var hostGo = new GameObject("TacticalMapMFD_BoxToggle", typeof(RectTransform));
            hostGo.layer = parent.gameObject.layer;
            hostGo.transform.SetParent(parent, false);

            var enemyRt = tls.toggleFactionItems[tls.toggleFactionItems.Count - 1].transform as RectTransform;
            var laserRt = tls.toggleLaser.transform as RectTransform;
            var hostRt = (RectTransform)hostGo.transform;
            if (enemyRt != null && laserRt != null)
            {
                hostRt.anchorMin = laserRt.anchorMin;
                hostRt.anchorMax = laserRt.anchorMax;
                hostRt.pivot = laserRt.pivot;
                hostRt.sizeDelta = laserRt.sizeDelta;
                hostRt.anchoredPosition = (enemyRt.anchoredPosition + laserRt.anchoredPosition) * 0.5f;
                hostGo.transform.SetSiblingIndex(tls.toggleLaser.transform.GetSiblingIndex());
            }

            var style = MfdTheme.GetControl("laser");
            var def = MfdJsonFormParser.Parse(TgtBoxJson);
            if (def?.fields != null && def.fields.Length > 0)
            {
                var f = def.fields[0];
                var btn = MfdJsonFormRenderer.CreatePresetButton(hostRt, "Btn_BOX", f.label, style, Plugin.Cfg.EnableRegionSelect.Value, out Image frameImg, out TextMeshProUGUI tmp);
                var brt = (RectTransform)btn.transform;
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                btn.onClick.AddListener(() => TacticalMapApi.NotifyFormEvent(def.formId, f.id, "onClick", f.onClick, (!Plugin.Cfg.EnableRegionSelect.Value).ToString()));
                MfdTooltip.Attach(btn.gameObject, "Toggle ALT+drag rectangular box selection on the map.");

                _controls["box"] = new MfdRenderedControl { Id = "box", StylePreset = f.stylePreset, FrameImage = frameImg, Label = tmp, Style = style };
            }

            _tgtInjected = true;
            Plugin.Log?.LogInfo("[UI] Injected JSON-driven 'BOX' toggle into TGT panel (preset: laser).");
        }

        // ==================== 2. MAP PANEL: 'TERRAIN' & 'MAP MOD' (JSON-DRIVEN) ====================
        private static void TryInjectMapOptionsButtons()
        {
            var mapOpts = SceneSingleton<MapOptions>.i;
            if (mapOpts == null || mapOpts.screen == null || mapOpts.screen.displayPanel == null)
                return;

            Transform panel = mapOpts.screen.displayPanel.transform;
            if (panel.Find("TacticalMapMFD_TerrainSection") != null)
            {
                _mapInjected = true;
                return;
            }

            MfdTheme.CaptureFromLiveUi(_mfd);
            if (!MfdTheme.HasCapturedMapOptions) return;

            BuildMapJsonRow(panel, "TacticalMapMFD_TerrainSection", "TERRAIN", 86f, MapTerrainJson);
            BuildMapJsonRow(panel, "TacticalMapMFD_ModSection", "MAP MOD", 26f, MapModJson);

            _mapInjected = true;
            Plugin.Log?.LogInfo("[UI] Injected JSON-driven TERRAIN & MAP MOD rows into MAP OPTIONS.");
        }

        private static void BuildMapJsonRow(Transform panel, string sectionName, string labelText, float bottomOffset, string json)
        {
            var go = new GameObject(sectionName, typeof(RectTransform));
            go.layer = panel.gameObject.layer;
            go.transform.SetParent(panel, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, bottomOffset);
            rt.sizeDelta = new Vector2(-14f, sectionName.StartsWith("TacticalMapMFD_Hud", StringComparison.Ordinal) ? 30f : 48f);

            var bg = go.AddComponent<Image>();
            bg.sprite = MfdTheme.ButtonFillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.55f);
            bg.raycastTarget = false;

            var fGo = new GameObject("Frame", typeof(RectTransform));
            fGo.layer = panel.gameObject.layer;
            fGo.transform.SetParent(rt, false);
            var frt = (RectTransform)fGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fImg = fGo.AddComponent<Image>();
            fImg.sprite = MfdTheme.ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = MfdTheme.SectionBorder;
            fImg.raycastTarget = false;

            var lblGo = new GameObject("Label", typeof(RectTransform));
            lblGo.layer = panel.gameObject.layer;
            lblGo.transform.SetParent(rt, false);
            var lbl = lblGo.AddComponent<TextMeshProUGUI>();
            MfdTheme.Panel.SectionLabelText.ApplyTo(lbl, MfdTheme.Panel.BorderColor);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 8f;
            lbl.fontSizeMax = 13f;
            lbl.text = labelText;
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            lbl.raycastTarget = false;
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(12f, 0f);
            lrt.sizeDelta = new Vector2(102f, 0f);

            var def = MfdJsonFormParser.Parse(json);
            if (def?.fields == null || def.fields.Length == 0)
            {
                Plugin.Log?.LogError($"[UI] Failed to parse MAP JSON row '{sectionName}'.");
                return;
            }

            float leftArea = 120f;
            float rightPad = 8f;
            float gap = 5f;
            float avail = Mathf.Max(160f, rt.rect.width > 120f ? rt.rect.width - leftArea - rightPad : 244f);
            int count = def.fields.Length;
            float w = (avail - gap * (count - 1)) / count;

            for (int i = 0; i < count; i++)
            {
                var f = def.fields[i];
                var style = MfdTheme.GetControl(f.stylePreset);
                var btn = MfdJsonFormRenderer.CreatePresetButton(rt, "Btn_" + f.id, f.label, style, false, out Image frameImg, out TextMeshProUGUI tmp);
                var brt = (RectTransform)btn.transform;
                brt.anchorMin = new Vector2(0f, 0.5f);
                brt.anchorMax = new Vector2(0f, 0.5f);
                brt.pivot = new Vector2(0f, 0.5f);
                brt.anchoredPosition = new Vector2(leftArea + i * (w + gap), 0f);
                brt.sizeDelta = new Vector2(w, sectionName.StartsWith("TacticalMapMFD_Hud", StringComparison.Ordinal) ? 22f : 30f);

                var captured = f;
                btn.onClick.AddListener(() => TacticalMapApi.NotifyFormEvent(def.formId, captured.id, "onClick", captured.onClick, captured.label, captured.payload));
                string tip = captured.id switch
                {
                    "terrain_van" => "Use default vanilla tactical map terrain colors.",
                    "terrain_carto" => "Apply high-readability cartographic terrain palette.",
                    "terrain_night" => "Apply low-glare night MFD terrain palette.",
                    "terrain_hicon" => "Apply high-contrast terrain palette.",
                    "base_fix" => "Prevent airbase clicks from accidentally targeting units inside the base.",
                    "all_bases" => "Show non-friendly bases on the tactical map and NAV switcher.",
                    "alt_m" => "Display altitude in meters (m).",
                    "alt_ft" => "Display altitude in feet (ft).",
                    "dist_km" => "Display distance/range in kilometers and meters (km / m).",
                    "dist_nm" => "Display distance/range in nautical miles and yards (nm / yd).",
                    "dist_mi" => "Display distance/range in statute miles and feet (mi / ft).",
                    "spd_kph" => "Display speed in kilometers per hour (km/h).",
                    "spd_kt" => "Display speed in knots (kt).",
                    "spd_mph" => "Display speed in miles per hour (mph).",
                    "spd_ms" => "Display speed in meters per second (m/s).",
                    _ => null
                };
                MfdTooltip.Attach(btn.gameObject, tip);
                _controls[f.id] = new MfdRenderedControl { Id = f.id, StylePreset = f.stylePreset, FrameImage = frameImg, Label = tmp, Style = style };
            }
        }

        // ==================== 3. HUD PANEL: 'UNITS' (METRIC / IMPERIAL) ====================
        private static void TryInjectHudUnitsRow()
        {
            var hudOpts = SceneSingleton<HUDOptions>.i;
            if (hudOpts == null || hudOpts.screen == null || hudOpts.screen.displayPanel == null)
                return;

            Transform panel = hudOpts.screen.displayPanel.transform;
            if (panel.Find("TacticalMapMFD_HudAltSection") != null)
            {
                _hudInjected = true;
                return;
            }

            MfdTheme.CaptureFromLiveUi(_mfd);
            if (!MfdTheme.HasCapturedMapOptions) return;

            // Extend HUD OPTIONS downward so ALT / DIST / SPEED sit cleanly below SHIPS with zero overlap
            var panelRt = panel as RectTransform;
            if (panelRt != null)
            {
                const float extraHeight = 112f; // 3 * 30f rows + 2 * 4f gaps + 14f padding
                if (Mathf.Approximately(panelRt.anchorMin.y, panelRt.anchorMax.y))
                {
                    float oldPivotY = panelRt.pivot.y;
                    panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, panelRt.sizeDelta.y + extraHeight);
                    // Keep the top edge (HUD OPTIONS title) anchored at the same vertical position
                    float shiftY = -extraHeight * (1f - oldPivotY);
                    panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, panelRt.anchoredPosition.y + shiftY);
                }
                else
                {
                    panelRt.offsetMin = new Vector2(panelRt.offsetMin.x, panelRt.offsetMin.y - extraHeight);
                }
            }

            BuildMapJsonRow(panel, "TacticalMapMFD_HudAltSection", "ALT", 78f, HudAltUnitsJson);
            BuildMapJsonRow(panel, "TacticalMapMFD_HudDistSection", "DIST", 44f, HudDistUnitsJson);
            BuildMapJsonRow(panel, "TacticalMapMFD_HudSpdSection", "SPEED", 10f, HudSpeedUnitsJson);
            _hudInjected = true;
            Plugin.Log?.LogInfo("[UI] Injected ALT / DIST / SPEED unit selector rows into HUD OPTIONS.");
        }

        // ==================== 4. CLONED PALA PANELS (TEMPLATE / AP / WPN) ====================
        private static void InstallTemplateCompatPanel(VirtualMFD mfd)
        {
            if (!TemplateCompat.Enabled) return;
            InstallClonedPalaPanel(mfd, TemplateCompat.PageId, TemplateCompat.TabLabel, "TacticalMapMFD_Template_Panel", TemplateCompat.BuildTemplatePanel, "[Compat]");
        }

        private static void InstallAutopilotCompatPanel(VirtualMFD mfd)
        {
            if (!NoAutopilotCompat.IsAvailable) return;
            InstallClonedPalaPanel(mfd, NoAutopilotCompat.PageId, NoAutopilotCompat.TabLabel, "TacticalMapMFD_AP_Panel", NoAutopilotCompat.BuildApPanel, "[Compat]");
        }

        private static void InstallWpnPanel(VirtualMFD mfd)
        {
            InstallClonedPalaPanel(mfd, WpnPanel.PageId, WpnPanel.TabLabel, "TacticalMapMFD_WPN_Panel", WpnPanel.BuildPanel, "[WPN]");
        }

        private static void InstallClonedPalaPanel(VirtualMFD mfd, string pageId, string tabLabel, string goName, Action<MFDScreen> buildAction, string logTag)
        {
            if (_entries.ContainsKey(pageId)) return;

            var leftBtns = LeftButtonsRef(mfd);
            var rightBtns = RightButtonsRef(mfd);
            var leftScreens = LeftScreensRef(mfd);
            var rightScreens = RightScreensRef(mfd);
            if (leftBtns == null || rightBtns == null || leftScreens == null || rightScreens == null) return;

            bool palaOnLeft = true;
            MFDScreen palaScreen = leftScreens.FirstOrDefault(s => s != null && string.Equals(s.shortName, "PALA", StringComparison.OrdinalIgnoreCase));
            if (palaScreen == null)
            {
                palaOnLeft = false;
                palaScreen = rightScreens.FirstOrDefault(s => s != null && string.Equals(s.shortName, "PALA", StringComparison.OrdinalIgnoreCase));
            }
            if (palaScreen == null) return;

            int slot = FindNextAlternatingFreeSlot(leftBtns, leftScreens, rightBtns, rightScreens, out bool isLeft);
            if (slot < 0)
            {
                Plugin.Log?.LogWarning($"{logTag} No free VirtualMFD bezel slot available for '{tabLabel}' panel.");
                return;
            }

            List<Button> btns = isLeft ? leftBtns : rightBtns;
            List<MFDScreen> screens = isLeft ? leftScreens : rightScreens;
            Button btn = btns[slot];

            GameObject cloneGo = UnityEngine.Object.Instantiate(palaScreen.gameObject, palaScreen.transform.parent);
            cloneGo.name = goName;

            var clonedScreen = cloneGo.GetComponent<MFDScreen>();
            if (clonedScreen == null)
            {
                UnityEngine.Object.Destroy(cloneGo);
                return;
            }

            clonedScreen.virtualMFD = mfd;
            clonedScreen.shortName = tabLabel;
            var btnTmp = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (btnTmp != null) clonedScreen.label = btnTmp;

            Image btnHighlight = FindButtonHighlightImage(btn, palaScreen.highlight);
            if (btnHighlight != null) clonedScreen.highlight = btnHighlight;

            buildAction?.Invoke(clonedScreen);

            // Enforce panel side relative to its bezel button:
            //   left button  -> panel grows LEFT  (pivot.x = 1, drawn left of left bezel)
            //   right button -> panel grows RIGHT (pivot.x = 0, drawn right of right bezel)
            if (clonedScreen.displayPanel != null)
            {
                var dp = clonedScreen.displayPanel.transform as RectTransform;
                MFDScreen vanillaRef = screens.FirstOrDefault(s => s != null && s != clonedScreen && !s.name.StartsWith("TacticalMapMFD_") && s.displayPanel != null);
                if (vanillaRef != null && clonedScreen.transform.parent != vanillaRef.transform.parent)
                    clonedScreen.transform.SetParent(vanillaRef.transform.parent, false);

                if (dp != null)
                {
                    float targetAnchorX = isLeft ? 0f : 1f;
                    float targetPivotX = isLeft ? 1f : 0f;
                    float sideGap = isLeft ? -12f : 12f;
                    var refRt = vanillaRef != null ? vanillaRef.displayPanel.transform as RectTransform : null;
                    if (refRt != null && isLeft != palaOnLeft)
                    {
                        dp.anchorMin = new Vector2(targetAnchorX, dp.anchorMin.y);
                        dp.anchorMax = new Vector2(targetAnchorX, dp.anchorMax.y);
                        dp.pivot = new Vector2(targetPivotX, dp.pivot.y);
                        dp.anchoredPosition = new Vector2(Mathf.Abs(refRt.anchoredPosition.x) * (isLeft ? -1f : 1f) + sideGap, dp.anchoredPosition.y);
                    }
                    else if (isLeft != palaOnLeft)
                    {
                        dp.anchorMin = new Vector2(targetAnchorX, dp.anchorMin.y);
                        dp.anchorMax = new Vector2(targetAnchorX, dp.anchorMax.y);
                        dp.pivot = new Vector2(targetPivotX, dp.pivot.y);
                        dp.anchoredPosition = new Vector2(isLeft ? -Mathf.Abs(dp.anchoredPosition.x) : Mathf.Abs(dp.anchoredPosition.x), dp.anchoredPosition.y);
                    }
                    clonedScreen.transform.SetAsLastSibling();
                }
            }

            while (screens.Count <= slot) screens.Add(null);
            screens[slot] = clonedScreen;

            if (btn.onClick.GetPersistentEventCount() == 0 && _hookedButtons.Add(btn))
            {
                Button capturedBtn = btn;
                bool capturedLeft = isLeft;
                capturedBtn.onClick.AddListener(() =>
                {
                    if (capturedLeft) mfd.PressLeftButton(capturedBtn);
                    else mfd.PressRightButton(capturedBtn);
                });
            }

            mfd.SetupButtons();
            CopyNativeButtonStyle(btn, btns, tabLabel);
            btn.enabled = true;
            btn.interactable = true;
            btn.gameObject.SetActive(DynamicMap.mapMaximized);
            clonedScreen.CloseScreen(Screen.width * (isLeft ? Vector3.left : Vector3.right));

            _entries[pageId] = new ClonedMfdEntry
            {
                Id = pageId,
                ShortName = tabLabel,
                IsLeft = isLeft,
                SlotIndex = slot,
                Button = btn,
                Screen = clonedScreen
            };

            Plugin.Log?.LogInfo($"{logTag} Installed native MFD '{tabLabel}' panel -> {(isLeft ? "L" : "R")}[{slot}].");
        }

        // ==================== 5. EXTERNAL API PAGES ====================
        private static void InstallExternalPages(VirtualMFD mfd)
        {
            var leftBtns = LeftButtonsRef(mfd);
            var rightBtns = RightButtonsRef(mfd);
            var leftScreens = LeftScreensRef(mfd);
            var rightScreens = RightScreensRef(mfd);
            if (leftBtns == null || rightBtns == null || leftScreens == null || rightScreens == null) return;

            foreach (var page in TacticalMapApi.RegisteredPages)
            {
                if (_entries.ContainsKey(page.Id)) continue;

                int slot = FindNextAlternatingFreeSlot(leftBtns, leftScreens, rightBtns, rightScreens, out bool isLeft);
                if (slot < 0) continue;

                var btns = isLeft ? leftBtns : rightBtns;
                var screens = isLeft ? leftScreens : rightScreens;
                Button btn = btns[slot];
                MFDScreen tpl = screens.FirstOrDefault(s => s != null && s.displayPanel != null);
                if (tpl == null) continue;

                GameObject go = new GameObject($"TacticalMapMFD_Ext_{page.TabLabel}", typeof(RectTransform));
                go.layer = tpl.gameObject.layer;
                go.transform.SetParent(tpl.transform.parent, false);
                var s = go.AddComponent<MFDScreen>();
                s.virtualMFD = mfd;
                s.shortName = page.TabLabel.Length > 4 ? page.TabLabel.Substring(0, 4).ToUpperInvariant() : page.TabLabel.ToUpperInvariant();
                s.label = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                s.highlight = FindButtonHighlightImage(btn, tpl.highlight);
                s.displayPanel = new GameObject("DisplayPanel", typeof(RectTransform));
                s.displayPanel.transform.SetParent(go.transform, false);

                var captured = page;
                TacticalMapApi.SafeCall("build:" + captured.Id, () => captured.OnBuild?.Invoke((RectTransform)s.displayPanel.transform));

                while (screens.Count <= slot) screens.Add(null);
                screens[slot] = s;
                mfd.SetupButtons();
                CopyNativeButtonStyle(btn, btns, s.shortName);
                s.CloseScreen(Screen.width * (isLeft ? Vector3.left : Vector3.right));

                _entries[page.Id] = new ClonedMfdEntry
                {
                    Id = page.Id,
                    ShortName = s.shortName,
                    IsLeft = isLeft,
                    SlotIndex = slot,
                    Button = btn,
                    Screen = s,
                    ExternalPage = captured
                };
            }
        }

        // ==================== SHARED HELPERS ====================
        private static void RefreshInjectedStates()
        {
            SetCtrl("box", "BOX", Plugin.Cfg.EnableRegionSelect.Value);

            var preset = Plugin.Cfg.TerrainMode.Value;
            SetCtrl("terrain_van", "VAN", preset == TerrainPreset.Vanilla);
            SetCtrl("terrain_carto", "CARTO", preset == TerrainPreset.TacticalCartographic);
            SetCtrl("terrain_night", "NIGHT", preset == TerrainPreset.NightMfd);
            SetCtrl("terrain_hicon", "HI-CON", preset == TerrainPreset.HighContrast);
            SetCtrl("base_fix", "BASE FIX", Plugin.Cfg.FixBaseSelectionConflict.Value);
            SetCtrl("all_bases", "ALL BASES", Plugin.Cfg.ShowAllFactionBases.Value);

            SetCtrl("alt_m", "M", HudUnitPatch.AltitudeUnit == HudAltitudeUnit.Meters);
            SetCtrl("alt_ft", "FT", HudUnitPatch.AltitudeUnit == HudAltitudeUnit.Feet);
            SetCtrl("dist_km", "KM", HudUnitPatch.DistanceUnit == HudDistanceUnit.Kilometers);
            SetCtrl("dist_nm", "NM", HudUnitPatch.DistanceUnit == HudDistanceUnit.NauticalMiles);
            SetCtrl("dist_mi", "MI", HudUnitPatch.DistanceUnit == HudDistanceUnit.Miles);
            SetCtrl("spd_kph", "KPH", HudUnitPatch.SpeedUnit == HudSpeedUnit.Kph);
            SetCtrl("spd_kt", "KT", HudUnitPatch.SpeedUnit == HudSpeedUnit.Knots);
            SetCtrl("spd_mph", "MPH", HudUnitPatch.SpeedUnit == HudSpeedUnit.Mph);
            SetCtrl("spd_ms", "M/S", HudUnitPatch.SpeedUnit == HudSpeedUnit.MetersPerSecond);
        }

        private static void SetCtrl(string id, string text, bool enabled)
        {
            if (_controls.TryGetValue(id, out var ctrl))
                ctrl.SetState(text, enabled);
        }

        private static Image FindButtonHighlightImage(Button btn, Image palaHighlightRef)
        {
            if (btn == null) return null;
            var imgs = btn.GetComponentsInChildren<Image>(true);
            if (imgs == null || imgs.Length == 0) return null;

            if (palaHighlightRef != null)
            {
                var byName = imgs.FirstOrDefault(i => i != null && string.Equals(i.name, palaHighlightRef.name, StringComparison.OrdinalIgnoreCase));
                if (byName != null) return byName;
            }

            var child = imgs.FirstOrDefault(i => i != null && i.gameObject != btn.gameObject && i != btn.targetGraphic);
            return child ?? (btn.targetGraphic as Image);
        }

        private static int FindNextAlternatingFreeSlot(
            List<Button> leftBtns, List<MFDScreen> leftScreens,
            List<Button> rightBtns, List<MFDScreen> rightScreens,
            out bool isLeft)
        {
            bool preferLeft = _nextSlotIsLeft;
            int slot = FindFreeSlot(preferLeft ? leftBtns : rightBtns, preferLeft ? leftScreens : rightScreens);
            if (slot >= 0)
            {
                isLeft = preferLeft;
                _nextSlotIsLeft = !preferLeft;
                return slot;
            }

            bool fallbackLeft = !preferLeft;
            slot = FindFreeSlot(fallbackLeft ? leftBtns : rightBtns, fallbackLeft ? leftScreens : rightScreens);
            if (slot >= 0)
            {
                isLeft = fallbackLeft;
                _nextSlotIsLeft = !fallbackLeft;
                return slot;
            }

            isLeft = preferLeft;
            return -1;
        }

        private static int FindFreeSlot(List<Button> buttons, List<MFDScreen> screens)
        {
            if (buttons == null || screens == null) return -1;
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i] == null) continue;
                bool occupied = i < screens.Count && screens[i] != null;
                if (!occupied) return i;
            }
            return -1;
        }

        private static void CopyNativeButtonStyle(Button target, List<Button> rail, string text)
        {
            Button modelBtn = (rail != null && rail.Count > 0 && rail[0] != null) ? rail[0] : null;
            if (modelBtn != null && modelBtn != target)
            {
                target.colors = modelBtn.colors;
                target.transition = modelBtn.transition;
                var modelImg = modelBtn.targetGraphic as Image;
                var targetImg = target.targetGraphic as Image;
                if (modelImg != null && targetImg != null)
                {
                    targetImg.color = modelImg.color;
                    targetImg.sprite = modelImg.sprite;
                    targetImg.material = modelImg.material;
                }
            }

            var targetTmp = target.GetComponentInChildren<TMP_Text>(true);
            if (targetTmp == null) return;
            var modelTmp = modelBtn != null ? modelBtn.GetComponentInChildren<TMP_Text>(true) : null;
            if (modelTmp != null && modelTmp != targetTmp)
            {
                targetTmp.font = modelTmp.font;
                targetTmp.fontSharedMaterial = modelTmp.fontSharedMaterial;
                targetTmp.fontStyle = modelTmp.fontStyle;
                targetTmp.fontSize = modelTmp.fontSize;
                targetTmp.enableAutoSizing = modelTmp.enableAutoSizing;
                targetTmp.fontSizeMin = modelTmp.fontSizeMin;
                targetTmp.fontSizeMax = modelTmp.fontSizeMax;
                targetTmp.color = modelTmp.color;
                targetTmp.characterSpacing = modelTmp.characterSpacing;
                targetTmp.margin = modelTmp.margin;
            }
            targetTmp.text = text;
            targetTmp.textWrappingMode = TextWrappingModes.NoWrap;
            targetTmp.alignment = TextAlignmentOptions.Center;
            targetTmp.alpha = 1f;
        }

        private static void CleanupEntries()
        {
            foreach (var kv in _entries)
            {
                if (kv.Value.Screen != null)
                    UnityEngine.Object.Destroy(kv.Value.Screen.gameObject);
            }
            _entries.Clear();
            _controls.Clear();
            _hookedButtons.Clear();
            _tgtInjected = false;
            _mapInjected = false;
            _hudInjected = false;
            _nextSlotIsLeft = true;
        }

        public static void Cleanup()
        {
            TacticalMapApi.OnRegistrationsChanged -= OnApiChanged;
            if (_eventsSubscribed)
            {
                TacticalMapApi.OnFormEvent -= HandleFormEvent;
                _eventsSubscribed = false;
            }
            MfdPointerShield.Reset();
            SpiGuidancePatch.ClearCache();
            CleanupEntries();
            _mfd = null;
        }
    }

    [HarmonyPatch(typeof(VirtualMFD), "Start")]
    internal static class PatchVirtualMfdStart
    {
        private static void Postfix(VirtualMFD __instance)
        {
            MfdMapShell.OnVirtualMfdReady(__instance);
        }
    }
}
