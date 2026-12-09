# Transparency probe

Independent WPF/WebView2 experiment. It is outside the solution and product build paths.
It opens its own full-screen checkerboard witness and a test window. No shells, remote
connections or product settings are used. Run one instance at a time. The witness covers
the primary screen during the experiment; close the test window to exit.

## Build and run

Use Windows PowerShell, the existing .NET 10 SDK, WebView2 runtime and cached product
NuGet packages. Choose an absolute workspace outside this repository:

```powershell
.\run.ps1 -WorkspaceDirectory C:\temp\transparency-probe -Renderer child
```

Renderer choices: `child` (WindowChrome/native captions), `composition` (experimental
CompositionControl), `child-layered`, `composition-layered` (experimental borderless
AllowsTransparency), `child-layered-chrome` (experimental native style mutation on a
layered WPF window; not a supported product design). No alternative is automatically selected.

## Drive the fixture

The returned command directory contains `ready.json`. Write a new command with a unique
`id` to `command.json` using an atomic file replacement. Wait for the matching `done.json`
before the next command. Failures are written to `command-error.txt`; stop and inspect
them before continuing. `capture` saves only the test rectangle, clipped to its witness,
with native metadata. These are local experiment artifacts; do not add them to the repository.

```json
{"id":"1","action":"configure","mechanism":"none","mode":"compact","alpha":0.5,"light":false,"opaqueReserve":true}
{"id":"2","action":"pattern","phase":0}
{"id":"3","action":"capture"}
{"id":"4","action":"pattern","phase":1}
{"id":"5","action":"capture"}
{"id":"6","action":"close"}
```

The runner defaults to `-Mechanism alpha` at opacity 0.5; use `-Mechanism none` for comparison.
The native caption area is left clear so its buttons are not overpainted; it has no theme tint.

Mechanisms: `alpha` (DWMSBT_NONE → full glass → blur API with an off-client region), `none` (DWMSBT_NONE and full glass), `glass-zero`, `blur-api`,
`blur-api-region`, `mica`, `acrylic`, `uniform` (diagnostic whole-window alpha, test last).
`refresh-style` toggles WPF WindowStyle for diagnosis; it is not required by the alpha path.
Use fresh processes to isolate DWM state between mechanisms when investigating causality.
`configure` also accepts diagnostic `captionFill:true` to paint over the native caption area.
`normal`, `compact`, `hidden` change the local header geometry. `width` accepts `width`;
`maximize` and `fullscreen` accept boolean `value`. `inactive` activates the witness;
a subsequent capture must include `inactive:true`. `hit-surface` accepts boolean `value`
and paints a diagnostic alpha 1/255 WPF backing; this changes the alpha contract.

`input` accepts a virtual `key` or screen `x`/`y`. `chord` accepts an array of virtual
`keys`. Each input event requires the exact test PID and foreground root; pointer input
also requires WindowFromPoint to belong to that root. A refusal sends no pointer event.
The temporary foreground activation joins input queues and always detaches them.
Captures may include the fixture's own witness through transparent pixels; input guards
are stricter. Do not interact with another application during a capture sequence.

`external` accepts the PID of a separately prepared isolated product instance, positions
it over this witness and hides the small fixture. Only use a test copy with a separate
state/config/profile. `external-effect` applies a named DWM mechanism to that test root.
The external process is not closed by `close`; shut it down separately and verify cleanup.

## Scope

Screenshots must show the changed witness markers through the background while foreground
text stays opaque. WPF Opacity, computed CSS and successful DWM return codes alone do not
prove desktop alpha. Layered windows and CompositionControl are diagnostic alternatives,
not an approved replacement for the product's native captions or renderer. The fixture's
header/menu are minimal and do not claim product parity, complete Snap, DPI, IME or
accessibility coverage. System appearance and transparency settings are not changed.

## Bounded caption experiment

`run-caption.ps1` is a separate experimental runner. Without `-ShowCaptionExperiment`
it only builds, including when `-BuildOnly` is specified. Building never opens windows.
Obtain explicit permission for the exact geometry and duration before visible use:

```powershell
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -BuildOnly
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -Mechanism redirection -Left 1540 -Top 40 -Seconds 45 -ShowCaptionExperiment
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -Mechanism alpha -Left 1540 -Top 40 -Seconds 45 -ShowCaptionExperiment
```

Each visible invocation creates two own topmost windows without requesting activation:
980×680 DIP witness at Left/Top and 920×600 DIP test inset by 24 DIP. They must fit
the primary work area; at 96 DPI DIP equals screen pixels. The rest of the screen
remains uncovered. No fullscreen, foreground calls, pointer movement, synthesized
input, external window control or command-file actions exist in this mode. No user
actions are needed; do not move/resize the test during measurement. Closing the test
ends the run. Windows close when measurements finish or the timer expires (10–60 s);
the runner terminates its process tree if it exceeds that limit by two seconds.
The previous runner and two-argument executable mode retain the original fullscreen
experiment for reproducibility; they are not the new presentation command.

Both mechanisms use WindowChrome, real DWM caption controls and the existing child
HWND WebView2. One WPF root brush supplies tint; HTML/body and the WebView default
background remain transparent. There is no additional header/button/body tint,
whole-window opacity or replacement caption painting. `redirection` tests documented
DWMWA_REDIRECTIONBITMAP_ALPHA (39, Windows 11 build 26100+); `alpha` uses the earlier
NONE → glass → off-client blur-region sequence. No automatic fallback occurs.

Six cases each capture two checkerboard/marker phases: dark 0.5 compact before and
after native frame repaint, light 0.5 compact, dark 0.5 normal, dark 0 and dark 1 compact.
Repaint uses RedrawWindow(INVALIDATE|FRAME|UPDATENOW|NOCHILDREN), not application-drawn
glyphs. This is an unverified composition hypothesis, not a claim of uniform captions.
Each mechanism needs a fresh invocation to isolate DWM state. Active/inactive state is
recorded, never forced. Native button input, Snap, maximize/restore and active-state
coverage require a separately described and authorized follow-up; this runner does
not prove them. Caption bounds are queried without sending synthetic hit-test messages.

Captures use only the test rectangle inside the witness. A bounded native z-order
walk refuses visible foreign window rectangles above the witness that intersect it,
and requires the test above the witness. This is not an atomic occlusion lock:
keep this own rectangle unobstructed during the run. Evidence and browser
profiles stay outside the repository. `ready.json`, per-case PNG/JSON, `completed.json`,
`closed.json` or `error.txt` identify readiness, measurements, completion, shutdown and
failures separately. A timeout, HRESULT or successful build is not physical alpha proof.

The initial per-pixel guard exceeded the 45 s matrix budget in both observed runs;
the current z-order guard subsequently completed one full six-case alpha run. The initial runs reached
dark/light compact phase pairs and one normal phase. They did not establish usable
uniform native captions: redirection produced no desktop alpha; the earlier alpha
path with a root tint left native glyph pixels dependent on the background phase.
No product fix or complete matrix is claimed.

The completed control reproduced matching header/button-background alpha at 0, 0.5
and 1. Native glyph pixels followed the tint-over-source equation instead of staying
intact; at opacity 1 the root brush covered them completely. Native frame repaint did
not repair this. All captures were inactive; active controls, native input, Snap and
maximize/restore remain untested. This is a negative result for these mechanisms and
painting order, not a general Windows impossibility claim.

The observed versions reused a metadata helper that sent WM_NCHITTEST to the own
test root. This was outside the no-hit-test scope and is not accepted as input proof;
the final caption mode queries DWM bounds only. This metadata correction has build
and static verification, with no further visible run. Native max-button decoration
was observed in part of the background row and excluded from uniform-tint samples.
