# CustomCaptionProbe

An isolated WPF/WebView2 prototype for custom caption buttons, background alpha,
input ownership and layout diagnostics. It is separate from the product build.

## Build

Use the existing Windows .NET 10 SDK and configured dependencies. From this directory:

```powershell
dotnet build CustomCaptionProbe.csproj
dotnet run --project HeadlessChecks/HeadlessChecks.csproj
```

The second command runs the managed headless checks. Building the prototype does
not establish runtime UI behavior or authorize opening its windows.

## Composition

The prototype uses a 34 DIP header with three 46 × 34 DIP WPF buttons and a child
HWND WebView2. One root brush supplies background tint; text and glyphs retain
independent opacity. WindowChrome retains caption height 34, zero glass, resize
border 6 DIP and minimum width 640. Native caption glyph painting is disabled.

The native bridge derives the maximize hit rectangle from current arranged,
visible/enabled geometry. An owned press invokes one action on inside release;
outside release, capture loss, deactivation and geometry changes cancel it.
Keyboard and automation actions use the same guarded adapter. Default system
operations retain Windows semantics.

## Diagnostics

The source provides content/client geometry, native host and DOM viewport
measurements, click traces, navigation callbacks and fixture failure diagnostics.
Keep generated logs and captures outside the repository. Diagnostic files can
contain local environment details and require review before sharing.

## Interactive use and limits

Interactive modes open dedicated test windows and may cover part of the desktop.
Use an isolated output/profile and explicit operator consent before displaying
windows or sending test input. Never direct input to an unrelated application.
Do not use installed application profiles as test data.

The prototype does not establish full product Snap, DPI, accessibility, alpha,
close-pipeline or OS support. Headless arithmetic and fake checks do not prove
actual desktop pixels or user input. See the source and runner for mode parameters.
