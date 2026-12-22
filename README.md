# Tactical Map MFD

A BepInEx 5 plugin for **Nuclear Option** (Unity 6 Mono) that enhances the native `VirtualMFD` tactical map with high-resolution cartographic terrain presets, a native targeting pod (`TGP`), GPS target management (`GPS`), enhanced landing overlay (`NAV`), box region target selection, weapon preset/jettison/fuel dump management (`WPN`), per-quantity HUD unit selection (`ALT` / `DIST` / `SPEED`), faction factory production timers, airbase click fixes, and a soft-reflection compatibility layer for third-party mods.

All custom UI matches Nuclear Option's native MFD aesthetic: smooth frosted dark panel backdrops, muted bevel borders, dark translucent button fills, antialiased hollow state frames, and 1-second hover tooltips on all modded controls.

> **New to the mod?** Start with the **[How to Use Guide](HOW_TO_USE.md)** for step-by-step instructions on every panel, hotkey, marker icon, and multiplayer rule.

![Tactical Map MFD overview showing alternating left and right mod panels](docs/images/mfd-overview-panels.png)

## What's New in v1.2.0

- **Separate Invisible Friendly Marker Units (`SpiMarkerUnit`):** GPS and TGP targets now use independent local-only invisible friendly `Unit`s (zero Mirage network traffic) so Nuclear Option's native HUD, `LaserDesignator`, `WeaponManager`, and `DynamicMap` handle CCRP/CCIP, laser, missile, and rocket guidance natively.
- **Distinct Unselected HUD & Map Icons:** GPS targets display an **amber hollow diamond with inner dot**; TGP targets display a **cyan reticle square with crosshair ticks** — visible on both the tactical map and 3D HUD even when not selected.
- **Buddy-Lasing & Selected-Target Priority:** Even when TGP is active and lasing, your own laser-guided and optical munitions strictly prioritize whatever target(s) are selected in `WeaponManager.targetList` (GPS or native units) — `SpiGuidancePatch` never hijacks a missile with an assigned non-TGP `targetUnit`. Turning off **`DSG`** immediately removes the TGP marker from the map and HUD.
- **TGP resets on respawn; GPS stays:** Saved GPS targets persist across respawns and restarts, each with its own isolated marker unit so deleting one never retargets in-flight munitions on another.
- **Player-Named, Unique, Editable GPS Targets:** Default names include your player tag (`{TAG}-PT-01`, `{TAG}-TGP-PT-01`). Click any row name to rename inline (`Enter` commits with uniqueness check, `Esc` or blur cancels; Rewired keyboard maps, `M`, `T`, and `Esc` pause lock while editing).
- **Lasing Fix:** Fixed `Unit.LineOfSight` rejecting invisible marker units by gating on `TgpPanel.IsLaserActive` and setting `visibleRange = 100f`, `visibility = 100f`, `maxRadius = 2.5f`, and `+1.5m` ground lift while keeping all renderers/colliders disabled.
- **TGP IR / Color Sync & Native Fog:** Toggling `MODE: IR` / `MODE: COLOR` now syncs the aircraft's native `TargetCam`, and the IR anti-fog override was removed so TGP IR matches the game's camera IR view.
- **3D-HUD-Aligned ILS Overlay:** `NAV` landing guidance matches Nuclear Option's updated 3D HUD layout, follows the units selected in the `HUD` panel (persisted to config), and hides approach lines while on the ground (`radarAlt < 3m`).
- **Ordered Alternating Bezel Slots + Configurable `F1` Panel Order:** Core panels always install first (after vanilla) alternating Left → Right → Left → Right in the order configured under `10. MFD Panel Order` (`WPN,TGP,GPS,NAV` by default). Compatibility and API panels always load last.
- **Independent HUD Units (`ALT` / `DIST` / `SPEED`)** saved to config immediately, & **`LDG OVR` (`AUTO → ON → OFF`)** in `NAV`.
- **BepInEx-safe Numeric Version:** `[BepInPlugin]` uses numeric `1.2.0` so BepInEx 5 always loads the plugin cleanly.

## Features

### `TGT` Panel — `BOX` Region Select
- Adds a native-style **`BOX`** toggle in the empty slot between `ENEMY` and `LASER`.
- Hold `Alt + LMB` (configurable) and drag to select multiple units inside a rectangle (`SEL: N` live overlay).
- Strictly respects the game's own target selection filters (`TargetListSelector.CheckExclusions`) and blocks map panning while dragging.
- Routes selections through `CombatHUD` when flying an aircraft so `CLEAR TARGETS` and faction/unit filters stay synchronized (see `src/Core/VanillaWorkarounds.cs` for the isolated `DeselectAll` workarounds).

![TARGET SELECTION panel with BOX toggle and active SEL: 4 region select overlay](docs/images/tgt-box-select.png)

### `MAP` Panel — HQ `TERRAIN` & `MAP MOD`
- **Terrain presets:** `VAN` (Vanilla), `CARTO` (Tactical Cartographic), `NIGHT` (Night MFD), `HI-CON` (High Contrast) — applied non-destructively at full native resolution with mipmaps, trilinear filtering, and anisotropic filtering so zoomed views stay crisp.
- **Map mod toggles:** `BASE FIX` (prevents airbase clicks from accidentally targeting units inside them and keeps airbase icons clickable) and `ALL BASES` (integrates airbase visibility and facility status tooltips adapted with permission from [NoMapAirbases](https://github.com/NiJeTi/NoMapAirbases)).
- **Faction Factory Timers:** Each faction info panel displays active factory production outputs (`unitName` / `WARHEAD` / `IDLE`) and live `MM:SS` countdown timers.

![MAP OPTIONS panel showing TERRAIN presets and MAP MOD toggles with CARTO active](docs/images/map-terrain-mod.png)

### `HUD` Panel — Independent `ALT` / `DIST` / `SPEED` Units
- Extends `HUD OPTIONS` downward cleanly below `SHIPS` and adds three compact selector rows:
  - **ALT:** `M` / `FT`
  - **DIST:** `KM` / `NM` / `MI`
  - **SPEED:** `KPH` / `KT` / `MPH` / `M/S`
- Overrides `UnitConverter` (`AltitudeReading`, `DistanceReading`, `SpeedReading`, `SpeedReadingGround`) independently so you can mix units freely across the HUD, cockpit, map, TGP, and `NAV` ILS overlay — saved immediately to BepInEx config.

![HUD OPTIONS panel with independent ALT, DIST, and SPEED unit selectors](docs/images/hud-units-panel.png)

### `TGP` Panel — Native Targeting Pod & SPI Guidance
- Renders a dedicated targeting camera matched to the exact `DynamicMap` square viewport across resolutions.
- Uses the game's native `TargetCam` COLOR / IR post-processing `Volume` (`renderPostProcessing = true`) and vanilla IR fog behavior.
- Smooth pixel-delta RMB drag slewing and HOTAS/arrow slewing with input shielding so map clicks and external autopilot RMB waypoints do not leak while TGP is active.
- **`AREA` / `POINT` / `MTRK` tracking:** `POINT` raycasts ignore the player's own aircraft colliders so ground locks never drift with aircraft speed.
- **`DESIGNATE` (SPI) & Laser:** Enforces the aircraft's actual `LaserDesignator` range and masking, allows designating arbitrary ground/GPS points for **Air-to-Ground** munitions only, and clears active SPI when cancelling all targets (`CombatHUD.DeselectAll`).
- **Vanilla HUD Integration (`SpiVanillaHudPatch` & `SpiMarkerUnit`):** Distinct cyan reticle icon on both the tactical map and 3D HUD even when unselected. Selected targets always keep priority (buddy-lasing workflow).

![TGP viewport in COLOR mode](docs/images/tgp-color-view.png)
![TGP viewport in IR mode](docs/images/tgp-ir-view.png)

### `GPS` Panel — Saved Coordinates & Map Markers
- Save current position, current target, TGP target (auto-numbered `{PLAYER}-TGP-PT-01`, `{PLAYER}-PT-01`, etc.), or pick directly on the map (`MAP PICK`) with terrain altitude resolution.
- Inline editable unique target names (`Enter` saves, `Esc`/blur cancels; keyboard shortcuts including `M` and `T` lock while typing).
- Distinct amber diamond icons on both the tactical map and 3D HUD even when unselected; clicking **`TGT`** adds to your selected target list without clearing existing targets.

![GPS TARGETS panel with saved waypoints](docs/images/gps-panel-list.png)
![GPS amber diamonds and TGP cyan reticle on the tactical map](docs/images/map-gps-tgp-icons.png)
![GPS amber diamonds and TGP cyan reticle on the 3D HUD](docs/images/hud-gps-tgp-icons.png)

### `NAV` Panel — Enhanced Landing Overlay (`AUTO` / `ON` / `OFF`)
- Single **`LDG OVR`** button cycles **`AUTO` -> `ON` -> `OFF` -> `AUTO`**.
- When set to **`ON`**, toggling landing gear switches it back to **`AUTO`**. When set to **`OFF`**, it stays off until changed by the user.
- Aligned to the game's updated 3D HUD, follows your `HUD` panel units, and hides approach lines while on the ground.

![NAV panel overview](docs/images/nav-panel-overview.png)

### `WPN` Panel — Weapon Presets, Order, Jettison & Fuel Dump
- Lists loaded `WeaponStation` groups with live ammo and saved target counts.
- **`SAVE` / `CLEAR`:** Saves currently selected targets for each weapon station and automatically re-selects them whenever that station becomes active.
- **`▲` / `▼`, `SKIP` & `JETTISON`:** Reorders weapon cycling without moving physical ordnance, with side-by-side **`SKIP`** and **`JETTISON`** buttons per row (singleplayer/host only; pod/capsule hiding and universal reload compatibility intact).
- **`DUMP FUEL`:** Fixed-wing toggle (`0.5%/s`) with wingtip mist trails and yellow **`DUMPING FUEL`** HUD indicator (disabled in multiplayer).

![WPN panel preview](docs/images/wpn-panel-preview.png)

### Multiplayer Fairness Locks
- **Disabled in multiplayer (host & client):** Laser designation (`LSR`), `DUMP FUEL`, and `JETTISON`.
- **Disabled for clients when the server lacks the mod:** TGP designation and GPS targeting.
- **Air-to-Ground only:** Air-to-air munitions and guns are barred from TGP/GPS designation and SPI guidance.

## Compatibility

`TacticalMapMFD` supports third-party MFD panels through **C# compatibility modules** (`Compat/`) using soft reflection and native UI styling helpers (`MfdTheme` and `MfdJsonFormRenderer`).

- **[Compatibility Guide](docs/COMPATIBILITY.md)** — Soft-reflection compat modules, native MFD style presets, and optional declarative JSON layout helper.
- **[Template Panel (`Compat/TemplateCompat.cs`)](Compat/TemplateCompat.cs)** — Hidden-by-default (`Enabled = false`) C# reference template sized identically to the vanilla `TGT` panel.
- **Built-in Integration: [NOAutopilot](https://github.com/qwerty1423/no-autopilot-mod)** (`Compat/NoAutopilotCompat.cs`) — Auto-detected native `AP` MFD panel with no hard DLL dependency.

## Configuration (`F1` Configuration Manager)

1. **Terrain Visualization:** `Terrain Preset`, `Terrain Brightness`, `Terrain Contrast`
2. **Selection & Input:** `Fix Base Selection Conflict`, `Airbase Priority Radius`, `Enable ALT+Drag Region Select`, `Region Select Modifier Key`
3. **Navigation & Landing:** `Independent Landing Guidance`
4. **Bases:** `Show All Bases`
5. **Controls & Compatibility:** `Mouse Wheel Zoom Fallback`, `Mouse Drag Pan Speed`
6. **Map Keyboard & HOTAS:** Nav keys, Rewired/Unity axis bindings, deadzone, repeat delay, area-select hold key
7. **TGP & GPS:** Mouse/HOTAS slew speeds, axis overrides, lock key/button
8. **NAV Landing Overlay:** `Enable NAV HUD Overlay`, `Glide Slope Angle (deg)`, `Short Field Threshold (m)`
9. **HUD Units:** `Altitude Unit`, `Distance Unit`, `Speed Unit`
10. **MFD Panel Order:** `Core Panel Order` (comma-separated, default `WPN,TGP,GPS,NAV`; live-applied)

![BepInEx F1 Configuration Manager panel order setting](docs/images/f1-panel-order.png)

## Documentation

- **[How to Use Guide](HOW_TO_USE.md)** — Complete player guide for panels, hotkeys, icons, renaming, lasing, and troubleshooting.
- [Architecture Overview](docs/ARCHITECTURE.md) — L0/L1 system diagram, node index, and verified `[HarmonyPatch]` inventory.
- [AI Agent Guide](docs/CLAUDE.md) — Repository layout, build/deploy commands, and conventions.
- [Compatibility & JSON Panel Guide](docs/COMPATIBILITY.md) — Third-party MFD integration guide.
- [Vanilla Map UI Properties](docs/VANILLA_MAP_UI_PROPERTIES.md) — Inspected Nuclear Option MFD control reference.
- [Planned Work & TODOs](docs/TODO.md) — Tracked future work.

## Installation

1. Install **BepInEx 5** for Nuclear Option.
2. Download the latest release zip from GitHub Releases and extract `TacticalMapMFD.dll` into `<Nuclear Option>/BepInEx/plugins/TacticalMapMFD/`.

## Building from Source

1. Copy `Directory.Build.user.props.example` to `Directory.Build.user.props` and set `<GameDir>` to your Nuclear Option installation path.
2. Build and deploy:
   ```bash
   dotnet build TacticalMapMFD.csproj -c Release -p:Deploy=true
   ```
3. The plugin deploys to `<GameDir>/BepInEx/plugins/TacticalMapMFD/TacticalMapMFD.dll`.

## Credits

- **MapAirbasesFeature** adapted with permission from [NoMapAirbases](https://github.com/NiJeTi/NoMapAirbases).
- **NOAutopilot** compatibility layer targets [NOAutopilot](https://github.com/qwerty1423/no-autopilot-mod) by `qwerty1423`.

## License

MIT — see [LICENSE](LICENSE).
