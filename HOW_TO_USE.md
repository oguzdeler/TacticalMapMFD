# How to Use Tactical Map MFD

This guide walks through every panel, button, hotkey, and workflow in **Tactical Map MFD**.

## Quick Start

1. Open the tactical map (`M` by default) while flying.
2. Core mod panels appear right after Nuclear Option's vanilla bezel buttons, alternating **Left → Right → Left → Right**:
   - Default order: **`WPN`** (1st free Left), **`TGP`** (1st free Right), **`GPS`** (next free Left), **`NAV`** (next free Right).
   - Compatibility and API panels (such as `NOAutopilot`'s `AP` tab) always load **last** so enabling or disabling other mods never shifts your core panels.
3. Press **`F1`** (BepInEx Configuration Manager) to adjust settings live, including **Core Panel Order** under `10. MFD Panel Order`.

![Tactical Map MFD overview showing alternating left and right mod panels](docs/images/mfd-overview-panels.png)

## Changing Panel Order (`F1` Menu)

- Open **`F1` → Tactical Map MFD → `10. MFD Panel Order` → `Core Panel Order`**.
- Enter any comma-separated order of `WPN`, `TGP`, `GPS`, `NAV` (for example: `TGP,GPS,WPN,NAV`).
- Changes apply immediately in-game. Missing names are appended automatically so no core panel can ever disappear.

![BepInEx F1 Configuration Manager panel order setting](docs/images/f1-panel-order.png)

## `TGP` Panel — Targeting Pod & Designation

1. Click **`TGP: OFF`** to switch the targeting pod **ACTIVE**. The viewport matches the exact size of the tactical map across resolutions.
2. **Slewing:**
   - **Right-drag (RMB)** inside the TGP viewport for smooth pixel-delta slewing. While TGP is active, RMB inputs stay inside the TGP and won't trigger map clicks or external autopilot waypoints.
   - **Arrow keys / HOTAS axes** (configured in `F1 → 7. TGP & GPS`) also slew the pod.
3. **Zoom & Sensor Mode:**
   - Use zoom buttons (or mouse wheel while hovering) to zoom in/out.
   - Click **`MODE: COLOR` / `MODE: IR`** to toggle IR mode. The button stays synchronized with your aircraft's native targeting camera (`TargetCam`) and preserves vanilla IR fog behavior.
4. **Tracking Modes:**
   - **`AREA`**: Free ground stabilization.
   - **`POINT`**: Locks to the ground coordinate under the crosshair (ignores your aircraft's own colliders so it never drifts with airspeed).
   - **`MTRK`**: Tracks a moving unit.
5. **Designation (`DSG`):**
   - TGP designation **requires TGP to be actively open/designated** and uses its own dedicated per-player invisible friendly marker unit with a **cyan reticle square icon** visible on both the tactical map and 3D HUD (even when unselected).
   - **Selected targets always have priority:** even while TGP is active and lasing, your own laser-guided and optical munitions only follow targets you actually select (GPS or native targets). This lets you buddy-lase a target while engaging other selected targets yourself.
   - Turning off **`DSG`** immediately removes the TGP marker from both the map and 3D HUD.
   - Respawning **automatically resets TGP** designation and markers, while saved GPS targets remain intact.
6. **Laser (`LSR`):**
   - Click **`LSR: OFF` / `LSR: ARMED`** to lase the designated target whenever it is inside your aircraft's actual `LaserDesignator` range (aircraft pod limits still apply). Disabled in multiplayer.

![TGP viewport in COLOR mode](docs/images/tgp-color-view.png)
![TGP viewport in IR mode](docs/images/tgp-ir-view.png)

## `GPS` Panel — Saved Coordinates & Multi-Target Selection

GPS targets are completely **separate** from TGP designation and work **without** TGP open.

- **Saving targets:**
  - **`SAVE HERE`**: Saves your aircraft's current position (`{PLAYER}-AC-01`).
  - **`SAVE TGT`**: Saves the active TGP point (`{PLAYER}-TGP-PT-01`), selected map unit, or aircraft position (`{PLAYER}-WP-01`).
  - **`MAP PICK`**: Click any point on the tactical map to save its ground-altitude-resolved coordinates (`{PLAYER}-PT-01`).
- **Default naming & uniqueness:**
  - Auto-named targets include your player callsign/tag prefix (up to 6 alphanumeric characters).
  - No two saved GPS targets can share the same name (case-insensitive).
- **Renaming inline:**
  - Click a target's name field to edit it. While focused, keyboard shortcuts (including **`M`** map toggle, **`T`** chat, and **`Esc`** pause) are locked.
  - Press **`Enter`** to validate uniqueness and save the new name (updates both JSON and the live map/HUD marker).
  - Press **`Esc`** (or click outside without pressing `Enter`) to cancel and revert to the previous name.
- **Selecting (`TGT`):**
  - Each saved GPS target has its own persistent local invisible friendly marker unit with a **distinct amber diamond icon** visible on both the tactical map and 3D HUD (even when unselected).
  - Clicking **`TGT`** **adds** that GPS target to your selected target list without clearing other targets — just like a normal static ground unit.
- **Slew / Go (`GO`) & Delete (`X`):**
  - **`GO`**: Centers the map on the target (or slews the TGP to it if TGP is active).
  - **`X`**: Deletes **only** that waypoint and its own marker unit. In-flight munitions tracking other GPS targets are unaffected.
  - Saved GPS targets persist across respawns and game restarts (`BepInEx/plugins/TacticalMapMFD/tacticalmap_gps_targets.json`).

![GPS TARGETS panel with saved waypoints](docs/images/gps-panel-list.png)
![GPS amber diamonds and TGP cyan reticle on the tactical map](docs/images/map-gps-tgp-icons.png)
![GPS amber diamonds and TGP cyan reticle on the 3D HUD](docs/images/hud-gps-tgp-icons.png)

## `MAP` & `TGT` Panels

- **`BOX` (in `TGT` panel):** Hold **`Alt + LMB`** (configurable in `F1`) and drag to select multiple units inside a rectangle while respecting vanilla target filters.
- **`TERRAIN` (in `MAP` panel):** Switch between **`VAN`**, **`CARTO`**, **`NIGHT`**, and **`HI-CON`** at full native texture resolution.
- **`MAP MOD` (in `MAP` panel):** Toggle **`BASE FIX`** (airbase click priority) and **`ALL BASES`** (show all faction bases & facility tooltips).
- **Factory Timers:** Each faction panel shows active factory production outputs (`unitName` / `WARHEAD` / `IDLE`) and live `MM:SS` countdowns.

## `HUD` Panel — Independent Units

Three compact rows at the bottom of `HUD OPTIONS` let you mix units independently across the HUD, cockpit, map, TGP, and `NAV` ILS overlay — saved automatically to config:

- **`ALT`**: `M` / `FT`
- **`DIST`**: `KM` / `NM` / `MI`
- **`SPEED`**: `KPH` / `KT` / `MPH` / `M/S`

![HUD OPTIONS panel with independent ALT, DIST, and SPEED unit selectors](docs/images/hud-units-panel.png)

## `NAV` Panel — Landing Overlay

- **`LDG OVR`** cycles **`AUTO` → `ON` → `OFF` → `AUTO`**.
- When set to **`ON`**, toggling landing gear automatically returns it to **`AUTO`**. When set to **`OFF`**, it stays off until you change it.
- The ILS overlay follows the units selected in the `HUD` panel, aligns with the game's updated 3D HUD, and hides approach lines while on the ground (`radarAlt < 3m`).

![NAV panel overview](docs/images/nav-panel-overview.png)

## `WPN` Panel — Presets, Ordering, Jettison & Fuel Dump

- **`SAVE` / `CLEAR`**: Saves selected targets per weapon station and re-selects them when that station becomes active.
- **`▲` / `▼` / `SKIP`**: Reorders weapon cycling without altering physical hardpoints.
- **`JETTISON`**: Drops the selected station's stores (disabled in multiplayer).
- **`DUMP FUEL`**: Fixed-wing fuel dump at `0.5%/s` with wingtip mist and `DUMPING FUEL` HUD indicator (disabled in multiplayer).

## Multiplayer Fairness Locks

- **Disabled in all multiplayer (host & client):** Laser (`LSR`), `DUMP FUEL`, and `JETTISON`.
- **Disabled for clients when the server does not have the mod:** TGP designation and GPS targeting.
- **Air-to-Ground only:** Air-to-air munitions and guns cannot use TGP/GPS designation.

## Troubleshooting

- **Mod does not appear in `F1`:** Verify `TacticalMapMFD.dll` is inside `<Nuclear Option>/BepInEx/plugins/TacticalMapMFD/` and check `BepInEx/LogOutput.log` for `[Tactical Map MFD]` startup lines.
- **Glide bomb HUD range / `SHOOT` missing with UI Plus:** Known compatibility interaction with UI Plus's HUD handling; check your UI Plus settings if affected.
- **GPS target won't lase:** Aircraft without a laser pod (or targets outside `LaserDesignator` range) cannot be lased — this matches vanilla aircraft limits.
- **Resetting panel order:** Set `Core Panel Order` back to `WPN,TGP,GPS,NAV` in `F1 → 10. MFD Panel Order`.
