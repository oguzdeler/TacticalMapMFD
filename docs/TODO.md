# Planned Work & TODOs

## Future
- **Better fuel dump wingtip position location:** Improve wingtip nozzle coordinate detection in `src/Features/WpnPanel.cs` (`FindWingtipLocalPositions`) so the fuel dump mist originates accurately at the trailing wingtips across all fixed-wing aircraft (including swept, delta, twin-boom, and folding-wing airframes).
- **Decide on `MfdJsonForm` helper:** Compatibility modules (`Compat/TemplateCompat.cs`, `Compat/NoAutopilotCompat.cs`) are C# soft-reflection modules because live telemetry, toggling, and third-party method calls cannot be driven by JSON alone. Decide whether to keep `MfdJsonForm` (`schemaVersion: 2`) strictly as an optional layout helper or replace its remaining usages with direct `MfdTheme` / `MfdJsonFormRenderer.CreatePresetButton` C# builders to remove the extra JSON step.
- **Music Player Integration:** Listen and control your music through MFD.(youtube-spotify)
- **Designation marker on the TGP:** It becomes more clear that target is designated in the TGP view. Like text and stuff.
- **Better Factory Output View On The Faction Panel:** As the title suggests. Will add a new option to the select in the faction page that shows factories and their output with timers. Right now it could be bugged.
- **HUD Fade for LOS:** Just a slight fading for targets to which you don't have LOS
