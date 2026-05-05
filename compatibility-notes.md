# OSRTT WinUI3 Original Compatibility Notes

Date: 2026-05-04
Last updated: 2026-05-05

## Goal

Bring the WinUI3 version closer to the original WinForms launcher in three areas:

1. Calculation behavior
2. File format compatibility
3. Final display mode behavior

## External WinUI3 References

These external skill/MCP references are useful as design and implementation guidance, but they are not installed or directly callable in the current environment.

- `Windows App Developer` by `kyle93afc`
- `XAML Stylist Agent`
- `Microsoft Learn MCP Server`
- `WinUI 3 Development Plugin`

## Current Environment Limitation

- The local skill list is empty in this environment.
- No MCP server is exposed in the current tool list.
- Treat the references above as constraints and guidance only, not as directly invokable tools.

## Project-Level WinUI 3 Rules

- Prefer global styles and shared resources first.
- Keep page-local styling minimal unless a page has a real exception.
- Do not use UWP-only APIs.
- `ContentDialog` must always set `XamlRoot`.
- File and folder pickers must be initialized with a Win32 window handle.
- Use `DispatcherQueue` for UI-thread marshaling.
- Treat backdrop, acrylic, and other material changes as runtime-sensitive and verify them in a narrow scope before expanding them.
- Use a stable theme resource strategy that works for both light and dark mode.

## What Was Changed

### Result import/export

- WinUI3 now writes `001-FULL-OSRTT.csv` using the original column order:
  - `Starting RGB`
  - `End RGB`
  - `Complete Response Time (ms)`
  - `Initial Response Time ...`
  - `Perceived Response Time ...`
  - `Overshoot ...`
  - `Visual Response Rating`
  - `Input Lag (ms)`
- WinUI3 now imports original `FULL-OSRTT.csv` files without recomputing processed values.
- If a selected `RAW-OSRTT.csv` has a sibling `FULL-OSRTT.csv`, WinUI3 now prefers the FULL file.
- When importing a folder, WinUI3 prefers `*-FULL-OSRTT.csv` first, then falls back to `*-RAW-OSRTT.csv`.
- Legacy JSON settings embedded in original files are still parsed when present.

### Heatmap behavior

- Default heatmap RT mode is now `Perceived`, matching the original launcher default view.
- The heatmap page now presents the original-style final result categories instead of exposing all RT variants as separate primary choices.

### UI wording

- The results import action was renamed from `Import RAW` to `Import Results` to reflect support for both original RAW and FULL files.

### Fluent visual pass

- The main window now uses a Mica backdrop as the base material.
- Content pages use transparent roots with semi-transparent surface cards to create Fluent-style elevation.
- Button radius and title sizing were adjusted to better match the modern Windows 11 visual language.

### NavigationView and page surface pass

- `NavigationView` now uses a transparent Fluent/Mica-friendly root and a semi-transparent pane treatment.
- Navigation selection resources were adjusted to make the selected item feel more like a Windows 11 navigation surface.
- All pages now use transparent roots and a shared page-surface card wrapper for consistent spacing, corner radius, and hierarchy.
- `Expander`, `Button`, `ComboBox`, `NumberBox`, and `TextBox` styles were centralized so controls no longer depend on scattered page-local visual defaults.
- Runtime `AcrylicBrush` injection for transient popup/flyout theme resources was tested but removed because the current Windows App Runtime 1.8 / WinUI 3.1.8 runtime crashed during app startup in `Microsoft.UI.Xaml.dll` (`0xc000027b`). For now, transient popup/flyout surfaces should stay on stable WinUI defaults unless tested in a narrow, explicit control-level style.

### ResultsPage convergence pass

- ResultsPage now uses shared resources for repeated layout details instead of page-local visual overrides where possible.
- The response chart expander content now reuses `CompactExpanderContentStackStyle`.
- The processed transitions table header and row template now reuse `ResultsTableRowGridStyle` for shared row padding and column spacing.
- The CRT/PRT/IRT ScottPlot series setup was consolidated into `AddResponseSeries(...)` while preserving the same colors, legend labels, and selected-series highlighting behavior.
- Chart mode switching is now `RadioButton.Tag` driven, removing hard-coded control-name branches and unused chart title code.
- A quick scan across Results, Response Time, and Heatmaps confirmed ResultsPage is no longer the main source of repeated chart/list layout code; remaining repetition is mostly broader page-shell and Expander alignment cleanup in other pages.

### Theme and language settings

- Settings persistence now includes:
  - `ThemeIndex` (`0=System`, `1=Light`, `2=Dark`)
  - `LanguageIndex` (`0=English`, `1=Chinese`)
- The app applies saved theme settings on startup using `ElementTheme` and updates shared surface brushes for light/dark visual parity.
- A language selector was added to Settings with `English` and `中文` options.
- Chinese mode currently covers the primary shell/navigation and the core Settings page labels.
- Business pages still contain mostly hard-coded English strings and should be localized page-by-page.

### WinUI3 migration guidance reviewed

- Reviewed GitHub `awesome-copilot` skill: `winui3-migration-guide`.
- Key development rules to follow for this project:
  - Use `Microsoft.UI.Xaml.*` namespaces for XAML/UI APIs, not legacy `Windows.UI.Xaml.*`.
  - Use `App.MainWindow` or tracked window instances instead of `Window.Current`.
  - Use `DispatcherQueue.TryEnqueue` instead of `CoreDispatcher`.
  - Always set `ContentDialog.XamlRoot` before `ShowAsync()` in WinUI 3.
  - Use `ContentDialog`, not `Windows.UI.Popups.MessageDialog`.
  - Initialize file/folder pickers with a Win32 window handle via `WinRT.Interop.InitializeWithWindow.Initialize(...)`.
  - Use `AppWindow` for desktop window management instead of UWP `ApplicationView` / `CoreWindow` APIs.
  - Avoid `GetForCurrentView()` patterns; use `AppWindow`, `XamlRoot`, `DispatcherQueue`, or Win32 interop equivalents depending on the scenario.
  - WinUI 3 settings for unpackaged desktop apps should use JSON under `LocalApplicationData`, which this project already does.

### Follow-up implementation preferences

- Prefer shell-level or shared-resource changes before per-page visual overrides.
- Keep XAML styling changes incremental and verifiable.
- If a styling or backdrop change has startup risk, test it in isolation before spreading it across the app.
- Treat Microsoft Learn WinUI 3 guidance as the default authority when API behavior is unclear.

## Build Verification

- Command: `dotnet build OSRTT-WinUI3.sln`
- Result: succeeded with warnings only
- Command: `dotnet build "OSRTT-WinUI3.sln" /p:Platform=x64`
- Result: succeeded with warnings only after the NavigationView/page surface/theme/language pass.
- Launch verification: `OSRTT-WinUI3.exe` remained running after startup.
- Command: `dotnet build "OSRTT-WinUI3.sln"`
- Result: succeeded with warnings only after the ResultsPage convergence pass.
- Command: `dotnet msbuild -p:Configuration=Debug -p:Platform=x64 --nologo`
- Result: succeeded with warnings only and produced `bin\x64\Debug\net10.0-windows10.0.26100.0\OSRTT-WinUI3.exe`.
- Launch verification: `OSRTT-WinUI3.exe` started successfully from the x64 Debug output and remained running after startup.

## Notes

- RAW import still recomputes results when no processed file is available.
- The UI now uses the original term `Visual Response Rating` everywhere user-facing.
- In-app acrylic was intentionally kept conservative because Windows backdrop guidance recommends Mica for long-lived app surfaces and acrylic for transient surfaces.
- In-app acrylic remains blocked by current runtime stability. XAML-declared acrylic resources caused XAML compiler failure, and runtime popup/flyout acrylic resource injection caused startup crashes. Reintroduce only after testing with the installed Windows App Runtime version.
- Exact parity with the original launcher depends on the source file type and embedded legacy settings.
- Chinese localization is currently partial and intentionally focused on shell/settings. Full localization needs a resource-based string system or page-level mappings.
