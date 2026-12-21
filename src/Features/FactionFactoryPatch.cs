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
    /// Displays live Factory production output and countdown timers directly inside each
    /// faction panel (InfoPanel_Faction), scoped strictly to that panel's own FactionHQ.
    /// </summary>
    internal static class FactionFactoryPatch
    {
        private sealed class PanelUi
        {
            public RectTransform Box;
            public TextMeshProUGUI Body;
            public float NextRefresh;
        }

        private static readonly Dictionary<InfoPanel_Faction, PanelUi> _panels = new Dictionary<InfoPanel_Faction, PanelUi>();
        private static readonly StringBuilder _sb = new StringBuilder(256);
        private static Factory[] _cachedFactories;
        private static float _nextFactoryScan;

        public static void UpdatePanel(InfoPanel_Faction panel)
        {
            if (panel == null || !panel.Initialized || panel.factionHQ == null) return;
            if (panel.screen == null || !panel.screen.isActive) return;

            if (!_panels.TryGetValue(panel, out var ui) || ui.Box == null || ui.Body == null)
            {
                ui = CreateOverlay(panel);
                if (ui == null) return;
                _panels[panel] = ui;
            }

            if (Time.unscaledTime < ui.NextRefresh) return;
            ui.NextRefresh = Time.unscaledTime + 1.0f;

            if (_cachedFactories == null || Time.unscaledTime >= _nextFactoryScan)
            {
                _nextFactoryScan = Time.unscaledTime + 4.0f;
                _cachedFactories = Object.FindObjectsByType<Factory>(FindObjectsSortMode.None);
            }

            FactionHQ hq = panel.factionHQ;
            float missionTime = 0f;
            if (NetworkSceneSingleton<MissionManager>.i != null)
                missionTime = NetworkSceneSingleton<MissionManager>.i.MissionTime;

            _sb.Clear();
            int count = 0;

            if (_cachedFactories != null)
            {
                for (int i = 0; i < _cachedFactories.Length; i++)
                {
                    Factory f = _cachedFactories[i];
                    if (f == null || f.attachedUnit == null || f.attachedUnit.disabled) continue;
                    if (f.attachedUnit.NetworkHQ != hq) continue;

                    string output;
                    if (f.productionUnit != null)
                        output = !string.IsNullOrEmpty(f.productionUnit.unitName) ? f.productionUnit.unitName : f.productionUnit.name;
                    else if (f.factoryType == Factory.FactoryType.Nukes)
                        output = "WARHEAD";
                    else
                        output = "IDLE";

                    string timerStr = "--:--";
                    if (output != "IDLE" && f.productionInterval > 0.5f)
                    {
                        float elapsed = missionTime - f.lastProductionTime;
                        float rem = Mathf.Max(0f, f.productionInterval - elapsed);
                        int mins = Mathf.FloorToInt(rem / 60f);
                        int secs = Mathf.FloorToInt(rem % 60f);
                        timerStr = $"{mins:00}:{secs:00}";
                    }

                    if (count > 0) _sb.Append('\n');
                    _sb.Append(output.ToUpperInvariant());
                    _sb.Append("  ");
                    _sb.Append(timerStr);
                    count++;
                    if (count >= 4) break;
                }
            }

            if (count == 0)
            {
                ui.Box.gameObject.SetActive(false);
                return;
            }

            ui.Box.gameObject.SetActive(true);
            ui.Body.text = _sb.ToString();
        }

        private static PanelUi CreateOverlay(InfoPanel_Faction panel)
        {
            var dp = panel.screen?.displayPanel != null ? panel.screen.displayPanel.transform as RectTransform : panel.transform as RectTransform;
            if (dp == null) return null;

            var boxGo = new GameObject("TacticalMapMFD_FactoryOutput", typeof(RectTransform), typeof(Image));
            boxGo.layer = dp.gameObject.layer;
            boxGo.transform.SetParent(dp, false);

            var rt = (RectTransform)boxGo.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(8f, -68f);
            rt.offsetMax = new Vector2(-8f, -4f);

            var bg = boxGo.GetComponent<Image>();
            bg.sprite = MfdTheme.ButtonFillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.03f, 0.05f, 0.06f, 0.90f);
            bg.raycastTarget = false;

            var frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.layer = boxGo.layer;
            frameGo.transform.SetParent(boxGo.transform, false);
            var fRt = (RectTransform)frameGo.transform;
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            var fImg = frameGo.GetComponent<Image>();
            fImg.sprite = MfdTheme.ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = MfdTheme.SectionBorder;
            fImg.raycastTarget = false;

            var hdr = MfdUi.NativeLabel(rt, "Hdr", "FACTORIES", 9.5f, FontStyles.Bold, TextAlignmentOptions.Left, MfdTheme.InkBright);
            hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            hdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            hdr.rectTransform.pivot = new Vector2(0f, 1f);
            hdr.rectTransform.anchoredPosition = new Vector2(8f, -3f);
            hdr.rectTransform.sizeDelta = new Vector2(-16f, 14f);

            var body = MfdUi.NativeLabel(rt, "Body", "", 9.0f, FontStyles.Normal, TextAlignmentOptions.TopLeft, MfdTheme.Ink);
            body.rectTransform.anchorMin = new Vector2(0f, 0f);
            body.rectTransform.anchorMax = new Vector2(1f, 1f);
            body.rectTransform.pivot = new Vector2(0f, 1f);
            body.rectTransform.offsetMin = new Vector2(8f, 4f);
            body.rectTransform.offsetMax = new Vector2(-8f, -17f);

            return new PanelUi { Box = rt, Body = body, NextRefresh = 0f };
        }

        public static void Cleanup()
        {
            foreach (var kv in _panels)
            {
                if (kv.Value?.Box != null)
                    Object.Destroy(kv.Value.Box.gameObject);
            }
            _panels.Clear();
            _cachedFactories = null;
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
