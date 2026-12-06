# SvR Forge 0.2.0-layout

This is a developer preview based on PortIT 1.4.1, not a stable replacement for the customized V18.2 editor. Original copyright (c) 2026 MrSUL, MIT license.

## Main window
- Window minimum 760 x 480 device-independent units, clamped to display work area; native chrome reserve.
- Wide mode: source, preview/meshes, settings. Narrow mode: one switchable sidebar and a central preview, with hysteresis (enter below 1230, exit at 1270). The controls remain instantiated and keep their values.
- Seven original action buttons moved into a wrapping full-width footer; settings retain their scroll viewer.
- Preview controls no longer overlay the model; preview/mesh heights use a 3:2 ratio.
- Compact header and source controls; mesh detail and type are visible in the label area, and long names have tooltips.
- Old Discord notification, private relay and upstream updater remain disabled.

## Verification
Static inspection: all 64 pre-existing named controls preserved, eight new named controls; seven action buttons in the footer. XAML tag nesting checked. Runtime build and visual tests still pending.

## Acceptance matrix
Test 1920x1080 at 100% and 125%; 1366x768 at 100%, 125% and 150%; resize across the breakpoint, and maximize/restore. No obscured export buttons; source/setting state preserved; both sidebars visible at wide width; list and preview usable; selected model remains selected while resizing; in-ring and entrance selection remains functional; all conversion/install buttons preserve their existing behavior. Check long labels and paths. Also check viewer and dialogs separately.

## Compatibility track
The user's private V18.2 archive contains custom compiled DLLs but no complete source. A separate V18.3 layout-only package was prepared from it: 33 scoped changes per UI DLL, central column star-sized, mesh area proportional, compact spacing. Original engine and all other archive files preserved. The package is not a public fork release and its binaries/debug symbols are not committed. V18.2 custom multi-attire, imported SVRMOD editing and per-attire preview must still be recovered and migrated before a stable Forge release. Do not infer in-game validation from a layout change.

## Build
Use the fork build script (requires .NET 10 SDK), which does not require the upstream private relay. Do not use the upstream make_release.ps1 on this branch.
