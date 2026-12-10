# Indoor Navigation

An iPhone app that guides people through indoor spaces where GPS doesn't reach. Pick a building, describe what you need in plain language (like *"I need a charger"*), preview multi-floor routes on a 2D plan or 3D miniature, and follow turn-by-turn guidance that adapts to how you hold your phone.

Built in Unity for iOS as part of **MAMN41 (UX/XR)** at Lund University and demonstrated across three floors of IKDC (the VR Lab building).

## Key Features

- **Natural-language search:** Understands everyday requests on-device via Apple Foundation Models (reading the user's need, shortlisting matching places, and asking at most one clarifying question when ambiguous, e.g., item vs. room) with automatic keyword search fallback.
- **2D & 3D route preview:** Compare up to three route options across floors (including step-free routes via *Avoid stairs*) on a blueprint-style 2D floor plan or an interactive 3D miniature.
- **Tilt-aware navigation:** Raise the phone for live **AR path guidance** with LiDAR depth occlusion and a heading-up minimap; lower the phone for a full **2D floor plan**.
- **Indoor positioning:** Relocalises using ARKit world maps and barometric floor detection, with quick manual fallbacks (pick a nearby door or tap your location on the map) whenever relocalisation is slow.

---

## Quick Start

### For Users (iPhone)

> **Requirements:** iPhone with **iOS 15.0+** (tested on iPhone 16 Pro; **iOS 26+** enables the on-device language model). Portrait orientation only.

1. **Install the app:** Sideload `IndoorNavigation-unsigned.ipa` onto your iPhone using [Sideloadly](https://sideloadly.io/) (installing over an existing build keeps saved world maps and session logs).
2. **Choose a building & locate yourself:** Select a building and wait briefly for ARKit positioning. If it takes too long, tap **Tell the app where I am** to pick a nearby door or mark your spot on the map.
3. **Ask for what you need:** Search by place name or describe your need. Answer a short follow-up question if prompted, then compare routes in **2D** or **3D**.
4. **Follow the route:**
   - **Hold the phone up** for AR guidance on the camera view + minimap.
   - **Lower the phone** for the 2D floor plan.
   - *(Developer panel: triple-tap the top-left corner of the screen.)*

### For Developers

#### Prerequisites

- **Unity `6000.3.24f1`** with **iOS Build Support** *(keep `com.unity.xr.arfoundation` and `com.unity.xr.arkit` pinned at `6.3.5`)*
- **Windows with PowerShell** for `Tools/Package-Xcode.ps1` *(macOS works for Editor development)*
- **Python 3.9+** *(optional, standard library only, for `Tools/scan-to-plan`)*

#### Run in the Unity Editor

1. Clone the repository and open the `IndoorNavigation/` folder in Unity Hub.
2. Run all tests via **Window → General → Test Runner → EditMode → Run All** (~500 tests across `Core`, `Adapters`, and `UI`; the IKDC package tests are skipped automatically when local `StreamingAssets/IKDC/` data is absent).
3. Open `IndoorNavigation/Assets/IndoorNavigation/Scenes/App.unity` and press **Play**.

Even though `RunConfig.asset` is configured for real sensors on iPhone, `CompositionRoot` automatically falls back to placeholder adapters in the Editor (and loads `StreamingAssets/SamplePackage` when `StreamingAssets/IKDC` is absent), so you can drive the entire app from the keyboard:

| Key | Action |
|---|---|
| `W` | Toggle developer panel |
| `F` / `L` | Position found / lost |
| `↑` / `↓` | Raise phone (AR) / lower phone (2D map) |
| `Q` / `S` / `X` | Simulate search: needs clarification / results / no match |
| `N` / `G` | Advance route step / arrive |
| `D` | Simulate download failure |

> **Tip:** Use **Tools → Indoor Navigation → Capture Screen Gallery** and **Open Screen Gallery** to render and inspect all UI screens across iPhone sizes (`Library/BlueprintReview`) without an iPhone build.

#### Build for iPhone (No Local Mac Required)

1. In Unity, open **File → Build Profiles → iOS → Build** and export `App.unity` to an empty folder outside the repo (e.g., `E:\IndoorNavigationBuilds\build-01\Xcode`).
2. Package the export from the repo root *(the output file must be named `xcode-export.zip`)*:
   ```powershell
   .\Tools\Package-Xcode.ps1 -ExportDirectory E:\IndoorNavigationBuilds\build-01\Xcode -ZipPath E:\IndoorNavigationBuilds\build-01\xcode-export.zip
   ```
3. Create a GitHub Release with a new tag (e.g., `export-01`) and attach `xcode-export.zip`.
4. Run the **iOS unsigned build** workflow in GitHub Actions with `export_tag` set to that tag (`build_runner: macos-26`, `xcode` empty for the newest Xcode 26+ SDK), download the `unsigned-ipa-<run>` artifact (`IndoorNavigation-unsigned.ipa`), and install it with Sideloadly.

See [`Docs/guides/ios-build-runners.md`](Docs/guides/ios-build-runners.md) for runner and SDK details.

---

## Architecture

The codebase follows **Ports and Adapters (Hexagonal Architecture)** with a single **Composition Root** and **passive UI presenters** (ADRs [0001](Docs/decisions/0001-ports-and-adapters.md)–[0003](Docs/decisions/0003-composition-root.md)).

### 1. Assembly Boundaries

Each layer under `IndoorNavigation/Assets/IndoorNavigation/Runtime/` is its own Unity `.asmdef` assembly with strict one-way dependencies:

```text
  ┌────────────────────────────────────────────────────────┐
  │                 IndoorNavigation.App                   │
  │  CompositionRoot · RunConfig · DeveloperActions/Keys   │
  │  MiniatureRenderer · MapRecordingActions               │
  └──────────────┬──────────────────────────┬──────────────┘
                 │                          │
                 ▼                          ▼
  ┌──────────────────────────┐  ┌──────────────────────────┐
  │ IndoorNavigation.Adapters│  │   IndoorNavigation.UI    │
  │ ARKit · Files · Sensors  │  │ ScreenHost · Presenters  │
  │ On-Device LLM · Fakes    │  │ UXML · Tokens.uss        │
  └──────────────┬───────────┘  └───────────┬──────────────┘
                 │                          │
                 └────────────┬─────────────┘
                              ▼
  ┌────────────────────────────────────────────────────────┐
  │                 IndoorNavigation.Core                  │
  │  Pure C# (noEngineReferences: true) — zero UnityEngine │
  │  Session · Routing · Positioning · Search · Venue      │
  │  Miniature · Ports                                     │
  └────────────────────────────────────────────────────────┘
```

- **`IndoorNavigation.Core`** has `noEngineReferences: true`, so all domain logic compiles and runs in fast, deterministic EditMode unit tests without a phone or scene.
- **`IndoorNavigation.App`** (`CompositionRoot.cs`) is the *only* place that instantiates adapters, reads `RunConfig.asset`, plugs ports into `AppSession`, and registers screen presenters with `ScreenHost`.
- **`Plugins/iOS/`** provides thin Swift / Objective-C++ bridges called by `Adapters` on iOS: `OnDeviceModelBridge.swift` (Apple Foundation Models), `RoomPlanBridge.swift` (RoomPlan), `IndoorNavigationAltimeter.mm` (CoreMotion barometer), and `IndoorNavigationBridge.mm` (iOS keyboard/UI helpers).
- Legacy folders `Runtime/Diagnostics`, `Runtime/Platform`, and `Runtime/Presentation` belong to the earlier `ARBootstrap` and `LocalisationLab` reference scenes — keep new work in `Core`, `Adapters`, `UI`, and `App`.

### 2. Ports & Adapters

Every external capability enters `Core` through an interface in `Core/Ports/`:

| Port (`Core/Ports/`) | Real iOS Adapter (`Adapters/`) | Editor / Placeholder (`Adapters/`) |
|---|---|---|
| `IPositionSource` | `AR/WorldMapPositionSource` (ARKit world maps + door-corner alignment) | `Placeholders/PlaceholderPositionSource` |
| `IDeviceAttitude` | `AR/ArCameraAttitude` (AR camera pitch for raise/lower) | `Placeholders/PlaceholderDeviceAttitude` |
| `IAltimeter` | `Device/IosAltimeter` (barometric floor changes via CoreMotion) | `null` in Editor |
| `IPlaceSearch` | `Search/OnDevicePlaceSearch` (`Device/IosOnDeviceModel` + keyword fallback) | `Placeholders/PlaceholderPlaceSearch` (keyword search) |
| `IVenueDirectory` | *Future venue service* (`RunConfig.venueData = Placeholder`) | `Placeholders/PlaceholderVenueDirectory` |
| `IVenueRepository` | *Future venue service* (`RunConfig.venueData = Placeholder`) | `Placeholders/PlaceholderVenueRepository` (`StreamingAssets`) |
| `ISessionLog` | `Data/JsonLinesSessionLog` (JSONL logs in `persistentDataPath`) | Same (echoes to Unity Console in Editor) |
| `IClock` | `SystemClock` | `SystemClock` (faked in unit tests) |

### 3. Session Statechart & UI Flow

All user navigation flows through `SessionMachine` (9 states) owned by `AppSession`:

```text
ChoosingBuilding ──► GettingData ──► Locating ──► Asking ◄──► Clarifying
                                                    │  ▲           │
                                                    │  │           ▼
                                                    │  └─── ChoosingPlace
                                                    │              │
                                                    ▼              ▼
                                                  Previewing ──► Navigating ──► Arrived
```

- **State + ViewMode → Screen:** `AppSession` computes the active `ScreenCodes` value from its current `SessionState` and `ViewMode` (e.g., `Navigating` renders `NavigateAr`, `NavigateMap`, or `Miniature` depending on phone tilt and user toggle).
- **Passive views:** `ScreenHost` listens to `AppSession.Changed` and shows exactly one `ScreenPresenter` at a time, plus shared overlays (toasts, keyboard avoidance, copy/paste edit menu). Individual screens never open or reference each other.
- **Thermal & power management:** `CompositionRoot` + `IdleRenderPolicy` throttle 2D screens to 30 fps (15 fps when idle or during model inference), boost to 60 fps during touch gestures/animations, and suspend camera blit and LiDAR occlusion behind opaque screens while keeping 6DoF ARKit tracking alive.

### 4. Where to Make Common Changes

| If you want to… | Start here | Tests |
|---|---|---|
| Add or edit a screen's layout or controls | `Runtime/UI/Screens/<Screen>.uxml`, `<Screen>Presenter.cs`, `Runtime/UI/Tokens.uss` | `Tests/UI/BlueprintUiTests.cs` + Screen Gallery |
| Change screen transitions or session state | `Runtime/Core/Session/SessionMachine.cs`, `AppSession.cs` | `Tests/EditMode/SessionMachineTests.cs` |
| Change route planning, alternatives, or guidance | `Runtime/Core/Routing/` (`RoutePlanner`, `RouteAlternatives`, `OffRouteMonitor`, `Manoeuvres`) | `Tests/EditMode/Route*Tests.cs` |
| Tune natural-language search or clarification | `Runtime/Core/Search/` (`SearchPrompt`, `RequestReading`, `CatalogueFacts`, `Clarification`) & `Adapters/Search/OnDevicePlaceSearch.cs` | `Tests/EditMode/Search*Tests.cs`, `Tests/Adapters/OnDevicePlaceSearchTests.cs` |
| Work on AR positioning, alignment, or floor detection | `Runtime/Core/Positioning/` & `Runtime/Adapters/AR/` | `Tests/EditMode/PlanAlignmentTests.cs`, `FloorChangeDetectorTests.cs`, etc. |
| Change the 3D miniature | `Runtime/Core/Miniature/MiniatureBuilder.cs` & `Runtime/App/MiniatureRenderer.cs` | `Tests/EditMode/MiniatureBuilderTests.cs` |
| Edit sample venue data | `Assets/StreamingAssets/SamplePackage/` (format in [ADR 0004](Docs/decisions/0004-venue-package-format.md)) | `Tests/EditMode/VenueValidatorTests.cs` |
| Convert RoomPlan scans into 2D/3D plans | `Tools/scan-to-plan/` (`python -m unittest -v`) | `Tools/scan-to-plan/test_scan_to_plan.py` |

### 5. Repository Layout

```text
.
├── IndoorNavigation/                # Unity project (Unity 6000.3.24f1)
│   └── Assets/
│       ├── IndoorNavigation/
│       │   ├── Runtime/             # Core, Adapters, UI, App (+ legacy lab scenes)
│       │   ├── Editor/              # iOS build post-processors & Screen Gallery tool
│       │   ├── Scenes/              # App.unity (+ ARBootstrap, LocalisationLab)
│       │   ├── Resources/           # RouteRibbon.shader, RQ2 search benchmark list
│       │   └── Tests/               # EditMode (Core), Adapters, and UI tests
│       ├── Plugins/iOS/             # Native Swift / Objective-C++ bridges
│       └── StreamingAssets/         # Bundled SamplePackage (local IKDC data is gitignored)
├── Tools/
│   ├── Package-Xcode.ps1            # Validates and zips Unity's Xcode export for CI
│   └── scan-to-plan/                # Python tool converting RoomPlan scans to 2D/3D plans
├── Docs/                            # Guides, testing logs, ADRs, poster, and archive
└── .github/workflows/               # macOS CI workflow for unsigned iOS IPA builds
```

### Contributing Guidelines

- Keep `IndoorNavigation.Core` free of `UnityEngine` references and add EditMode tests for new `Core` logic.
- Always commit Unity `.meta` files alongside assets (rename/move assets inside Unity).
- Keep private venue data (`StreamingAssets/IKDC/`, building scans, ARKit world maps, session logs, Xcode exports, and `.ipa` files) out of git.
- Document significant architectural choices as a new ADR in [`Docs/decisions/`](Docs/decisions/).

---

## Documentation

Browse [`Docs/README.md`](Docs/README.md) for the full index:

- **Guides:** [`Docs/guides/`](Docs/guides/) — Unity scene setup, iOS build runners, world maps, spatial alignment, and UI refinement.
- **Testing & Lab Notes:** [`Docs/testing/`](Docs/testing/) — iPhone device test log and IKDC lab visit reports.
- **Architecture Decisions:** [`Docs/decisions/`](Docs/decisions/) — 24 ADRs explaining design and UX choices.
- **Poster & Archive:** [`Docs/poster/`](Docs/poster/) and [`Docs/archive/`](Docs/archive/).

## Licence

[MIT](LICENSE) — Owner: Fury (`fury471`).
