# Tactical Map MFD

A BepInEx 5 plugin for **Nuclear Option** (Unity 6 Mono) that enhances the native `VirtualMFD` tactical map with high-resolution cartographic terrain presets, a native targeting pod (`TGP`), GPS target management (`GPS`), enhanced landing overlay (`NAV`), box region target selection, weapon preset/jettison/fuel dump management (`WPN`), per-quantity HUD unit selection (`ALT` / `DIST` / `SPEED`), faction factory production timers, airbase click fixes, and a soft-reflection compatibility layer for third-party mods.

All custom UI matches Nuclear Option's native MFD aesthetic: smooth frosted dark panel backdrops, muted bevel borders, dark translucent button fills, antialiased hollow state frames, and 1-second hover tooltips on all modded controls.

![In-flight tactical view with MAP OPTIONS on the left and NOAutopilot AP panel on the right](docs/images/tactical-view-inflight.png)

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
- Overrides `UnitConverter` (`AltitudeReading`, `DistanceReading`, `SpeedReading`, `SpeedReadingGround`) independently so you can mix units freely across the HUD, cockpit, map, and TGP, persisted in BepInEx config.

### `TGP` Panel — Native Targeting Pod & SPI Guidance
- Renders a dedicated targeting camera matched to the exact `DynamicMap` square viewport across resolutions.
- Uses the game's native `TargetCam` COLOR / IR post-processing `Volume` (`renderPostProcessing = true`) and vanilla IR fog behavior.
- Smooth pixel-delta RMB drag slewing and HOTAS/arrow slewing with input shielding so map clicks and external autopilot RMB waypoints do not leak while TGP is active.
- **`AREA` / `POINT` / `MTRK` tracking:** `POINT` raycasts ignore the player's own aircraft colliders so ground locks never drift with aircraft speed.
- **`DESIGNATE` (SPI) & Laser:** Enforces the aircraft's actual `LaserDesignator` range and masking, allows designating arbitrary ground/GPS points for **Air-to-Ground** munitions only, and clears active SPI when cancelling all targets (`CombatHUD.DeselectAll`).
- **Vanilla HUD Integration (`SpiVanillaHudPatch`):** Feeds designated SPI directly into Nuclear Option's vanilla `HUDBombingState` (CCRP), `HUDLaserGuidedState`, `HUDMissileState`, `PhysicalHUDMissileState` (cockpit 3D HUD for glide bombs and A2G missiles with `CalcRange` fallback), and `HUDBoresightState` (rockets with ballistic lead and radial circle-of-arc ring) with zero fake networked `Unit`s.

### `GPS` Panel — Saved Coordinates & Map Markers
- Save current position, current target, TGP target (auto-numbered `TGP-PT-01`, `PT-01`, etc.), or pick directly on the map (`MAP PICK`) with terrain altitude resolution.
- Displays numbered GPS markers on the tactical map and allows overriding the active designated SPI from any saved entry.

### `NAV` Panel — Enhanced Landing Overlay (`AUTO` / `ON` / `OFF`)
- Single **`LDG OVR`** button cycles **`AUTO` -> `ON` -> `OFF` -> `AUTO`**.
- When set to **`ON`**, toggling landing gear switches it back to **`AUTO`**. When set to **`OFF`**, it stays off until changed by the user.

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

## Documentation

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
