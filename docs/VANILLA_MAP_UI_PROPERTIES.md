# Vanilla Nuclear Option Map UI — Input & Style Property Catalog

Verified directly against `Assembly-CSharp.dll` via Mono.Cecil inspection.  
Nuclear Option uses **Unity UGUI + TextMeshPro** with a lightweight `ScriptableObject` style system (`NuclearOption.UIStyleSystem`). Runtime serialized pixel dimensions, exact RGBA colors, sprites, and font asset references live inside Unity scene/prefab assets and are captured dynamically at runtime by `MfdTheme.CaptureFromLiveUi()` — not hardcoded.

---

## 1. Global Style System (`NuclearOption.UIStyleSystem`)

| Type | Kind | Key Fields / Properties | Purpose |
|---|---|---|---|
| `ThemeManager` | static class | `Active` (`ThemeGroup`), `Vanilla` (`ThemeGroup`), `StyleLabels`, `ThemeGroupChanged` (`SafeEvent`) | Holds active theme group and notifies UI components when the player switches themes. |
| `Theme` | `ScriptableObject` | `Id`, `ButtonStyles` (`List<ButtonStyleItem>`), `ImageStyles` (`List<ImageStyleItem>`), `TextStyles` (`List<TextStyleItem>`) | JSON-loadable named style collections keyed by `StyleLabel`. |
| `ButtonStyle` | class | `Color` (`Color`), `Text` (`TextStyle`) | Base tint + text style for themed buttons. |
| `ImageStyle` | class | `Color` (`Color`) | Tint color for themed UI images/borders. |
| `TextStyle` | class | `Color` (`Color`), `Font` (`TMP_FontAsset`), `Material` (`Material`) | Font asset, material, and color for TMP text. |
| `ColorTheme` | `ScriptableObject` | `MapBackground`, `MapIconFriendly`, `MapIconHostile`, `MapIconNeutral`, `*Selected`, `HudUnit*`, `Warning`, `Alert`, `AllClear`, `DetectedPing`, `PassivePing`, `TargetPing` | Semantic palette tokens for map background, unit icons, and tactical pings. |
| `ThemeSetter` | `MonoBehaviour` | `theme`, `previousTheme`, `themeContext` | Applies a `Theme` on `Awake()` / restores on `OnDestroy()`. |

> **Important difference from CSS:** There is no automatic cascade/inheritance. Newly created `GameObject`s do not receive styles unless they clone a styled prefab, attach a `ThemeSetter`, or explicitly read and apply colors in code.

---

## 2. Panels & Bezel Toggle Buttons (`VirtualMFD` & `MFDScreen`)

| Component | Key Fields | Behavior & Positioning |
|---|---|---|
| `VirtualMFD` | `leftButtons` (`List<Button>`), `rightButtons` (`List<Button>`), `leftScreens` (`List<MFDScreen>`), `rightScreens` (`List<MFDScreen>`), `showPos` (`Vector3`), `hidePos` (`Vector3`), `activeLeft`, `activeRight` | 6 left + 6 right bezel buttons toggling corresponding `MFDScreen` panels. |
| `MFDScreen` | `displayPanel` (`GameObject`), `highlight` (`Image`), `label` (`TextMeshProUGUI`), `shortName` (`string`), `isActive` (`bool`), `aircraftOnly` (`bool`), `virtualMFD` (`VirtualMFD`) | `ShowScreen(posShow)` activates `displayPanel`, sets `transform.localPosition = posShow` (vertically centered by `VirtualMFD`), enables `highlight` border image, and sets `isActive = true`. `CloseScreen(posClose)` reverses this. |

**Bezel button state differentiation:**
- **Enabled / Active:** `MFDScreen.highlight.enabled = true` (green border frame visible).
- **Passive / Inactive:** `MFDScreen.highlight.enabled = false` (only base button background + dim/standard label shown).
- **Disabled / Unassigned (`-`):** No `MFDScreen` assigned to slot.

---

## 3. Vanilla Map UI Form Inputs

### 3.1 Map Options Toggle Button (`MapOptions_ToggleButton`)
Used on **`MAP OPTIONS`** (`OBJ`, `TARGET`, `JAMMING`, `LABELS`, `HIDE`, `INFO`, `AMMO`, `ORDERS`, `TINY`, `SMALL`, `MEDIUM`, `LARGE`, `PILOT`, `AIRBASE`).

| Field | Type | Visibility | Role |
|---|---|---|---|
| `colorIsOn` | `Color` | private | Enabled/ON border & label tint. |
| `colorIsOff` | `Color` | private | Disabled/OFF border & label tint. |
| `image` | `Image` | private | Frame/border graphic tinted between `colorIsOn` / `colorIsOff`. |
| `label` | `TextMeshProUGUI` | private | Button text tinted between `colorIsOn` / `colorIsOff`. |
| `status` | `bool` | public | Current on/off state. |
| `isActive` | `bool` | public | Interactable/active flag. |
| `onFocus` | `bool` | public | Pointer hover/focus state. |
| `OnToggleMethod` | `CallBackEvent` | public | Callback fired when toggled. |

**State differentiation (`SetColor()`):** Background image is identical for every button. Only `image.color` (border) and `label.color` switch between `colorIsOn` (enabled) and `colorIsOff` (disabled/off). Subscribes to `OnThemeGroupChanged`.

### 3.2 Target Selection Toggle Button (`TargetListSelector_ToggleButton`)
Used on **`TARGET SELECTION`** (`FRIENDLY`, `ENEMY`, `LASER`, `HUD`, `AIR`, `MSL`, `GND`, `BLD`, `SHP`, and vehicle type icons).

| Field | Type | Visibility | Role |
|---|---|---|---|
| `colorIsOn` | `Color` | private | Enabled/ON border & label tint (note: `FRIENDLY` is blue, `ENEMY` is red, `LASER`/`HUD`/categories are green). |
| `colorIsOff` | `Color` | private | Disabled/OFF border & label tint. |
| `image` | `Image` | public | Frame/border graphic tinted on state change. |
| `label` | `TextMeshProUGUI` | public | Button text tinted on state change. |
| `status` | `bool` | public | Current toggle state. |
| `isActive` | `bool` | public | Interactable/active flag. |
| `onFocus` | `bool` | public | Pointer hover/focus state. |
| `context` | `ButtonContext` | private | Filter category context. |
| `OnToggle` | `Action` | private | Event raised on toggle. |

**Preset sources on `TargetListSelector`:**
- **`laser` preset:** `TargetListSelector.toggleLaser`
- **`hud_follow` preset:** `TargetListSelector.toggleFollowHUD`
- **`friendly` preset:** `TargetListSelector.toggleFactionItems[0]`
- **`enemy` preset:** `TargetListSelector.toggleFactionItems[1]`

### 3.3 Target Selection Action Buttons (`TargetListSelector`)
Used for **`RESET FILTER`** and **`CLEAR TARGETS`**.

| Button | Image Field | Label Field | Color Field | Style Preset Key |
|---|---|---|---|---|
| `RESET FILTER` | `resetButtonImage` (`Image`) | `resetButtonLabel` (`TextMeshProUGUI`) | `resetColor` (`Color`) | `"reset_filter"` |
| `CLEAR TARGETS` | `clearButtonImage` (`Image`) | `clearButtonLabel` (`TextMeshProUGUI`) | `clearColor` (`Color`) | `"clear_targets"` |

### 3.4 HUD Options Toggle Button (`HUDOptions_ToggleButton`)
Used on **`HUD OPTIONS`** (`NAV`, `GUN`, `A2A`, `A2G`, `EW`, `LOG`, category/vehicle/building toggles, `MAXIMIZE`).

| Field | Type | Visibility | Role |
|---|---|---|---|
| `colorIsOn` | `Color` | private | Enabled/ON border & label tint. |
| `colorIsOff` | `Color` | private | Disabled/OFF border & label tint. |
| `image` | `Image` | private | Frame/border graphic tinted on state change. |
| `label` | `TextMeshProUGUI` | private | Button text tinted on state change. |
| `status` | `bool` | public | Current toggle state. |
| `onFocus` | `bool` | public | Pointer hover/focus state. |
| `category` | `HUDOptions_Category` | private | Associated HUD category. |
| `context` | `ButtonContext` | private | Mode/category/type context. |
| `settings` | `HUDOptions_Priorities` | public | Backing priority settings object. |

### 3.5 Select / Dropdown (`InfoPanel_Faction.currentDisplayDropdown`)
Used on **`PALA`** and **`BDF`** faction panels (`FORCES`, `PLAYERS`, `AIRBASES`, `RESERVES`, `LOSSES`, `VALUE`, `MANPOWER`).

| Field | Type | Role |
|---|---|---|
| `currentDisplayDropdown` | `TMP_Dropdown` | Native TextMeshPro dropdown control (`captionText`, `itemText`, `template`, `targetGraphic`, `colors`, `options`). |

**Preset key:** `"select"` — cloned directly from `InfoPanel_Faction.currentDisplayDropdown` at runtime so dropdown box, arrow, border, popup list, hover highlight, font, and font size match `PALA` 1:1.

### 3.6 Slider & Checkbox (Extended JSON Controls)
- **Native map panels do not expose a standalone `UnityEngine.UI.Slider` or `Toggle`.**
- In `MfdJsonFormRenderer`:
  - **`checkbox`** / **`toggle`** uses the exact native `MapOptions_ToggleButton` border-only style (`colorEnabled` / `colorDisabled`, unchanged dark background).
  - **`slider`** uses captured native track/fill/handle colors derived from `MfdTheme.GetControl("default")` and exact native font/fontSize for label and numeric readout.

---

## 4. Runtime Capture

`MfdTheme.CaptureFromLiveUi()` runs automatically when the tactical map is opened and extracts live serialized values from:
1. `VirtualMFD` (bezel buttons & highlight images)
2. `MapOptions` (panel background, section headers, `MapOptions_ToggleButton`)
3. `TargetListSelector` (`toggleLaser`, `toggleFollowHUD`, `toggleFactionItems`, `resetButton*`, `clearButton*`)
4. `HUDOptions` (`HUDOptions_ToggleButton`)
5. `InfoPanel_Faction` (`currentDisplayDropdown` `TMP_Dropdown`)
