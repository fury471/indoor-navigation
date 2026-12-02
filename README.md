# Indoor Navigation

An iPhone app that guides people indoors, where GPS doesn't reach. A visitor picks a building, says what they need ("I need a charger"), answers a short clarifying question if the request is ambiguous, previews the route on a 2D plan or a 3D miniature, and follows it. With the phone raised they see AR guidance and a small 2D map; with the phone lowered they see the 2D map.

It is the project of the course MAMN41 (UX/XR) at Lund University, built in Unity for iOS. The demo uses three floors of the VR lab building (IKDC): on floor 1 the VR lab, the toilets, the lifts and stairs S1; on floor 2 the rooms, WCs and restaurant marked on its plan; on floor 3 rooms 308 and 310 by the printer. The work-in-progress seminar is on **5 Nov 2026**, the final seminar on **11 Dec**, and user tests start on **14 Dec**.

Owner: Fury (fury471). Licence: MIT.

## Status on 2 Dec 2026 (frozen for the user tests)

| Part | State |
|---|---|
| Walking skeleton: ten visitor screens, the session statechart, route planner, sample two-floor package, developer panel | Done; device-tested 26 Oct |
| Visitor screens against the October blueprint | Build 26 (`final-008`, decision 21) was tested on the iPhone on 1 Dec; build 27 refines keyboard dismissal across all inputs (`INUI_DismissKeyboard` + inline editing without Unity's floating input bar), unifies Screen 1's sheet into one unclipped scroll container with card-styled floor/door lists, standardises a 4-tier button/chip/input size system (`48 pt` actions and inputs, flush `.button-row` split buttons, `56 pt` list rows, `44 pt` back buttons (chips `36 pt` since build 28), `48×48 pt` map controls), redesigns Screen 2 / 2b so natural-language smart search and instant place-route matches never duplicate each other, and adds a mobile thermal/power budget (30 fps on 2D UI / LLM screens and 60 fps only during live camera or touch gestures, suspended 4K camera blit and LiDAR occlusion behind opaque screens while keeping 6DoF tracking alive, and two-layer cached `RouteView` rendering). Unity iOS re-export and iPhone check pending. See `Docs/blueprint-refinement.md` and `Docs/device-tests.md` |
| Real phone attitude (raise for AR, lower for 2D) | Done; device-tested 26 Oct |
| Real position from ARKit world maps, aligned to the plan by door corners (decision 7) | Works, but too slow and unreliable on its own (lab visit 1, builds 4–6) |
| **Where are you?** when the map is slow: mark the door of the room you're in, or of the corridor door you're at (decision 11), or set your position on the map (decision 18); Fix position at any time | Doors named from the package (build 23); device test pending |
| World-map library on the phone: name, test, continue and delete maps, name doors (developer only) | Builds 4–7 |
| Live corner anchors while recording and after restoring a map | Build 11 device report: improved alignment, with about 25–30 cm remaining offset after a loop during active recording/Continue; cause not yet established |
| Check left / Check right during recording and checkpoint testing | Updated 31 Oct export: final paused group has 56 samples at six corners, 14.96–23.87 cm residuals during a user-reported ~20 m walk. Independent building/plan accuracy remains unverified |
| Pause → checkpoint test → Continue; recording cleanup | Updated log contains 82 paused checks in two checkpoint groups and reloads completing in 12.7, 4.5 and 7.7 s. No post/anchor separation at log precision. Full Unity execution and the remaining device checklist are pending |
| Floor plan and miniature of the real building | Plans of floors 1–3 in local IKDC package 1.7.1: all of Fury's labels to 2 Dec (walls, doors, guard rails, the floor 3 printer, door names, the vault's cables and Meta Quest headsets, and where Stairs S1 and the west stairs are entered), with visitor-facing descriptions (authoring notes moved to `note`). `apply_labels_170.py` builds the next package from the labels page. Floor 1 is from the evacuation drawing (build 17), floor 2 from the room-booking screen, floor 3 from its evacuation plan. Two checks on site are open: where stairs S1 is entered on floors 2 and 3, and floor 2's lift fronts. See build 23 in `Docs/device-tests.md` |
| Floor changes after a lift or the stairs | Build 21: the barometer notices the new floor and confirms it; screen E ("I'm on floor N") stays as the fallback (decision 16). Build 23 adds the E2 toast. Device test pending |
| AR minimap and low-phone recovery | Tappable heading-up minimap and lost-position tips implemented. The uncertainty-based prompt and thresholds in decision 9 still need the low-phone walk |
| Route options in the preview (decision 21) | Build 26: up to three routes (by each staircase or lift, the step-free one always, other ways by the penalty method), filtered by stretch and sharing. Tap a row or a line to choose; Avoid stairs removes the options with stairs. iPhone check pending |
| RQ2: understanding the request with Apple's on-device model (decisions 20–21) | Build 25: the phone reports the model available (English and Swedish). Build 26: the search and screens 2b, 3b, 3, 4 and 4b, answers only from the catalogue's facts, one question at most, keyword search as the fallback with a banner. iPhone check pending |
| Build 28, the freeze (decision 22) | Fields ride on the keyboard; short entrances for screens, sheets and cards; places in one spot share a pin with chips to choose; smaller chips; the RQ2 test list in the developer panel (model against keywords, CSV in the session logs); the keyword banner says why; pose-only redraws at most 20 a second and 30 fps with the camera feed. Tested on the iPhone as `final-010`: its entrances did not run, so build 29 replaces them |
| Build 29, fixes after `final-010` (decision 23) | 4d's cards keep one size, and the chosen one is centred; the chips' number discs are fixed; motion that always runs, for screens, sheets, folds, presses and choices (Reduce Motion: fades only); a quiet 2D screen is drawn at 15 frames a second; maps are read in the background and the next one ahead, and a good match counts after 1 s. Tested on the iPhone as `final-011` |
| Build 30, fixes after `final-011` (decision 24) | The model reads the request first (the need and what would help) and the places are ordered by that reading, with no example need to copy ("My phone is dead" should find the chargers); copy and paste in every text field; shared-pin chips start at the margin and no hint looks like a text box; the first fold grows smoothly; AR and map labels are sized by their text. Tested on the iPhone as `final-012` |
| Build 31, fixes after `final-012` | Recorded items and equipment are marked `(item)` in the prompt, inherit ancestor spaces' recorded words during ranking, and preserve the item sought alongside its purpose without hardcoding domain terms; 3D miniature immediately deactivates cleared route meshes before on-demand rendering so only the chosen route shows from the first frame; padded multi-line labels (speech bubbles, AR capsules, locate notes) sit inside capsule containers so UI Toolkit never clips wrapped lines, and the miniature hint, need chip and edit menu adapt within screen bounds; strictly locked to Portrait across PlayerSettings, `Info.plist` and `CompositionRoot`; further thermal/power cuts (`ARSession.matchFrameRateRequested = false`, 32-bit SDR unlit URP without HDR/shadows, lazy model prewarm on search-field focus, 15 fps during model inference, pitch-gated wall-plane detection, skipped pose-only refreshes on non-pose screens). Unity iOS re-export and iPhone check pending (`final-013`) |
| Venue service, study set-up | The venue service is future work (decision 20); the package download stays the on-device placeholder. The study kit (test plan, observation sheet, consent, questionnaire, interview guide) is open |

`Docs/device-tests.md` has every device test, and `Docs/lab-visit-1.md` what we learnt in the lab.

## Getting started

You need:
- Windows with PowerShell (the scripts are PowerShell; macOS works for the Editor but the build steps below assume Windows);
- **Unity 6000.3.24f1** with iOS Build Support (don't upgrade the Editor or the packages: AR Foundation and the Apple ARKit XR Plug-in are pinned at 6.3.5);
- Python 3.9 or newer for `Tools/scan-to-plan` (standard library only);
- for device work: an iPhone with iOS 15 or newer (tested on an iPhone 16 Pro), Sideloadly, and write access to the GitHub repo to make releases and run the build workflow.

Then:
1. Clone the repo and open the folder `IndoorNavigation/` in Unity Hub. Let the packages resolve.
2. **Window → General → Test Runner → EditMode → Run All.** Expect 493 tests (455 Core, 37 adapter and one UI integration test; the 22 IKDC package tests are skipped when `StreamingAssets/IKDC` is absent). The UI test temporarily enters Play mode to exercise the real screens at phone sizes and saves PNGs to `Library/BlueprintReview`. See `Docs/device-tests.md` for the latest verification.
3. Open `Assets/IndoorNavigation/Scenes/App.unity` and press Play. In the Editor, position and phone attitude are placeholders that you drive from the keyboard (on screen 1, choose the floor, then **Tell the app where I am** works with sample doors):

   | Key | Does |
   |---|---|
   | W | open or close the developer panel |
   | F / L | position found / lost |
   | ↑ / ↓ | raise / lower the phone |
   | Q, S, X | a search that needs a question / has results / has no match |
   | N, G | next route step / arrive |
   | D | make the next download fail |

   On the iPhone, the developer panel opens with a **triple tap in the top-left corner**.
4. Read `Docs/walking-skeleton-guide.md` part A and B for how the scene is wired, and the decision records in `Docs/decisions/` for why.

The Editor can't record or load world maps; that needs the iPhone. Everything in `Runtime/Core` runs and is tested without a phone.

## Review the UI without an iPhone build

- **Review screen layouts in bulk.** In Unity, choose **Tools → Indoor Navigation → Capture Screen Gallery**. This runs the UI capture test. When Unity returns to Edit Mode, choose **Tools → Indoor Navigation → Open Screen Gallery**. The gallery links to the captured states and shows the phone sizes side by side. Run capture again after editing the UI. The HTML and PNGs are local under `Library/BlueprintReview`.
- **Try interactions live.** Open `App.unity`, choose **Window → General → Device Simulator**, select an iPhone, and press Play. Use the Game view for the keyboard shortcuts above. The developer panel also exposes the simulated controls.

The gallery uses the bundled sample building and includes an IKDC column when the local IKDC package is installed. Real AR tracking, the camera feed, and iOS system UI still need an iPhone.

## Building for the iPhone

No local Mac is required: Unity exports an Xcode project on Windows, GitHub Actions builds an unsigned IPA on a macOS runner, and Sideloadly signs and installs it. The workflow defaults to `macos-26` (Apple Silicon) and builds with its newest Xcode, which must be 26 or newer because the on-device language model needs the iOS 26 SDK (build 25); `macos-26-intel` and the `macos-15` images remain selectable. See `Docs/ios-build-runners.md` for compatibility checks and switching a queued run.

1. Unity → **File → Build Profiles → iOS → Build** into a new, empty folder outside the repo, for example `E:\IndoorNavigationBuilds\position-010\Xcode`. The iOS profile builds `App.unity` only.
2. From the repo root:
   ```powershell
   .\Tools\Package-Xcode.ps1 -ExportDirectory E:\IndoorNavigationBuilds\position-010\Xcode -ZipPath E:\IndoorNavigationBuilds\position-010\xcode-export.zip
   ```
   It checks the export, refuses to overwrite a ZIP and prints its SHA-256.
   From build 21, first check that the export's `Info.plist` includes the Motion & Fitness and Camera usage descriptions (`ConfigureMotionUsage.cs` sets both and links `CoreMotion` and `AVFoundation`):
   ```powershell
   Select-String -LiteralPath E:\IndoorNavigationBuilds\position-010\Xcode\Info.plist -Pattern 'NS(Motion|Camera)UsageDescription' -Context 0,1
   ```
3. GitHub → Releases → new release with a new tag (`export-position-010`) on the commit you pushed, attach `xcode-export.zip`.
4. GitHub → Actions → **iOS unsigned build** → Run workflow with `export_tag` = that tag, `build_runner` = `macos-26` and `xcode` left empty (the newest Xcode on the host). The first step stops with a clear message if that Xcode's iOS SDK lacks Foundation Models. Re-running an old run keeps its old workflow definition, so start a new run after pushing a workflow change.
5. Download the `IndoorNavigation-unsigned.ipa` artifact (kept 3 days) and install it with Sideloadly over the old app, so the maps and logs on the phone stay.
6. Record the test in `Docs/device-tests.md`: date, build tag, source commit, what passed, what didn't.

The workflow builds the uploaded export, not the current source: a push alone changes nothing on the phone.

## How the code is organised

Ports and Adapters, with one composition root (decisions 1–3). Each folder under `IndoorNavigation/Assets/IndoorNavigation/Runtime/` is its own assembly, and the arrows are the only allowed references:

```
Core      IndoorNavigation.Core       pure C#, no UnityEngine (session statechart, venue package,
                                      route planner, positioning maths, the ports)
Adapters  IndoorNavigation.Adapters → Core      AR Foundation, files, placeholders: one per port
UI        IndoorNavigation.UI       → Core      UI Toolkit screens (UXML + one presenter each), panel W
App       IndoorNavigation.App      → all       CompositionRoot, RunConfig, developer actions
Tests/EditMode  IndoorNavigation.Core.Tests → Core
```

`RunConfig.asset` chooses real or placeholder adapters. The older folders `Diagnostics`, `Platform` and `Presentation` belong to the first experiments (the `ARBootstrap` and `LocalisationLab` scenes). They are kept as a reference lab: `LocalisationLab` is where world-map relocalisation first worked, and it is the comparison when the app's own recorder misbehaves. Don't add to them.

Where to look:

| You want to … | Look at |
|---|---|
| Change what a screen shows | `UI/Screens/<Screen>.uxml` and its presenter; shared styles in `UI/Tokens.uss` |
| Change the flow between screens | `Core/Session` (statechart, tests in `SessionMachineTests`) |
| Change routing | `Core/Routing`, `Core/Venue/RouteGraph` |
| Work on positioning | `Core/Positioning` (fit, coverage, recording rules) and `Adapters/AR` (ARKit) |
| Change the building data | `Assets/StreamingAssets/SamplePackage` (format: decision 4) |
| Turn scans into a plan and a miniature | `Tools/scan-to-plan` |

## Documents

| Document | What it is for |
|---|---|
| `Docs/blueprint-refinement.md` | **Current work:** the visitor screens against the blueprint, passes 1–3 (builds 18, 19 and 23), and what is left |
| `Docs/walking-skeleton-guide.md` | Unity set-up of the App scene, the commit order of the skeleton, six lessons |
| `Docs/real-position-guide.md` | The idea behind world maps and door-corner alignment (part A); parts C and D are history |
| `Docs/build-15-guide.md` | blueprint-style 2D map with north-up/heading-up and view cone, the drawing as ground truth, the AR track with occlusion and line of sight, and starting from any floor-1 map |
| `Docs/archive/build-14-guide.md` | Build 14: the floor-1 plan under the route, the 3D miniature and exploded view (screen D), and the floor-1 test |
| `Docs/archive/build-7-guide.md` | Builds 7 to 10 (finding your position, arrows in AR) and the floor-by-floor lab visit 2 |
| `Docs/archive/continue-corner-check.md` | **Current diagnostic task:** measure corner residuals while Continue updates the map; interpretation and criteria for deciding a correction |
| `Docs/archive/recording-pause-and-cleanup.md` | Build 13: Pause saves and tests an unchanged checkpoint, Continue resumes, checkpoint button cleanup and startup fixes |
| `Docs/archive/map-analysis-2026-10-31.md` | Analysis of the supplied iPhone logs/native map archives: measured residuals, workflow evidence, alignment gaps and next checks |
| `Docs/archive/map-loop-analysis-2026-10-31.md` | Updated export: paused-checkpoint measurements and the user-reported ~20 m final-group walk; supersedes the initial analysis for current results |
| `Docs/spatial-alignment-and-acceptance.md` | Proposed partial-WorldMap qualification and the common coordinate relationship between evacuation-derived geometry, the 2D plan and the 3D miniature |
| `Docs/world-map-guide.md` | How to record, test, continue and delete world maps (builds 4–6) |
| `Docs/lab-visit-1.md` | What happened in the lab on 29 Oct, the numbers, and what changed because of it |
| `Docs/lab-visit-2.md` | Lab visit 2 (21 Nov): the floor 2 and 3 maps, how their plans were made and aligned, and package 1.5.0 |
| `Docs/archive/localisation-experiment.md` | The localisation method and how it is measured |
| `Docs/device-tests.md` | Every device test, newest last |
| `Docs/decisions/` | Decision records 1–24 (context, decision, consequences, sources) |
| `Tools/scan-to-plan/README.md` | The scan converter, its checks and its limits |

The architecture document, the UI blueprint (38 boards) and the reference log live outside the repo; ask Fury for access. Where they and the repo disagree about the code, the repo wins.

`Docs/archive/` keeps guides and one-off analyses that later builds replaced. They are history: read them for why something was done, not for how the app works now.

## Rules for working here

- **Data stays out of git.** World maps, session logs, scans, photos of the building, Xcode exports and IPAs live outside the repo (Fury keeps them under `E:\Lund\S3P1P2\MAMN41_UXXR\` and `E:\IndoorNavigationBuilds\`). Building scans show private spaces: share them only when needed, and don't upload them to cloud AI tools without checking the university's rules.
- **No secrets in the app or the repo.** The LLM key will live in the venue service, never in a Unity build. No signing certificates or service keys in commits.
- **Minimum iOS stays 15.0** (decision 6). Features that need newer iOS check availability.
- **Stage explicit paths**, not `git add .`, and check `git diff --cached --stat` before committing. Unity often rewrites `ProjectSettings/ProjectSettings.asset` (`preloadedAssets`): leave it out unless you changed it on purpose.
- **Commit `.meta` files** with their assets; let Unity create them first. Rename assets inside Unity.
- **Commit messages** use `feat:`, `fix:`, `docs:`, `build:`, `chore:`, `test:`, with a scope where useful (`feat(position): …`). Don't rewrite published history.
- **Cite what you use.** Every technique or number taken from a paper or Apple's documentation is cited where it is used (decision records, guides) and in the reference log.
- **Keep names as they are:** British `Localisation`, `Docs/`, `Plugins/iOS/`, exact casing.
- **New behaviour gets a test** when it is logic in `Core`; device behaviour gets a line in `device-tests.md`.
- **Documentation is in English and changes with the code.** Keep the README status, affected guides, decision records and device-test log consistent. Distinguish implemented behaviour, proposed changes, user-reported results and verified test results; do not describe diagnostics as an accuracy fix.
- A big choice (a format, a frame, a dependency) gets a decision record in `Docs/decisions/`.

## What is open

Short list; the architecture document has the full plan.

1. Run the Continue corner-check comparison (`Docs/archive/continue-corner-check.md`): establish baseline/revisit residuals, then select and validate a correction for the remaining build-11 offset. Earlier build-10 checks in `Docs/archive/build-7-guide.md` part D remain relevant where not yet verified.
2. Build 24 in Unity and on the iPhone (checklist in `Docs/device-tests.md`): the download state across restarts, screen 1's guide, bar and fold, 1b's Try again, "Turn around" after a reroute, the toasts above the sheet, 4d's numbered cards; then build 23's straight routes, instruction card and named doors again.
3. On site: where stairs S1 is entered on floors 2 and 3, and whether floor 2's lift fronts really sit 0.5–0.8 m north of floors 1 and 3 (package 1.6.2, decision 18). The rest of the plan labels (other stairs, the remaining WCs), then package 1.6.x. Measure the floor-to-floor height (the barometer assumes 4 m).
4. Measure the uncertainty-based "raise the phone" prompt (decision 9) and floor height along the ramp.
5. The venue service, LLM search (RQ2), the measured localisation test (world map versus door fix), the study (tests from 14 Dec), report draft 2.
