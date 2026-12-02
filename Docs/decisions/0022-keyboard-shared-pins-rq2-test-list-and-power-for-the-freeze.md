# 22. Keyboard, shared pins, the RQ2 test list and power, for the freeze

Date: 2026-12-02
Status: Accepted. The last build before the user tests (build 28, `final-010`). Builds on decision records 20 and 21 and on Fury's build 27 (c350ed2: keyboard dismissal, unified controls, 30 fps on 2D screens).

## Context

Fury tested build 27 (`final-009`) and asked for one more round before freezing the project:

1. **Keyboard.** The keyboard covers the text field at the bottom of 3 ("Add a detail"). Fields should sit on top of the keyboard and move up and down with it, smoothly, on every screen. Interactions in general should be animated smoothly at a low power cost.
2. **Overlapping marks.** The cables and the Meta Quest headsets he labelled in the VR lab's vault sit 0.4 m apart, so their pins cover each other. Marks at the same place (very close, or semantically similar) should be one mark. Tapping it should show chips below that can be swiped left and right, like the suggestion chips.
3. **Smaller chips**, the suggestion chips included.
4. **Finish the on-device intelligence.**
5. **Lower the power cost and improve performance:** the phone must not heat up.
6. **His new labels:** items and stairs entries go into the package.

## Decision

### 1. Fields ride on the keyboard (`KeyboardAvoidance`)

- **The keyboard's frame.** The iOS bridge observes UIKit's `keyboardWillChangeFrameNotification`, "a notification that posts immediately prior to a change in the keyboard's frame", and its hide notification. It keeps:
  - the part of the screen the keyboard will cover, from `keyboardFrameEndUserInfoKey`;
  - the animation's duration.
- **What moves.** The focused field's container is moved up with `translate` by exactly the overlap, plus 10 pt. The container is the nearest `.keyboard-lift`, else its sheet, else the field's row. The move uses a USS transition of the keyboard's own duration, so the field rides with the keyboard as it comes up and goes down.
- **Scroll views stay usable.** A `.keyboard-pad` scroll view gets the same space at its bottom, so nothing above the field becomes unreachable. Screen 3's conversation also scrolls to its newest lines.
- **Where it applies:**
  - lifted: 3's detail row and the report sheet's note;
  - padded: the lists of 2 and V1, whose fields are at the top and so never move.
- **Why it is cheap.** Unity recommends transitions on the transform properties, because changes to other properties "might cause layout recalculations". `translate` is a transform, so the panel does not lay out again while the field moves. The bridge is read at most 30 times a second, and only while a field has focus or the keyboard is still going down. Otherwise nothing runs.

### 2. Short entrances, transforms and opacity only

_Replaced in build 29 by decision record 23, section 3: these USS entrances often did not run on the phone._

- Screens fade in over 0.14 s.
- Overlays fade in while their sheet slides up 32 pt.
- Screen 1's fold, and 3's question, answers and detail card, fade and slide in.
- Only `opacity` (which has a "fast pass that prevents the regeneration of the geometry") and `translate` animate. Each entrance costs a few repaints, then nothing.

### 3. Places in one spot share a pin (`RouteView`, `PlaceMap`)

- **When two pins become one.** Pins closer than 30 pt on screen are one pin. So are places of one group (their room, else their type) within 3 m, at any zoom: the vault's cables and headsets, or two toilets side by side.
- **How they group.** The grouping is single linkage over the pins on the floor. It is recomputed only when the pins or the map's scale or position change.
- **What the shared pin shows.** A dark disc with the number of places, teal when one of them is chosen.
- **Tapping it.** Tapping lists the places as chips in a row under the map, swiped sideways like the suggestion chips. On 4d each chip carries its place's number; on 6 it carries the place's icon. A chip chooses its place: 6 shows its details card, and on 4d it becomes the chosen card.

### 4. Smaller chips

- Chips are 36 pt high with 13 px text, instead of 44 pt and 14 px. This covers the common-place chips, area and door chips, floor chips, the need chip and the new place chips.
- Apple's guideline is a 44 × 44 pt hit target. The chips keep 6 pt between them, and every chip opens something a full-size row or button also offers. This is a trade-off Fury asked for.

### 5. The on-device intelligence, finished

- **RQ2's offline test list.** The developer panel's new group runs a list of requests (`Resources/RQ2/ikdc-requests.txt`) through two searches, one request at a time: the on-device model's search and the keyword search.
  - **Scoring:** each answer is scored against the places the catalogue holds for it, at 1 and at 3. A question counts with every place its answers lead to. For a request the building cannot meet, "nothing offered" is the right answer.
  - **Also recorded:** questions, keyword fallbacks, errors and the median time.
  - **Output:** a CSV beside the session logs (Files app), and the summary in the session log and on the panel.
  - **The list:** 25 requests. 20 are everyday needs (Fury's printer case among them), 2 are in Swedish and 3 have no answer in the building.
- **The fallback banner says why.** "Smart search needs Apple Intelligence, which is off on this phone", "is still getting ready", "This phone can't run smart search", or "took too long", instead of one generic line.
- **Swedish.** The instructions now say: "The visitor may write in English or Swedish. Always answer in English." The phone reports both locales as supported (build 25), and the screens stay in English.

### 6. Power

Fury's build 27 already capped 2D screens at 30 fps. It also turns the camera image and LiDAR depth off behind opaque screens, and caches the plan's drawing. This build adds:

- **Screens follow the pose at most 20 times a second.**
  - ARKit reports a new pose whenever the phone moves 10 cm or turns 3°, which is nearly every frame while walking. Each report redrew the current screen.
  - Now a change that only moved the pose is drawn at once if 50 ms have passed since the last drawing, and otherwise once more when they have, with the newest pose. Every other change is drawn at once.
  - At walking pace that is a step of 7 cm.
- **30 fps with the camera feed too** (screens 1 and A). It was 60.
  - The rates are now in `RunConfig`: `uiFps` 30, `cameraFps` 30, `gestureFps` 60 while a finger moves a map.
  - Unity's documentation names lowering `targetFrameRate` as the way "to conserve battery life and avoid overheating on mobile devices".
  - ARKit keeps tracking at its own rate.
- **The corners' anchors are read five times a second, not every frame.** ARKit moves them only when it corrects its map.

### 7. Package 1.7.1 from Fury's labels of 2 Dec

- **Two places in the VR lab's vault:** "Type-C cables and power adapters" and "Meta Quest headsets", with their room as the parent and the name's words as keywords.
- **Six stairs entries.**
  - Stairs S1's flights now run from floor 1's way up to floor 2's way down, and from floor 2's way up to floor 3's way down.
  - The west stairs run from floor 2's way up to floor 3's way down.
  - Three pins sat on the stairwell's end wall in the plan, so the tool moved them 0.45 m off it, to the side with a way to the corridors.
  - Floor 3's "up" entry leads to a floor the app has no plan of, so it is left out.
- **Stairs S1's flights count as one staircase.** They are entered about 6 m apart on floor 2's landing. `RouteChoiceSettings.ConnectorBankMetres` is 8 m (it was 4 m), so the route options still treat both flights as one staircase.

## Consequences

- With the stairs entries, Stairs S1 and the lifts stand side by side. The fastest way between floors may be either, and the preview offers both.
- The 2D map's dot moves 20 times a second instead of up to 60.
- RQ2 can be measured on the phone before the participants come. The test list is study material: change its expected places when the catalogue changes.
- The project is frozen after this build, apart from fixes the pilot finds.

## References

- Apple. UIKit, `keyboardWillChangeFrameNotification`. https://developer.apple.com/documentation/uikit/uiresponder/keyboardwillchangeframenotification
- Unity 6. USS transitions. https://docs.unity.com/en-us/engine/6000.6/manual/uitoolkits/uielements/uie-uss/properties/uie-transitions
- Unity 6. `Application.targetFrameRate`. https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/application/targetframerate
- Apple. Human Interface Guidelines, Accessibility: controls of at least 44 × 44 pt (already cited in `Tokens.uss`).
