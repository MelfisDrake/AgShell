# AgShell

English | [Русский](README.ru.md)

A Windows terminal built for working with several coding agents at once: sessions are grouped into named workspaces, each session shows the status of its agent (working / waiting / done), and everything the window can do is available through a local API and the `agshellctl` CLI, so agents can drive the terminal themselves.

AgShell is an independent Windows implementation in C# based on the model and command conventions of [umputun/agterm](https://github.com/umputun/agterm) (macOS, MIT), with selected adapted components, scripts and tests. AgShell is a separate project and name; it is not affiliated with or endorsed by agterm. See [third-party notices](THIRD-PARTY-NOTICES.md) for attribution.

**Status:** experimental 0.x software; public source is available at [MelfisDrake/AgShell](https://github.com/MelfisDrake/AgShell). Version 0.5.4 is published; 0.6.0 is prepared but unpublished. Releases 0.5.1–0.5.3 belong to the previous repository; their tags and downloads are not assets of this source repository. Verified usage is limited to Windows 11 x64 at 96 DPI. Back up your state and save shell work before upgrading. There is no support SLA or promise of compatibility across all systems.

## Installation

Technical prerequisites: Windows x64 with ConPTY (Windows 10 1809+ API baseline), and the Microsoft Edge WebView2 Runtime. This is a technical baseline, not a Windows 10 support claim. The distributed self-contained build does not require a separate .NET SDK; building from source requires .NET SDK 10 and Node.js LTS.

- **Installer** `agshell-0.5.4-setup.exe` is available on the [Releases page](https://github.com/MelfisDrake/AgShell/releases). It installs per user without administrator rights and adds `agshellctl` to PATH. Optionally installs the agent status hooks and the skill for Claude Code and Codex right away, and registers the AgShell event log (this one asks for administrator rights).
- **Portable** `agshell-0.5.4-win-x64.zip` is available on the Releases page: unpack anywhere and run `agshell.exe`. `agshellctl` on PATH, the hooks and the skill are installed from the command palette (Ctrl+Shift+P): “Add agshellctl to PATH”, “Install the agent status hooks”, “Install the AgShell skill for Claude Code and Codex”. The welcome window offers the same on first launch. Running them again is safe: “Add agshellctl to PATH” also takes other folders holding `agshellctl.exe` off the user’s PATH, and off the system PATH after a Windows administrator prompt (only when it has any; cancelling the prompt changes nothing), so an older copy is not found first.

When upgrading from published 0.3.0, save your work and back up your state. Close the old windows before explicitly stopping their shared `agshell.exe --host`; the installer cannot reliably replace the running legacy host. Its live processes do not transfer to 0.4.0. See the [live restoration notes](docs/agshellctl.md) for the preserved legacy pane ids.

Published 0.4.0 can remove web/themes before refusing to replace a busy file; close AgShell before rerunning that installer. The 0.4.1 installer fix restores the previous installation files after an ordinary refusal or cancellation and still removes outdated web/themes files on a successful upgrade. It needs temporary space for a copy of the existing installation. If restoration cannot finish, Setup reports the retained backup's location.

Current sources preserve existing Start Menu and desktop shortcuts during upgrades, including their target, arguments and chosen profile launcher. The post-install launch uses the Start Menu shortcut too; an already pinned shortcut is left untouched. New shortcuts still point to the installed executable. Custom routes must continue to reference the installation being updated; Setup does not infer a profile from running processes or repair missing custom launchers. A repeated executable launch addresses only its own `AGSHELL_STATE_DIR` (the default profile when unset), and fails if that profile is occupied but cannot receive the request. The actual 0.5.1→0.5.2 upgrade and the limits of shortcut verification are described below.

The skill can also be installed as a plugin from this repository (use only one of the two ways, otherwise it is unclear which copy the agent picks up):

```
claude plugin marketplace add MelfisDrake/AgShell
claude plugin install agshell@agshell

codex plugin marketplace add MelfisDrake/AgShell
codex plugin add agshell@agshell
```

The interface speaks Russian or English: Settings → General → Language; by default it follows Windows. `agshellctl` output is in English.

Distributions include `LICENSE`, `THIRD-PARTY-NOTICES.md` and `licenses/` with the bundled components' license texts. Keep them with the portable files when redistributing them.

Builds are unsigned; SmartScreen may warn about an unknown publisher. Verify the download source and published asset digest before deciding to run it. Before uninstalling, remove the hooks from `~/.claude/settings.json` (and `~/.codex/config.toml`, the Pi extension and the OpenCode plugin, if installed), otherwise the agents will keep calling a missing `agshellctl`.

Uninstall removes the program, its shortcuts, Explorer entries and its directory from the user PATH. State, configuration, custom themes, hooks and skills are retained. Inactive daemon copies are removed; copies still in use remain under `%LOCALAPPDATA%\agshell\live` until they can be removed after their processes end.

The development installer preserves the existing permissions of `AgShell.EventLog.dll` during upgrades, independently of the Event Log registration task. With that task disabled, it does not register the provider again, request elevation or add service read access that was absent. If permissions cannot be preserved, setup fails; if rollback cannot finish, the previous files and a separate security descriptor are retained for recovery. This fix is included in published 0.5.4.

## Release status and tested scope

Version and upgrade notes for earlier releases describe historical behavior. Their former tags, Actions runs and assets do not establish provenance for a release from this repository.

Windows 10, other or mixed DPI, IME, accessibility, text scaling, high contrast, multiple monitors, sleep/logoff/reboot and the full graphics/transparency matrix remain unverified. Transparency without blur has known limitations. Earlier upgrade precautions above still apply. Compatible live daemons can preserve shells; incompatible builds require an explicit restart and process survival is not guaranteed.

## 0.6.0 — prepared, unpublished

Version 0.6.0 is prepared but unpublished; its tag and downloads are not available yet.

- Protect saved live processes when restoration settings cannot be trusted; keep pane restart identity stable across asynchronous work and pane moves.
- Bound slow-peer output queues and release transports and queues on detach, connection failure and EOF.
- Make Settings and Quick Terminal initialization, retry and closing safer; keep failure controls readable across themes.
- Return output credits after the terminal parser consumes each frame. Independent native input keeps output acknowledgements responsive; normal process exit closes the native console and drains final output. Remote consumers are adopted before live attachment.
- Flush terminal output on demand, removing empty periodic wakeups.

Compatibility: this client requires flow v1 and native I/O v1. Published 0.5.4 and older daemons cannot be attached automatically. Save work and finish selected jobs using the old app before upgrading; create new terminals with the compatible app and daemon afterward. Resume agent conversations through the agent's supported mechanism. Replacing executables does not transfer running OS processes. Preserved pane IDs are not proof of attachment.

Flow limits apply per pane/viewer to accounted payload, not total application RAM. A stalled viewer can slow the other viewers of the same pane. Ordered delivery applies during normal compatible flow; reconnect snapshots restore terminal state, not every raw byte from an interrupted connection.

Selected managed/headless checks and one scoped real WebView main-window flow scenario passed before the final scheduler change; that scheduler has separate headless coverage. A product CPU percentage gain, fresh scheduler GUI coverage, Quick/remote GUI flows, Native AOT, release runtime 10.0.14, installer upgrade and the full OS/DPI/provider/uninstall matrix are not established by these checks. The release pipeline and published assets still require their own verification.

## 0.5.4 release

Version 0.5.4 was published from this repository. The following changes belong to that release.

- Settings controls have associated names and descriptions in English and Russian. Numeric actions expose their purpose, value and units; status color and shape controls expose context, expanded state and selection. Existing commands and numeric limits are preserved.
- The control pipe recovers from a client disconnecting before acceptance with Windows error 232, retaining ownership of its name and normal shutdown behavior.
- Installer upgrades preserve the Event Log resource DLL's owner, group, DACL and inheritance, including rollback. With registration disabled, setup does not register the provider again, request elevation or add previously absent service read access. Failed restoration retains the previous files and security descriptor for recovery.
- Isolated test startup can explicitly opt into live terminals with `AGSHELL_ISOLATED=1` and `AGSHELL_ISOLATED_LIVE=1`. Live copies stay in `<state>/live-builds`; state/config guards remain active, and JumpList, toast integration and global hotkeys stay disabled. This is not a security sandbox; see the isolated startup section below.
- The web interface includes the official AgShell favicon.

Representative Settings accessibility checks cover both languages; they do not establish full accessibility support. Real upgrade, Event Log provider decoding and uninstall for these changes remain untested. The broader OS/DPI/input matrix remains unverified. Publication requires fresh frontend assets and verification of the complete HTML/JavaScript/CSS/favicon payload; existing local output is not a release candidate. See the [release procedure](docs/release.md).

## 0.5.3 release

Version 0.5.3 was published in the previous repository. Its source and test results are historical references, not verification of assets in this repository.

- State recovery diagnostics now explain read/access failures, invalid JSON, unsupported versions and backup failures. JSON values are omitted; write protection, preserved backups and the refusal to prune live sessions with an incomplete inventory remain in place.
- CLI help adds explanations and examples for existing commands, including repeated status waits and recent-session JSON output. Command behavior and exit codes are unchanged; the English and Russian reference and agent skill are updated.
- A second launch that cannot reach the instance holding its state directory now prefixes its stderr message with `agshell:`.
- Closing a page while WebView2 is still initializing now defers browser disposal until initialization finishes, so its continuation cannot resume a disposed control.
- Ordinary builds now select the same .NET runtime, host, Native AOT compiler and linker packs 10.0.14 as release builds, avoiding the vulnerable ILCompiler 10.0.13 selection without suppressing NuGet audit. This does not update the SDK or shared runtime installed on the build machine.

Historical 0.5.3 checks do not validate 0.5.4 binaries. A new release requires verification of its own source, workflow and published assets.

## 0.5.2 release

Compared with 0.5.1:

- WPF caption buttons share the window background tint and alpha. Caption shortcut handling, Acrylic initialization and Hidden-mode native frame painting are corrected.
- Floating terminal overlays paint an opaque backing without showing the panes underneath; closing an overlay or split preserves the remaining pane state.
- SearchAddon cleanup covers hidden scratch search, and OSC terminator tracking follows xterm parsing.
- Upgrades preserve existing Start Menu and desktop shortcut targets, arguments and profile launchers. Post-install launch follows the saved Start Menu route; repeated launches activate their own state directory.
- An explicit isolated test startup mode and read-only `window projection` command support diagnostics.

The selected Windows 11 x64 / 96 DPI checks cover representative caption, theme/alpha/blur, pane/overlay, keyboard focus and light/dark text states. Some unchanged appearance and pane results are reused from the preceding build; this is not a complete graphics or accessibility matrix. Narrator, IME, high contrast/text scaling and other OS/DPI/GPU/monitor configurations remain unverified.

An actual 0.5.1→0.5.2 upgrade preserved the observed 22 daemon/Windows WSL PTY process pairs, saved shortcut bytes and profile launcher, and the Start Menu route reused the same GUI. The existing taskbar pin click was reported by the user but was not instrumentally recorded; complete Explorer pin/cache behavior and survival of every shell are not guaranteed. Replacing the Event Log DLL required a separate administrator-approved registration to restore service read access.

The packages are unsigned. Windows Defender removed the inner Inno Setup process on the first upgrade attempt with `Behavior:Win32/SuspClickFix.G2`; a separately approved second attempt with the same setup succeeded. The cause is unproven, and a false positive has not been established. Do not disable protection to install. SmartScreen may also warn about an unknown publisher.

Release ZIP and setup are built and published by the GitHub release workflow from the committed public source. The locally tested build has the same product source; its binary hashes and ProductVersion describe that local build and are not the hashes or version provenance of the GitHub artifacts. Verify the published artifact digests after the workflow finishes. The included .NET runtime remains 10.0.14.

## 0.5.1 release

Compared with the previously installed 0.5.0:

- Own contributions now use MIT. Full upstream attribution, including the adapted agterm icon, is included in source, ZIP/setup and standalone hook/skill installs.
- The runtime provenance and original license texts cover the bundled .NET 10.0.14 runtime, Windows SDK projections/CsWinRT and direct packages; release publishing pins that runtime version.
- The local HTML bridge checks the message Source, the live overlay registry and the reply destination. Local HTML remains trusted and has command access, including without `--js`; this is defense in depth, with no remote exploit established. Closing an overlay during asynchronous browser initialization also stops its pending work before it can access a disposed WebView2.
- Source and downloads use [MelfisDrake/AgShell](https://github.com/MelfisDrake/AgShell); private security reports use [GitHub Security Advisories](https://github.com/MelfisDrake/AgShell/security/advisories/new), as described in SECURITY.md.

The portable build receives an isolated smoke check. Setup is compiled and checked statically; installer execution, runtime upgrade and registration are not verified for this release. The Windows 11 x64 / 96 DPI scope and unverified matrix above remain in effect.

## Bugs, contributions and security

Use [CONTRIBUTING.md](CONTRIBUTING.md) for bug reports and small contributions, and [SECURITY.md](SECURITY.md) for private security reporting. Remove private terminal content, credentials and machine identifiers from attachments. Review of reports and fixes is best effort.

## Documentation

- [docs/agshellctl.md](docs/agshellctl.md) — reference for `agshellctl` and what the window can do
- [docs/roadmap.md](docs/roadmap.md) — work stages (in Russian)
- [docs/release.md](docs/release.md) — how to build and publish a release (in Russian)
- [docs/decisions/](docs/decisions/) — decisions taken and why (in Russian)

The shared title bar uses a native WindowChrome frame with workspace/session/window identity and the toolbar actions: recent sessions, attention, scratch, split, overlays, dashboard, Quick Terminal and custom commands. Recent, attention and custom commands open themed keyboard-accessible popovers. In current sources, normal and compact use WPF minimize, maximize/restore and close buttons with the shared background tint; Hidden keeps a thin drag strip (native top frame plus 3 DIP in a normal window). Interface visibility settings and existing menu, API and keymap actions still apply. Caption Close retains the user confirmation.

The 0.5.2 checks and their limits are described in the release section above. They cover selected states on one Windows 11 x64 system at 96 DPI; no complete caption, accessibility or graphics matrix is claimed.

## License

Own contributions: [MIT](LICENSE), Copyright (c) 2026 MelfisDrake. Upstream copyrights and license terms remain in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), including the adapted agterm icon. No Microsoft or upstream endorsement is claimed.

Before a first source build, prepare the native VT with `scripts/build-agshell-vt.ps1` using the pinned Zig version; then run `dotnet build agshell.slnx` and `dotnet test agshell.slnx`. See [build prerequisites](docs/release.md).

For a separate test process, set `AGSHELL_ISOLATED=1` together with an explicit absolute `AGSHELL_STATE_DIR`. The directory must be separate from the normal `%APPDATA%\agshell` and `%APPDATA%\agshell-debug` roots (including their ancestors and descendants). Other flag values, including an empty value, are rejected; unset the variable for normal startup. `AGSHELL_STATE_DIR` alone retains normal behavior. The mode disables live startup/recovery/prune and `live.*` commands, JumpList, toast registration/display/removal, and global hotkeys; additional windows in the process share the policy. Settings requesting `restoreMode=live/rerun` or `configDirectory` outside its own state are rejected without saving; config defaults to its own `config` subfolder. An occupied state directory never activates another window.

To exercise native live terminals in an isolated test process, additionally set `AGSHELL_ISOLATED_LIVE=1` and use `restoreMode=live` in its own settings. This opt-in requires `AGSHELL_ISOLATED=1`; other values are rejected. Live commands and maintenance then operate on its own state and pipes, and daemon copies stay in `<state>/live-builds`. JumpList, toast integration and global hotkeys remain disabled; rerun remains unavailable. Use a fresh state/config without external links, includes, hooks or agent commands.

This is not a sandbox: use a fresh owned directory and preflighted synthetic state/config without external references, includes, or user profiles. Path checks are lexical and do not investigate filesystem aliases. The mode permits ordinary appearance/monitor reads, system diagnostics, WSL discovery, and its own shell/WebView2 children. Child processes may inherit the environment variable; the app does not change the user's global environment. GUI execution requires separate preparation and consent.
