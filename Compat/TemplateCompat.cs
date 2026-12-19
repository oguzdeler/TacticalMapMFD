using System;
using TacticalMapMFD.Api;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;

namespace TacticalMapMFD.Compat
{
    /// <summary>
    /// Reference compatibility template for third-party Nuclear Option mods.
    /// Hidden by default (<see cref="Enabled"/> = false) so it does not occupy a bezel slot in-game.
    ///
    /// To create your own compatibility panel:
    ///   1. Copy this file and rename the class.
    ///   2. Set Enabled = true (or gate it on Chainloader.PluginInfos.ContainsKey(TargetPluginGuid)).
    ///   3. Find and replace every descriptive placeholder string below (e.g. "Panel Toggle Button",
    ///      "Your Mod Page ID", "Panel Title", "Section Header Label", etc.).
    ///
    /// Panel dimensions automatically match the vanilla Target Selection (TGT) panel.
    /// </summary>
    internal static class TemplateCompat
    {
        /// <summary>
        /// Set to true only when testing or inside your copied compatibility module.
        /// Kept false on the reference template so no extra bezel button appears in-game.
        /// </summary>
        public static readonly bool Enabled = false;

        /// <summary>Target mod BepInEx plugin GUID (used for soft detection via Chainloader.PluginInfos).</summary>
        public const string TargetPluginGuid = "com.example.yourmod";

        /// <summary>Unique internal page identifier registered in MfdMapShell.</summary>
        public const string PageId = "your_mod_page_id";

        /// <summary>Panel Toggle Button text shown on the VirtualMFD bezel (max 4 characters).</summary>
        public const string TabLabel = "TPL";

        /// <summary>
        /// Complete, up-to-date JSON form schema (schemaVersion: 2) covering every supported
        /// top-level option, field type, field property, and standardized stylePreset:
        ///
        /// Top-level:
        ///   schemaVersion, formId, target, title, clearContainer, fields
        ///
        /// Field types:
        ///   section, label, select, slider, button, toggle, checkbox
        ///
        /// Field properties:
        ///   id, type, label, stylePreset, options, stringValue, boolValue, floatValue,
        ///   min, max, x, y, w, h, row, onDraw, onClick, onChange, payload
        ///
        /// Style presets (MfdTheme.Presets):
        ///   default, map_toggle, laser, hud_follow, friendly, enemy,
        ///   reset_filter, clear_targets, hud_toggle, checkbox, select
        /// </summary>
        public const string TemplateFormJson = @"{
            ""schemaVersion"": 2,
            ""formId"": ""com.example.yourmod.panel"",
            ""target"": ""your_mod_page_id"",
            ""title"": ""Panel Title"",
            ""clearContainer"": true,
            ""fields"": [
                {
                    ""id"": ""section_header_id"",
                    ""type"": ""section"",
                    ""label"": ""Section Header Label"",
                    ""stylePreset"": ""default"",
                    ""x"": 0, ""y"": -52, ""w"": 332, ""h"": 26,
                    ""row"": ""section_row"",
                    ""onDraw"": ""on_section_drawn"",
                    ""payload"": ""optional_metadata""
                },
                {
                    ""id"": ""static_label_id"",
                    ""type"": ""label"",
                    ""label"": ""Static Readout Label"",
                    ""stylePreset"": ""default"",
                    ""stringValue"": ""Static Readout Value"",
                    ""x"": 0, ""y"": -84, ""w"": 332, ""h"": 20,
                    ""row"": ""label_row"",
                    ""onDraw"": ""on_label_drawn"",
                    ""payload"": ""optional_metadata""
                },
                {
                    ""id"": ""dropdown_select_id"",
                    ""type"": ""select"",
                    ""label"": ""Dropdown Select Label"",
                    ""stylePreset"": ""select"",
                    ""options"": [""Dropdown Option 1"", ""Dropdown Option 2"", ""Dropdown Option 3""],
                    ""stringValue"": ""Dropdown Option 1"",
                    ""x"": 0, ""y"": -110, ""w"": 332, ""h"": 38,
                    ""row"": ""select_row"",
                    ""onDraw"": ""on_select_drawn"",
                    ""onChange"": ""on_select_changed"",
                    ""payload"": ""optional_metadata""
                },
                {
                    ""id"": ""numeric_slider_id"",
                    ""type"": ""slider"",
                    ""label"": ""Numeric Slider Label"",
                    ""stylePreset"": ""default"",
                    ""min"": 0,
                    ""max"": 100,
                    ""floatValue"": 50,
                    ""x"": 0, ""y"": -156, ""w"": 332, ""h"": 36,
                    ""row"": ""slider_row"",
                    ""onDraw"": ""on_slider_drawn"",
                    ""onChange"": ""on_slider_changed"",
                    ""payload"": ""optional_metadata""
                },
                {
                    ""id"": ""default_style_button_id"",
                    ""type"": ""button"",
                    ""label"": ""Default Style Button"",
                    ""stringValue"": ""Default Style Button"",
                    ""stylePreset"": ""default"",
                    ""x"": -84, ""y"": -202, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_1"",
                    ""onDraw"": ""on_default_button_drawn"",
                    ""onClick"": ""on_default_button_clicked"",
                    ""payload"": ""preset:default""
                },
                {
                    ""id"": ""map_toggle_style_button_id"",
                    ""type"": ""toggle"",
                    ""label"": ""Map Toggle Style Button"",
                    ""boolValue"": false,
                    ""stylePreset"": ""map_toggle"",
                    ""x"": 84, ""y"": -202, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_1"",
                    ""onDraw"": ""on_map_toggle_drawn"",
                    ""onClick"": ""on_map_toggle_clicked"",
                    ""onChange"": ""on_map_toggle_changed"",
                    ""payload"": ""preset:map_toggle""
                },
                {
                    ""id"": ""laser_style_button_id"",
                    ""type"": ""toggle"",
                    ""label"": ""Laser Style Button"",
                    ""boolValue"": false,
                    ""stylePreset"": ""laser"",
                    ""x"": -84, ""y"": -236, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_2"",
                    ""onDraw"": ""on_laser_button_drawn"",
                    ""onClick"": ""on_laser_button_clicked"",
                    ""onChange"": ""on_laser_button_changed"",
                    ""payload"": ""preset:laser""
                },
                {
                    ""id"": ""hud_follow_style_button_id"",
                    ""type"": ""toggle"",
                    ""label"": ""HUD Follow Style Button"",
                    ""boolValue"": false,
                    ""stylePreset"": ""hud_follow"",
                    ""x"": 84, ""y"": -236, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_2"",
                    ""onDraw"": ""on_hud_follow_drawn"",
                    ""onClick"": ""on_hud_follow_clicked"",
                    ""onChange"": ""on_hud_follow_changed"",
                    ""payload"": ""preset:hud_follow""
                },
                {
                    ""id"": ""friendly_style_button_id"",
                    ""type"": ""button"",
                    ""label"": ""Friendly Style Button"",
                    ""stylePreset"": ""friendly"",
                    ""x"": -84, ""y"": -270, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_3"",
                    ""onDraw"": ""on_friendly_button_drawn"",
                    ""onClick"": ""on_friendly_button_clicked"",
                    ""payload"": ""preset:friendly""
                },
                {
                    ""id"": ""enemy_style_button_id"",
                    ""type"": ""button"",
                    ""label"": ""Enemy Style Button"",
                    ""stylePreset"": ""enemy"",
                    ""x"": 84, ""y"": -270, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_3"",
                    ""onDraw"": ""on_enemy_button_drawn"",
                    ""onClick"": ""on_enemy_button_clicked"",
                    ""payload"": ""preset:enemy""
                },
                {
                    ""id"": ""reset_filter_style_button_id"",
                    ""type"": ""button"",
                    ""label"": ""Reset Filter Style Button"",
                    ""stylePreset"": ""reset_filter"",
                    ""x"": -84, ""y"": -304, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_4"",
                    ""onDraw"": ""on_reset_filter_drawn"",
                    ""onClick"": ""on_reset_filter_clicked"",
                    ""payload"": ""preset:reset_filter""
                },
                {
                    ""id"": ""clear_targets_style_button_id"",
                    ""type"": ""button"",
                    ""label"": ""Clear Targets Style Button"",
                    ""stylePreset"": ""clear_targets"",
                    ""x"": 84, ""y"": -304, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_4"",
                    ""onDraw"": ""on_clear_targets_drawn"",
                    ""onClick"": ""on_clear_targets_clicked"",
                    ""payload"": ""preset:clear_targets""
                },
                {
                    ""id"": ""hud_toggle_style_button_id"",
                    ""type"": ""toggle"",
                    ""label"": ""HUD Toggle Style Button"",
                    ""boolValue"": false,
                    ""stylePreset"": ""hud_toggle"",
                    ""x"": -84, ""y"": -338, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_5"",
                    ""onDraw"": ""on_hud_toggle_drawn"",
                    ""onClick"": ""on_hud_toggle_clicked"",
                    ""onChange"": ""on_hud_toggle_changed"",
                    ""payload"": ""preset:hud_toggle""
                },
                {
                    ""id"": ""checkbox_toggle_id"",
                    ""type"": ""checkbox"",
                    ""label"": ""Checkbox Toggle Label"",
                    ""boolValue"": true,
                    ""stylePreset"": ""checkbox"",
                    ""x"": 84, ""y"": -338, ""w"": 160, ""h"": 28,
                    ""row"": ""buttons_row_5"",
                    ""onDraw"": ""on_checkbox_drawn"",
                    ""onClick"": ""on_checkbox_clicked"",
                    ""onChange"": ""on_checkbox_changed"",
                    ""payload"": ""preset:checkbox""
                }
            ]
        }";

        private static MFDScreen _screen;

        /// <summary>
        /// Builds the template panel using the exact dimensions of the vanilla Target Selection (TGT) panel.
        /// </summary>
        public static void BuildTemplatePanel(MFDScreen clonedScreen)
        {
            if (!Enabled || clonedScreen == null || clonedScreen.displayPanel == null) return;
            _screen = clonedScreen;

            var dp = clonedScreen.displayPanel.transform as RectTransform;
            if (dp == null) return;

            // Match the exact runtime dimensions of the vanilla TGT (TargetListSelector) panel
            Vector2 tgtSize = GetTgtPanelSize();
            dp.localScale = Vector3.one;
            dp.anchorMin = new Vector2(dp.anchorMin.x, 0.5f);
            dp.anchorMax = new Vector2(dp.anchorMax.x, 0.5f);
            dp.pivot = new Vector2(dp.pivot.x, 0.5f);
            dp.anchoredPosition = new Vector2(dp.anchoredPosition.x, 0f);
            dp.sizeDelta = tgtSize;

            // Disable cloned scripts from the template screen so they do not overwrite JSON controls
            foreach (var mb in clonedScreen.displayPanel.GetComponents<MonoBehaviour>())
            {
                if (mb != null && mb != clonedScreen && !(mb is UnityEngine.UI.Graphic))
                    mb.enabled = false;
            }
            for (int i = dp.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(dp.GetChild(i).gameObject);

            // Smooth frosted vertical-gradient backdrop & subtle muted bevel border
            MfdTheme.ApplySmoothPanelBackdrop(dp);

            var containerGo = new GameObject("JsonFormContainer", typeof(RectTransform));
            containerGo.layer = dp.gameObject.layer;
            containerGo.transform.SetParent(dp, false);
            var crt = (RectTransform)containerGo.transform;
            crt.anchorMin = Vector2.zero;
            crt.anchorMax = Vector2.one;
            crt.offsetMin = new Vector2(12f, 40f);
            crt.offsetMax = new Vector2(-12f, -10f);

            var statusGo = new GameObject("LastEventStatusLabel", typeof(RectTransform));
            statusGo.layer = dp.gameObject.layer;
            statusGo.transform.SetParent(dp, false);
            var statusTmp = statusGo.AddComponent<TextMeshProUGUI>();
            MfdTheme.GetControl("default").Text.ApplyTo(statusTmp, MfdTheme.Ink);
            statusTmp.enableAutoSizing = true;
            statusTmp.fontSizeMin = 8f;
            statusTmp.fontSizeMax = 11f;
            statusTmp.overflowMode = TextOverflowModes.Ellipsis;
            statusTmp.alignment = TextAlignmentOptions.Center;
            statusTmp.textWrappingMode = TextWrappingModes.NoWrap;
            statusTmp.raycastTarget = false;
            statusTmp.text = "Last Event Callback Label";
            var srt = statusTmp.rectTransform;
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 0f);
            srt.pivot = new Vector2(0.5f, 0f);
            srt.anchoredPosition = new Vector2(0f, 12f);
            srt.sizeDelta = new Vector2(-24f, 22f);

            MfdJsonFormRenderer.Render(crt, TemplateFormJson, evt =>
            {
                if (evt.EventType == "onDraw") return;
                if (statusTmp != null)
                    statusTmp.text = $"{evt.EventName}: {evt.Value}";
            });

            Plugin.Log?.LogInfo($"[Compat] Built Template panel ({tgtSize.x:0}x{tgtSize.y:0}, matching TGT panel).");
        }

        public static void LateUpdate()
        {
            if (!Enabled || _screen == null || !_screen.isActive) return;

            // TODO: Add active panel updating (live polling / event-driven state push for JSON-defined panels)
            //       once the reactive update contract is planned.
        }

        private static Vector2 GetTgtPanelSize()
        {
            var tls = SceneSingleton<TargetListSelector>.i;
            if (tls != null && tls.screen != null && tls.screen.displayPanel != null)
            {
                var rt = tls.screen.displayPanel.transform as RectTransform;
                if (rt != null)
                {
                    float w = rt.rect.width > 120f ? rt.rect.width : rt.sizeDelta.x;
                    float h = rt.rect.height > 120f ? rt.rect.height : rt.sizeDelta.y;
                    if (w > 120f && h > 120f)
                        return new Vector2(w, h);
                }
            }
            return new Vector2(360f, 440f);
        }
    }
}
