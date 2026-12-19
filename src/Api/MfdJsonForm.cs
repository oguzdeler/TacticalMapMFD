using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Api
{
    /// <summary>
    /// Serializable JSON definition for a modular MFD panel or overlay form.
    /// Every element, style preset, position, and callback event name is declared inside JSON.
    /// </summary>
    [Serializable]
    public sealed class MfdFormDefinition
    {
        public string formId;
        /// <summary>Optional target panel: "test", "map", "tgt", "hud", or custom page id.</summary>
        public string target;
        public string title;
        public bool clearContainer = true;
        public MfdFormField[] fields;
    }

    [Serializable]
    public sealed class MfdFormField
    {
        public string id;
        /// <summary>"select" | "button" | "toggle" | "checkbox" | "slider" | "label" | "section"</summary>
        public string type;
        public string label;
        /// <summary>
        /// Standardized style preset name resolved through MfdTheme:
        /// "default", "map_toggle", "laser", "hud_follow", "friendly", "enemy",
        /// "reset_filter", "clear_targets", "hud_toggle", "select".
        /// </summary>
        public string stylePreset;
        public string[] options;
        public string stringValue;
        public bool boolValue;
        public float floatValue;
        public float min = 0f;
        public float max = 100f;

        // Optional explicit placement (0 = auto-flow layout)
        public float x;
        public float y;
        public float w;
        public float h;
        public string row;

        // JSON-declared callbacks & payload
        public string onDraw;
        public string onClick;
        public string onChange;
        public string payload;
    }

    /// <summary>
    /// Runtime handle returned for a rendered JSON control so callers can refresh active state.
    /// </summary>
    internal sealed class MfdRenderedControl
    {
        public string Id;
        public string StylePreset;
        public Image FrameImage;
        public TextMeshProUGUI Label;
        public MfdControlStyleSpec Style;
        public TMP_Dropdown Dropdown;

        public void SetState(string text, bool enabled)
        {
            Color c = enabled ? Style.ColorEnabled : Style.ColorDisabled;
            if (Label != null)
            {
                if (text != null && Label.text != text) Label.text = text;
                Label.color = c;
            }
            if (FrameImage != null)
                FrameImage.color = MfdTheme.SoftenBorder(c, enabled ? 0.88f : 0.58f);
        }
    }

    /// <summary>
    /// Bulletproof, zero-dependency JSON parser for <see cref="MfdFormDefinition"/>.
    /// Avoids UnityEngine.JsonUtility quirks (e.g. silent null arrays or missing defaults).
    /// </summary>
    internal static class MfdJsonFormParser
    {
        public static MfdFormDefinition Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                int idx = 0;
                object root = ReadValue(json, ref idx);
                if (root is not Dictionary<string, object> obj)
                {
                    Plugin.Log?.LogError("[Form] JSON root must be an object '{...}'.");
                    return null;
                }

                var def = new MfdFormDefinition
                {
                    formId = GetStr(obj, "formId"),
                    target = GetStr(obj, "target"),
                    title = GetStr(obj, "title"),
                    clearContainer = GetBool(obj, "clearContainer", true)
                };

                if (obj.TryGetValue("fields", out object fObj) && fObj is List<object> fList)
                {
                    var fields = new List<MfdFormField>(fList.Count);
                    for (int i = 0; i < fList.Count; i++)
                    {
                        if (fList[i] is not Dictionary<string, object> fo) continue;
                        var f = new MfdFormField
                        {
                            id = GetStr(fo, "id"),
                            type = GetStr(fo, "type"),
                            label = GetStr(fo, "label"),
                            stylePreset = GetStr(fo, "stylePreset"),
                            stringValue = GetStr(fo, "stringValue"),
                            boolValue = GetBool(fo, "boolValue", false),
                            floatValue = GetFloat(fo, "floatValue", 0f),
                            min = GetFloat(fo, "min", 0f),
                            max = GetFloat(fo, "max", 100f),
                            x = GetFloat(fo, "x", 0f),
                            y = GetFloat(fo, "y", 0f),
                            w = GetFloat(fo, "w", 0f),
                            h = GetFloat(fo, "h", 0f),
                            row = GetStr(fo, "row"),
                            onDraw = GetStr(fo, "onDraw"),
                            onClick = GetStr(fo, "onClick"),
                            onChange = GetStr(fo, "onChange"),
                            payload = GetStr(fo, "payload")
                        };

                        if (fo.TryGetValue("options", out object oObj) && oObj is List<object> oList)
                        {
                            var opts = new string[oList.Count];
                            for (int oi = 0; oi < oList.Count; oi++)
                                opts[oi] = oList[oi]?.ToString() ?? "";
                            f.options = opts;
                        }
                        fields.Add(f);
                    }
                    def.fields = fields.ToArray();
                }

                return def;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[Form] JSON parse error: {ex.Message}");
                return null;
            }
        }

        private static string GetStr(Dictionary<string, object> d, string k)
            => d.TryGetValue(k, out object v) && v != null ? v.ToString() : null;

        private static bool GetBool(Dictionary<string, object> d, string k, bool fallback)
        {
            if (!d.TryGetValue(k, out object v) || v == null) return fallback;
            if (v is bool b) return b;
            return bool.TryParse(v.ToString(), out bool parsed) ? parsed : fallback;
        }

        private static float GetFloat(Dictionary<string, object> d, string k, float fallback)
        {
            if (!d.TryGetValue(k, out object v) || v == null) return fallback;
            if (v is double dbl) return (float)dbl;
            if (v is float flt) return flt;
            return float.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? parsed : fallback;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static object ReadValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ReadObject(s, ref i);
            if (c == '[') return ReadArray(s, ref i);
            if (c == '"') return ReadString(s, ref i);
            if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
            if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
            if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
            return ReadNumber(s, ref i);
        }

        private static Dictionary<string, object> ReadObject(string s, ref int i)
        {
            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            i++; // skip '{'
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return dict; }

            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] == '}') { i++; break; }
                string key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                dict[key] = ReadValue(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
            }
            return dict;
        }

        private static List<object> ReadArray(string s, ref int i)
        {
            var list = new List<object>();
            i++; // skip '['
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }

            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] == ']') { i++; break; }
                list.Add(ReadValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
            }
            return list;
        }

        private static string ReadString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return "";
            i++; // skip '"'
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char esc = s[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int cp))
                            {
                                sb.Append((char)cp);
                                i += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static double ReadNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E'))
                i++;
            string tok = s.Substring(start, i - start);
            return double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
        }
    }

    /// <summary>
    /// Zero-dependency JSON form renderer driven exclusively by standardized named styles from <see cref="MfdTheme"/>.
    /// Every interaction invokes <see cref="TacticalMapApi.NotifyFormEvent"/> (and legacy OnFormChanged).
    /// </summary>
    internal static class MfdJsonFormRenderer
    {
        public static bool Render(
            RectTransform container,
            string json,
            Action<MfdFormEvent> onLocalEvent = null,
            Dictionary<string, MfdRenderedControl> outControls = null)
        {
            if (container == null || string.IsNullOrWhiteSpace(json)) return false;

            MfdFormDefinition def = MfdJsonFormParser.Parse(json);
            if (def == null || def.fields == null)
            {
                Plugin.Log?.LogError($"[Form] Failed to parse form or empty fields array.");
                return false;
            }

            if (def.clearContainer)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.Destroy(container.GetChild(i).gameObject);
            }

            float availW = container.rect.width > 120f ? container.rect.width - 20f : 310f;
            float y = -8f;
            string formId = def.formId ?? "";

            void Emit(MfdFormField field, string eventType, string eventName, string value)
            {
                if (string.IsNullOrEmpty(eventName))
                    eventName = $"{field.id}.{eventType}";
                var evt = new MfdFormEvent(formId, field.id ?? "", eventType, eventName, value ?? "", field.payload ?? "");
                TacticalMapApi.NotifyFormEvent(evt.FormId, evt.ElementId, evt.EventType, evt.EventName, evt.Value, evt.Payload);
                onLocalEvent?.Invoke(evt);
            }

            if (!string.IsNullOrEmpty(def.title))
            {
                var titleTmp = CreateText(container, "FormTitle", def.title.ToUpperInvariant(), MfdTheme.Panel.TitleText, TextAlignmentOptions.Center, MfdTheme.Ink);
                PlaceTop(titleTmp.rectTransform, 0f, y, availW, 28f);
                y -= 34f;
                AddLine(container, y, availW, MfdTheme.Panel.BorderColor);
                y -= 14f;
            }

            int drawnCount = 0;
            for (int i = 0; i < def.fields.Length; i++)
            {
                var f = def.fields[i];
                if (f == null || string.IsNullOrEmpty(f.type)) continue;

                string kind = f.type.Trim().ToLowerInvariant();
                MfdControlStyleSpec style = MfdTheme.GetControl(f.stylePreset);
                float rowH = f.h > 1f ? f.h : (kind == "section" ? 28f : (kind == "select" ? 44f : 42f));
                float rowW = f.w > 1f ? f.w : availW;

                if (kind == "label")
                {
                    var lblTmp = CreateText(container, "Lbl_" + f.id, (f.label ?? f.stringValue ?? "").ToUpperInvariant(), style.Text, TextAlignmentOptions.MidlineLeft, style.ColorEnabled);
                    PlaceTop(lblTmp.rectTransform, f.x, f.y != 0f ? f.y : y, rowW, rowH);
                    if (f.y == 0f) y -= (rowH + 6f);
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, f.stringValue ?? "");
                    drawnCount++;
                    continue;
                }

                if (kind == "section")
                {
                    var sec = CreateSectionFrame(container, "Sec_" + f.id, f.y != 0f ? f.y : y, rowW, rowH, MfdTheme.Panel.BgColor, MfdTheme.Panel.BorderColor);
                    var sl = CreateText(sec, "Title", (f.label ?? "").ToUpperInvariant(), MfdTheme.Panel.SectionLabelText, TextAlignmentOptions.MidlineLeft, MfdTheme.Panel.BorderColor);
                    PlaceLeft(sl.rectTransform, 10f, 0f, rowW - 20f, rowH);
                    if (f.y == 0f) y -= (rowH + 8f);
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, f.label ?? "");
                    drawnCount++;
                    continue;
                }

                if (kind == "button")
                {
                    float btnW = f.w > 1f ? f.w : availW;
                    float btnH = f.h > 1f ? f.h : Mathf.Max(32f, style.SizeDelta.y);
                    string btnText = string.IsNullOrEmpty(f.stringValue) ? (f.label ?? f.id ?? "BUTTON") : f.stringValue;
                    var btn = CreatePresetButton(container, "Btn_" + f.id, btnText.ToUpperInvariant(), style, active: true, out Image frameImg, out TextMeshProUGUI tmp);
                    var brt = btn.transform as RectTransform;
                    if (f.y != 0f || f.x != 0f)
                        PlaceTop(brt, f.x, f.y != 0f ? f.y : y, btnW, btnH);
                    else
                    {
                        PlaceTop(brt, 0f, y, btnW, btnH);
                        y -= (btnH + 10f);
                    }

                    var captured = f;
                    btn.onClick.AddListener(() => Emit(captured, "onClick", captured.onClick, btnText));
                    if (outControls != null && !string.IsNullOrEmpty(f.id))
                        outControls[f.id] = new MfdRenderedControl { Id = f.id, StylePreset = f.stylePreset, FrameImage = frameImg, Label = tmp, Style = style };
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, btnText);
                    drawnCount++;
                    continue;
                }

                if (kind == "toggle" || kind == "checkbox")
                {
                    bool state = f.boolValue;
                    float btnW = f.w > 1f ? f.w : availW;
                    float btnH = f.h > 1f ? f.h : Mathf.Max(28f, style.SizeDelta.y);
                    string btnText = string.IsNullOrEmpty(f.label) ? (state ? "ON" : "OFF") : f.label.ToUpperInvariant();
                    var btn = CreatePresetButton(container, "Tog_" + f.id, btnText, style, state, out Image frameImg, out TextMeshProUGUI tmp);
                    var brt = btn.transform as RectTransform;
                    PlaceTop(brt, f.x, f.y != 0f ? f.y : y, btnW, btnH);
                    if (f.y == 0f) y -= (btnH + 10f);

                    var captured = f;
                    btn.onClick.AddListener(() =>
                    {
                        state = !state;
                        Color c = state ? style.ColorEnabled : style.ColorDisabled;
                        if (frameImg != null) frameImg.color = c;
                        if (tmp != null) tmp.color = c;
                        Emit(captured, "onClick", captured.onClick, state ? "true" : "false");
                        Emit(captured, "onChange", captured.onChange, state ? "true" : "false");
                    });
                    if (outControls != null && !string.IsNullOrEmpty(f.id))
                        outControls[f.id] = new MfdRenderedControl { Id = f.id, StylePreset = f.stylePreset, FrameImage = frameImg, Label = tmp, Style = style };
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, state ? "true" : "false");
                    drawnCount++;
                    continue;
                }

                if (kind == "select" && f.options != null && f.options.Length > 0)
                {
                    var box = CreateSectionFrame(container, "SelRow_" + f.id, f.y != 0f ? f.y : y, rowW, rowH, new Color(0f, 0f, 0f, 0.22f), MfdTheme.Panel.BorderColor);
                    if (f.y == 0f) y -= (rowH + 10f);

                    var lbl = CreateText(box, "Label", (f.label ?? f.id ?? "SELECT").ToUpperInvariant(), MfdTheme.Panel.SectionLabelText, TextAlignmentOptions.MidlineLeft, MfdTheme.Ink);
                    PlaceLeft(lbl.rectTransform, 10f, 0f, 92f, rowH);

                    TMP_Dropdown dd = CreateNativeSelect(box, f, rowW - 114f, 28f, out MfdRenderedControl ctrl);
                    var captured = f;
                    if (dd != null)
                    {
                        dd.onValueChanged.AddListener(idx =>
                        {
                            string val = (idx >= 0 && idx < captured.options.Length) ? captured.options[idx] : "";
                            Emit(captured, "onChange", captured.onChange, val);
                        });
                        if (outControls != null && !string.IsNullOrEmpty(f.id))
                            outControls[f.id] = ctrl;
                    }
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, f.stringValue ?? f.options[0]);
                    drawnCount++;
                    continue;
                }

                if (kind == "slider")
                {
                    var box = CreateSectionFrame(container, "SldRow_" + f.id, f.y != 0f ? f.y : y, rowW, rowH, new Color(0f, 0f, 0f, 0.22f), MfdTheme.Panel.BorderColor);
                    if (f.y == 0f) y -= (rowH + 10f);

                    var lbl = CreateText(box, "Label", (f.label ?? f.id ?? "SLIDER").ToUpperInvariant(), MfdTheme.Panel.SectionLabelText, TextAlignmentOptions.MidlineLeft, MfdTheme.Ink);
                    PlaceLeft(lbl.rectTransform, 10f, 0f, 92f, rowH);

                    var valTmp = CreateText(box, "Val", f.floatValue.ToString("0"), MfdTheme.Slider.ValueText, TextAlignmentOptions.MidlineRight, MfdTheme.Slider.FillColor);
                    PlaceRight(valTmp.rectTransform, -10f, 0f, 44f, 24f);

                    var slider = CreateStyledSlider(box, 108f, Mathf.Max(60f, rowW - 166f), f.min, f.max, f.floatValue);
                    var captured = f;
                    slider.onValueChanged.AddListener(v =>
                    {
                        valTmp.text = v.ToString("0");
                        Emit(captured, "onChange", captured.onChange, v.ToString("0.0"));
                    });
                    if (!string.IsNullOrEmpty(f.onDraw)) Emit(f, "onDraw", f.onDraw, f.floatValue.ToString("0.0"));
                    drawnCount++;
                }
            }

            Plugin.Log?.LogInfo($"[Form] Rendered '{formId}' ({drawnCount} element(s)).");
            return drawnCount > 0;
        }

        public static Button CreatePresetButton(Transform parent, string name, string text, MfdControlStyleSpec style, bool active,
            out Image frameImage, out TextMeshProUGUI labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);

            // Smooth vertical-gradient dark translucent button interior matching vanilla MFD buttons.
            // Never paint a button's interior solid green/yellow/gray.
            var bgImg = go.AddComponent<Image>();
            bgImg.sprite = MfdTheme.ButtonFillSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;

            Color stateColor = active ? style.ColorEnabled : style.ColorDisabled;
            Color frameColor = MfdTheme.SoftenBorder(stateColor, active ? 0.88f : 0.58f);

            var bGo = new GameObject("Border", typeof(RectTransform));
            bGo.layer = go.layer;
            bGo.transform.SetParent(go.transform, false);
            var brt = (RectTransform)bGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            // Smooth antialiased 9-sliced hollow frame with subtle rounded corner bevel
            frameImage = bGo.AddComponent<Image>();
            frameImage.sprite = MfdTheme.ButtonFrameSprite;
            frameImage.type = Image.Type.Sliced;
            frameImage.color = frameColor;
            frameImage.raycastTarget = false;

            labelTmp = CreateText(go.transform, "Label", text, style.Text, TextAlignmentOptions.Center, stateColor);
            labelTmp.enableAutoSizing = true;
            labelTmp.fontSizeMin = 8f;
            labelTmp.fontSizeMax = Mathf.Clamp(style.Text.FontSize, 9f, 13f);
            labelTmp.overflowMode = TextOverflowModes.Ellipsis;
            var lrt = labelTmp.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(5f, 1f);
            lrt.offsetMax = new Vector2(-5f, -1f);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            return btn;
        }

        private static TMP_Dropdown CreateNativeSelect(RectTransform parent, MfdFormField f, float width, float height, out MfdRenderedControl ctrl)
        {
            ctrl = null;
            var selectStyle = MfdTheme.Select;
            TMP_Dropdown dd;

            if (selectStyle.SourceDropdown != null)
            {
                var ddGo = UnityEngine.Object.Instantiate(selectStyle.SourceDropdown.gameObject, parent);
                ddGo.name = "Select_" + f.id;
                dd = ddGo.GetComponent<TMP_Dropdown>();
                dd.onValueChanged = new TMP_Dropdown.DropdownEvent();
                PlaceRight(ddGo.transform as RectTransform, -10f, 0f, width, height);
            }
            else
            {
                var ddGo = new GameObject("Select_" + f.id, typeof(RectTransform));
                ddGo.layer = parent.gameObject.layer;
                ddGo.transform.SetParent(parent, false);
                var img = ddGo.AddComponent<Image>();
                img.color = selectStyle.BgColor;
                dd = ddGo.AddComponent<TMP_Dropdown>();
                PlaceRight(dd.transform as RectTransform, -10f, 0f, width, height);

                var capTmp = CreateText(ddGo.transform, "Label", f.options[0], selectStyle.CaptionText, TextAlignmentOptions.MidlineLeft, selectStyle.BorderColor);
                capTmp.rectTransform.anchorMin = Vector2.zero;
                capTmp.rectTransform.anchorMax = Vector2.one;
                capTmp.rectTransform.offsetMin = new Vector2(8f, 0f);
                capTmp.rectTransform.offsetMax = new Vector2(-24f, 0f);
                dd.captionText = capTmp;
            }

            dd.ClearOptions();
            dd.AddOptions(new List<string>(f.options));

            int initialIdx = 0;
            if (!string.IsNullOrEmpty(f.stringValue))
            {
                int found = Array.FindIndex(f.options, o => string.Equals(o, f.stringValue, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) initialIdx = found;
            }
            dd.value = initialIdx;
            dd.RefreshShownValue();

            ctrl = new MfdRenderedControl
            {
                Id = f.id,
                StylePreset = "select",
                Dropdown = dd,
                Label = dd.captionText as TextMeshProUGUI,
                Style = MfdTheme.GetControl("default")
            };
            return dd;
        }

        private static Slider CreateStyledSlider(RectTransform parent, float leftX, float width, float min, float max, float initial)
        {
            var s = MfdTheme.Slider;
            var go = new GameObject("Slider", typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var srt = (RectTransform)go.transform;
            srt.anchorMin = new Vector2(0f, 0.5f);
            srt.anchorMax = new Vector2(0f, 0.5f);
            srt.pivot = new Vector2(0f, 0.5f);
            srt.anchoredPosition = new Vector2(leftX, 0f);
            srt.sizeDelta = new Vector2(width, s.Height);

            var track = new GameObject("Background", typeof(RectTransform));
            track.layer = go.layer;
            track.transform.SetParent(srt, false);
            track.AddComponent<Image>().color = s.TrackColor;
            var trt = (RectTransform)track.transform;
            trt.anchorMin = new Vector2(0f, 0.42f);
            trt.anchorMax = new Vector2(1f, 0.58f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.layer = go.layer;
            fillArea.transform.SetParent(srt, false);
            var fart = (RectTransform)fillArea.transform;
            fart.anchorMin = new Vector2(0f, 0.42f);
            fart.anchorMax = new Vector2(1f, 0.58f);
            fart.offsetMin = Vector2.zero;
            fart.offsetMax = Vector2.zero;

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.layer = go.layer;
            fill.transform.SetParent(fart, false);
            fill.AddComponent<Image>().color = s.FillColor;
            var frt = (RectTransform)fill.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.layer = go.layer;
            handleArea.transform.SetParent(srt, false);
            var hart = (RectTransform)handleArea.transform;
            hart.anchorMin = Vector2.zero;
            hart.anchorMax = Vector2.one;
            hart.offsetMin = new Vector2(4f, 0f);
            hart.offsetMax = new Vector2(-4f, 0f);

            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.layer = go.layer;
            handle.transform.SetParent(hart, false);
            var handleImg = handle.AddComponent<Image>();
            handleImg.color = s.HandleColor;
            var hrt = (RectTransform)handle.transform;
            hrt.sizeDelta = s.HandleSize;

            var slider = go.AddComponent<Slider>();
            slider.fillRect = frt;
            slider.handleRect = hrt;
            slider.targetGraphic = handleImg;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = Mathf.Clamp(initial, min, max);
            return slider;
        }

        private static RectTransform CreateSectionFrame(Transform parent, string name, float topY, float w, float h, Color bgColor, Color borderColor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var bg = go.AddComponent<Image>();
            bg.sprite = MfdTheme.ButtonFillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.55f);
            bg.raycastTarget = false;

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, topY);
            rt.sizeDelta = new Vector2(w, h);

            var fGo = new GameObject("Frame", typeof(RectTransform));
            fGo.layer = go.layer;
            fGo.transform.SetParent(rt, false);
            var frt = (RectTransform)fGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fImg = fGo.AddComponent<Image>();
            fImg.sprite = MfdTheme.ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = MfdTheme.SoftenBorder(borderColor, 0.58f);
            fImg.raycastTarget = false;
            return rt;
        }

        private static void AddLine(Transform parent, float y, float w, Color c)
        {
            var g = new GameObject("Line", typeof(RectTransform));
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            var img = g.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            var rt = (RectTransform)g.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, 1.5f);
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, MfdTextStyleSpec style,
            TextAlignmentOptions align, Color color)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            var tmp = g.AddComponent<TextMeshProUGUI>();
            style.ApplyTo(tmp, color);
            tmp.text = text;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static void PlaceTop(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void PlaceLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void PlaceRight(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
