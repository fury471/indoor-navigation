# 19. Show the search on screen 1, fold the other ways, keep the download state, and close the blueprint's gaps

Date: 2026-11-29
Status: Accepted. Builds on decision records 11, 13 and 18.

## Context

Fury tested build 23 (`final-005`) on the iPhone and refined it himself (commit bdeed19: camera permission through `AVCaptureDevice`, and blueprint flows). On 29 Nov he asked for four things.

1. **Screen 1 as the blueprint draws it** (p. 3):
   - the camera view with corner marks and dots;
   - the chip "VR lab building · floors 1–2";
   - a short sheet: "Finding where you are", "Hold the phone up and slowly look around the room.", a progress bar, "Matching the room with the saved map", and "Choose my position on the map".

   Build 23's sheet instead listed the floor, the area chips, the door option and the hints at once. The progress was a seconds counter.
2. **Fold the other ways.** Choosing the floor, the area ("inside the VR lab") and starting at a door must stay available, but folded, so that Fury can open and close them without breaking the flow.
3. **The download state.** After a download, going back to choose the building still offered "Download and continue". V3 always said "Downloading map data · 0 %", even during the update check or while the package was opened. Causes:
   - the placeholder repository kept the installed version in memory only;
   - V1 and V2 did not ask whether the package was on the phone;
   - V3 had no stages.
4. **Check the whole app against the blueprint** and fix missing logic, without breaking the features added beyond it.

## Decision

1. **The search, shown truthfully** (`LocateProgress`, `IPositionSource.Progress`).
   - The bar moves through the floor's saved maps in the order they are tried (`SubmapRotation`, decision record 13). The current map counts by its time against its dwell.
   - Under the bar, one line says what happens: "Loading the saved map", "Matching the room with the saved map · VR lab (2 of 3)", or "Found a match. Checking it…".
   - The bar never fills before a match (at most 90 %). A match being checked shows 95 %.
   - The bar is not a timer that pretends to finish. It shows real work, as the first of the blueprint's feedback rules asks ("Always show status", after Nielsen 1994).
2. **The positioning guide** (`ScanGuide`, `FeaturePointFeed`).
   - Four corner marks frame the view and breathe slowly while the room is matched.
   - The dots are ARKit's current feature points, projected to the screen and thinned to at most 90. These are "notable features detected in the camera image" that world tracking works from (Apple, `ARFrame.rawFeaturePoints`), and a world map records the same kind of points (Apple, `ARWorldMap.rawFeaturePoints`).
   - Few dots mean little to track or match, such as a blank wall or a dark room (Apple, *Managing session life cycle and tracking quality*: insufficient features). So the dots show the person where to point the phone.
   - Apple does not promise a stable number or arrangement of the points, so they are a guide only and are never counted for a decision.
   - The point cloud manager runs only while screen 1 matches, or while the position is uncertain in the camera view (F2, which the blueprint draws with the same marks). It is shared safely with the map recorder.
3. **One fold: "More ways to find you".**
   - The fold holds the floor (with Change floor), the area chips and "Start at a door or room".
   - Its summary line says what is chosen ("Floor 1 · VR lab corridor"), so nothing is hidden without a trace.
   - It opens and closes with one tap and stays as the person left it, also on the next start (`PlayerPrefs`). It never opens by itself.
   - The floor question, the door list and 0b remain their own states, as before.
4. **1b · Room not recognised, as drawn** (p. 4).
   - A warning card: "Can't recognise this room yet. Point the phone at walls, doors and signs, not the floor. Good light helps."
   - An info note: "Only the mapped part of … works. Outside it, choose your position on the map."
   - **Try again** (`AppSession.RetryLocating`) starts the floor's maps again, the chosen area first, and restarts the wait, so the reminder returns only after another full wait.
   - **0b** is a page of its own, with Open Settings and Continue without camera.
5. **The download state is kept and shown.**
   - The placeholder repository writes the installed versions to `installed-venues.txt` (written to a temporary file, then moved).
   - V1 and V2 show "On this phone", "Update available" or nothing. V2's button reads "Continue", "Update and continue" or "Download and continue" accordingly.
   - V3 has three stages (checking, downloading, opening) and the blueprint's parts list (`DownloadParts`): building information, floor plans and 3D model, places and routes, and every file checked. Each part is done when the bytes of its last file have arrived, in the manifest's order. The miniature is built from the plans, so "and 3D model" is true.
   - The blueprint's "Room maps for finding your position" is left out. The world maps are recorded on the phone and are not part of the package.
6. **The blueprint pass** (pages 2–16, the glossary and the rules):
   - **Toasts** (glossary: "Short message above the sheet for 3 s. Never blocks and never needs a tap").
     - 3 s, not 4.
     - A dark pill with an icon, just above the lowest sheet of the current screen. Build 23 placed it at the top, where it covered the instruction card.
     - The blueprint's wording: "Route updated", "You're on floor 2", "Position found", "Route finished", "View held" and "View released" (new).
     - "Report saved" stays, not "Report sent", because reports stay on the phone.
   - **B4 · Turn around** (glossary: "Turn around" replaces the next step).
     - `FacingCheck` compares the heading with the way the route leaves the user, towards the point the drawn route aims at.
     - Beyond 135° (the step categories' sharp turn, decision record 18, after Klippel et al. 2004), the card says "Turn around". Right after a reroute it adds "You left the route. Directions updated."; otherwise "The way to go is behind you".
     - The card returns to the step below 90°: a margin, so a heading near the limit does not flip the card.
     - Outside a reroute, it needs 1 s, so a glance back does not change the card. The 1 s is a chosen value.
     - The same card shows in AR, 2D and 3D (behaviour rule 4).
   - **4d · Numbered pins and cards.** Pins carry the numbers of a row of cards to swipe. The chosen pair turns teal. A tap chooses; a second tap on the chosen card opens the route preview (5). "Details and report" keeps 6b's Report wrong information. Browsing (6) keeps plain pins.
   - **1c** keeps its two taps (decision record 18), now in the blueprint's layout: a "Where are you?" card on top with the next step, the map, and a sheet with what happens next and **Confirm position**. The note says what really happens: "From here the camera follows you", not the blueprint's "Your dot stays here until the camera recognises the room".
   - **H** has the blueprint's radio list, "What's wrong?", "Add a note (optional)" and a close button.
   - **G** lists the place's details as icon rows (where, the hint, the description).
   - **F2** shows the positioning guide around "Look around slowly".

## Consequences

- The person sees what the search is doing and where the camera finds detail. The bar's speed depends on the number of maps and their dwell, not on how close a match is. No such measure exists before ARKit matches.
- Point clouds cost some power while screen 1 matches. They are off on every other screen except F2.
- The fold hides three options. Its summary line and the 1b card point to them, and the person's choice to keep it open is remembered.
- "Turn around" relies on the heading of the AR camera, or of the phone when it is lowered. With the camera off, the heading is the one set on 1c and does not change.
- Thresholds that are chosen values, kept as constants: the fold's default (closed), 90 dots, 3 s toasts (the blueprint's value), 1 s and 90° in `FacingCheck`, and 84 % card width in 4d.
- Device checks are listed under build 24 in `Docs/device-tests.md`.

## References

- Apple. `ARFrame.rawFeaturePoints`. https://developer.apple.com/documentation/arkit/arframe/rawfeaturepoints
- Apple. `ARWorldMap.rawFeaturePoints`. https://developer.apple.com/documentation/arkit/arworldmap/rawfeaturepoints
- Apple. *Managing Session Life Cycle and Tracking Quality*. https://developer.apple.com/documentation/arkit/managing-session-life-cycle-and-tracking-quality
- Unity. AR Foundation 6.3, `ARPointCloud` (`positions` in point cloud space). https://docs.unity3d.com/Packages/com.unity.xr.arfoundation@6.3/api/UnityEngine.XR.ARFoundation.ARPointCloud.html
- Nielsen, J. (1994). Enhancing the explanatory power of usability heuristics. In *Proceedings of CHI '94*, 152–158. doi:10.1145/191666.191729. The blueprint cites it for its feedback rules.
- Klippel, A. et al. (2004), already cited in decision record 18: the turn categories behind the 135° limit.
