<!-- ARCH-VERSION: 1.2.0 -->

# TacticalMapMFD — Architecture

Indexed architecture map for `oguzdeler/TacticalMapMFD` (BepInEx 5 plugin for Nuclear Option, Unity 6 Mono, `net48`, plugin version `1.1.0`, API version `2`).

## Index — read a slice, not the file

| Topic | Section | Grep anchor |
| --- | --- | --- |
| System diagram (mod / game / platform) | L0 | `^## L0` |
| Lifecycle & frame timeline | L1.1 | `^### L1\.1` |
| Map input routing & vanilla bug workarounds | L1.2 | `^### L1\.2` |
| MFD shell, theme, UI helpers & JSON form API v2 | L1.3 | `^### L1\.3` |
| WPN panel, cycle order, universal reload compat & fuel dump | L1.4 | `^### L1\.4` |
| Map features (airbases, nav/landing, region select, terrain) | L1.5 | `^### L1\.5` |
| Soft-reflection compat (`Compat/`) | L1.6 | `^### L1\.6` |
| Configuration & settings | L1.7 | `^### L1\.7` |
| Complete file & type node index | Node index | `^## Node index` |
| All `[HarmonyPatch]` targets & reflected game types | Game types we patch or read | `^## Game types we patch or read` |
| Maintenance checklist | Keeping this current | `^## Keeping this current` |

## L0 — System map

```mermaid
flowchart LR
    classDef mod fill:#1e3a5f,stroke:#4ea1ff,color:#e8f2ff
    classDef game fill:#3b2d1f,stroke:#d99a4e,color:#fff3e0
    classDef platform fill:#263238,stroke:#90a4ae,color:#eceff1

    BepInEx["BepInEx 5 + HarmonyX"]:::platform
    Unity["Unity 6 Mono (Update / LateUpdate / OnGUI)"]:::platform

    Plugin["Plugin (src/Plugin.cs)"]:::mod
    Settings["Settings (src/Settings.cs)"]:::mod
    Shell["MfdMapShell + MfdTheme + MfdUi"]:::mod
    Api["TacticalMapApi v2 + MfdJsonForm"]:::mod
    Router["MapInputRouter + MapAccess + VanillaWorkarounds"]:::mod
    Wpn["WpnPanel + WpnCycleOrderPatch + WpnRearmPodPatch"]:::mod
    Features["MapAirbases / NavLanding / RegionSelector / TerrainPalette"]:::mod
    Compat["NoAutopilotCompat / TemplateCompat"]:::mod

    GameMap["DynamicMap / AirbaseMapIcon / MapToolTip / TargetListSelector"]:::game
    GameMfd["VirtualMFD / AirbaseOverlay / PhysicalAirbaseOverlay"]:::game
    GameAc["Aircraft / WeaponManager / WeaponStation"]:::game

    BepInEx --> Plugin
    Unity --> Plugin
    Plugin --> Settings
    Plugin --> Shell
    Plugin --> Router
    Plugin --> Wpn
    Plugin --> Features
    Plugin --> Compat
    Compat --> Api
    Api --> Shell
    Shell --> GameMfd
    Router --> GameMap
    Features --> GameMap
    Features --> GameMfd
    Features --> GameAc
    Wpn --> GameAc
    Wpn --> Shell
```

Legend: **Blue** = TacticalMapMFD (`src/`, `Compat/`), **Amber** = Nuclear Option game types (`Assembly-CSharp.dll`), **Slate** = runtime platform.

## L1 — Subsystems

### L1.1 Frame timeline (`src/Plugin.cs`)

- **`Awake()`**: Binds `Settings` (`ConfigEntry` entries across 5 sections), creates Harmony instance, patches all `[HarmonyPatch]` classes, and initializes `WpnPanel`, `MfdMapShell`, and `Compat` modules (`NoAutopilotCompat`; `TemplateCompat` stays disabled).
- **`Update()`**: Drives per-frame polling for `MfdMapShell`, `RegionSelector`, `WpnPanel` (fuel dump progression, HUD/panel updates), and active compat hooks.
- **`LateUpdate()`**: Runs post-game updates where map/overlay transforms or MFD panel state have already settled.
- **`OnGUI()`**: Draws immediate-mode overlays such as the `WpnPanel` HUD fuel dump badge (`DrawHudOverlay`) and `RegionSelector` drag rectangle.
- **`OnDestroy()`**: Cleans up Harmony patches and created UI/particle objects.

### L1.2 Map input routing & vanilla workarounds (`src/Core/`)

- **`MapAccess`** (`src/Core/MapAccess.cs`, 45 lines): Cached Harmony `FieldRef` accessors into `DynamicMap` internals so routing, features, and `NoAutopilotCompat` avoid repeated reflection.
- **`MapInputRouter`** (`src/Core/MapInputRouter.cs`, 207 lines): Intercepts map clicks and icon selections (`DynamicMap.SelectFromMap`, `AirbaseMapIcon.ClickIcon`, `DynamicMap.SelectIcon(Unit)`, `DynamicMap.MapControls`), guarding reads with `Plugin.Cfg != null`.
- **`VanillaWorkarounds`** (`src/Core/VanillaWorkarounds.cs`, 58 lines): Isolated vanilla bug patch (`TargetListSelector.DeselectAll`). Each workaround documents date, root cause, update risk, and `DELETE WHEN GAME UPDATE FIXES THIS ISSUE`.

### L1.3 MFD shell, theme, UI helpers & JSON form API v2 (`src/UI/`, `src/Api/`)

- **`MfdMapShell`** (`src/UI/MfdMapShell.cs`, 737 lines): Patches `VirtualMFD.Start` to integrate custom MFD bezel panels and buttons. Uses the shared `InstallClonedPalaPanel` helper for cloned bezel panels (`Template`, `AP`, `WPN`) and manages JSON-driven injections into `TGT`, `MAP`, and `HUD`.
- **`MfdTheme`** (`src/UI/MfdTheme.cs`, 658 lines): Native Nuclear Option visual styling — frosted vertical-gradient backdrops (`ApplySmoothPanelBackdrop`), dark translucent fills (`ButtonFillSprite`), antialiased hollow 9-sliced borders (`ButtonFrameSprite`), and style spec structs (`MfdTextStyleSpec`, `MfdControlStyleSpec`, `MfdPanelStyleSpec`, `MfdBezelButtonStyleSpec`, `MfdSliderStyleSpec`, `MfdSelectStyleSpec`).
- **`MfdUi`** (`src/UI/MfdUi.cs`, 224 lines): `MfdPointerShield` (blocks click-through from MFD UI to world/map) and shared Unity UI construction helpers.
- **`ITacticalMapApi` & `TacticalMapApi`** (`src/Api/ITacticalMapApi.cs`, 89 lines; `src/Api/TacticalMapApi.cs`, 253 lines): Public API v2 (`ApiVersion = 2`) with `MapInteractionMode`, registration DTOs, and `MfdFormEvent`. See `docs/COMPATIBILITY.md` for consumer usage.
- **`MfdJsonForm`** (`src/Api/MfdJsonForm.cs`, 736 lines): Parses and renders declarative JSON forms (`MfdFormDefinition`, `MfdFormField`, `MfdRenderedControl`, `MfdJsonFormParser`, `MfdJsonFormRenderer`) into native-styled MFD controls.

### L1.4 WPN panel, cycle order, universal reload compat & fuel dump (`src/Features/WpnPanel.cs`, `src/Features/WpnCycleOrderPatch.cs`)

- **`WpnPanel`** (`src/Features/WpnPanel.cs`, 1,824 lines): Native `WPN` MFD panel providing:
  - Station presets and custom weapon cycle ordering.
  - Side-by-side **`SKIP`** and **`JETTISON`** buttons per weapon station row.
  - Generic structural pod/tube capsule jettison (`w is MissileLauncher || HasNonWeaponMesh(pod)`): hides `spawnedPrefab` via `SetActive(false)` without destroying mounts so resupply and reload mods can restore them cleanly.
  - `SyncWeaponIndex`: snaps `WeaponStation.weaponIndex` to the first loaded attached mount after jettison/rearm.
  - **`DUMP FUEL`** toggle (`FuelDumpFractionPerSecond = 0.005f`), wingtip mist `ParticleSystem`, and HUD status badge in `DrawHudOverlay`.
- **`WpnCycleOrderPatch` & `WpnRearmPodPatch`** (`src/Features/WpnCycleOrderPatch.cs`, 66 lines):
  - Overrides `WeaponManager.NextWeaponStation` / `PreviousWeaponStation` to honor custom cycle order and skip flags.
  - `WpnRearmPodPatch` applies Prefix/Postfix patches to `WeaponStation.Rearm(int)` and `WeaponStation.SetAmmoLevel(float)`: restores hidden pods, re-enables non-`JammingPod` `w.enabled`, activates only non-`MountedMissile` GameObjects, and calls `SyncWeaponIndex`. This fixes vanilla's unclamped `weaponIndex--` end-to-start rearm behavior and makes jettisoned hardpoints compatible with Ace Combat Style Reloads and airborne resupply mods.

### L1.5 Map features (`src/Features/`)

- **`MapAirbasesFeature`** (`src/Features/MapAirbasesFeature.cs`, 152 lines): Adapted from `NoMapAirbases` (`https://github.com/NiJeTi/NoMapAirbases`). Reuses `ShowAirbasesMethod` and gates visibility on `Plugin.Cfg.ShowAllFactionBases` (`ALL BASES` toggle). Patches `DynamicMap.Maximize` and dynamically targets `MapToolTip.RefreshAirbaseTooltip` / `MapToolTip.RefreshCarrierTooltip`.
- **`NavLandingGuidance`** (`src/Features/NavLandingGuidance.cs`, 102 lines): Resets gear guidance state on `Aircraft.SetGear(bool)` and hooks `AirbaseOverlay` and `PhysicalAirbaseOverlay` (`UpdateNearestAirbase`, `LateUpdate`).
- **`RegionSelector`** (`src/Features/RegionSelector.cs`, 287 lines): `ALT+drag` multi-select box on the tactical map respecting `TargetListSelector.CheckExclusions`.
- **`TerrainPalette`** (`src/Features/TerrainPalette.cs`, 292 lines): Custom terrain color palettes via `DynamicMap.LoadMapImage` and `DynamicMap.Maximize`.

### L1.6 Soft-reflection compatibility (`Compat/`)

- **`NoAutopilotCompat`** (`Compat/NoAutopilotCompat.cs`, 1,031 lines): Soft reflection integration for `com.qwerty1423.NOAutopilot`. Builds a native `AP` panel sized to the live `TGT` panel and reuses `MapAccess` field refs.
- **`TemplateCompat`** (`Compat/TemplateCompat.cs`, 333 lines): Disabled reference template (`Enabled = false`) illustrating how to add a new soft-compat panel.

### L1.7 Configuration & settings (`src/Settings.cs`)

- **`Settings` & `TerrainPreset`** (`src/Settings.cs`, 92 lines): Defines 8 BepInEx config sections and 32 `ConfigEntry` bindings, persisted to `<game>/BepInEx/config/com.nuclearoption.tacticalmapmfd.cfg`.

## Node index

| File | Lines | Top-level types | Role |
| --- | --- | --- | --- |
| `src/Plugin.cs` | 112 | `Plugin` | Entry point, Harmony bootstrap, Unity lifecycle |
| `src/Settings.cs` | 173 | `TerrainPreset`, `Settings` | BepInEx config (8 sections, 32 entries) |
| `src/Api/ITacticalMapApi.cs` | 89 | `MapInteractionMode`, interfaces/DTOs | Public API v2 contracts |
| `src/Api/MfdJsonForm.cs` | 736 | `MfdFormDefinition`, `MfdFormField`, `MfdRenderedControl`, `MfdJsonFormParser`, `MfdJsonFormRenderer` | JSON form parser & native MFD renderer |
| `src/Api/TacticalMapApi.cs` | 253 | `MfdFormEvent`, `TacticalMapApi` | Public API v2 implementation |
| `src/Core/MapAccess.cs` | 45 | `MapAccess` | Cached Harmony `FieldRef` accessors for `DynamicMap` |
| `src/Core/MapInputRouter.cs` | 213 | `MapInputRouter`, `PatchSelectFromMap`, `PatchAirbaseClickIcon`, `PatchSelectUnitIcon`, `PatchMapControlsFallback` | Map click/icon routing patches |
| `src/Core/MapZoomBlockPatch.cs` | 63 | `MapZoomBlockPatch`, `PatchCameraChaseStateZoomBlock`, `PatchCameraOrbitStateZoomBlock` | Blocks camera zoom leak while map is open |
| `src/Core/VanillaWorkarounds.cs` | 58 | `VanillaWorkarounds`, `PatchTargetListDeselectAll` | Isolated vanilla bug workarounds |
| `src/Features/GpsPanel.cs` | 272 | `GpsWaypointData`, `GpsWaypointStore`, `GpsPanel` | GPS coordinate target manager & JSON persistence |
| `src/Features/MapAirbasesFeature.cs` | 152 | `MapAirbasesFeature`, `DynamicMapMaximizeAirbasesPatch`, `MapToolTipRefreshAirbasePatch` | Base status overlay & tooltips (`NoMapAirbases`) |
| `src/Features/MapNavInput.cs` | 498 | `MapNavInput` | Keyboard/HOTAS map nav & area box select |
| `src/Features/NavLandingGuidance.cs` | 102 | `NavLandingGuidance`, `PatchAircraftSetGearReset`, `PatchAirbaseOverlayUpdate`, `PatchAirbaseOverlayLateUpdate`, `PatchPhysicalAirbaseOverlayUpdate`, `PatchPhysicalAirbaseOverlayLateUpdate` | Gear reset & airbase landing overlays |
| `src/Features/NavPanel.cs` | 615 | `NavPanel` | NAV MFD panel & enhanced landing HUD overlay |
| `src/Features/RegionSelector.cs` | 287 | `RegionSelector` | `ALT+drag` map multi-select |
| `src/Features/TerrainPalette.cs` | 292 | `TerrainPalette`, `PatchLoadMapImage`, `PatchDynamicMapMaximizeTerrain` | Map terrain palette presets |
| `src/Features/WpnCycleOrderPatch.cs` | 66 | `WpnCycleOrderPatch`, `WpnRearmPodPatch` | Custom cycle order & universal reload/pod restoration |
| `src/Features/TgpPanel.cs` | 711 | `TgpTrackMode`, `TgpSensorMode`, `TgpPanel` | Targeting pod MFD panel & camera viewport |
| `src/Features/WpnPanel.cs` | 1,824 | `WpnPanel` | WPN MFD panel, skip/jettison, tube pod hide, fuel dump |
| `src/UI/MfdMapShell.cs` | 740 | `MfdMapShell`, `PatchVirtualMfdStart` | Cloned bezel panels (`InstallClonedPalaPanel`) & injections |
| `src/UI/MfdTheme.cs` | 658 | `MfdTextStyleSpec`, `MfdControlStyleSpec`, `MfdPanelStyleSpec`, `MfdBezelButtonStyleSpec`, `MfdSliderStyleSpec`, `MfdSelectStyleSpec`, `MfdTheme` | Native frosted MFD styling & 9-slice sprites |
| `src/UI/MfdUi.cs` | 224 | `MfdPointerShield`, `MfdUi` | Pointer blocking & UI helper builders |
| `Compat/NoAutopilotCompat.cs` | 1,031 | `NoAutopilotCompat` | Soft reflection compat for `NOAutopilot` |
| `Compat/TemplateCompat.cs` | 333 | `TemplateCompat` | Reference template (`Enabled = false`) |

## Game types we patch or read

| Game type & member | Patch / access | Source file | Notes |
| --- | --- | --- | --- |
| `DynamicMap.SelectFromMap` | `[HarmonyPatch]` | `src/Core/MapInputRouter.cs` | Intercept map clicks |
| `AirbaseMapIcon.ClickIcon` | `[HarmonyPatch]` | `src/Core/MapInputRouter.cs` | Intercept airbase icon clicks |
| `DynamicMap.SelectIcon(Unit)` | `[HarmonyPatch]` | `src/Core/MapInputRouter.cs` | Intercept unit icon selection |
| `DynamicMap.MapControls` | `[HarmonyPatch]` | `src/Core/MapInputRouter.cs` | Fallback map control routing |
| `DynamicMap.*` (cached `FieldRef`) | Reflection | `src/Core/MapAccess.cs` | Reused by router, features, and `NoAutopilotCompat` |
| `TargetListSelector.DeselectAll` | `[HarmonyPatch]` | `src/Core/VanillaWorkarounds.cs` | Isolated vanilla bug workaround |
| `TargetListSelector.CheckExclusions` | Direct call | `src/Features/RegionSelector.cs` | Respects exclusion rules during `ALT+drag` |
| `DynamicMap.LoadMapImage` | `[HarmonyPatch]` | `src/Features/TerrainPalette.cs` | Applies terrain color palette |
| `DynamicMap.Maximize` | `[HarmonyPatch]` | `src/Features/TerrainPalette.cs`, `src/Features/MapAirbasesFeature.cs` | Re-applies palette & airbase visibility |
| `MapToolTip.RefreshAirbaseTooltip` | Dynamic `TargetMethods()` | `src/Features/MapAirbasesFeature.cs` | Airbase tooltip info |
| `MapToolTip.RefreshCarrierTooltip` | Dynamic `TargetMethods()` | `src/Features/MapAirbasesFeature.cs` | Carrier tooltip info |
| `Aircraft.SetGear(bool)` | `[HarmonyPatch]` | `src/Features/NavLandingGuidance.cs` | Resets landing guidance state |
| `AirbaseOverlay.UpdateNearestAirbase` | `[HarmonyPatch]` | `src/Features/NavLandingGuidance.cs` | Nearest airbase overlay |
| `AirbaseOverlay.LateUpdate` | `[HarmonyPatch]` | `src/Features/NavLandingGuidance.cs` | Overlay refresh |
| `PhysicalAirbaseOverlay.UpdateNearestAirbase` | `[HarmonyPatch]` | `src/Features/NavLandingGuidance.cs` | Physical airbase overlay |
| `PhysicalAirbaseOverlay.LateUpdate` | `[HarmonyPatch]` | `src/Features/NavLandingGuidance.cs` | Physical overlay refresh |
| `WeaponManager.NextWeaponStation` | `[HarmonyPatch]` | `src/Features/WpnCycleOrderPatch.cs` | Custom cycle order & skip |
| `WeaponManager.PreviousWeaponStation` | `[HarmonyPatch]` | `src/Features/WpnCycleOrderPatch.cs` | Custom cycle order & skip |
| `WeaponStation.Rearm(int)` | Prefix + Postfix | `src/Features/WpnCycleOrderPatch.cs` | Restores pods & syncs `weaponIndex` |
| `WeaponStation.SetAmmoLevel(float)` | Prefix + Postfix | `src/Features/WpnCycleOrderPatch.cs` | Restores pods & syncs `weaponIndex` |
| `CameraChaseState.UpdateState` | `[HarmonyPatch]` | `src/Core/MapZoomBlockPatch.cs` | Blocks `Zoom View`/`FOV` leak while map is open |
| `CameraOrbitState.Inputs` | `[HarmonyPatch]` | `src/Core/MapZoomBlockPatch.cs` | Blocks `Zoom View`/`FOV` leak while map is open |
| `VirtualMFD.Start` | `[HarmonyPatch]` | `src/UI/MfdMapShell.cs` | Installs cloned MFD panels & JSON injections |

## Keeping this current

- Bump `<!-- ARCH-VERSION: ... -->` when updating architecture or matching a new release.
- Whenever you add, remove, or rename a `.cs` file or top-level type, update **Node index** here and **Layout** in `docs/CLAUDE.md`.
- Whenever you add or remove a `[HarmonyPatch]` target, verify with `grep -rn 'HarmonyPatch' src/ Compat/` and update **Game types we patch or read**.
- Keep zero local/personal paths (`/home/`, `/mnt/`, usernames, emails) in all committed files.
