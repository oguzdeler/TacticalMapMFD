# TacticalMapMFD — AI Agent Guide

**READ A SLICE, NOT A FILE.** This repository totals ~7,600 lines across 19 C# source files and docs. Do not read full large files (especially `WpnPanel.cs`, `NoAutopilotCompat.cs`, `MfdMapShell.cs`, `MfdJsonForm.cs`, or `MfdTheme.cs`) when a targeted `grep` or line-range read gives you what you need.

## Index — read a slice, not the file

| File | Lines | Purpose | How to slice |
| --- | --- | --- | --- |
| `HOW_TO_USE.md` | ~125 | Player-facing guide for every panel, hotkey, icon, rename lock, and MP rule | Read directly |
| `docs/CLAUDE.md` | 101 | Agent rules, build/deploy commands, layout table, conventions | `grep -n '^## ' docs/CLAUDE.md` |
| `docs/ARCHITECTURE.md` | 175 | L0 Mermaid map, L1 subsystem flows, node index, all `[HarmonyPatch]` targets | `grep -n '^## ' docs/ARCHITECTURE.md` |
| `docs/COMPATIBILITY.md` | 127 | Public API v2 (`ITacticalMapApi`) & third-party mod integration guide | `grep -n '^## ' docs/COMPATIBILITY.md` |
| `docs/VANILLA_MAP_UI_PROPERTIES.md` | 124 | Vanilla `DynamicMap` / MFD UI property notes | `grep -n '^## ' docs/VANILLA_MAP_UI_PROPERTIES.md` |
| `docs/TODO.md` | 5 | Open items | Read directly |
| `README.md` | 96 | User-facing overview, features, credits, install | `grep -n '^## ' README.md` |

Use placeholders `<game>` and `<repo>` in docs, code comments, and commit messages. Never commit absolute local paths (e.g., `/home/...`, `/mnt/...`), usernames, or emails.

## Project snapshot

- **Plugin:** `Tactical Map MFD` (`com.nuclearoption.tacticalmapmfd`)
- **Version:** `1.2.0` (`TacticalMapMFD.csproj`, `src/Plugin.cs`, `README.md`)
- **Public API:** `ApiVersion = 2` (`src/Api/TacticalMapApi.cs`)
- **Target:** Nuclear Option (Unity 6 Mono, `net48`, `LangVersion=latest`, `Nullable=disable`, BepInEx 5 + HarmonyX)
- **Project file:** `TacticalMapMFD.csproj` (excludes `tools/**`, sets `GenerateDocumentationFile=true`)

## Build, deploy, and verify

```bash
# Build Release and deploy DLL into <game>/BepInEx/plugins/TacticalMapMFD/
dotnet build TacticalMapMFD.csproj -c Release -p:Deploy=true --nologo

# Build with explicit game directory (or set NUCLEAR_OPTION_ROOT env var)
dotnet build TacticalMapMFD.csproj -c Release -p:Deploy=true -p:GameDir="<game>" --nologo

# Verify zero personal/local paths before committing
grep -rnE '(/home/|/mnt/)' src/ Compat/ docs/ README.md
```

Target result: **`0 Warning(s), 0 Error(s)`**.

Deploy output: `<game>/BepInEx/plugins/TacticalMapMFD/TacticalMapMFD.dll`.

## Layout (all 24 C# source files)

| Path | Lines | Top-level types | Architecture ref |
| --- | --- | --- | --- |
| `src/Plugin.cs` | 112 | `Plugin` | L1.1 |
| `src/Settings.cs` | 173 | `TerrainPreset`, `Settings` | L1.7 |
| `src/Api/ITacticalMapApi.cs` | 89 | `MapInteractionMode`, API interfaces & DTOs | L1.3 |
| `src/Api/MfdJsonForm.cs` | 736 | `MfdFormDefinition`, `MfdFormField`, `MfdRenderedControl`, `MfdJsonFormParser`, `MfdJsonFormRenderer` | L1.3 |
| `src/Api/TacticalMapApi.cs` | 253 | `MfdFormEvent`, `TacticalMapApi` | L1.3 |
| `src/Core/HudUnitPatch.cs` | 126 | `HudAltitudeUnit`, `HudDistanceUnit`, `HudSpeedUnit`, `HudUnitPatch`, `PatchUnitAltitude`, `PatchUnitDistance`, `PatchUnitSpeed`, `PatchUnitSpeedGround` | L1.7 |
| `src/Core/MultiplayerGuard.cs` | 80 | `MultiplayerGuard` | L1.5 |
| `src/Core/MapAccess.cs` | 45 | `MapAccess` | L1.2 |
| `src/Core/MapInputRouter.cs` | 213 | `MapInputRouter`, `PatchSelectFromMap`, `PatchAirbaseClickIcon`, `PatchSelectUnitIcon`, `PatchMapControlsFallback` | L1.2 |
| `src/Core/VanillaWorkarounds.cs` | 58 | `VanillaWorkarounds`, `PatchTargetListDeselectAll` | L1.2 |
| `src/Features/FactionFactoryPatch.cs` | 176 | `FactionFactoryPatch` | L1.5 |
| `src/Features/SpiGuidancePatch.cs` | 112 | `SpiGuidancePatch` | L1.5 |
| `src/Features/SpiVanillaHudPatch.cs` | 889 | `SpiVanillaHudPatch`, `PatchHudBombingSpi`, `PatchHudLaserGuidedSpi`, `PatchHudMissileSpi`, `PatchHudBoresightSpi`, `PatchPhysicalHudMissileSpi` | L1.5 |
| `src/Features/GpsPanel.cs` | 272 | `GpsWaypointData`, `GpsWaypointStore`, `GpsPanel` | L1.5 |
| `src/Features/MapAirbasesFeature.cs` | 152 | `MapAirbasesFeature`, `DynamicMapMaximizeAirbasesPatch`, `MapToolTipRefreshAirbasePatch` | L1.5 |
| `src/Features/MapNavInput.cs` | 498 | `MapNavInput` | L1.5 |
| `src/Features/NavLandingGuidance.cs` | 102 | `NavLandingGuidance`, `PatchAircraftSetGearReset`, `PatchAirbaseOverlayUpdate`, `PatchAirbaseOverlayLateUpdate`, `PatchPhysicalAirbaseOverlayUpdate`, `PatchPhysicalAirbaseOverlayLateUpdate` | L1.5 |
| `src/Features/NavPanel.cs` | 615 | `NavPanel` | L1.5 |
| `src/Features/RegionSelector.cs` | 287 | `RegionSelector` | L1.5 |
| `src/Features/TerrainPalette.cs` | 292 | `TerrainPalette`, `PatchLoadMapImage`, `PatchDynamicMapMaximizeTerrain` | L1.5 |
| `src/Features/WpnCycleOrderPatch.cs` | 66 | `WpnCycleOrderPatch`, `WpnRearmPodPatch` | L1.4 |
| `src/Features/TgpPanel.cs` | 711 | `TgpTrackMode`, `TgpSensorMode`, `TgpPanel` | L1.5 |
| `src/Features/WpnPanel.cs` | 1,824 | `WpnPanel` | L1.4 |
| `src/UI/MfdMapShell.cs` | 740 | `MfdMapShell`, `PatchVirtualMfdStart` | L1.3 |
| `src/UI/MfdTheme.cs` | 658 | `MfdTextStyleSpec`, `MfdControlStyleSpec`, `MfdPanelStyleSpec`, `MfdBezelButtonStyleSpec`, `MfdSliderStyleSpec`, `MfdSelectStyleSpec`, `MfdTheme` | L1.3 |
| `src/UI/MfdUi.cs` | 224 | `MfdPointerShield`, `MfdUi` | L1.3 |
| `Compat/NoAutopilotCompat.cs` | 1,031 | `NoAutopilotCompat` | L1.6 |
| `Compat/TemplateCompat.cs` | 333 | `TemplateCompat` | L1.6 |

## Paths under `<game>`

- Plugin DLL: `<game>/BepInEx/plugins/TacticalMapMFD/TacticalMapMFD.dll`
- Runtime config: `<game>/BepInEx/config/com.nuclearoption.tacticalmapmfd.cfg`
- Logs: `<game>/BepInEx/LogOutput.log`
- Optional autopilot JSON: `<game>/BepInEx/plugins/TacticalMapMFD/tacticalmap_mfd_autopilot.json` (do not alter unless explicitly requested)
- Managed game assemblies (for decompiling): `<game>/NuclearOption_Data/Managed/Assembly-CSharp.dll`

## Debugging & decompiling

- Inspect live Harmony patches, initialization order, and plugin errors in `<game>/BepInEx/LogOutput.log` (`grep -i 'TacticalMap\|Harmony\|Exception'`).
- To check game internals before changing a patch or `FieldRef`, decompile the exact type rather than guessing:

```bash
ilspycmd -t DynamicMap "<game>/NuclearOption_Data/Managed/Assembly-CSharp.dll"
ilspycmd -t WeaponStation "<game>/NuclearOption_Data/Managed/Assembly-CSharp.dll"
```

- Find all Harmony patches in this repo quickly:

```bash
grep -rn 'HarmonyPatch' src/ Compat/
```

## Conventions

1. **Native MFD visual fidelity:** Match Nuclear Option's MFD look using frosted vertical-gradient backdrops (`MfdTheme.ApplySmoothPanelBackdrop`), dark translucent fills (`ButtonFillSprite`), and antialiased hollow 9-sliced borders (`ButtonFrameSprite`). Only border and text colors should change with state.
2. **Cloned MFD panels:** Reuse `MfdMapShell.InstallClonedPalaPanel` for panels cloned into the MFD bezel (`Template`, `AP`, `WPN`) rather than duplicating setup code.
3. **Vanilla bug workarounds:** Isolate game bug fixes in `src/Core/VanillaWorkarounds.cs` with the date, root cause, update risk, and a `DELETE WHEN GAME UPDATE FIXES THIS ISSUE` marker.
4. **Universal reload / resupply compatibility:** When modifying jettison or pod-hiding logic in `WpnPanel.cs`, keep `WpnRearmPodPatch` (`WeaponStation.Rearm(int)` & `WeaponStation.SetAmmoLevel(float)`) and `WpnPanel.SyncWeaponIndex` consistent so tubed weapons, pods, Ace Combat Style Reloads, and airborne resupply mods continue working.
5. **Preserve tuned constants & user files:** Do not alter `WpnPanel.FuelDumpFractionPerSecond` (`0.005f`) or `<game>/BepInEx/plugins/TacticalMapMFD/tacticalmap_mfd_autopilot.json` unless explicitly asked.
6. **Soft compatibility only:** External mod integrations in `Compat/` must use reflection with graceful fallback and zero hard DLL references (`Compat/TemplateCompat.cs` stays `Enabled = false` as a reference template).
7. **Zero warnings & zero personal paths:** Keep builds at `0 Warning(s), 0 Error(s)` and exclude `/home/`, `/mnt/`, usernames, and emails from committed files and commit messages.
8. **Credits:** `MapAirbasesFeature` is adapted from `NoMapAirbases` (`https://github.com/NiJeTi/NoMapAirbases`, fork: `https://github.com/oguzdeler/NoMapAirbases`). Keep attribution intact.
9. **Keep docs in sync:** When adding/removing source files, `[HarmonyPatch]` targets, or config entries, update `docs/CLAUDE.md` and `docs/ARCHITECTURE.md` (bump `ARCH-VERSION`).
