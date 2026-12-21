# Tactical Map MFD

A BepInEx 5 plugin for **Nuclear Option** (Unity 6 Mono) that enhances the native `VirtualMFD` tactical map with cartographic terrain presets, box region target selection, airbase click conflict fixes, independent landing guidance, and a standardized JSON-driven compatibility layer for third-party mods.

All custom UI matches Nuclear Option's native MFD aesthetic: smooth frosted dark panel backdrops, muted bevel borders, dark translucent button fills, and antialiased hollow state frames.

![In-flight tactical view with MAP OPTIONS on the left and NOAutopilot AP panel on the right](docs/images/tactical-view-inflight.png)

---

## Features

### `TGT` Panel — `BOX` Region Select
- Adds a native-style **`BOX`** toggle in the empty slot between `ENEMY` and `LASER`.
- Hold `Alt + LMB` (configurable) and drag to select multiple units inside a rectangle (`SEL: N` live overlay).
- Strictly respects the game's own target selection filters (`TargetListSelector.CheckExclusions`).
- Blocks map panning while `Alt + LMB` is held so dragging never shifts the map.
- Routes selections through `CombatHUD` when flying an aircraft so `CLEAR TARGETS` and faction/unit filters stay synchronized (see `src/Core/VanillaWorkarounds.cs` for the isolated vanilla `DeselectAll` workaround).

![TARGET SELECTION panel with BOX toggle and active SEL: 4 region select overlay](docs/images/tgt-box-select.png)

### `MAP` Panel — `TERRAIN` & `MAP MOD`
- **Terrain presets:** `VAN` (Vanilla), `CARTO` (Tactical Cartographic), `NIGHT` (Night MFD), `HI-CON` (High Contrast) — applied non-destructively with live brightness and contrast controls.
- **Map mod toggles:** `BASE FIX` (prevents airbase clicks from accidentally targeting units inside them and keeps airbase icons clickable) and `ALL BASES` (integrates airbase visibility and facility status tooltips adapted with permission from [NoMapAirbases](https://github.com/NiJeTi/NoMapAirbases)).

![MAP OPTIONS panel showing TERRAIN presets and MAP MOD toggles with CARTO active](docs/images/map-terrain-mod.png)

### `HUD` Panel — `LDG GUIDE`
- Expands the `HUD OPTIONS` panel downward and adds an **`LDG GUIDE`** toggle (`AUTO` / `ON`) so runway borders, glideslope, and approach guidance can be displayed regardless of landing gear state.
- Automatically resets back to `AUTO` when landing gear is toggled.

![HUD OPTIONS panel expanded with LDG GUIDE: AUTO toggle at the bottom](docs/images/hud-ldg-guide.png)

### `WPN` Panel — Weapon Presets, Order, Jettison & Fuel Dump
- Lists loaded `WeaponStation` groups with live ammo and saved target counts.
- **`SAVE` / `CLEAR`:** Saves currently selected targets for each weapon station and automatically re-selects them whenever that station becomes active.
- **`▲` / `▼`, `SKIP` & `JETTISON`:** Reorders weapon cycling (`NextWeaponStation` / `PreviousWeaponStation`) without moving physical ordnance. Every weapon station row displays toggleable **`SKIP`** (`SKIP` / `SKIP: ON`) and **`JETTISON`** buttons side by side.
- **`JETTISON`:** Physically drops external munitions unguided with aircraft collisions ignored so hardpoints take no damage (singleplayer/host only; internal bay weapons, lasers, guns, JATO, and cargo cannot be jettisoned). For tubed/podded weapons (such as `AGR-18` and `AGR-24`), jettisoning also hides the launcher/pod capsule without destroying mounts, and rearms/resupplies cleanly restore pods and sync `weaponIndex` (compatible with vanilla, Ace Combat Style Reloads, and airborne resupply mods).
- **`DUMP FUEL`:** Fixed-wing toggle (helicopters excluded) that steadily dumps fuel at `0.5%/s` from wingtip mist trails and displays a yellow **`DUMPING FUEL`** HUD indicator while active.

![WPN panel preview](docs/images/wpn-panel-preview.png)

---

## Compatibility

`TacticalMapMFD` supports third-party MFD panels through **C# compatibility modules** (`Compat/`) using soft reflection and native UI styling helpers (`MfdTheme` and `MfdJsonFormRenderer`). It is **not** a codeless JSON-only plugin system: JSON (`schemaVersion: 2`) only describes optional declarative UI layout, while runtime toggling, telemetry, and third-party mod calls still live in C#.

- **[Compatibility Guide](docs/COMPATIBILITY.md)** — How C# soft-reflection compat modules work, native MFD style presets, and optional declarative JSON layout helper.
- **[Template Panel (`Compat/TemplateCompat.cs`)](Compat/TemplateCompat.cs)** — Hidden-by-default (`Enabled = false`) C# reference template sized identically to the vanilla `TGT` panel.

### Built-in Integration: NOAutopilot (`AP` Panel)
- Soft runtime compatibility patch (`Compat/NoAutopilotCompat.cs`) for **[NOAutopilot](https://github.com/qwerty1423/no-autopilot-mod)** (`com.qwerty1423.NOAutopilot`).
- Automatically detects the mod when installed (no hard DLL dependency) and renders its complete F8 **Autopilot controls** inside a native `AP` MFD bezel panel — including live telemetry readouts, input fields, `LC`/`RST`/`Spd`/`AB0`/`CLR`, `APPLY`/`ENGAGE`/`DISENGAGE`, `AJ-`/`GCAS`/`ALS`, `LP`/`LZ`/`CENTER`/`AIRCRAFT`, `NAV MODE`/`CYCLE WP`, and waypoint management (`SKIP WP`, `UNDO WP`, `CLEAR ALL`, `NEXT`/`ETA`).

![Native MFD AP panel compared side by side with NOAutopilot's original BepInEx IMGUI window](docs/images/ap-panel-comparison.png)

---

## Configuration (`F1` Configuration Manager)

1. **Terrain Visualization:** `Terrain Preset`, `Terrain Brightness`, `Terrain Contrast`
2. **Selection & Input:** `Fix Base Selection Conflict`, `Airbase Priority Radius`, `Enable ALT+Drag Region Select`, `Region Select Modifier Key`
3. **Navigation & Landing:** `Independent Landing Guidance`
4. **Bases:** `Show All Bases`
5. **Controls & Compatibility:** `Mouse Wheel Zoom Fallback`, `Mouse Drag Pan Speed`

---

## Documentation

- [Architecture Overview](docs/ARCHITECTURE.md) — Indexed L0/L1 system diagram, node index, and verified `[HarmonyPatch]` inventory.
- [AI Agent Guide](docs/CLAUDE.md) — Indexed repository layout, build/deploy commands, and conventions.
- [Compatibility & JSON Panel Guide](docs/COMPATIBILITY.md) — How to add third-party MFD panels using JSON, input types, standardized style presets, and event callbacks.
- [Vanilla Map UI Properties](docs/VANILLA_MAP_UI_PROPERTIES.md) — Inspected reference of Nuclear Option's native MFD controls and fields.
- [Planned Work & TODOs](docs/TODO.md) — Tracked future work (including improved wingtip detection and `MfdJsonForm` review).

---

## Installation

1. Install **BepInEx 5** for Nuclear Option.
2. Download `TacticalMapMFD-v1.1.0.zip` from the latest release and extract `TacticalMapMFD.dll` into `<Nuclear Option>/BepInEx/plugins/TacticalMapMFD/`.

## Building from Source

1. Copy `Directory.Build.user.props.example` to `Directory.Build.user.props` and set `<GameDir>` to your Nuclear Option installation path.
2. Build and deploy:
   ```bash
   dotnet build TacticalMapMFD.csproj -c Release -p:Deploy=true
   ```
3. The plugin deploys to `<GameDir>/BepInEx/plugins/TacticalMapMFD/TacticalMapMFD.dll`.

## License

MIT — see [LICENSE](LICENSE).
