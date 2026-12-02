# Device tests

## 2026-09-27 — AR bootstrap

- Device: iPhone 16 Pro
- Unity: 6000.3.24f1
- Scene: ARBootstrap
- Build label: bootstrap-001
- Source/pipeline checkpoint: dc23c0c
- Export release: export-001
- Installation: Sideloadly
- Result: Successfully installed and ran on the iPhone.

### Observations
- Live camera feed: Camera worked.
- Session status: SessionTracking
- Tracking reason: None

## 2026-09-29 — One-time tracking cube

- Device: iPhone 16 Pro
- Build label: tracking-001
- Export release: export-002
- Result: All five device checks passed.

### Observations
- The status panel displayed tracking-001.
- One orange cube appeared after tracking became ready.
- Moving sideways changed the viewing angle; the cube did not follow the camera.
- Moving closer made the cube appear larger.
- Looking away and back showed the cube near its original location.

### Limitations
- Qualitative observation only; drift was not measured.
- No building-map alignment or persistence across app launches tested.

## 2026-09-29 — Native iOS bridge

- Device: iPhone 16 Pro
- Build label: native-001
- Result: Passed.
- Observed: Native bridge: OK.
- Verified: Unity C# successfully called the native function.
- Not yet tested: Swift integration or RoomPlan capture.

## 2026-09-30 — RoomPlan capability

- Device: iPhone 16 Pro
- Build: roomplan-support-001
- Export release: export-004
- Result: Passed.
- Native bridge: OK.
- RoomPlan: supported.
- AR session: SessionTracking; reason: None.
- Camera background and test cube visible.
- Room capture and saved-map localisation not yet tested.

## 2026-10-01 — Localisation recovery: visual check

- Device: iPhone 16 Pro
- Build: localisation-002
- Saved localisation files are accessible through Apple Devices.
- Manual observation: after restarting and loading the saved map,
  the reference cube appeared at its expected physical location.
- Result: qualitative check passed.
- Recovery time and position/orientation errors were not measured.
- Scope: the tested local area; multi-floor behaviour remains untested.

## 2026-10-26 — Walking skeleton

- Device: iPhone 16 Pro
- Unity: 6000.3.24f1
- Scene: App
- Source commit: e1f1579
- Export release: export-skeleton-001
- Installation: Sideloadly

- Result: passed, except V3b (see Observations).

### Observations
- Scenario with panel W: V1 → V3 → 1 → 2 → 3 → 4 → 5 → B ↔ A → lift to floor 2 → G passed. Avoid stairs moved the cable-drawer route from the stairs (48 m) to the lift (59 m). 5b appeared for the colour printer. Cancel on V3 returned to V1.
- Camera permission asked at screen 1, not at launch: yes, after deleting and reinstalling the app. An earlier build with the same app ID had already been allowed.
- Screen A showed the live camera: yes. Screen 1 hid it behind a solid background; made transparent afterwards, to check in the next build.
- Session log found in SessionLogs: yes, copied off the phone with Apple Devices.
- V3b (forced failed download): did not appear. The placeholder skipped a package it had already installed in the same run. Fixed in 7c7e457 and checked in the Editor; recheck in the next device build.

### Limitations
- Position, search, downloads and phone attitude are placeholders driven by panel W.

## 2026-10-26 — Real phone attitude

- Device: iPhone 16 Pro
- Unity: 6000.3.24f1
- Scene: App
- Source commit: 54d2d44
- Export release: export-skeleton-002
- Installation: Sideloadly

- Result: flat gives B; raising it upright for half a second gives A; lowering it gives B; quick wobbles don’t flip the screen; OK: **V3b** (Change → panel **Download fails** → Download → V3b → **Try again**), and the **camera behind screen 1**.

## 2026-10-27 to 28 — Real position, builds 3 and 3b (home)

- Device: iPhone 16 Pro
- Scene: App
- Export releases: `export-position-001` (build 3: world-map position, door corners), `export-position-002` (build 3b: the live coverage map)
- Result: not recorded separately. The session logs of 28 Oct (00:14, 01:31–01:35) show home rehearsals: the recorder opened, door corners marked, recordings cancelled. No map was saved in those runs.

## 2026-10-29 — Lab visit 1, build 3c

- Device: iPhone 16 Pro
- Scene: App
- Source commit: 812106b
- Export release: `export-position-003`
- Installation: Sideloadly
- Result: **partly failed.** One world map (`area-1`, 52.1 MiB, 10 corners) was recorded and relocalised in 6 of 7 tries, in 10–39 s when it worked first time, but up to 5 min with re-applying, and once not at all in 4 min. Tracking restarted in the middle of the recording without the recorder noticing, so the map and its corners mix two frames. RoomPlan scans of the lab were unusable.
- Full report with the numbers: `Docs/lab-visit-1.md`.

### Limitations
- The spot of each relocalisation try wasn't written down.
- Floor 2, both floors in one map, the lift ride and the low-phone walk were not done.

## 2026-10-30 — World-map library, build 4 (home)

- Device: iPhone 16 Pro
- Scene: App
- Source commit: a8ece1d
- Export release: `export-position-004`
- Result: **failed.** New, short recordings at home did not relocalise.
- Cause, found afterwards: the app loads `area-1`'s map at start, ARKit keeps it as the session's initial world map, and the reset at the start of a recording ran with it again. Each new recording began by matching the old map. The 29 Oct logs show the same (`recording started …` followed by `Limited Relocalizing`). The LocalisationLab scene never had this, because it recorded in a fresh launch.

## 2026-10-30 — Stale-map fix and World maps screen, build 5 (home)

- Device: iPhone 16 Pro
- Scene: App
- Source commit: 9ba384d
- Export release: `export-position-005`
- Result: **passed** for relocalisation: a new map, `test1`, relocalised after relaunching. Delete worked.
- Problems found: the World maps screen and the recorder didn't fit the screen (panels squeezed into each other as doors and maps were added); continuing a map showed only the marked doors, not what the map already covered; the map's size wasn't visible while recording. Fixed in build 6.

## Build 6 — recorder layout, earlier coverage, map size

- Source commit: e7f1e51
- Export release: `export-position-006`
- Result: to be tested. Checks: both screens fit with 10 doors and 10 maps; Continue shows the earlier coverage in grey; the size line updates about every 20 s; Undo never removes a corner that came with the continued map.

## Build 7 — start at a door, arrows in AR

- Source commit: dc934c6 (its subject line came out garbled by shell quoting)
- Export release: `export-position-007`
- Result: built; superseded by build 8 before its device test. It opened the door list by itself after 10 s, offered doors only from the corridor, and had no route material in the scene.

## Build 8 — floor first, start inside a room, a reminder instead of a switch

- Source commit: 7324a64, plus the route material (c248162, a73a969)
- Export release: `export-position-008`
- Result: **failed at home (30 Oct, screenshots).**
  - The screen underneath showed through the developer overlays: screen 2's search field and button, or screen 1's "Which floor are you on?" sheet, mixed with the recorder.
  - The live map sat in the middle of the screen, under the crosshair, and its text ran into it.
  - A map whose corners were less than 1 m apart relocalised but never counted as located (the recording-frame fit needed 1 m between marks), so the app stayed on the floor question.
  - Marks 0.29 m and 0.19 m apart were accepted as doors and the map could be saved with them.
  - The empty door row's hint was cut off.
- Fixed in build 9.
- Originally planned checks, now for build 9 (`Docs/archive/build-7-guide.md` parts D and E). Checks: screen 1 asks the floor first and "Change floor" works; the hint follows the phone's tilt; after about 10 s raised a reminder appears and nothing switches by itself; "Keep trying" goes back to the map; a door fix from the corridor and from inside a room both place you correctly and refuse a wrong width; Fix position keeps tracking; door names and start rooms are saved with the map; the orange door posts stand on the corners after a fix.

## Build 9 — fixes from build 8

- Export release: `export-position-009`
- What changed:
  - developer overlays hide the app's screens while open;
  - the live map sits in the recorder's top card, so nothing but the crosshair is in the middle;
  - while a door is named, the sheet shows only the naming part;
  - text and buttons in sheets and cards never shrink, so only lists give way on short screens;
  - a relocalised map always counts as located;
  - a map can be saved only with two doors at a door's width (0.6–2.5 m), and the recorder says which door to mark again.
- Layout checked with an HTML replica at 390×694 (iPhone SE) and 390×848 (iPhone 16 Pro): nothing overlaps the crosshair, nothing runs off the screen.
- Source commit: 8f080aa
- Result: **installed at home (30 Oct): tapping a door chip in the recorder did nothing**, and with Doors in AR the posts stood visibly off their corners after relocalising (cause and change under build 10), so doors could not be named or marked again. Two causes in the code, both removed in build 10:
  - the chips were in a sideways-scrolling ScrollView. On a touch screen, Unity's ScrollView takes over a touch that moves more than 10 units (or lands while the row is still gliding), and the chip never gets its click (UI Toolkit `ScrollView` source: `ScrollThresholdSquared = 100`, `CapturePointer`);
  - each chip showed the door's width to the centimetre, and ARKit keeps refining the anchors, so the row could be rebuilt between finger down and finger up.

## Build 10 — rooms inside rooms

- Export release: `export-position-010`
- What changed:
  - **door chips work on the phone:** a plain wrapping row instead of a scroll view, 44 points high (Apple's default control size on iOS), at most five at once with a **More** chip, and the newest door's page shown after marking it. A chip shows the door's number and name, "(room)" for a start room, and "one corner" or "check" only when something needs doing; the width is on the door's sheet. Each tap is logged (`map door sheet d2`);
  - **door corners follow ARKit's corrections:** each marked corner gets an ARKit anchor, and just before saving takes the anchor's position. The save log says how far they moved (`corners moved with ARKit's anchors before saving`), and the Saved message too when it is 5 cm or more. Recording start logs `corner anchors on`. Build 9's home test (30 Oct) showed the door posts visibly off their corners after relocalising: build 9 saved each corner where it was marked, before ARKit's later corrections. Maps from builds up to 9 must be recorded again;
  - wording: screen 1 lists "at a door, outside it" instead of "in the corridor", and 1b and the recorder say "outside the door (in the corridor, or in the room around it)", so a room inside a room (the VR lab's inner room, where the demo starts) reads right.
- Layout checked with the HTML replica at 390×694 and 390×848 with five chips, recording and naming: the crosshair stays clear while recording.
- Source commits: 91184b5 (wording), 1944743 (chips) and the corner anchors on top of them.
- Result: to be tested (`Docs/archive/build-7-guide.md` parts D and E), with the checks listed under builds 8 and 9.

## Live corner-anchor fix — local source updated 30 Oct 2026

- Applied the prepared door-marker patch to the original local project, on top of `d9c6369`.
- Corners appear during recording, including the first corner, and follow tracked anchor poses. Saved anchor identities reconnect corners after relocalisation; Continue keeps restored anchors. Saving requires normal tracking, no pending anchor requests, and a tracked anchor for every corner.
- Validation on the updated local source: Core, Adapters and App compile against the installed Unity 6000.3.24f1 dependencies with Editor and iOS-player definitions; both test assemblies compile. All 286 existing Core tests and three engine-independent adapter tests pass in the offline NUnit runner. This does not constitute an iOS player build.
- Full Unity EditMode run attempted, but Unity refused to open the project because another instance already had it open. The three Unity-dependent tests (JSON persistence, legacy JSON and corner rendering) remain pending. Run EditMode **Run All** in the open Editor; expected total is 292 tests.
- Device result: pending; no new export or IPA produced. Test first-corner visibility with Doors in AR off, additional scanning and return to doors, undo/remark, save and cold relocalisation, then Continue and save again. Check that interruption prevents saving. Physical drift still requires measurement on the iPhone.
- Older maps without anchor identities remain readable, but their displaced corners must be checked and remarked or recorded again. Adding anchors at old coordinates cannot repair earlier drift.

## Continue corner checks — local source updated 31 Oct 2026

- Planned build: **12**, export folder `position-012`, release tag `export-position-012`. Export, IPA build and device result are pending; this build adds diagnostics rather than an automatic drift correction.
- Report from build 11: corners initially match, but are about 25–30 cm off after walking a loop while recording/continuing. Walking a loop before marking did not eliminate the offset. This occurred during active mapping, not just a loaded-map validation.
- Added Check left / Check right to the recorder's door sheet. Selecting one replaces the main Mark action with a repeatable Check action; Stop check returns to marking. Checks work during New or Continue, with normal tracking and a tracked corner anchor. They preserve the corner, anchor and stored map.
- A check reports horizontal anchor-to-raycast residual in centimetres, signed height residual, and the rendered foot's 3D distance from the current anchor. The displayed foot is sampled from its actual renderer; its render-frame age is shown and logged because it can predate the click's anchor/raycast sample.
- Session log event `corner-check` includes map/mode/corner, anchor identity, anchor and observed session positions, signed delta, renderer position/frame age, camera pose, hit type/trackable, mapping state, recording seconds and walked distance. The residual includes aiming and floor-estimation errors; it is not an independent measurement of ARKit drift.
- Validation: Core, UI, Adapters and App compile with Editor and iOS-player definitions against Unity 6000.3.24f1 dependencies. Both test assemblies compile; 286 Core and three engine-independent adapter tests pass offline. Recorder UXML parses and whitespace checks pass. Extended the renderer regression test to cover session-space sampling under a moved origin, updated positions, replaced identities and hidden/removed posts. Full Unity execution of this test, UI layout/touch behaviour and device sampling remain pending; no IPA produced here.
- Next device check: follow `Docs/archive/continue-corner-check.md`. Record both corners immediately after entering Continue and after one loop, from the same side of the door. Preserve the session log and screenshots before remarking.
- Follow-up correction is evidence-dependent and not implemented yet: distinguish display/update faults, local alignment error and independently verified venue-data errors. Do not use the reported 25–30 cm as a permanent global offset. Record any later correction and its separate checkpoint validation alongside the diagnostic results.

## Build 13 — checkpoint pause/test and recording cleanup (31 Oct 2026)

- Planned export: `export-position-013`; no export/IPA produced by this change. Build 12 was installed on the iPhone (user report); its numeric Check results have not yet been supplied.
- Kept Developer panel → Log check point and removed its identical World maps shortcut. Check left/right remains the separate physical-corner comparison.
- Pause saves a valid checkpoint, stops recorder updates and reloads it for visitor-style relocalisation. The saved map/alignment/coverage files stay unchanged during testing; ARKit's internal map can still evolve. Once relocalised, checks use restored corner anchors. Continue is enabled only with normal tracking in the checkpoint frame and tracked corners. Backgrounding during checkpoint testing causes a fresh load on return. Interrupted active recordings still cannot be saved.
- Fixed the new-map transition while another map is relocalising: cancel pending load/relocalisation work, clear the initial map and reset once. Ignore transient old relocalisation frames only during bounded startup grace, keep edits disabled until the fresh frame is ready, and retain interruption checks after tracking has started.
- Other inspection fixes: preserve a saved unlisted map's floor on load and after saving; validate the alignment before clearing state for Continue; refuse save completion if tracking or a required corner anchor is lost. Paused testing disables door metadata edits so Continue cannot silently discard them.
- Low-impact quality/performance changes: require 0.5 s of continuous normal tracking before marking/saving, prefer detected floor polygons over estimated-plane fallback, record hit type and reuse raycast buffers. Refit the preview only when anchor geometry changes and remove a per-frame temporary anchor-list allocation. These do not establish a measured reduction of accumulated drift.
- Validation: Core, UI, Adapters and App compile for Editor and iOS-player definitions; both test assemblies compile. All 291 Core and three engine-independent adapter tests pass offline (294 total). Expected Unity EditMode total: 298. Added regression coverage for stale relocalisation startup, later frame changes, stable-tracking gates and saved-map floor/cancelled-load state. The full Unity run could not start because another Editor has this project open. UI/device behaviour remains pending.
- Device checks: start Test on an existing map and immediately create a new map; verify no false interruption. Record enough doors and reach Mapped, Pause, relocalise, check corners, confirm the checkpoint files are unchanged, Continue, add/save, and cold-load again. Repeat on a floor-3 map not in the sample package, background during the checkpoint test, and test genuine interruption during active recording. Record residuals before claiming accuracy improvement.

### Device export analysed on 31 Oct

- Source: `lab-visit-1/temp/SessionLogs` and `WorldMaps`, supplied by Fury. See `archive/map-analysis-2026-10-31.md` for source lines, method and limitations. Logs demonstrate the checkpoint-pause workflow but have no explicit build/commit field.
- Latest session (14:11–14:18 Stockholm): 11 Continue checks across six corners, 3.28–18.74 cm horizontal residual (pooled median 12.55 cm). All hits are PlaneWithinPolygon with Mapped status; display/anchor separation is logged as 0.0000 m. This is not independently surveyed building accuracy.
- Four same-session relocalisations complete in 4.5, 18.1, 4.2 and 7.1 s. Two Pause/checkpoint-test cycles resume via Continue. No active-recording interruption is logged in this session. Paused corner checks, cold-launch accuracy, floor-3 recovery and backgrounded checkpoint recovery remain unverified.
- Native archive inspection finds all 20 recorded corner entries across the three map files, with matching saved JSON positions. `test` door widths remain 0.983/0.882/0.935 m across its two saved versions. `area-1` d4 is 0.530 m and needs physical confirmation.
- Keep `test` for controlled follow-up. All exported planKnown flags are false and fitted is false, so evacuation-plan/miniature alignment has not yet been evaluated. The analysis also identifies a persisted coverage-path bridging artefact; no runtime correction or raw-data edit was made.

### Follow-up paused walk, export updated around 14:47

- Source: `session-20261031-134403.jsonl`. User clarifies that an approximately 20 m walk occurred within the last paused group; an accidental workflow change separates it from the first group. See `archive/map-loop-analysis-2026-10-31.md`.
- Two checkpoint groups contain 26 and 56 checks respectively. Final-group residuals are 14.96–23.87 cm across six corners, with per-corner medians 18.38/22.47/16.37/15.36/16.09/17.57 cm. The repeated samples are correlated and include hit/aiming error, not independently surveyed position errors.
- All 82 paused checks report zero post/anchor separation at log precision and detected-plane hits. Three reloads complete in 12.7, 4.5 and 7.7 s. No intervening recording/save/restart occurs inside the final paused check group; `walked=0.00` is expected while recorder accumulation is paused.
- Current native map/JSON positions still agree, with six persistent corner IDs in both `test` versions. Map-to-evacuation-plan alignment remains unmeasured. Keep the candidate map and proceed to named, independently measured plan controls; no raw-data correction or runtime change was made by the analysis.

## Build 14 — floor-1 plan, 3D miniature and exploded view (31 Oct 2026)

- Planned export: `position-014`, tag `export-position-014`; no export/IPA produced by this change. Guide: `archive/build-14-guide.md`.
- New: the IKDC package for floor 1's demo zone in `StreamingAssets/IKDC` (git-ignored), the plan under the route on screens 5 and B, screen D (3D miniature, floors of the route stacked 10 m apart, orbit/pinch/reset), catalogue search over the package, and floor 2/3 landing places at stairs S1 for testing the exploded view.
- Validation: Core, UI, Adapters and App compile for Editor and iOS-player definitions against stand-ins for the Unity API. 303 Core tests pass offline; the 3 IKDC package tests pass against the real package files. Expected Unity EditMode total: 313. A smoke run reads the package through the app's reader and drives the session from the VR lab to Toilet 1 (22.6 m) and to the floor 3 landing (36.7 m, three floors in the miniature), including screen D in preview and during the route. Rendering, touch behaviour and frame rate on the iPhone are not verified; the preview images were made with an offline renderer of the same model.
- Device result: pending. Checks: position in the VR lab; blue dot against the plan at the VR lab door, Toilet 1 door and stairs door `d3`; walls/doors along the route; 3D turn/pinch/reset/back; exploded view for "floor 3"; which side of door `d3` stairs S1 is on.
- 4 Nov, site check by Fury: door `d3` of the stairs-and-lifts map is an electrical room (ELRUM, no entry); the stairs end 1 m east of it, in the stair hall. Package 1.1.1 moves `stairs-1` (and `stairs-2`/`stairs-3` above it) to that point, removes the route through `d3`, enters the hall by the corridor opening (new node `j-stair-hall`) and marks the hall as stairs. VR lab → stairs S1: 33.1 m (was 36.7 m). Package check: no problems; 303 Core and 3 IKDC package tests pass offline.

## Build 15 — blueprint look, drawing as ground truth, AR track, any-map start (4 Nov 2026)

- Planned export: `position-015`, tag `export-position-015`; no export/IPA produced by this change. Guide: `build-15-guide.md`.
- Registration with the drawing as ground truth: the sign's printed rules gave its vanishing points (29 and 16 line segments); with the EXIF focal length (5749 px), the two directions come out 89.8° apart. Scans may now only move by a similarity (the drawing) or rigidly (recordings). Door corners: 0.09 m mean, RMS 0.12 m, worst 0.28 m (21 doors); leave-one-out 0.20 m mean, 0.17 m median, 0.46 m worst (13 doors). Package 1.2.0: the alignment markers moved 0.26 m on average (at most 0.51 m); the drawing moved 0.40 m on average against the previous registration.
- Validation: Core, UI, Adapters and App compile for Editor and iOS defines against stand-ins for the Unity API. 318 Core tests and 4 IKDC package tests pass offline. The latter include AR guidance from the VR lab (pin hidden) and at the toilet lobby (pin shown, track reaching it). Expected Unity EditMode total: 329. The package check finds no problems: VR lab → Toilet 1 22.4 m; → stairs S1 32.9 m. The shader, occlusion, touch and rendering are unverified on device.
- Unity Editor, 4 Nov 14:10: EditMode Run All 329/329 passed. Before that, three fixes: the occlusion set-up moved to the adapters (`DepthOcclusion.cs`), because the App assembly does not reference AR Subsystems; the submap rotation now tolerates a test without the venue's area list; and the overlay falls back to the XR Origin when its trackables do not exist yet. `OverlayShowsOneCorner…`, failing since build 13, now compares the round-tripped foot within 0.1 mm.
- Device result: pending. Checks: time to first fix from each floor-1 zone; false-match test in the corridor; track hidden by walls and pin hidden from inside the VR lab; track legibility on different floors; heading-up turning; dot against the room at three doors.


## Build 16 — route snap, AR floor target, area hint, labelled and calibrated plan (4 Nov 2026)

- 16a (phone test of build 15, 4 Nov 15:10):
  - The route starts at the nearest node the user can see, and the dot snaps onto the route leg, with a dotted link when more than 0.8 m off the route.
  - The AR destination is an orange floor ring plus a screen pin "Name · N m".
  - The north-up/heading-up button is also on Preview.
  - Locate offers area chips. A chosen map gets 20 s and one reset per switch.
- 16b (decision record 14):
  - The drawing is calibrated with a second-order warp. Wall angle spread 1.32° → 0.52°; corner 89.21° → 89.84°. Door corners: fit 0.095 → 0.102 m; held out 0.147 → 0.160 m mean.
  - The plan is built from Fury's labels: 149 walls, 1 glass wall, 51 doors, plus 47 traced stair lines.
  - The lift doorways were opened where the recordings measured them.
  - The toilet route goes through the lobby opening (new node `d-toilet-lobby`); VR lab → Toilet 1 is 23.6 m. Package 1.3.0.
- Validation: Core, UI, Adapters and App compile against stand-ins for the Unity API. 319 Core tests and 6 IKDC package tests pass offline. The package tests include "every recorded doorway is open" and "labelled doors, stairs and glass are present". No route edge crosses a wall. Expected Unity EditMode total: 332.
- Device result: pending. Checks:
  - The doors read as leaf plus arc on the 2D map, with no wall stubs.
  - The route from the VR lab to the toilets goes through the lobby opening.
  - The dot is joined to the route when starting inside the VR lab.
  - The AR floor ring and pin at the toilet lobby.
  - Time to first fix with and without an area chip.

## Build 17 — straightened plan, rooms from walls, route margins, blueprint look (4 Nov 2026)

- Reported by Fury (phone test, 19:15): labelled walls were not square; the 2D and 3D looked off-blueprint; the route ran close to walls.
- Decision record 15:
  - Fury's walls straightened against the drawing: 150 pieces became 130 walls; median shift 0.07 m; ink under the walls 89.6 → 109.6.
  - Rooms rebuilt from the walls: 57 spaces, with VR lab, Toilets, lifts and Stairs S1 named.
  - The corridor route on x = 38.4, with doors crossed square-on. Every route edge keeps ≥ 0.5 m from walls away from doorways (lowest 0.58 m), and no edge crosses a wall.
  - The 2D and 3D in the blueprint palette, with 0.6 m walls in the miniature.
  - Package 1.4.0. VR lab → Toilet 1: 24.1 m.
- Validation: Core, UI, Adapters and App compile against stand-ins for the Unity API. 319 Core tests and 7 IKDC package tests pass offline; the new package test is the route clearance. Expected Unity EditMode total: 333. Offline previews of 2D (north-up, during the route, heading-up) and 3D were rendered with the mirror renderer.
- Device result: pending. Checks:
  - Walls straight and corners closed on the 2D map.
  - The route in the corridor's middle in 2D and in AR.
  - The AR track through the VR lab door and the toilet lobby opening without touching the frames.
  - The miniature's look against screen D of the blueprint.

## Build 18 — visitor screens refined against the blueprint (5 Nov 2026)

- Source commit: c277560. Earlier this entry was headed "Visitor UI blueprint refinement (local source)".

- Implemented: building search/details, local typing suggestions and common-place browsing; map/AR controls and floor browsing; text steps, first-route tip, destination details and recovery tips; last-known-position feedback; revised preview, navigation, miniature and arrival layouts. See `blueprint-refinement.md` for exact coverage and remaining blueprint work.
- Screen C is registered with the existing map presenter. Floor browsing never changes the user's confirmed floor. Held views still allow an explicit map tap, and unlocking/leaving 3D uses the current phone attitude. A final review also fixed view buttons being captured as miniature orbit gestures.
- Validation: **343/343 tests passed in Unity 6000.3.24f1**, including 328 Core, 14 adapter tests with the local IKDC package, and one UI integration test. Runtime sources compiled against Unity's actual assemblies. New Core regressions cover floor browsing, view hold/manual map, tilt during gestures/sheets, leaving 3D, study mode, last-known fixes and catalogue navigation.
- The UI test loads the production UXML/presenters and renders the sample flow at **390 x 844** and **375 x 667**, plus the real IKDC plan at **402 x 874**. It checks control bindings, touch-target heights, screen bounds and clipped map controls. Screenshot review found clipped controls on the short screen; a compact bottom-row layout fixes them. Images and XML are in the ignored `IndoorNavigation/Library/BlueprintReview` folder.
- Device result (Fury, on the iPhone, reported 13 Nov): **better than build 17, but not yet the blueprint.** The screens still looked different from the designed ones, and some interactions were not user-friendly. The individual problems were not written down. Build 19 answers with an audit of every screen against the blueprint.

## Build 19 — blueprint pass 2: type, lists, icons and sheets (13 Nov 2026)

- Audit of the 16 rendered screen states of build 18 against blueprint pages 2–12 (`blueprint-refinement.md`, "Pass 2").
- On every screen:
  - Atkinson Hyperlegible, regular and bold, as the blueprint specifies (`Runtime/UI/Fonts`, SIL Open Font License). Build 18 used Unity's default font, with thin, widely spaced headings.
  - Lists are one card with hairlines, an icon tile at the left and a chevron at the right edge.
  - Status is a small pill. Search fields have a magnifier and an accent border.
  - Sheets reach the bottom edge; the grey band under them is gone.
  - Steps, details, tips and the floor picker open as a sheet from the bottom. A tap on the dimmed area closes them.
- Per screen:
  - V1b has its own empty state. V2 has the back button, and size and version rows ("320 KB", never "0.0 MB").
  - 5 shows the walking time first, then distance and how the floor changes. Avoid stairs and Steps as text are one card.
  - 5c shows an icon and a distance per step and marks the current one "Now".
  - C puts **My floor** inside the top card.
  - F shows a warning icon and two actions, Show tips and End route. F3 numbers its tips.
- Walking time assumes 1 m/s and rounds up to whole minutes (`Wording.Minutes`).
- Validation: Core, UI, Adapters and App compile against stand-ins for the Unity API. 328 Core tests pass offline. An HTML replica of 20 screen states at 390 × 844 and 375 × 667 shows no button off screen or under 43 points. The fonts, icons and real rendering are unverified until Unity runs the UI test.
- Source commit: 8511ddc, plus three small fixes after the first render (see the next line).
- Unity result (13 Nov, 19:14): EditMode Run All **343/343 passed**. The renders in `Library/BlueprintReview` show the font, icons, lists and bottom sheets as intended. Three defects were found in them and fixed afterwards: a building name wrapping over its detail line on V1, the map's status pill wrapping and being cut off, and the floor number losing its tile on the selected row. Run the tests once more to confirm these.
- Device result: pending. Checks: the list in `blueprint-refinement.md`, "Next device check".

## Build 20 — floors 2 and 3, lift links, screen-plan map style (21 Nov 2026)

- Venue package **1.5.0** (in `StreamingAssets/IKDC`, out of git; a copy and the 1.4.0 backup are in `E:\Lund\S3P1P2\MAMN41_UXXR\floor-plans\packages\`). Floor 1 is unchanged. How floors 2 and 3 were made is in `lab-visit-2.md`.
  - Three new areas with their door-corner markers: `stairs-elevator-zone01` (floor 2, lifts), `stairs-elevator-zone02` (floor 3, lifts) and `printer-zone` (floor 3, rooms 308 and 310). The world maps are the ones recorded on the phone on 21 Nov, under the same names.
  - Plans of floors 2 and 3. Floor 2 is drawn from the building's room-booking screen, with room numbers. Floor 3 is traced from its evacuation plan, with the green escape routes left out.
  - Lifts link floors 1, 2 and 3 (step-free). Stairs S1 still links them too. New places: lifts and stairs S1 on floors 2 and 3, rooms 216, 217 and 294, the WC by the lift lobby and the restaurant (floor 2), 308 Datorsal and 310 Lärosal (floor 3). The floor 2 map labels all four WCs the screen plan marks.
- App: the map draws plans in the screen-plan style (dark walls of one weight, rooms barely apart; `RouteView`). Plans may give a space a short `label` (`PlanSpace.Label`).
- Map labels laid out as indoor maps in Google Maps and similar products: WCs, lifts, stairs and the restaurant as a round icon badge (new icons in `NavigationIcon`: wc, lift, stairs, food), named ones with their name under the badge once zoomed in; rooms as text at their middle, the number first and number with name once zoomed in; a label shows only when it fits inside its room and does not overlap one placed before it (amenities first, then rooms in the recorded zones, then larger rooms), so more labels appear as you zoom in; labels stay upright and have a light halo (`.map-label`, `.map-poi` in `Tokens.uss`). Preview: `floor-plans\floors-2-3\map-labels-preview.png`.
- Tests: `IkdcPackageTests` updated (a step-free way up now exists, by lift) and extended: the plans of floors 2 and 3, the lifts stacked on all floors, VR lab → 310 by lift, every new map's markers equal to its doors on the plan, doorways open on all three floors.
- Checks before Unity (script `floor-plans\floors-2-3\tools\check_pkg.py`): the app's validator rules pass; the markers of all 7 maps equal their plan doors; the lift doors and nodes are identical on all floors; no route edge on floors 1–3 crosses a wall. VR lab → 310: 79 m walked, by the wide lift.
- Build: export folder `final-001\Xcode` (Fury, 21 Nov). Release tag, ZIP SHA-256 and source commit not recorded here.
- Unity result: all tests passed after the package on the PC was refreshed. Device result (21 Nov, iPhone 16 Pro): the 2D plan style works. Problems, all addressed in build 21:
  1. The route did not start where Fury had just relocalised: it began about 1 m from the dot (and a fix during the preview left the route planned from the old position).
  2. The 3D miniature looked busy and its one-finger orbit was unfriendly (a vertical swipe tilted near and far edges, a sideways swipe spun the model).
  3. The other-floor route's dashes were dense; floor 3's plan had many short stray lines; the plan's fills looked patchy (some white, some grey).
  4. After riding the lift to floor 3 the app stayed on floor 1.
  5. Stairs should be used when shorter; Fury offered to mark which stairs and WCs are open.

## Build 21 — route from where you stand, floor changes by barometer, one colour system, map-style 3D view (21 Nov 2026)

Why each change was made, with sources: decision record 16.

- **Route start.** The route is planned from where you are when the preview opens, again after a new fix or a walk of more than 2 m while previewing, and again when you tap Start. Of the visible nodes near you it starts at the one that makes the whole way shortest. On the map the route line starts at your dot; only through a wall is the link a dotted hint.
- **Progress.** Nodes you walk past within 3 m of the route count as reached, so a cut corner no longer stalls the progress. Stairs and lifts count as reached within 3 m (in front of the lift doors), and a ride from floor 1 to 3 waits for floor 3, not for floor 2's node on the way.
- **Floor changes.** The barometer (Core Motion's relative altitude, `Plugins/iOS/IndoorNavigationAltimeter.mm`, `IosAltimeter`) notices when the height settles a whole floor away (about 4 m). At a lift or stairs, arriving on the route's next floor confirms it without a tap and the floor's maps are tried at once (lift lobby first). A stop on a floor in between does not. Elsewhere, the app switches to the floor and finds the position there. Without a barometer, or if Motion & Fitness is declined, screen E works as before. The first start asks for Motion & Fitness (`NSMotionUsageDescription`, added by `ConfigureMotionUsage.cs`).
- **2D map colours.** Three fills, one meaning each: outside the building, inside it (halls), rooms; walls dark in the recorded zones and grey elsewhere, all at 3:1 or more. Amenity icons are solid white glyphs on one slate badge (`MapPoiIcon`). The route on another floor is evenly spaced dots.
- **Package 1.6.0.** Every floor has its building footprint as its first space (`id: building`). Floor 3's walls are tidied (210 → 147: joined across the plan's symbols, loose short bits dropped, the outline joined) and rooms 308 and 310 are drawn. Checks (`tools\check21.py`): validator rules pass, markers equal plan doors on all 7 maps, lifts stack. Routes still take the lift to floors 2 and 3: stairs S1 is the only stair mapped and is 5–7.5 m longer for those rooms.
- **Package 1.6.1: Fury's first labels** (`tools\apply_labels.py`, checks `tools\check211.py`):
  - Floor 3: the 33 flagged lines removed, 2 drawn walls added (the lift car's sides). Floor 2: 3 drawn walls added.
  - Stairs S1 moved onto Fury's pins, inside its space, on floors 1–3, and reached from the lift lobby. Routes to floors 2 and 3 still take the lift, which stays a little shorter.
  - New places on floor 2, each with a step-free route: Dining hall, Restaurant reception, WC west wing and WC north.
  - The west-wing stairs (always open, floors 2 and 3 only) link Fury's pins on both floors. On floor 3 the node is 0.45 m from the pin, off the short wall it sat on. Routes now take them when shorter: room 216 → 310 is 38.8 by these stairs against 63.4 by lift (planner cost, metres plus 5 per floor). With Avoid stairs on, the lift.
  - Floor 1's lifts and WCs, and floor 2's lifts, were already in the app; the pins confirm they are open.
  - Not labelled yet: the other stairs and the remaining WCs.
- **3D view.** Each floor is its 2D plan laid flat on a slab cut to the building's footprint, in the 2D colours; only the floors you walk on are shown. It opens north up from 55° above. One finger moves it, pinch zooms, a two-finger twist turns it, a two-finger swipe up or down tilts it (25°–85°); Reset view returns to the start.
- **Labelling page** (claude.ai artifact "IKDC plan labels"): pins for stairs, WCs, lifts, printers and other things with status and comment; flags for stray lines; missing walls. The labels feed package 1.6.x.
- Tests: 344 core EditMode tests pass offline (Mono + Unity Roslyn; all 7 Editor and 4 iOS-player assemblies compile against Unity 6000.3.24f1), including new ones for the barometer, the multi-floor lift ride (including intermediate stops before reaching the lift node), a cut corner, replanning after a fix, `FloorChangeDetector`, cyclic place parents, `LabelPoint` edge cases, idempotent view interaction and `AppSession.Dispose`. `IkdcPackageTests`: the exploded view of a stairs route 1→3 shows floors 1 and 3; every floor has its footprint; floor 3 has rooms 308 and 310.
- Build: export folder `E:\IndoorNavigationBuilds\final-003\Xcode`, release tag `export-final-003`, from commit `a4efe98` (Fury's refinement of build 21: hot paths, barometer, gesture and UI edge cases, resource leaks). `final-002` (commit `02f0158`) was not tested on the phone. Before packaging, check that the exported `Info.plist` holds `NSMotionUsageDescription`: without it the app stops when the barometer starts. ZIP SHA-256, workflow run and IPA: pending.
- Unity result: built and installed by Fury (25 Nov). ZIP SHA-256 and workflow run not recorded here. Device result (25 Nov, iPhone 16 Pro, four screenshots), all addressed in build 22:
  1. The AR track ran along one side of a floor-3 corridor instead of its middle; the minimap put the dot about 0.9 m to one side of the route line while Fury walked down the middle.
  2. The AR track did not start where Fury stood but some way ahead or to the side.
  3. Walking 5–7 m off the route for several seconds did not plan it again.
  4. After a relocalisation the progress stuck: the 2D route ran behind and ahead of the dot, did not follow as Fury walked, and the AR track was out of view.
- Original checklist for build 21:
  1. Motion & Fitness is asked for once.
  2. A route starts at the dot, also after Fix position in the preview.
  3. Ride the lift from floor 1 to 3: screen E shows "Take the lift to floor 3" in front of the doors, and on arrival the floor switches by itself and the lobby map relocalises.
  4. Walk the stairs: the floor confirms at the top.
  5. The 3D view's gestures.
  6. The 2D colours, icons and the dotted route on another floor.

## Build 22 — follow the user along the whole route, reroute after 3 s off it, route in the corridor's middle (25 Nov 2026)

Why each change was made, with sources: decision record 17.

- **Progress after a fix.** The user's place on the route is found on every leg ahead on their floor, not only the three around the next node (`RouteProgress.Snap`). A fix further along moves the progress on at once (build 21, screenshot 4).
- **The route starts at you.** The planned route's first node is where you stood (`Route.FromUser`, id `you`); the camera view and the 2D map both draw from your feet to the route when no wall stands between (`RouteProgress.JoinsUser`).
- **Reroute.** Off the route (more than 5 m from it, or a wall between you and it) for 3 s without a break plans it again from where you are; the 2D map, the AR track and the step follow. Standing still counts too. A fix off the route reroutes at once, also on a new floor. Log lines: `route: planned again: off the route for 3 s`, `... found away from the route on the new floor`.
- **One settings object.** All thresholds are in `NavigationTuning` (defaults: arrival 1.5 m, floor link 3 m, on route 3 m, replan 2 m, reroute 5 m for 3 s, corridor at most 6 m wide, centring at most 1.5 m).
- **Corridor centring.** When the building loads, junctions move onto their corridor's centre line, measured from the plan's walls (`CorridorCentring`). Package 1.6.1: 23 of 40 junctions move, at most 1.37 m, no leg gains a wall crossing, 10–15 ms. Log line: `venue: centred 23 of 40 junctions ...`.
- **Wall correction.** While a route is followed, ARKit also detects vertical planes; twice a second the walls seen are paired with the plan's walls and the plan is shifted to fit them, 30 % of the way per update, at most 1.5 m in total, reset by every new fix (`WallCorrection`, `WorldMapPositionSource`). Log line: `walls: correction 0.62 m (x …, z …) from 3 of 5 walls seen`.
- Tests: 367 core EditMode tests pass offline (Mono + Roslyn), 23 more than build 21: matching several legs ahead, a doubling-back route, the floor-link stretch, off-route by distance and by wall, the route ahead from the user and through a wall, the chevron metres, the 3-second monitor, the tuning checks, centring in a straight corridor, a corner, a hall, a doorway and a far move, the wall correction (one direction, a corner, an outlier, the cap, short and crossing walls), and five session scenarios (3 s off route, a short step aside, standing still, a fix further along, found away from the route on a new floor). `IkdcPackageTests`: centring keeps every leg wall-free. The Editor and iOS-player assemblies are not compiled offline: Unity compiles them on the next build.
- Build: pending (`final-004`).
- On the phone, check:
  1. In a corridor, the AR track runs down the middle within a few seconds of walking with the camera up; the log shows `walls:` lines.
  2. The AR track starts at your feet when you start a route and after Fix position.
  3. Walk into a side corridor or 6 m away: within about 3 s the route, the map and the AR track turn to the new way. A short step aside does not reroute.
  4. Fix position further along the route: the progress jumps to you, and the map shows the walked part grey.
  5. Lift to another floor and walk away from the lift before the floor is found: the route is planned again from where you are found.
  6. Build 21's checks still hold: floor change by barometer, 3D gestures, 2D colours.
- Unity result: built and installed by Fury (28 Nov). ZIP SHA-256 and workflow run not recorded here. Device result (28 Nov, iPhone 16 Pro, four screenshots), all addressed in build 23:
  1. Floor 3 lift lobby: the AR track went straight, then turned sharply left.
  2. Floor 3 corridor to room 308: the AR track wove towards the right wall and back.
  3. VR lab: the route went sideways and hooked back; the minimap showed a short stub sideways from the dot.
  4. The instruction card always read "Walk to the next turn · In 6 m", with the same arrow.
  - Fury also finished the plan labels (28 Nov): walls, door symbols, the guard rails around stairs S1 on floor 3, the floor 3 printer, and names for the doors Fix position offers.

## Build 23 — straight routes, real instructions, named doors and the rest of the blueprint (28 Nov 2026)

Why each change was made, with sources: decision record 18.

- **Straight routes.** A planned route drops every plain junction that a straight line can skip without crossing a wall or coming closer to one than the route did, up to 0.75 m (`RouteSmoothing`, `NavigationTuning.SmoothingClearanceMetres`). Doors, stairs, lifts and places stay. Log line: `route: 4 nodes (11 before straightening), 44 m, ...`. Offline on package 1.6.2:
  - floor 3 lifts → 308: 11 → 4 nodes;
  - VR lab → 308: 22 → 13 nodes.
- **The line from you.** On the map and in the camera view, the route is drawn from your feet straight to the farthest node ahead you can walk to in a line (`RouteProgress.Join`). Through a wall it starts on the route, as before.
- **Instruction card.**
  - The next manoeuvre, with its own icon: slight, turn or sharp, left or right; turn around; a door; stairs up or down; the lift; arrive.
  - The detail line gives the distance along the route and what to pass: "Now", "In 7 m", "In 30 m, through the door".
  - The text steps (5c) list the same steps (`Manoeuvres`).
  - In the camera view a bent arrow stands at the next turn while it is within 15 m and in sight.
- **Fix position doors.** Only the package's maps, with Fury's names; each doorway once (`DoorList.FromArea`, `DoorList.Distinct`). On IKDC: 15 named doors. Log line: `position: doors offered: 15 of 17 in 7 areas`.
- **Package 1.6.2** (`floor-plans\floors-2-3\tools\apply_labels_162.py`, from `labels-2026-11-28.json`):
  - Floor 2: 18 lines removed, 44 walls added. Floor 3: 55 lines removed, 52 walls added.
  - 7 doors drawn on floor 2 and 9 on floor 3, with door symbols.
  - The floor 3 printer, by room 308.
  - Door names for 15 map doors.
  - Links rebuilt where the new walls cut the old ones: the WC north, room 294, and stairs S1 on floors 2 and 3. Stairs S1 now sits outside the guard rails, 1.3 m and 2.2 m from the pins.
  - Checks: no route leg crosses a wall except floor 2's two lift doors (see below); every node is reachable; markers equal plan doors on all 7 maps.
  - **To check on site:**
    1. Where is stairs S1 entered on floors 2 and 3?
    2. Floor 2's lift pins and drawn lift fronts are 0.5–0.8 m north of floors 1 and 3; the lift nodes stay stacked.
- **Remaining blueprint screens:**
  - 0 Welcome (first start).
  - 0b Camera access off, with Open Settings and Continue without camera.
  - 1b Room not recognised.
  - 1c Set your position on the map: tap where you stand, then a spot ahead, then "I'm here". Log line: `position: position set on the map: ...`.
  - 4d Show on map, and 6 Choose on map, with 6b details: Route here, Report wrong information.
  - Toasts for B4 (new directions), E2 (now on floor N), F (position found, after a loss of 2 s or more), G (route ended) and H (report saved).
  - H Report a problem, kept in the session log: `report: <category> | place <id> | screen <code> | <position> | <text>`.
  - G shows the place's photo when the package has one.
  - V3b Use the saved version.
  - Developer panel: "Camera on/off (0b)" for the Editor.
- Tests: 385 core EditMode tests pass offline (Mono + Roslyn), 18 more than build 22:
  - straightening: a zigzag, a corner, doors and floor links, no plan;
  - the join: a straight line from the user, never past a door, the lead-in behind a wall;
  - manoeuvres: turn sizes, a door joined to its turn, one step per ride, the metres to the next step;
  - the AR turn sign;
  - one-point-and-heading alignment;
  - door names and de-duplication;
  - 1c (set, refused, back);
  - the B4 toast;
  - V3b (saved version, none on a first download);
  - choose on map;
  - a report;
  - the session's steps.

  Core, UI, Adapters and App compile together offline against the build's Unity 6000.3.24f1 libraries with `UNITY_IOS` defined. Updated in Unity only:
  - `IkdcPackageTests`: stairs S1 beside its space on floors 2 and 3; door names offered once.
  - `BlueprintUiTests`: renders 1c and choose-on-map.
- Build: pending (`final-005`).
- On the phone, check:
  1. Floor 3 from the lifts to 308: the AR track runs straight down the corridor, with one gentle bend leaving the lobby; no weave.
  2. In the VR lab, start a route: the track goes from your feet straight to the door.
  3. The card shows "Turn right · In 20 m", "Go through the door", "Take the lift to floor 3" and the matching icons; the steps list (tap the card) matches. A turn sign stands at the next corner in AR.
  4. Fix position: the door list shows the names once each.
  5. "Room not recognised" after the reminder time; "Set my position on the map", then walk: the dot follows.
  6. Choose on map from screen 2; Show on map from the suggestions; Report wrong information gives a toast.
  7. Walk off the route: the toast "New directions from here".
  8. Ride the lift: "Now on floor 3".
  9. Turn camera access off in Settings and open the app: screen 0b.

### 28 Nov 2026 — Build 23 camera permission fix and blueprint refinement

- Device report on Build 23: Screen 1 always showed **Camera access is off** (`0b`) even when Camera permission was enabled in iOS Settings.
- Cause:
  1. `WorldMapPositionSource` checked `Application.RequestUserAuthorization(UserAuthorization.WebCam)` and `Application.HasUserAuthorization(UserAuthorization.WebCam)`, but `Packages/manifest.json` omits `com.unity.modules.webcam` and `ProjectSettings.asset` strips engine code (`stripEngineCode: 1`), so `HasUserAuthorization(WebCam)` always returned `false` on iOS while ARKit managed camera capture natively.
  2. Calling `RequestUserAuthorization` in `Update()` also ran on frame 1 at launch (before Screen 1), and `AppSession` had no `CameraChanged` subscription to refresh Screen 1 while `ChoosingFloor` was open.
- Fix and refinements:
  - **Native iOS camera status:** `INCamera_AuthorizationStatus()` in `Assets/Plugins/iOS/IndoorNavigationBridge.mm` queries `[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo]` (`Restricted` / `Denied` => `CameraDenied`, `NotDetermined` / `Authorized` => allowed so ARKit prompts at Screen 1). `ConfigureMotionUsage.cs` links `AVFoundation.framework` alongside `CoreMotion.framework` and ensures `NSCameraUsageDescription` is non-empty in `Info.plist`.
  - **Camera-off mode coherence:** `IPositionSource.CameraChanged` notifies `AppSession` on focus/settings changes; `ArAvailable` prevents switching to Screen `A`, hides the view-hold button and first-start AR tip (`S`), uses `"Position set on the map"` for the `1c` toast, shows `"Camera off · dot stays where set"` on `B`, and lets `1c` confirm with one tap (heading optional).
  - **Session, search, routing and UI fixes:** `OpenSetOnMap` works directly from `F3` during navigation and cancels straight back to the route; `ChoosePlaceOnMap` (`6`) returns directly to `2` on close, and `Back` from Preview restores `4d`/`6` when picked from a pin; `RefineAsync` after `BrowsePlaces` returns to `2` instead of searching `"Places in this building"`; `ShowStepFreePlaces` implements `5b` (`PlaceholderPlaceSearch` also honours `AvoidStairs`); `PreviewPresenter` counts `Steps.Count` instead of `Nodes.Count - 1`; `RoutePlanner.EdgeCost` ignores cross-floor `(x, z)` landing offsets on `IsFloorLink` edges (matching `Route.LengthMetres` and `AppSession.Cost`, so `n-vr-lab -> stairs-3` climbs Stairs S1 rather than detouring via the lift); `Manoeuvres.TryTurn` preserves turns preceded by a `< 0.3 m` kink; `MiniaturePresenter` (`D`) shows the warning card and last-known pose when lost; `ArrivedPresenter` (`G`) hides the duplicate map when a photo is present; `PlaceSheets` fixes report-sheet z-order, multiline field styling and place categories; `SuggestionsPresenter` fixes `4b` empty-list spacing and compact 2-row footers; `IkdcPackageTests.Plan_LeavesEveryRecordedDoorwayOpen` exempts floor 2's stacked `lift-wide` and `lift-narrow` doors pending the on-site lift-front check (decision record 18).
- Verification:
  - **395** Core EditMode tests pass (`Mono` + `Roslyn` and Unity Test Runner, 10 more than initial Build 23), `BlueprintUiTests` passes in Unity Test Runner, and all `Tools/scan-to-plan` Python unit tests pass.
  - All 9 Editor/test assemblies and all 4 `UNITY_IOS` non-Editor player assemblies (`Core`, `Adapters`, `UI`, `App`) compile with zero errors against Unity `6000.3.24f1`; all 17 `.uxml` files parse cleanly.
- Build and iPhone check: pending Unity iOS re-export (`final-006`; GitHub Actions builds the uploaded Xcode export ZIP, so a fresh Unity iOS export is required for `IndoorNavigationBridge.mm` and the C# fixes to take effect).
  - Additional phone checks:
    1. With Camera ON in iOS Settings, Screen 1 opens floor selection / world-map locating normally (never `0b`).
    2. Toggle Camera OFF in iOS Settings and return to the app: Screen `0b` appears at once; tap **Continue without camera**, place your dot in 1 tap on `1c`, and verify navigation stays in 2D (`B`) even with the phone raised.
    3. Toggle Camera back ON in iOS Settings while on Screen 1: `0b` clears and world-map locating resumes.

## Build 24 — screen 1 as the blueprint, folded options, kept download state, blueprint pass 4 (29 Nov 2026)

Result of `final-005` (build 23 with Fury's own refinements, commit bdeed19), tested by Fury on 29 Nov:
- After a download, going back to choose the building still offered "Download and continue". V3 showed "Downloading map data" even when nothing was downloaded.
- Screen 1 listed every option at once, unlike the blueprint's short sheet with corner marks, dots and a progress bar.

Why each change was made, with sources: decision record 19.

- **Screen 1 (`1`, `1b`, `0b`).**
  - Building chip "IKDC · floors 1–3".
  - Corner marks with ARKit's feature points as dots.
  - "Finding where you are" and one line of advice.
  - A bar through the floor's saved maps, with "Matching the room with the saved map · <area> (i of n)".
  - "Choose my position on the map".
  - The floor, the area and the doors are folded under **More ways to find you**. The fold remembers whether it was left open.
  - After the reminder time: the 1b card, the mapped-part note and **Try again**. Log line: `locate: try again on floor N[, <area> first]`.
  - 0b is a page of its own.
- **Download state.**
  - Installed versions are kept in `installed-venues.txt` in the app's data folder.
  - V1 and V2 show "On this phone" or "Update available". V2's button reads "Continue", "Update and continue" or "Download and continue".
  - V3 shows its stage and the parts list. Log lines: `download: up to date: <id> <version> is on the phone`, or `download: start <id> <version> (the phone has <old version>)`.
- **Toasts.** 3 s, as a pill with an icon just above the sheet, so the instruction card stays readable. "Route updated", "You're on floor N", "Position found", "Route finished", "View held" / "View released", "Report saved".
- **B4.**
  - The card says "Turn around · You left the route. Directions updated." when new directions lead behind you.
  - It says "Turn around · The way to go is behind you" when you face away from the route for 1 s.
  - Log lines: `route: facing away from the route`, `route: facing the route again`.
- **4d.** Numbered pins and a row of numbered cards to swipe; the chosen pair is teal. A second tap on the chosen card opens the route preview. "Details and report" opens 6b.
- **Package 1.6.3** (local, 29 Nov). Fury renamed one Fix-position door on the labels page: `inside-vrlab/d2` changes from "Door next to fire alarm in VR lab" to "Door next to extinguisher, VR lab". His note: the door is inside the VR lab.
  - Only the manifest's door names change, so it is applied with `floor-plans\floors-2-3\tools\apply_door_names.py` (labels `labels-2026-11-29.json` against `labels-2026-11-28.json`).
  - The tool refuses when any other label changed, since that needs the full build.
  - The new version makes a phone with 1.6.2 show "Update available" (checklist item 1).
- **1c** in the blueprint's layout, with **Confirm position**. **H** with radio rows. **G** with the place's details as icon rows. **F2** with the corner marks and dots.
- Tests:
  - 410 core EditMode tests pass offline (Mono + Roslyn), 15 more than build 23's 395:
    - the download parts and on-phone state;
    - Try again;
    - area names;
    - the progress fraction;
    - `FacingCheck`;
    - "Turn around" after a reroute.
  - Core, UI, Adapters and App compile together offline against Unity 6000.3.24f1's libraries with `UNITY_IOS`.
  - `BlueprintUiTests` is updated in Unity only. It now renders `locate-floor`, `locate`, `locate-more`, `not-recognised` and `suggestions-map`, and checks the fold and Try again.
- Build: pending (`final-006`).
- On the phone, check:
  1. With 1.6.2 on the phone, the building list says "Update available"; update to 1.6.3, and Fix position lists "Door next to extinguisher, VR lab". Go back to the building list: it says "On this phone". Open it: V2 shows the version and **Continue**. V3 says "Checking for updates", then "Opening the building on this phone", and does not download again.
  2. Quit the app and start it again: still "On this phone".
  3. Screen 1:
     - The chip and the corner marks show, with white dots where the camera sees detail. There are few dots on a blank wall.
     - The bar moves, and the line names the map being tried when the floor has several.
  4. Tap **More ways to find you**: floor, area chips and the door option. Close it, then restart the app: it stays closed. Open it, then restart: it stays open.
  5. Wait for 1b: the warning card and **Try again**. Tap it: the advice and the bar start again.
  6. Walk off the route until it is planned again, facing away from the new way: the card says "Turn around · You left the route. Directions updated." Turn round: the next step shows. The toast "Route updated" sits above the sheet, not over the card.
  7. Hold the view with the lock: "View held"; release: "View released".
  8. Search "toilet", tap **Show on map**: numbered pins and cards; swipe, tap a card, then tap it again for the route.
  9. Report a problem from G: radio rows; the toast "Report saved".
  10. In AR, cover the camera until the position is uncertain: the corner marks and dots frame "Look around slowly".


## Build 25 — can the on-device language model run? (1 Dec 2026)

Why: decision record 20. RQ2's search will run on Apple's on-device model, so this build only asks the phone whether it can. It also proves that the build pipeline works with Xcode 26 or newer.

- **The probe:**
  - `Assets/Plugins/iOS/OnDeviceModelBridge.swift` asks `SystemLanguageModel.default.availability`.
  - `OnDeviceModel.Availability()` reads the answer once at start.
  - Log line: `model: on-device language model: <answer>`. The developer panel shows the same answer under the world-map status.
- **Answers:**
  - `available; English yes; Swedish yes`: go ahead with the search.
  - `unavailable: appleIntelligenceNotEnabled`: turn on Settings → Apple Intelligence & Siri.
  - `unavailable: modelNotReady`: the model is still downloading; wait on Wi-Fi and charging.
  - `unavailable: deviceNotEligible`: use plan B (decision record 20).
  - `not in this build`: the IPA was built with an Xcode older than 26.
- **Pipeline:** the workflow defaults to `macos-26` and the newest Xcode, and stops at **Select Xcode** if the SDK lacks Foundation Models. `FoundationModels.framework` is linked weakly, so the minimum stays iOS 15.
- Tests: Core, UI, Adapters and App compile together offline against Unity 6000.3.24f1's libraries with `UNITY_IOS`. The Swift file is compiled only by Xcode on the runner.
- Build: `final-007`, installed by Fury on 1 Dec 2026.
- On the phone, check:
  1. The workflow's **Select Xcode** step names Xcode 26 or newer, and the build succeeds.
  2. The app starts as before.
  3. The developer panel shows "On-device model: …", and the session log has the `model:` line.
- **Result (Fury, 1 Dec):** the model shows **available**, with English and Swedish both **Yes**. The search was built in build 26.
  - Feedback, all handled in build 26:
    - screen 0 on every start;
    - the building chip back to V1;
    - a purple flash when the 3D miniature opens;
    - the fold arrow the wrong way, and the "Start at a door or room" button missing its bottom line;
    - more than one route in the preview;
    - labels for items and stairs entries.

## Build 26 — understanding the request, route options, items and stairs entries (1 Dec 2026)

Why: decision record 21. Fury's feedback on build 25, and the blueprint's "Understanding the request" (pages 4–5) built on the on-device model.

- **Quick fixes:**
  - screen 0 on every start;
  - "IKDC floors 1–3 · Change" on screen 1 goes back to V1;
  - no purple flash when the miniature opens;
  - the fold arrow points up when folded;
  - "Start at a door or room" has its full border.
- **Search (2b, 3b, 3, 4, 4b):**
  - The on-device model answers from the catalogue's facts only.
  - One question at most, with "Not sure, show both".
  - Reasons are shown as recorded facts.
  - The need chip can be removed to widen the search.
  - Refine search keeps your words.
  - Keyword search answers, with its banner, when the model cannot answer within 10 s.
- **Route options (5):**
  - up to three routes, the chosen one in colour, the others grey with a time tag;
  - tap a row or a line to choose;
  - Avoid stairs removes every option with stairs.
- **Package 1.7.0:** visitor-facing descriptions, with authoring notes moved out of what the app shows. The labels page has two new pin types, "Place or item" and "Stairs entry".
- Tests: 441 core and EditMode tests pass offline, among them 10 for the route options, 11 for the model's answers and 10 new session tests. The 5 adapter tests for the on-device search and 2 new IKDC package tests (no authoring notes in visitor facts; the printer has facts to match) run in Unity's Test Runner. Core, UI, Adapters and App compile together offline with `UNITY_IOS`.
- Build: pending (`final-008`).
- On the phone, check:
  1. Every start opens on screen 0, then V1. On screen 1, the building chip says "Change" and goes back to V1.
  2. Screen 1's fold: the arrow points up when folded and down when open, and "Start at a door or room" has a bottom line.
  3. Choose a destination on another floor: the preview lists the stairs route (Fastest) and the lift route (Step-free). Tap the lift row: the line turns teal, the stairs line turns grey, and the time tags follow. Tap the grey line: the choice switches back.
  4. Turn Avoid stairs on: the stairs option disappears. Turn it off: it comes back, and the fastest is chosen.
  5. Choose the lift route, walk a few metres, then press Start: the route is still by the lift.
  6. Open 3D from the preview: no purple flash.
  7. Search "I need a document printed now or my document is gone, I need a new one":
     - 3b shows the dots, then 4 suggests the printer on floor 3, with recorded facts as reasons;
     - the need chip reads something like "Print a document";
     - the log has `search:`, `model: asked`, `model: answer` and `result:` lines.
  8. Search "I need to charge my phone". If a question comes, try "Not sure, show both", then do it again and type a detail instead.
  9. Search "gym" (not in the building): 4b names the need and offers other searches.
  10. Turn on flight mode, or wait for a slow answer: within about 10 s, keyword search answers with its banner.

## Build 27 — keyboard dismissal, Screen 1 sheet scroll, unified controls, smart-search UX, and thermal optimization (1 Dec 2026)

Result of `final-008` (build 26), tested on the iPhone 16 Pro on 1 Dec:
- The iOS keyboard and Unity's floating mobile input bar stayed on screen after typing and tapping a row or button (V1 → V2, 2b, 3, H, World maps).
- Screen 1 and 1b scrolled only the small `more-body` slit at the bottom of the sheet, clipping button borders (`Start at a door or room` and the 4th door in `Where are you?`).
- Action button heights and horizontal margins varied (`44 pt` vs `48 pt` vs `52 pt`, `4 px` inset on split rows, `52 pt` vs `44 pt` back buttons, `48 pt` vs `56 pt` map controls).
- On Screen 2 / 2b, `Describe what you need instead` and `Search` both opened the same smart-search surface even when no place names matched (`Where can I get lunch?`).
- The iPhone 16 Pro grew noticeably hot during a short session.

Changes in source:
- **Keyboard dismissal (`IndoorNavigationBridge.mm`, `ScreenPresenter`, `ScreenHost`, presenters):**
  - Every `TextField` sets `hideMobileInput = true` so typing happens inline without Unity's duplicate floating input bar.
  - `ScreenPresenter.AttachKeyboardGuard` dismisses focus and the iOS keyboard (`INUI_DismissKeyboard` via `UIApplication sendAction:@selector(resignFirstResponder)`) whenever a tap lands outside a `TextField`, when a focused container hides (`SetVisible`), on screen transitions (`ScreenHost`), or on Return/submit.
- **Screen 1 / 1b sheet & door list (`Locate.uxml`, `LocatePresenter`, `Tokens.uss`):**
  - Replaced the nested `more-body` scroll slit with one unified `locate-scroll` container (`max-height: 76%`, border-safe inner padding, smooth scroll on opening `More ways to find you`).
  - Styled floor and door pickers as `ListRows` cards above a hairline-separated sticky action footer.
- **Unified 4-tier control sizing (`Tokens.uss`, UXMLs, `PlaceSheets`, `SetOnMapPresenter`):**
  - Standard action buttons and single-line inputs: `48 pt` (`16 px` Bold, radius `14`), with `.button-row` negative-gutter alignment so split buttons sit flush with full-width controls.
  - List rows: `56 pt` minimum height.
  - Chips, inline compact buttons (`button--small`), and header back/close buttons: `44 pt`.
  - Floating map controls (`5`, `B`, `C`, `A`): `48×48 pt`.
- **Screen 2 / 2b smart-search flow (`Ask.uxml`, `AskPresenter`, `NavigationControls`):**
  - Discovery (`2`): tapping an example need runs `AskAsync` directly; footer holds `Browse places` and `Choose on map` without a disabled `Search` button.
  - Typing (`2b`): collapses the top header and hides the bottom footer so suggestions sit clear of the keyboard; separates `Places · go straight to route` from a single `"sparkle"` smart-search card (`Search for “…”` when 0 place names match, `Find matches for “…”` below matched places).
- **Thermal & battery optimization (`CompositionRoot`, `DepthOcclusion`, `RouteView`, `WorldMapPositionSource`, `ArCameraAttitude`, `FeaturePointFeed`, `NavigateArPresenter`, `MiniaturePresenter`, `MiniatureRenderer`):**
  - Adaptive `Application.targetFrameRate`: `60 fps` only when the live camera is visible (`1`, `1b`, `A`, `MapRecorder`) or a map/3D touch gesture is active; `30 fps` across all opaque 2D UI and LLM screens.
  - Behind opaque screens, disables `ARCameraBackground` (4K video + depth blit) and sets `Camera.cullingMask = 0` with solid-colour clear while keeping `ARSession` 6DoF tracking and `PlanAlignment` active.
  - Enables LiDAR `AROcclusionManager` only when 3D AR overlays are visible (`A`, `Doors in AR`, `MapRecorder`), and pauses `ARSession` when back on `V1`/`V2`/`V3` or `0b`.
  - Splits `RouteView` into cached `planLayer` + dynamic `overlayLayer` (skipping floor-plan re-tessellation and `PlaceLabels` when `ScreenTransform` is unchanged in `NorthUp` mode) and batches wall/stair/door-leaf/glass strokes.
  - Throttles camera-permission polling (`1 Hz`), attitude pitch (`10 Hz`), feature-point projection (`10 Hz`), pauses `NavigateArPresenter`'s pin timer outside Screen `A` (`30 Hz` when active), and caps the 3D miniature `RenderTexture` at `1280 px` with `2×` MSAA.
- Verification:
  - All 17 `.uxml` files validated; all 9 Editor/test assemblies and all 4 `UNITY_IOS` non-Editor player assemblies compile with zero errors; **441** Core EditMode tests and **36** `scan-to-plan` Python tests pass offline; `BlueprintUiTests` updated with Screen 1 button-height parity and Screen 2b smart-search assertions.
- Build: pending fresh Unity iOS export (`final-009`; required because `IndoorNavigationBridge.mm`, UXML/USS and C# changed).
- On the phone, check:
  1. On `V1`, type `ikdc` (confirm no floating bar above the keyboard) and tap the IKDC row: `V2` opens with the keyboard dismissed at once.
  2. On `1` and `1b`, open **More ways to find you** and scroll up/down: the whole sheet scrolls smoothly with full button borders, and **Where are you?** shows equal-height footer buttons below a clean divider.
  3. On `2`, tap an example (`Where can I get lunch?`) to jump straight to `3b`/`4`; go back, type `Where can I get lunch?` (`Search for “Where can I get lunch?”` card only, no duplicate bottom `Search`) and `pri` (`Places · go straight to route` above `Find matches for “pri”`); tap `Cancel` and confirm the keyboard closes.
  4. Navigate a multi-floor route lowering (`B`), raising (`A`), and opening `3D` (`D`): verify 6DoF tracking and AR occlusion work as before while phone temperature stays cool/warm rather than hot.

## Build 28 — fields on the keyboard, shared pins, smaller chips, the RQ2 test list, power, package 1.7.1 (2 Dec 2026)

Why: decision record 22, the freeze build. Fury's feedback on `final-009` (build 27):
- the keyboard covers 3's "Add a detail" field;
- the vault's cables and headsets pins overlap;
- the chips should be smaller;
- the on-device search is unfinished;
- the phone gets warm.

Changes:
- **Fields ride on the keyboard** with the keyboard's own animation. This covers 3's detail row and the report sheet's note; the lists of 2 and V1 keep their last rows reachable.
- **Short entrances:**
  - screens fade in;
  - overlays fade in while their sheet slides up;
  - screen 1's fold and 3's question cards slide in.
- **Places in one spot share a pin** with a count. Tapping it shows chips to swipe under the map.
- **Chips** are 36 pt high instead of 44 pt.
- **Developer panel:** "Run the RQ2 test list" runs 25 requests through the on-device model and the keyword search. It writes `rq2-test-<time>.csv` beside the session logs.
- **The keyword banner** says why smart search did not answer.
- **Power:**
  - pose-only redraws at most 20 a second;
  - 30 fps with the camera feed (rates in `RunConfig`);
  - anchors read five times a second.
- **Package 1.7.1** (local `StreamingAssets/IKDC`; 1.7.0 is backed up in `Library/ClaudeSync/ikdc-1.7.0/`):
  - the vault's cables and headsets;
  - Stairs S1 and the west stairs entered where Fury labelled them.

Tests:
- 445 core and EditMode tests pass offline: 4 new for the test list, 441 before.
- One IKDC package test is updated for the stairs entries: Stairs S1's way up now walks across floor 2's landing.
- The UI and adapter tests run in Unity.

Build: pending (`final-010`).

On the phone, check:
1. **The detail field.** Search "I need to charge my phone", go back to 3 with Refine search, and tap "Add a detail". The field rises with the keyboard and stays just above it, and the bubble above stays visible. Close the keyboard: the field goes back down with it.
2. **The report sheet.** Open a place's details, then Report wrong information, and tap the note. The sheet rises above the keyboard.
3. **V1 and 2.** Type in the search fields. The last rows of the lists can still be scrolled into view above the keyboard.
4. **Shared pins.** Open Browse the map on floor 1. The cables and headsets show one pin with "2". Tap it: two chips appear under the map. Swipe and tap one: its details show. On 4d (search "VR headset or cables"), the chips carry the cards' numbers.
5. **Chips.** The chips on 2, 1 and the floor chips are visibly smaller and still easy to tap.
6. **The RQ2 test list.**
   - Developer panel → "Run the RQ2 test list". It takes a few minutes, and the panel shows "Running 7/25 model…".
   - The summary has a line for the model and one for keywords.
   - Copy the CSV from the Files app (On My iPhone → Indoor Navigation → SessionLogs).
7. **Heat.** Walk a 5-minute route with the phone raised and lowered. It should stay warm at most, not hot. The 2D map's dot still moves smoothly.
8. **Stairs routes.** From the VR lab, route to Stairs S1 on floor 3. The preview offers the stairs and the lift. The stairs route starts at Fury's floor 1 entry, and on floor 2 it walks round the landing to the next flight.

## Build 29 — centred cards, chip numbers, motion, idle drawing, relocalisation without a stall (2 Dec 2026)

Why: decision record 23. Fury's check of `final-010` (build 28):
- a single card on 4d filled the width, and the chosen card was not centred;
- the pick chips' numbers sat in the wrong place, and the chosen chip's disc covered its number;
- no transitions showed;
- relocalising froze the picture.

Changes:
- **4d's cards:**
  - all cards are 84 % of the width, a single card too;
  - choosing a card glides it to the middle;
  - a swipe settles on the card nearest the middle.
- **Chip number discs:** a fixed 22 pt circle with centred text (a `> Label` rule had overridden it).
- **Motion (`UiMotion`):**
  - screens fade and rise in;
  - overlays slide up and back down;
  - screen 1's fold grows and shrinks;
  - cards and sections fade in;
  - buttons and cards shrink slightly while pressed;
  - chosen chips, cards and route options change colour smoothly;
  - with Reduce Motion on, only fades.
  - every motion is eased (ease-out cubic) over elapsed time, and runs at 60 fps;
  - buttons and cards rest at an explicit scale of 1.
- **Idle drawing:** a 2D screen left alone for 2 s is drawn at 15 frames a second until the next touch or change (`RunConfig.idleSeconds`, `idleRenderInterval`).
- **Relocalisation:**
  - map files are read and fitted on a worker thread;
  - the next map in the rotation is read ahead;
  - a good match counts after 1 s of normal tracking (was 2 s).

Tests:
- 448 core and EditMode tests pass offline: 3 new for the idle drawing, 445 before.
- The UI test ends the fold's motion before its visibility checks, and waits for every motion to come to rest before it measures and photographs a screen. Its touch-target message now gives the control's layout height, scale and opacity.
- The UI and adapter tests run in Unity.

Build: pending (`final-011`).

On the phone, check:
1. **One card.** Search "Toilet" on 4d with one result showing (or tap a single pin). The card has the same width as when several show, and it stands in the middle with the next card's edge visible when there are more.
2. **Choosing.** Tap pin 3: the strip glides until card 3 is centred. Swipe the strip and let go between two cards: it settles on the nearer one, and the map follows.
3. **Pick chips.** Tap the vault's shared pin on 4d. Each chip's number sits in a round disc left of the name; on the chosen chip the disc is white and the number teal.
4. **Motion.**
   - Change screens (2 → 3 → 4d → preview): each new screen fades and rises in.
   - Open and close the steps sheet and the report sheet: they slide up and down.
   - On screen 1, open and close "More ways to find you": it grows and shrinks, and the rows below move with it.
   - Press any button: it dips slightly.
   - With Settings → Accessibility → Motion → Reduce Motion on, the same changes only fade.
5. **Relocalising.** On screen 1 with several maps, watch the camera picture while maps are tried: it should not freeze for a noticeable moment when the next map starts. The session log shows "map applied for …" and "relocalised in … after … s"; note the times against build 28's.
6. **Wrong matches.** Watch the session log for "rejected a match". Report any position that jumps to the wrong place right after "relocalised".
7. **Heat.** Leave the 2D map on screen while standing still for a minute, then touch it: it responds at once. Walk a 5-minute route as in build 28: warm at most.

## Build 30 — the model reads the need first, copy and paste, shared-pin chips, first fold, adaptive labels (2 Dec 2026)

Why: decision record 24. Fury's check of `final-011` (build 29):
- "My phone is dead" was read as "Print a document" and answered with the printer;
- there was no copy and paste in the search box;
- the shared-pin chips started at the screen's edge, and the card under them looked like a text box;
- the first fold jumped open;
- the AR pin's label ran out of its capsule.

Changes:
- **Search, two steps** (`RequestReading`, `PlaceRelevance`, `INModel_Read`):
  1. The model first writes the need and two to six kinds of things that would help, from the request alone.
  2. The places are ordered by the words they share with that reading.
  3. The model then decides with the reading in its prompt.
  - The instructions no longer give "Print a document" as an example. Each place also lists its other names from the catalogue.
  - The reading gets up to 3 s within the 10 s; if it fails or comes late, the search goes on without it.
- **Edit menu** (`TextEditMenu`): a long press on a text field opens Paste, Select all, Copy, Cut (or Copy all / Cut all).
- **Shared pins:**
  - the chips start at the 16 pt margin;
  - while they wait for a choice, there is no card and the title says "· choose one";
  - 6's hint is plain muted text.
- **Fold:** measured after the panel's layout pass, so it grows the first time too.
- **Labels:**
  - the AR pin sizes to its label (up to 72 % of the width, wrapping) and is centred by translate;
  - map labels are measured with their own font;
  - the 3D view's destination name sizes to the name.

Tests:
- 454 core and EditMode tests pass offline (6 new).
- The adapter tests gain 3 (the reading orders the places; a failed reading is skipped; both steps are prewarmed).
- The UI test copies and pastes through the menu and saves "edit-menu" screenshots.
- The adapter and UI tests run in Unity: expect 492.

Build: pending (`final-012`).

On the phone, check:
1. **The dead phone.** Search "My phone is dead".
   - Screen 4 should suggest Type-C cables and power adapters, with "Looking for" saying something like "Charge a phone", not "Print a document".
   - The session log shows "model: read: {…}" before "model: asked".
   - Try "Min mobil har dött" too.
2. **The RQ2 test list** (developer panel). Run it and compare top 1, top 3 and the median time with build 28's run. The list now has 27 requests.
3. **Copy and paste.**
   - In Safari or Notes, copy a phrase. In the app's search box, press and hold: the menu shows Paste. Tap it; if iOS asks "Allow Paste", allow it. The phrase appears.
   - Press and hold again: Select all, then Copy. Paste it into Notes.
4. **Shared pins.**
   - On 6 (Browse), tap the toilets' shared pin. The "3 places here · choose one" title and the first chip start at the left margin, with no card under them. Tap a chip: its card appears.
   - With nothing tapped, 6 shows "Tap a pin to see the place" as plain grey text.
5. **First fold.** Force-quit the app, open it, and on screen 1 tap "More ways to find you". It grows open the first time too.
6. **AR label.** Navigate to Type-C cables and power adapters. The pin's dark capsule holds the whole "Type-C cables and power adapters · 8 m", wrapping to two lines if needed, centred over the pin.

## Build 31 — item-aware search reasoning, bubble & capsule layout, single-route 3D miniature, portrait lock, and thermal cuts (2 Dec 2026)

Reported on the iPhone (`final-012`, three screenshots):
- "I want some device to run my VR app" read as `Looking for: Run VR app` and suggested only `VR lab` instead of `Meta Quest headsets`;
- on screen 3b, the dark request speech bubble clipped the bottom half of its second wrapped line, and on screen D the bottom gesture hint clipped at both screen edges;
- on screen D (`Route to Dining hall`), multiple scheduled routes appeared on the 3D miniature initially until the user interacted with it;
- the app could rotate to landscape when iOS Portrait Orientation Lock was off;
- the iPhone 16 Pro still ran hot.

Changes:
- **General item-aware on-device search (no domain hardcoding):**
  - `SearchPrompt.Request` marks `PlaceKind.Object` and `PlaceKind.Item` entries as `(item)` (or `(item, <type>)`) instead of dropping generic `"place"` with no label.
  - `CatalogueFacts.TextsOf` walks ancestor `ParentOf` spaces so items recorded inside sub-areas inherit their room's recorded domain words during `PlaceRelevance` ordering, and `OnDevicePlaceSearch` always orders places by cues (falling back to the request words if the reading step times out).
  - `SearchPrompt.ReadingInstructions` (and `OnDeviceModelBridge.swift`'s `readingSchema`) preserves both the concrete item/device/room sought and its purpose instead of collapsing to the task verb alone; `SearchPrompt.Instructions` grounds matches against the visitor's own request first and ranks matching recorded `(item)` entries ahead of general rooms that hold them.
  - `PlaceholderPlaceSearch` now filters out unroutable catalogue entries even when `AvoidStairs` is off, and `CommonTypes` excludes the generic `"place"` item label.
- **Adaptable UI capsules & layout:**
  - Wrapped padded multi-line `Label`s on 3/3b (`.bubble`), A (`.ar-destination`, `.ar-pin-pill`) and 1b (`.info-note`) inside `VisualElement` capsule containers so UI Toolkit measures wrapped height inside the padded inner width without slicing lines; added a `BlueprintUiTests` assertion guarding speech-bubble bounds.
  - Added 16 pt horizontal margins, wrapping and a subtle ground backdrop to `.miniature-hint` on screen D, flexible wrapping to `.need-chip` on screen 4, and screen-edge horizontal clamping to `TextEditMenu`.
- **3D miniature initial route fix:**
  - `MiniatureRenderer.Clear()` immediately deactivates (`SetActive(false)`) and detaches old route `GameObject`s before `Object.Destroy` (which waits until end-of-frame after `LateUpdate`), and `MiniaturePresenter.Render()` builds the selected route before activating/resizing the view, so an on-demand `view.Render()` never captures a previous route option.
- **Strict Portrait lock:**
  - Locked orientation to Portrait in `ProjectSettings/ProjectSettings.asset` (`defaultScreenOrientation: 0`, autorotation flags off), `ConfigureMotionUsage.cs` (`UISupportedInterfaceOrientations` = `UIInterfaceOrientationPortrait`), and `CompositionRoot.Awake()`.
- **Thermal & power cuts:**
  - Disabled `ARSession.matchFrameRateRequested` in `App.unity` and `CompositionRoot` (ARKit was overriding `Application.targetFrameRate = 30` back to 60 fps as soon as `ARSession` started on screen 1) and verified `Application.targetFrameRate` directly in `SetTargetFrameRate`.
  - Disabled unused 64-bit HDR colour buffers and shadow passes in `Mobile_RPAsset.asset` and `App.unity`, enabled `metalFramebufferOnly` and disabled legacy 60 Hz `accelerometerFrequency` in `ProjectSettings.asset`, and switched the miniature `RenderTexture` to a 16-bit depth buffer without HDR.
  - Made `OnDevicePlaceSearch.Prewarm()` lazy until the user focuses screen 2's search box, stepped rendering down to 15 fps during 3b model inference (`session.Searching`), gated ARKit vertical wall-plane detection (`WantsWalls`) to `pitch >= 25°` so floor-facing walks skip plane meshing, skipped pose-only UI refreshes on screens that do not display a live pose (`ScreenHost.ShowsLivePose`), and throttled `IosAltimeter` native reads to 2 Hz.

Validation:
- All 17 `.uxml` files parse cleanly; all 9 Editor/test assemblies (including `ConfigureMotionUsage.cs` with `UNITY_EDITOR;UNITY_IOS`) and all 4 `UNITY_IOS` player assemblies compile with zero errors against Unity 6000.3.24f1.
- **455/455 Core EditMode tests**, offline adapter test, and **36/36 Python `scan-to-plan` tests** pass; expected Unity EditMode total is **493**.

Build: pending (`final-013`).

On the phone, check:
1. **Device-for-purpose search.** Ask `"I want some device to run my VR app"` (and run the 28-case RQ2 list in panel W): `Meta Quest headsets` should be suggested first with `need` keeping the device sought.
2. **Speech bubbles & hints.** Check 3b with a two-line request (`"I want some advice to run my VR app"`): the dark bubble frames both lines cleanly with full bottom padding; check D's bottom gesture hint stays within 16 pt margins.
3. **3D miniature with multiple routes.** Preview `Dining hall` from floor 1, switch between stairs and lift options on 5, and tap `3D`: only the single chosen route appears immediately before touching the 3D model.
4. **Portrait lock.** Unlock iOS Portrait Orientation Lock and turn the phone sideways on V1, 1, 2, 5, B, D and A: the UI and keyboard never rotate to landscape.
5. **Thermals.** Walk a route and run smart searches: verify sustained 30 fps camera / 15–30 fps 2D UI without 60 fps override and noticeably lower casing heat.


## Build 32 — the edit menu opens on a selection and is drawn on top; the 3D view stops flickering (2 Dec 2026)

Reported on the iPhone (`final-013`): text in screen 2's search box could be selected, but no Copy / Paste / Cut menu appeared.

Why (decision record 24's menu, build 30):
- it opened only on a long press, and on the phone that press did not open it, even though selecting text worked;
- it was drawn inside the field, so anything after the field (screen 2's list) would have covered it when it opened below the field;
- it read the keyboard's selection before the field's, and the keyboard's does not follow a selection made by touch in the field.

Changes (`TextEditMenu`):
- **When it opens, as on iOS:**
  - as soon as text in the focused field is selected (by a tap, a double tap or a drag): the selection is checked ten times a second while a field has focus, so the menu does not depend on how the touch reached the field;
  - on a double tap in a focused field, which also offers Paste in an empty field;
  - on a long press, as before.
- **Where it is drawn:**
  - in the panel's top layer, over everything;
  - above the field, or below it when the space above is under the status bar or the camera housing (from `Screen.safeArea`, not a fixed size);
  - inside the screen's sides;
  - it follows the field 30 times a second while open, so it rides up with the keyboard.
- **The keyboard stays up.** Touching the menu changes no focus (`FocusController.IgnoreEvent`, "prevent the event from changing the current focused VisualElement").
- **Which selection it uses.** The field's own selection, the one drawn on screen, comes first.
- **When it closes.** On typing, on any other touch, or when the field loses focus or its screen is left.

Tests:
- 455 core EditMode tests pass offline.
- The UI test opens the menu, copies, pastes, and checks that a selection opens the menu by itself and that the menu is the top layer.

On the phone, check:
1. Type a request on screen 2 and tap it so the text is selected: the dark menu appears below the box with Copy, Cut (and Paste if the clipboard has text). Copy, then paste it into Notes.
2. Clear the box, double-tap it: Paste appears (after copying something elsewhere). If iOS asks "Allow Paste", allow it.
3. With the menu open, the keyboard stays up, and typing a letter closes the menu.
4. Repeat on screen 3's "Add a detail" field (near the keyboard): the menu sits above the field.

### Build 32, continued — the 3D view stops flickering

Reported on the iPhone (`final-013`, two screenshots of D): the 3D view flickered. Wall lines broke into dashes, and the route near "you" and the stair lines shimmered as the view moved.

Why: each floor is drawn as thin layers 2 to 4 cm apart (corridors, rooms, stair lines, walls, then the route), and they could not be kept in order:
- **Clip planes.** The near clip plane fell to 0.1 m whenever the zoom range was wide, while the model stood 50 to 400 m away. Depth precision depends on the near plane's distance.
- **Depth buffer.** Build 31 cut the view's depth buffer to 16 bits.
- **Overlapping spaces.** Spaces drawn inside other spaces lay in the same plane.
- **Thin lines.** Thin wall lines also broke into dashes when zoomed out, with 2x multisampling.

Changes (`MiniatureRenderer`, `MiniatureBuilder`):
- **Clip planes.** The near and far planes hug the model's bounding sphere, with the far plane at most 400 times the near one.
- **Depth buffer.** A 24-bit depth request again; Metal serves it as a 32-bit float depth.
- **Layers:**
  - each nesting level of a space lies a step (1.2 cm) higher, up to two levels;
  - the layer order is explicit and tested: corridors, rooms, nested rooms, stair lines, grey walls, dark walls, the route's casing, the route.
- **Multisampling.** 4x, with the samples kept in the GPU's tile memory (memoryless on iOS), so it costs no memory or bandwidth.

Tests:
- 456 core EditMode tests pass offline; the new one covers nested spaces and the layer order.
- **The UI test waits in real time, not in frames.** In Fury's run the Editor ran about 500 frames a second, so the test's 20-frame wait for layout was 40 ms. The developer panel, just opened, was measured before it had been laid out (0 pt at every level).
- Capture now waits 0.15 s before and after motion, and up to 1 s for a control just shown to be laid out.
- **A layout-stall probe.** Earlier runs failed at a different screen each time, with a just-shown screen at 0 pt even after 3 s. If a control is still at 0, the probe records each ancestor's layout flags, the panel's state and the log in `IndoorNavigation/Library/BlueprintUiDiagnostics.txt`. It then marks the root for layout to tell the two causes UI Toolkit 6000.3's source allows apart (a stuck "needs layout" mark, or the layout guard left set by an exception). The test still fails if any stall happened.
- In Unity all 494 EditMode tests pass, with no layout stall recorded in that run.

Build: pending (`final-014`).

On the phone, check:
1. Preview Restaurant (floor 2, lift) and Printer, floor 3 (stairs), and tap 3D.
2. Zoom fully out, then fully in; pan, twist and tilt.
3. Wall lines stay solid, and the route, the stair lines and the rooms do not shimmer or break into dashes at any zoom.
