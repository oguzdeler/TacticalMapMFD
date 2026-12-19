# Planned Work & TODOs

## Future
- **Better fuel dump wingtip position location:** Improve wingtip nozzle coordinate detection in `src/Features/WpnPanel.cs` (`FindWingtipLocalPositions`) so the fuel dump mist originates accurately at the trailing wingtips across all fixed-wing aircraft (including swept, delta, twin-boom, and folding-wing airframes).
- **Decide on `MfdJsonForm` helper:** Compatibility modules (`Compat/TemplateCompat.cs`, `Compat/NoAutopilotCompat.cs`) are C# soft-reflection modules because live telemetry, toggling, and third-party method calls cannot be driven by JSON alone. Decide whether to keep `MfdJsonForm` (`schemaVersion: 2`) strictly as an optional layout helper or replace its remaining usages with direct `MfdTheme` / `MfdJsonFormRenderer.CreatePresetButton` C# builders to remove the extra JSON step.
