using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Adds a native "Factories" option to each faction panel's (InfoPanel_Faction) dropdown selectbox.
    /// When selected, hides the other section views and shows live factory production output and countdown
    /// timers scoped strictly to that panel's own FactionHQ.
    /// </summary>
    internal static class FactionFactoryPatch
    {
        private const string OptionLabel = "Factories";

        private static readonly AccessTools.FieldRef<InfoPanel_Faction, TMP_Dropdown> DropdownRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, TMP_Dropdown>("currentDisplayDropdown");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> PlayersContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("players_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> AirbaseContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("airbase_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> TotalValueContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("total_value_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> BuildingsContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("buildings_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> VehiclesContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("vehicles_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> ShipsContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("ships_container");
        private static readonly AccessTools.FieldRef<InfoPanel_Faction, GameObject> AircraftContainerRef =
            AccessTools.FieldRefAccess<InfoPanel_Faction, GameObject>("aircraft_container");

        private sealed class PanelUi
        {
            public GameObject Container;
            public TextMeshProUGUI Header;
            public TextMeshProUGUI Body;
            public int OptionIndex;
            public float NextRefresh;
        }

        private static readonly Dictionary<InfoPanel_Faction, PanelUi> _panels = new Dictionary<InfoPanel_Faction, PanelUi>();
        private static readonly StringBuilder _sb = new StringBuilder(512);
        private static Factory[] _cachedFactories;
        private static float _nextFactoryScan;

        public static void EnsureSetup(InfoPanel_Faction panel)
        {
            if (panel == null || !panel.Initialized) return;
            if (_panels.TryGetValue(panel, out var existing) && existing.Container != null)
                return;

            TMP_Dropdown dropdown = DropdownRef(panel);
            if (dropdown == null) return;

            int optionIndex = -1;
            for (int i = 0; i < dropdown.options.Count; i++)
            {
                if (string.Equals(dropdown.options[i]?.text, OptionLabel, StringComparison.OrdinalIgnoreCase))
                {
                    optionIndex = i;
                    break;
                }
            }

            if (optionIndex < 0)
            {
                dropdown.options.Add(new TMP_Dropdown.OptionData(OptionLabel));
                optionIndex = dropdown.options.Count - 1;
                dropdown.RefreshShownValue();
            }

            PanelUi ui = CreateContainer(panel, optionIndex);
            if (ui == null) return;

            _panels[panel] = ui;
        }

        public static bool HandleToggleDisplayType(InfoPanel_Faction panel)
        {
            if (panel == null) return true;
            EnsureSetup(panel);

            if (!_panels.TryGetValue(panel, out var ui) || ui.Container == null)
                return true;

            TMP_Dropdown dropdown = DropdownRef(panel);
            if (dropdown == null) return true;

            if (dropdown.value == ui.OptionIndex)
            {
                panel.currentDisplay = (InfoPanel_Faction.DisplayType)ui.OptionIndex;
                SetVanillaContainersActive(panel, false);
                ui.Container.SetActive(true);
                ui.NextRefresh = 0f;
                RefreshPanelContent(panel, ui);
                return false; // Skip vanilla switch
            }

            if (ui.Container.activeSelf)
                ui.Container.SetActive(false);

            return true; // Run vanilla ToggleDisplayType normally
        }

        public static void UpdatePanel(InfoPanel_Faction panel)
        {
            if (panel == null || !panel.Initialized || panel.factionHQ == null) return;
            if (panel.screen == null || !panel.screen.isActive) return;

            EnsureSetup(panel);
            if (!_panels.TryGetValue(panel, out var ui) || ui.Container == null) return;

            TMP_Dropdown dropdown = DropdownRef(panel);
            if (dropdown == null || dropdown.value != ui.OptionIndex)
            {
                if (ui.Container.activeSelf)
                    ui.Container.SetActive(false);
                return;
            }

            if (!ui.Container.activeSelf)
            {
                SetVanillaContainersActive(panel, false);
                ui.Container.SetActive(true);
            }

            if (Time.unscaledTime < ui.NextRefresh) return;
            RefreshPanelContent(panel, ui);
        }

        private static void RefreshPanelContent(InfoPanel_Faction panel, PanelUi ui)
        {
            ui.NextRefresh = Time.unscaledTime + 1.0f;

            if (_cachedFactories == null || Time.unscaledTime >= _nextFactoryScan)
            {
                _nextFactoryScan = Time.unscaledTime + 4.0f;
                _cachedFactories = UnityEngine.Object.FindObjectsByType<Factory>(FindObjectsSortMode.None);
            }

            FactionHQ hq = panel.factionHQ;
            float missionTime = 0f;
            if (NetworkSceneSingleton<MissionManager>.i != null)
                missionTime = NetworkSceneSingleton<MissionManager>.i.MissionTime;

            _sb.Clear();
            int count = 0;
            int activeCount = 0;

            if (_cachedFactories != null)
            {
                for (int i = 0; i < _cachedFactories.Length; i++)
                {
                    Factory f = _cachedFactories[i];
                    if (f == null || f.attachedUnit == null || f.attachedUnit.disabled) continue;
                    if (f.attachedUnit.NetworkHQ != hq) continue;

                    string output;
                    bool isIdle = false;
                    if (f.productionUnit != null)
                    {
                        output = !string.IsNullOrEmpty(f.productionUnit.unitName) ? f.productionUnit.unitName : f.productionUnit.name;
                    }
                    else if (f.factoryType == Factory.FactoryType.Nukes)
                    {
                        output = "WARHEAD";
                    }
                    else
                    {
                        output = "IDLE";
                        isIdle = true;
                    }

                    if (!isIdle) activeCount++;

                    string timerStr = "--:--";
                    if (!isIdle && f.productionInterval > 0.5f)
                    {
                        float elapsed = missionTime - f.lastProductionTime;
                        float rem = Mathf.Max(0f, f.productionInterval - elapsed);
                        int mins = Mathf.FloorToInt(rem / 60f);
                        int secs = Mathf.FloorToInt(rem % 60f);
                        timerStr = $"{mins:00}:{secs:00}";
                    }

                    if (count > 0) _sb.Append('\n');
                    string colorHex = isIdle ? "#9AAAB4" : "#8AFFB5";
                    _sb.Append(output.ToUpperInvariant());
                    _sb.Append("   <color=");
                    _sb.Append(colorHex);
                    _sb.Append('>');
                    _sb.Append(timerStr);
                    _sb.Append("</color>");
                    count++;
                }
            }

            ui.Header.text = count > 0 ? $"FACTORIES  ({activeCount}/{count} ACTIVE)" : "FACTORIES  (0)";
            ui.Body.text = count > 0 ? _sb.ToString() : "<color=#9AAAB4>No active factories</color>";
        }

        private static void SetVanillaContainersActive(InfoPanel_Faction panel, bool active)
        {
            SetActiveSafe(PlayersContainerRef(panel), active);
            SetActiveSafe(AirbaseContainerRef(panel), active);
            SetActiveSafe(TotalValueContainerRef(panel), active);
            SetActiveSafe(BuildingsContainerRef(panel), active);
            SetActiveSafe(VehiclesContainerRef(panel), active);
            SetActiveSafe(ShipsContainerRef(panel), active);
            SetActiveSafe(AircraftContainerRef(panel), active);
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private static PanelUi CreateContainer(InfoPanel_Faction panel, int optionIndex)
        {
            // Match the exact parent and RectTransform placement of the vanilla Airbases/Players view.
            GameObject refContainer = AirbaseContainerRef(panel) ?? PlayersContainerRef(panel);
            Transform parent = refContainer != null ? refContainer.transform.parent : panel.transform;
            if (parent == null) return null;

            var go = new GameObject("TacticalMapMFD_FactoriesContainer", typeof(RectTransform), typeof(LayoutElement));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            if (refContainer != null && refContainer.transform is RectTransform refRt)
            {
                rt.anchorMin = refRt.anchorMin;
                rt.anchorMax = refRt.anchorMax;
                rt.pivot = refRt.pivot;
                rt.anchoredPosition = refRt.anchoredPosition;
                rt.sizeDelta = refRt.sizeDelta;
                rt.offsetMin = refRt.offsetMin;
                rt.offsetMax = refRt.offsetMax;
            }
            else
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(8f, 8f);
                rt.offsetMax = new Vector2(-8f, -8f);
            }

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.flexibleHeight = 1f;
            le.minHeight = 120f;

            // Subtle native card frame inside the view area
            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bgGo.layer = go.layer;
            bgGo.transform.SetParent(go.transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(2f, 2f);
            bgRt.offsetMax = new Vector2(-2f, -2f);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = MfdTheme.ButtonFillSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = new Color(0.03f, 0.05f, 0.06f, 0.72f);
            bgImg.raycastTarget = false;

            var hdr = MfdUi.NativeLabel(rt, "Hdr", "FACTORIES", 11f, FontStyles.Bold, TextAlignmentOptions.Left, MfdTheme.InkBright);
            hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            hdr.rectTransform.pivot = new Vector2(0f, 1f);
            hdr.rectTransform.anchoredPosition = new Vector2(8f, -6f);
            hdr.rectTransform.sizeDelta = new Vector2(-16f, 18f);

            var divGo = new GameObject("Div", typeof(RectTransform), typeof(Image));
            divGo.layer = go.layer;
            divGo.transform.SetParent(rt, false);
            var divRt = (RectTransform)divGo.transform;
            divRt.anchorMin = new Vector2(0f, 1f);
            divRt.anchorMax = new Vector2(1f, 1f);
            divRt.pivot = new Vector2(0.5f, 1f);
            divRt.offsetMin = new Vector2(8f, -28f);
            divRt.offsetMax = new Vector2(-8f, -27f);
            var divImg = divGo.GetComponent<Image>();
            divImg.color = MfdTheme.DividerLine;
            divImg.raycastTarget = false;

            var body = MfdUi.NativeLabel(rt, "Body", "", 10.5f, FontStyles.Normal, TextAlignmentOptions.TopLeft, MfdTheme.Ink);
            body.richText = true;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Ellipsis;
            body.lineSpacing = 8f;
            body.rectTransform.anchorMin = new Vector2(0f, 0f);
            body.rectTransform.anchorMax = new Vector2(1f, 1f);
            body.rectTransform.pivot = new Vector2(0f, 1f);
            body.rectTransform.offsetMin = new Vector2(8f, 8f);
            body.rectTransform.offsetMax = new Vector2(-8f, -34f);

            go.SetActive(false);

            return new PanelUi
            {
                Container = go,
                Header = hdr,
                Body = body,
                OptionIndex = optionIndex,
                NextRefresh = 0f
            };
        }

        public static void Cleanup()
        {
            foreach (var kv in _panels)
            {
                if (kv.Value?.Container != null)
                    UnityEngine.Object.Destroy(kv.Value.Container);
            }
            _panels.Clear();
            _cachedFactories = null;
        }
    }

    [HarmonyPatch(typeof(InfoPanel_Faction), nameof(InfoPanel_Faction.ToggleDisplayType))]
    internal static class PatchInfoPanelFactionToggleDisplayType
    {
        private static bool Prefix(InfoPanel_Faction __instance)
        {
            return FactionFactoryPatch.HandleToggleDisplayType(__instance);
        }
    }

    [HarmonyPatch(typeof(InfoPanel_Faction), "Update")]
    internal static class PatchInfoPanelFactionUpdate
    {
        private static void Postfix(InfoPanel_Faction __instance)
        {
            FactionFactoryPatch.UpdatePanel(__instance);
        }
    }
}
