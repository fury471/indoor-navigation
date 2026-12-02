# Visitor UI refinement

5 November 2026. Reference: Yu Fu's *Indoor Navigation view blueprints-selection*, version 14 October 2026, 19 pages. This is a refinement of the existing Unity app and its working building data. No scene rewiring is required.

## Implemented

| Blueprint views | Changes |
|---|---|
| V1, V1b, V2 | Filter supported buildings by name, show the empty state, inspect coverage and download size, then continue. Unavailable buildings cannot be downloaded. |
| 2, 2b, 4, 4b | Common-place chips and local name suggestions, direct preview from a named place, empty-search protection, scrollable result cards and a catalogue fallback from empty results. Described needs continue through the existing search adapter. |
| 5, 5b, 5c, S | Compact destination header, floor controls, an Avoid stairs switch, distinct no-route/step-free messages, scrollable route steps and the first-route raise/lower tip. The tip is remembered locally and skipped in the 2D-only study condition. |
| A | Transparent AR screen, tappable heading-up minimap, explicit map button, view lock, recovery tips and a destination pin positioned relative to the full screen. |
| B, B2, C | Floor picker, displayed-floor badge, other-floor banner and My floor action. Browsing another floor never changes the user's confirmed floor or route. Other-floor routes are dashed, and no live dot is drawn there. |
| B, C, F | Pan and pinch the 2D drawing, recentre, switch orientation, hold the view, read destination details or steps, and confirm ending a route. On short displays the map controls form a bottom row so they remain fully visible. |
| F, F2, F3 | Pause guidance wording, fade the route, show a grey last-known marker without a heading cone, and offer actionable recovery tips. AR pins stay hidden while positioning is lost. |
| D | The instruction header and text steps share the route state with 2D/AR; returning from 3D catches up with the phone's current attitude. View buttons are excluded from orbit gestures. |
| G | Arrival header, destination map and recorded location hints. The current catalogue has no photo field, so this view shows the actual map rather than a fabricated photo. |

Shared styles use the blueprint's teal, white and grey palette, orange destination markers, rounded cards and sheets, larger instruction text, and touch-sized controls. Inputs include visible placeholders. Scrolling lists preserve space for primary actions on shorter phones.

## Behaviour and existing decisions

- The session remains the owner of the selected floor, view hold, route and destination. Screen C now shares the map presenter instead of resolving to an unimplemented screen.
- Lock suppresses automatic tilt changes. The AR map button still works while locked; unlocking resumes the current physical phone attitude. Gestures and sheets temporarily suspend tilt switching.
- A last-known position is historical. Lost poses do not overwrite it or advance route progress. Its ring is not an estimated accuracy radius.
- The established door-corner recovery flow remains the recovery action (decision 11). Selecting a map floor is never treated as a new position fix.
- Building geometry, package 1.4.0, routing clearances, AR world alignment and occlusion are unchanged by this UI work.

## Validation

Unity 6000.3.24f1 runs the complete EditMode suite, including a UI test that enters Play mode, loads the real UXML and presenters, and renders into a texture. The suite has **422 tests**: 395 Core, 26 adapter and one UI integration test. Nineteen IKDC package tests require the local IKDC package.

The UI test exercises the sample two-floor flow at 390 x 844 and 375 x 667. When the IKDC package is installed, it also exercises the real plan at 402 x 874. It covers building details, typing suggestions, route preview, steps, floor selection, another floor, lost position, recovery, AR, locked AR-to-map switching and ending a route. Assertions check touch-target heights, screen bounds and map-control clipping. Rendered PNGs and test XML are under `IndoorNavigation/Library/BlueprintReview/`, excluded from git.

In Unity, run **Window > General > Test Runner > EditMode > Run All**. This test suite is not an iOS build or an on-device AR validation.

## Pass 2 (build 19, 13 November 2026)

Build 18 was tested on the iPhone. It was better, but still looked different from the blueprint, and some interactions were awkward. The 16 rendered screen states were then compared with blueprint pages 2–12.

| Found in build 18 | Blueprint | Build 19 |
|---|---|---|
| Unity's default font: thin headings, wide letter spacing, titles wrapping | Atkinson Hyperlegible, bold headings | The font ships in `Runtime/UI/Fonts`; bold text uses the bold file |
| One card per list row, "›" typed after the text | One card, hairlines, icon tile, chevron at the right | `ListRows` builds every list this way |
| Status as full-width bar or plain text | Small pill | `.pill` |
| Search fields without icon | Magnifier, accent border | `SearchField.Decorate` |
| Grey band under each sheet | Sheet to the bottom edge | The safe area is inside the sheet |
| Centred dialogs for steps, tips, floors | Sheets from the bottom (F3), menu at the button (B2) | Bottom sheets; a tap outside closes them |
| "Position uncertain" with a turn arrow, four actions | Warning icon, two actions | Warning icon; Show tips and End route, plus Fix position |
| "Viewing another floor" in two rows | One card with **My floor** | One card |
| Route preview shows "24 m" | Time, distance, floor change | "1 min", then "24 m · stairs to floor 2" |

Kept although the blueprint lacks them: **Fix position** (decision record 11), **Browse places** in place of "Choose on map", and the map in place of a photo on arrival.

Different from the blueprint on purpose: the floor picker is a bottom sheet, not a menu beside the floor button, because the sheet is within reach of the thumb and is the same pattern as steps and tips.

## Remaining blueprint work

Updated 28 Nov (build 23): the welcome and camera-permission screens, choosing a place on the map, setting the position by hand, off-route replanning, reports, destination photos and the saved version are built (pass 3 below). Still separate work: real downloads from a venue service, and the natural-language search with a language model (3, 3b). The app does not pretend those services exist: search uses the building's catalogue, and reports stay on the phone.

## Pass 3 (build 23, 28 November 2026)

Build 22 was tested on the iPhone (28 Nov). The route bent where the corridor ran straight, and the instruction card read "Walk to the next turn" with one arrow for every step. Fury asked for the rest of the blueprint, as a minimum viable product without the language model. Decision record 18 gives the reasons and sources.

| Blueprint | Build 23 |
|---|---|
| Instruction card (p. 7, 15): manoeuvre title, "In 20 m, through the open door", matching icon; tap for 5c | `Manoeuvres` from the route: slight, turn, sharp, turn around, door, stairs up/down, lift, arrive; the distance along the route; doors joined to their turn. 5c lists the same steps |
| A: a bent turn arrow at the turn | A turn sign at the next turn within 15 m in sight (`ArRouteOverlay.ShowTurn`) |
| 0 Welcome | First start only, over V1: numbered 1–3 steps and camera privacy note |
| 0b Camera access off | Checked natively via `AVCaptureDevice` (`IndoorNavigationBridge.mm`); on screen 1: Open Settings, or Continue without camera (1-tap map placement, 2D-only navigation, no AR tilt or tip) |
| 1b Can't recognise this room yet | The reminder after the waiting time is titled so, with door fixes and "Choose my position on the map" |
| 1c Set your position on the map | Screen 1c: tap where you stand, then a spot ahead (single tap when camera is off); "I'm here" fixes the position; also reachable from F3 |
| 4d Suggestions on the map; 6 Choose a place on the map; 6b Place details; 5b Step-free | One map view of the current places, one floor at a time (`Best match` pill on top list result, compact 2-row footer on short screens, `Show step-free places` on 5b); a pin opens details with Route here and Report wrong information |
| B3, B4, D, E, E2, F (found), G (Found it), H (sent) | Remaining minutes on B3, warning card on D when lost, barometer-aware E subtitle, and `SessionNotice` toasts shown for 4 s at the top of any screen |
| H Report a problem | Place-specific or route categories, multiline note, Send; kept in the session log on the phone |
| G with photo | The package's photo of the place when there is one (hiding the duplicate map); the map otherwise |
| V3b Use the saved version | Offered when the update or download failed before anything was loaded, with connection-check footer note |

Not built: the clarifying question and the described-need search with a language model (3, 3b). The local catalogue search stays.

Different from the blueprint on purpose:
- 1c asks for two taps, not a dial to turn, because one thumb can tap a door it can see more surely than it can turn an arrow.
- Reports stay on the phone, since there is no service to send them to.

## Pass 4 (build 24, 29 November 2026)

Build 23 (`final-005`) was tested on the iPhone. Fury asked for screen 1 as drawn, a fold for the other ways to find the position, a fix for the download state, and a check of the whole app against the blueprint. Decision record 19 gives the reasons and sources.

| Blueprint | Build 23 | Build 24 |
|---|---|---|
| 1: corner marks, dots, building chip, "Finding where you are", progress bar, "Matching the room with the saved map", "Choose my position on the map" | Floor row, area chips, door option and a seconds counter, all at once | As drawn. The bar and line follow the search through the floor's maps (`LocateProgress`); the dots are ARKit's feature points (`FeaturePointFeed`); the other ways are folded under "More ways to find you", which remembers its state |
| 1b: warning card, mapped-part note, Try again, Choose my position on the map | A changed title with door fixes | As drawn; Try again restarts the search and the wait |
| 0b: a page of its own | Inside the sheet | A page of its own |
| V1, V2, V3: on-phone status, parts list, "Download and continue" only when needed | Always "Download and continue" and "Downloading map data" | On-phone pills, button by state, V3 stages and parts list |
| Toast: above the sheet, 3 s, with an icon | At the top for 4 s, over the instruction card | As drawn; the glossary's messages, plus "View held / released" |
| B4: "Turn around · You left the route. Directions updated." | A toast only | The card says it when the new way lies behind the user (`FacingCheck`) |
| 4d: numbered pins and cards; the chosen pair teal; swipe | Plain pins and one details card | As drawn; "Details and report" keeps 6b's report |
| 1c: "Where are you?" card, sheet, Confirm position | Title, two buttons | The blueprint's layout; two taps kept |
| H: radio rows, close button | Chips, Cancel | As drawn |
| G: details as icon rows | Text lines | As drawn |
| F2: corner marks around "Look around slowly" | Pill only | Marks and dots |

Different from the blueprint on purpose:
- The V3 parts list has no "Room maps for finding your position", because the world maps are recorded on the phone and are not in the package.
- 1c's note says that the camera follows from the set position at once, which is what the app does.
- "Report saved", not "Report sent", because reports stay on the phone.

## Pass 5 (build 26, 1 December 2026)

The phone reported Apple's on-device model as available (build 25), so "Understanding the request" (blueprint pages 4–5) is built on it. The rules behind these screens are in decision record 21.

| Blueprint view | Build 26 |
|---|---|
| 2, 2b: describe a need, or type a name | The examples are needs ("I need a document printed now"). The common chips are the catalogue's most common types. Typed letters are highlighted in the name rows. A "Describe what you need instead" row sends the typed words as a request |
| 3b: understanding | The request as a bubble, three moving dots and two skeleton cards. Cancel goes back to 2 |
| 3: one clarifying question | The question with its one-line reason, two or three answers, and "Not sure, show both" always. Or type a detail ("Or add details") and send it |
| 4: suggestions | The request as a field (tap to edit it), the need as a chip (× widens the search), and "N places match". Each card shows the type icon, Best match, the name, where it is and the minutes, then the recorded facts it matches, with ticks, and the record's check date. Then Show on map, Refine search and Browse the map |
| 4b: nothing matches | Names the need ("Nothing in this building's records matches “Gym”") and offers two other searches the building has |
| Keyword search instead | A banner on 4 when the model was unavailable, slow (10 s) or unreadable |

Added beyond the blueprint, at Fury's request:
- **Screen 5 lists up to three routes**, as map apps do: the chosen one in colour, the others grey with a time tag. Avoid stairs removes every option with stairs.
- **The labels page** takes items visitors look for and stairs entries.

## Pass 6 (build 27, 1 December 2026)

Device testing of build 26 (`final-008`) on the iPhone 16 Pro surfaced six UX and thermal issues:

| Reported on the iPhone | Root cause | Build 27 refinement |
|---|---|---|
| Keyboard and floating `ikdc ✓ ✕` bar stay stuck on screen after tapping a building, place or submit button | `TextField.hideMobileInput` defaulted to `false` (opening Unity's secondary native input bar), and hiding a view or tapping a `Button` did not resign UIKit's first responder | Inline editing (`hideMobileInput = true`), panel-wide trickle-down outside-tap guard (`ScreenPresenter.AttachKeyboardGuard`), automatic blur before hiding focused subtrees (`SetVisible`) or changing screens (`ScreenHost`), and native `INUI_DismissKeyboard()` (`UIApplication sendAction:@selector(resignFirstResponder)`) |
| Screen 1 and 1b scroll awkwardly inside a cramped bottom slit, slicing button borders | `locate-sheet` kept 8 rigid children above a nested `more-body` `ScrollView` (and `door-list` had a raw 300 px cutoff right above `hide-doors`) | One unified `locate-scroll` container with inner border-safe padding for `1` and `1b` (auto-scrolling when `More ways to find you` opens), and card-styled `ListRows` for floor/door pickers above a hairline-divided sticky action footer |
| Inconsistent button sizes and indented half-button rows (e.g. `44 pt` `Keep trying…` above `52 pt` `Choose my position…`, `4 px` inset on 2-up rows) | Mixed `52`, `48`, `44` and `56` button rules and uncompensated `4 px` outer margins on `.half-button` | Unified 4-tier control scale across all 17 UXML views: `48 pt` standard action buttons and text fields, `.button-row` negative-gutter flush alignment, `56 pt` list rows, `44 pt` chips/inline controls/header back buttons, and `48×48 pt` map controls |
| Screen 2 / 2b shows both `Describe what you need instead` and a bottom `Search` button going to the same surface, even when `0` place names match | Both controls called `Session.AskAsync`, the header/footer stayed expanded during typing, and example rows only pasted text | `2` runs example needs in one tap and keeps a clean 1-row `Browse places` / `Choose on map` footer; `2b` collapses the header and hides the footer above the keyboard, separates `Places · go straight to route` from a single on-device smart-search card (`Search for “…”` when 0 names match, `Find matches for “…”` below matched places), and adds a `44×44` clear button |
| iPhone 16 Pro runs very hot | Uncapped ProMotion frame rate, LiDAR `AROcclusionManager` and 4K `ARCameraBackground` blitting behind opaque 2D screens, full floor-plan re-tessellation in `RouteView` on every `3°` turn, and unthrottled polling | `CompositionRoot` runs 60 fps only when the camera is visible or a touch gesture is active (30 fps on 2D UI and during LLM inference), disables `ARCameraBackground` + 3D culling behind opaque screens while preserving solid-colour clears and 6DoF `ARSession` tracking, enables LiDAR occlusion only when 3D AR overlays show, pauses `ARSession` on `V1`/`V2`/`V3`/`0b`, splits `RouteView` into cached `planLayer` + dynamic `overlayLayer` with batched strokes, caps the 3D miniature to `1280 px` / `2×` MSAA, and throttles sensor/UI timers |

## Pass 6 (build 28, 2 December 2026)

Fury's last round before the freeze (decision record 22).
- **Text fields ride on the keyboard.** The blueprint's 3 has the detail field at the bottom; with the keyboard up it now sits just above it, moving with the keyboard's own animation. The same applies to the report sheet (H).
- **Places in one spot share a pin.** The glossary's "Result pins and cards" assumed pins apart. Two items in the vault are one pin with a count, and tapping it shows chips to choose, in the same style as the suggestion chips.
- **Chips are 36 pt high,** below the 44 pt of pass 5 and build 27, at Fury's request.
- **Entrances:** screens fade in, sheets slide up, and 3's cards slide in. These are opacity and translate only.

## Pass 7 (build 29, 2 December 2026)

Fury's check of `final-010` (decision record 23).
- **4d's result cards.** The blueprint shows one card size. A single result no longer fills the width: every card is the multi-card width, and the chosen card stands in the middle of the strip.
- **The pick chips' number discs** are centred circles; on the chosen chip the disc is white with the number in the accent colour.
- **Motion.** Screens rise in, sheets slide up and down, screen 1's fold grows and shrinks, and pressed controls shrink a little. Pass 6's entrances did not run on the phone.

## Pass 8 (build 30, 2 December 2026)

Fury's check of `final-011` (decision record 24).
- **Shared pins.** The chip row and its title start at the 16 pt margin. While the chips wait for a choice there is no card under them; the title says "3 places here · choose one".
- **Hints are not cards.** 6's "Tap a pin to see the place" is muted text on the background, not a white card that reads as a text box.
- **Text fields** have an edit menu on a long press: Paste, Select all, Copy, Cut.
- **The AR pin's label** is as wide as its text and wraps within 72 % of the screen.

## Pass 9 (build 31, 2 December 2026)

Device testing of build 30 (`final-012`) on the iPhone 16 Pro surfaced six follow-up issues:
- **Item-aware grounded search without hardcoding.** Entries of kind `Object` / `Item` are marked `(item)` in the prompt, inherit ancestor spaces' recorded words during relevance ordering, and both the reading step and decision step preserve the concrete device/item/room sought alongside its purpose, ranking matching `(item)` entries ahead of general rooms that merely house them.
- **Adaptable capsule & speech-bubble layout.** Padded wrapping `Label`s on 3/3b (`.bubble`), A (`.ar-destination`, `.ar-pin-pill`) and 1b (`.info-note`) now sit inside `VisualElement` capsule containers so UI Toolkit measures wrapped line heights inside the true inner width without slicing bottom lines; D's gesture hint wraps inside 16 pt margins, 4's need chip wraps cleanly on narrow widths, `TextEditMenu` clamps horizontally inside screen bounds, and generic `"place"` entries are excluded from common-place chips.
- **3D miniature single-route rendering.** `MiniatureRenderer.Clear()` immediately deactivates and detaches old route `GameObject`s before deferred `Object.Destroy`, and `MiniaturePresenter` rebuilds the active route before enabling/resizing the view, preventing previous route options from being drawn into the initial `RenderTexture`.
- **Portrait lock.** Strictly locked to Portrait in `ProjectSettings.asset`, `ConfigureMotionUsage.cs` (`UISupportedInterfaceOrientations`), and `CompositionRoot.Awake()`.
- **Thermal & power optimisation.** Disabled `ARSession.matchFrameRateRequested` (which was overriding the 30 fps target back to 60 fps once ARKit started), disabled 64-bit HDR colour buffers and shadow passes in `Mobile_RPAsset.asset` and `App.unity`, made on-device model prewarming lazy until search-field focus, stepped rendering down to 15 fps while the on-device model runs on 3b, gated ARKit vertical wall-plane detection by phone pitch (`>= 25°`), skipped pose-only UI refreshes on screens without live pose, and throttled barometer polling to 2 Hz.

## Next device check

For build 30, use the checklist in `Docs/device-tests.md`. The list below is pass 2's.

1. Choose IKDC, inspect coverage, locate as usual, and search for Toilet 1.
2. Preview the route, inspect its text steps and start. Check the first-start tip and the Avoid stairs switch.
3. Browse another floor, return with My floor, pan/pinch, recentre and change orientation. Confirm that the world-aligned AR route stays fixed.
4. Raise/lower the phone; lock each view; open the map from the AR minimap while locked; unlock and confirm tilt resumes.
5. Lose/recover tracking. Verify the last-known marker, faded route, hidden AR pin and door recovery flow. Confirm a real floor change separately from browsing floors.
6. Check short-screen layout, keyboard behaviour, 3D orbit/pinch and arrival. Record the IPA/source version and results in `device-tests.md`.
