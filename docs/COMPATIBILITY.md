# Compatibility Guide

`TacticalMapMFD` lets third-party Nuclear Option mods add native MFD-style panels, buttons, toggles, dropdowns, and sliders without bundling custom UI shaders or breaking cockpit immersion.

> **Important:** Compatibility patches in `Compat/` are **C# soft-reflection modules**, **not** codeless standalone `.json` files. The `MfdJsonForm` (`schemaVersion: 2`) renderer only describes optional declarative UI layout and string event names — reading live telemetry, toggling options, and calling another mod's methods still require C# code. For new compat modules, you can skip JSON entirely and call `MfdTheme` + `MfdJsonFormRenderer.CreatePresetButton(...)` directly from C#.

A reference template is included in **[`Compat/TemplateCompat.cs`](../Compat/TemplateCompat.cs)** (`Enabled = false` by default so it stays hidden in-game), sized identically to the vanilla **TGT (`TargetListSelector`)** panel. Every label in the template uses a descriptive find-and-replace name (such as `"Panel Toggle Button"`, `"Panel Title"`, and `"Section Header Label"`) and showcases every supported control and style preset.

---

## 1. Requirements

- **Runtime:** BepInEx 5 (Unity 6 Mono) for Nuclear Option.
- **No hard dependency required:** You can integrate either by:
  1. **Soft reflection compat module in C#** (like [`Compat/NoAutopilotCompat.cs`](../Compat/NoAutopilotCompat.cs)) checking `Chainloader.PluginInfos.ContainsKey("<target.plugin.guid>")`.
  2. **Public API (`TacticalMapApi`)** — subscribe to `TacticalMapApi.OnFormEvent` and build controls via `MfdTheme` / `MfdJsonFormRenderer` (or optional JSON layout via `TacticalMapApi.DrawFormFromJson(json, container)`).
- **Panel template:** New bezel panels clone a native `MFDScreen` (`PALA`) and use `MfdTheme.ApplySmoothPanelBackdrop(rectTransform)` for the frosted vertical-gradient background and subtle bevel border.

---

## 2. How Compatibility Works

1. **Copy the template:** Start from [`Compat/TemplateCompat.cs`](../Compat/TemplateCompat.cs), rename the class, set `Enabled = true` (or gate it on `Chainloader.PluginInfos.ContainsKey(TargetPluginGuid)`), and replace the placeholder labels.
2. **Claim a free bezel slot** on `VirtualMFD` via the shared `MfdMapShell.InstallClonedPalaPanel(...)` helper (used by `InstallTemplateCompatPanel`, `InstallAutopilotCompatPanel`, and `InstallWpnPanel`).
3. **Build the panel** using `MfdTheme.ApplySmoothPanelBackdrop(...)` and render controls directly with `MfdJsonFormRenderer.CreatePresetButton(...)` (or optionally `MfdJsonFormRenderer.Render(container, json, onLocalEvent)`).
4. **Wire behavior & live updates in C#** via event callbacks, soft reflection, and `LateUpdate()`.

---

## 3. JSON Form Schema (`schemaVersion: 2`)

Top-level object:

```json
{
  "schemaVersion": 2,
  "formId": "com.example.mymod.panel",
  "target": "your_mod_page_id",
  "title": "PANEL TITLE",
  "clearContainer": true,
  "fields": [ ... ]
}
```

| Field | Type | Description |
| :--- | :--- | :--- |
| `schemaVersion` | `int` | Schema version (`2`). |
| `formId` | `string` | Unique identifier sent back with every `MfdFormEvent`. |
| `target` | `string` | Target panel ID (`"your_mod_page_id"`, `"autopilot"`, `"map"`, `"tgt"`, `"hud"`, or custom). |
| `title` | `string` | Optional centered header rendered at the top of the panel. |
| `clearContainer` | `bool` | Clears existing child objects in the container before drawing (default `true`). |
| `fields` | `array` | Ordered list of controls to render. |

### Supported Input Types (`fields[].type`)

| Type | Control Rendered | Emitted Events |
| :--- | :--- | :--- |
| `label` | Static TextMeshPro readout | `onDraw` |
| `section` | Soft bordered section banner | `onDraw` |
| `button` | Clickable dark-fill hollow-border button | `onDraw`, `onClick` |
| `toggle` | Stateful button toggling border & text color | `onDraw`, `onClick`, `onChange` (`"true"` / `"false"`) |
| `checkbox` | Standardized toggle preset for boolean options | `onDraw`, `onClick`, `onChange` (`"true"` / `"false"`) |
| `select` | Cloned native `TMP_Dropdown` (`InfoPanel_Faction`) | `onDraw`, `onChange` (selected option text) |
| `slider` | Styled horizontal slider with numeric readout | `onDraw`, `onChange` (formatted value) |

### Field Properties

| Property | Type | Notes |
| :--- | :--- | :--- |
| `id` | `string` | Element identifier returned in `MfdFormEvent.ElementId`. |
| `type` | `string` | One of the supported input types above. |
| `label` | `string` | Display text (uppercased automatically for MFD style). |
| `stylePreset` | `string` | Standardized theme preset name (see table below). |
| `options` | `string[]` | Dropdown entries (required for `select`). |
| `stringValue` | `string` | Initial option (`select`) or override button text. |
| `boolValue` | `bool` | Initial state for `toggle` / `checkbox`. |
| `floatValue` | `float` | Initial value for `slider`. |
| `min`, `max` | `float` | Range bounds for `slider` (defaults `0` to `100`). |
| `x`, `y`, `w`, `h` | `float` | Optional explicit top-anchored placement (`0` uses auto-flow layout). |
| `row` | `string` | Optional row grouping identifier. |
| `onDraw` | `string` | Event name emitted when rendered. |
| `onClick` | `string` | Event name emitted when clicked. |
| `onChange` | `string` | Event name emitted when value changes. |
| `payload` | `string` | Arbitrary metadata echoed back unchanged in `MfdFormEvent.Payload`. |

---

## 4. Standardized Style Presets (`stylePreset`)

All presets are captured at runtime directly from Nuclear Option's live UI (`MfdTheme.CaptureFromLiveUi`). Every button shares the same smooth dark translucent interior — only its antialiased hollow border and text color change with state.

| Preset Name | Vanilla Source |
| :--- | :--- |
| `default` | `MapOptions_ToggleButton` |
| `map_toggle` | `MapOptions_ToggleButton` |
| `checkbox` | `MapOptions_ToggleButton` |
| `laser` | `TargetListSelector.toggleLaser` |
| `hud_follow` | `TargetListSelector.toggleFollowHUD` |
| `friendly` | `TargetListSelector.toggleFactionItems[0]` |
| `enemy` | `TargetListSelector.toggleFactionItems[1]` |
| `reset_filter` | `TargetListSelector.resetButton*` |
| `clear_targets` | `TargetListSelector.clearButton*` |
| `hud_toggle` | `HUDOptions_ToggleButton` |
| `select` | `InfoPanel_Faction.currentDisplayDropdown` |

---

## 5. Receiving Events (`MfdFormEvent`)

```csharp
TacticalMapApi.OnFormEvent += evt =>
{
    // evt.FormId      -> "com.example.mymod.panel"
    // evt.ElementId   -> "btn_laser"
    // evt.EventType   -> "onDraw" | "onClick" | "onChange"
    // evt.EventName   -> custom event name from JSON
    // evt.Value       -> button text, "true"/"false", selected option, or slider value
    // evt.Payload     -> optional JSON payload string
};
```

---

## 6. Reference Implementations

- **[Template Panel (`Compat/TemplateCompat.cs`)](../Compat/TemplateCompat.cs)** — Hidden reference template (`TabLabel = "TPL"`, `Enabled = false`) containing all JSON schema options, field types, and presets.
- **[NOAutopilot Compat (`Compat/NoAutopilotCompat.cs`)](../Compat/NoAutopilotCompat.cs)** — Complete real-world integration for **[NOAutopilot](https://github.com/qwerty1423/no-autopilot-mod)** (`com.qwerty1423.NOAutopilot`), wiring live telemetry, numeric inputs, toggles, waypoint controls, and config entries into an `AP` MFD panel with zero hard DLL dependency.
