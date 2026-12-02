# 23. Motion, centred cards, and relocalisation without a stall

Date: 2026-12-02
Status: Accepted. A fix build on top of the freeze build (decision record 22): build 29, `final-011`. Amends decision record 13 (the wait before a match is checked) and replaces section 2 of decision record 22 (entrances).

## Context

Fury tested build 28 (`final-010`) and reported four problems:

1. **The cards on 4d.**
   - A single result filled the screen's width, while several results showed narrower cards. All cards should have the size of the multi-card layout.
   - The chosen card should sit in the middle, not at the left or right edge.
2. **The number discs on the pick chips** (shared pins, 4d) sat in the wrong place. On the chosen chip, the white disc covered its number.
3. **No motion.** Build 28's entrances did not show on the phone. Page changes, button presses and folds should all move smoothly, without hurting performance, and power use should drop further.
4. **Relocalising stalls the picture,** and should be faster.

## Decision

### 1. One card size, the chosen card in the middle (`PlaceMap`)

- **Size.** Every card is 84 % of the strip's width, a single card included, with 10 pt between cards.
- **Centring.** The strip has padding on both sides of half the leftover width, so the first and the last card can also stand in the middle.
- **Choosing a card** (by tapping a pin, a chip or the card itself) scrolls the strip until that card is centred. The scroll takes 0.26 s with an ease-out curve.
- **Swiping.** When a swipe comes to rest (0.14 s without movement), the card nearest the middle becomes the chosen card and is centred.
- **When the strip is rebuilt.** Only when the list of places changes. A new choice only changes the cards' classes, so no card is rebuilt.

### 2. The chips' number discs (`Tokens.uss`)

- **The cause.** The rule `.pick-chip > Label`, which left-aligns the chip's text, was more specific than `.pick-number`. So the disc's number was left-aligned and the disc was stretched.
- **The fix.** The disc now has its own rule, `.pick-chip > .pick-number`: a fixed 22 pt circle, centred text, and no shrinking. On the chosen chip the disc is white and the number is in the accent colour.
- **Other badges.** Every other `> Label` rule was checked for the same conflict. The map pins, the strip's numbers and the floor badges were not affected.

### 3. Motion that always runs (`UiMotion`)

- **Why build 28's entrances failed.** They added a USS class for the starting state and removed it 20 ms later. On the phone the panel did not always resolve the starting state before the class was removed, so the transition had nothing to run from.
- **How motion runs now.**
  - Each motion is a UI Toolkit value animation (`experimental.animation.Start(from, to, durationMs, onValueChanged)`, with ease-out cubic).
  - It writes inline styles every frame for a fixed time. At the end it clears them, so the element's own USS applies again.
  - This runs the same way whatever the panel resolved before.
- **What moves:**

  | What | Motion | Time |
  |---|---|---|
  | A new screen | fades in and rises 10 pt | 0.22 s |
  | The place map (opens over a screen) | the same as a new screen | 0.22 s |
  | An overlay (end confirmation, first-route tip, steps, report sheet) | the scrim fades and the sheet slides up 36 pt | 0.26 s |
  | An overlay closing | the scrim fades and the sheet slides down | 0.16 s |
  | Cards and sections that appear (3's question and answers, 1's door list, floor list and warning, 4d's chips, the cards coming back from the details, the details card) | fade in and drop 6 pt | 0.22 s |
  | Screen 1's fold ("More ways to find you") | the height grows or shrinks, and what is below moves with it | 0.22 s |
  | Pressing any button, card or route option | shrinks to 97 % (rows and cards to 98.5 %) | 0.1 s |
  | Choosing a chip, card or route option | colour and border change smoothly | 0.16 s |

- **Why it is cheap.**
  - Entrances and exits change only opacity and translate. Unity recommends transitions on transform properties, because others "might cause layout recalculations", and opacity has a "fast pass".
  - Only the fold changes height, because what is below it has to move. That lays the panel out again for 0.22 s, and then never again.
  - Each motion ends by itself. Nothing animates while the screen is still.
- **A fold's height** is measured before it opens. The fold is measured out of the flow (absolute position, at its final width, invisible) for one frame, so nothing below jumps.
- **Interruptions.** If an element is shown again while it is going out, it stops where it is and stays. If an element is taken off the panel, it takes its final state at once.
- **Reduce Motion.** When the iPhone's Reduce Motion setting is on, nothing slides or grows: elements only fade.
  - The setting is read through the iOS bridge (`UIAccessibilityIsReduceMotionEnabled`).
  - This follows Apple's guidance to replace motion with "a dissolve, highlight fade, or color shift".

- **Interpolation.** Each motion is interpolated over elapsed time, not by a fixed step per frame.
  - The animation maps the time since it started, t = elapsed / duration, through an easing curve, and interpolates linearly from the start value to the end value with it: value = from + (to − from) · ease(t). Unity's `ValueAnimation` has the easing curve (`easingCurve`, set with `Ease`) and the interpolation between the two values (`interpolator`) as separate parts.
  - So a dropped frame does not slow the motion down. It ends on time and only skips a step.
  - The curve is ease-out cubic, ease(t) = 1 − (1 − t)³. It starts at full speed and slows to rest. Material Design's motion guidance gives the same pattern for elements coming in: they "enter the screen at full velocity and slowly decelerate to a resting point".
  - **Durations.** The same guidance gives 225 ms for elements entering and 195 ms for elements leaving on mobile. Elements leaving "may have shorter durations, as they require less attention". The app's 220 ms entrances and 160 ms exits follow it.
  - The strip's glide to the chosen card uses the same curve (`UiMotion.Tween`). A finger on the strip stops the glide at once.
- **Frame rate while something moves.** The app runs at the gesture rate (`RunConfig.gestureFps`, 60) while a motion runs, and at 30 fps otherwise.
  - At 30 fps, a 0.22 s entrance has about 7 frames, which can look stepped. At 60 fps it has about 13.
  - Each motion lasts at most 0.26 s, so the extra frames are a short burst.
- **A resting scale for pressable controls.** Buttons, cards and route options state `scale: 1 1`. Without it, their resting value is "none". In the first version of build 29, the UI test measured the 2D map's instruction card at 0 pt high, most likely a scale transition from "none".

### 4. A quiet 2D screen is drawn less often (`IdleRenderPolicy`)

- **When.** On a 2D screen with no touch, no change on screen and no motion for 2 s, Unity draws only every second frame: 15 drawn frames a second at 30 fps.
- **Back to full rate.** The next touch (registered at pointer-down, before the finger lifts), a new screen or state, or a motion draws every frame again at once.
- **What keeps running.** Input, the session and ARKit still run every frame. Unity's `OnDemandRendering` controls "rendering speed independent from all other subsystems (such as physics, input, or animation)".
- **Never idle:** while the camera feed shows, a finger moves a map, the map recorder is open, a spinner turns (V3, or smart search answering), something animates, or the keyboard is up.
- **The walking dot.** A change that only moved the position does not count as activity. A 2D map watched while walking still saves drawing, and its dot moves on the frames that are drawn.
- **Configuration.** `RunConfig.idleSeconds` (2 s) and `RunConfig.idleRenderInterval` (2; 1 turns it off).

### 5. Relocalisation without a stall, and sooner (`WorldMapPositionSource`)

- **What stalled.** Loading a map did everything in one frame, on the main thread:
  - read the world map file, several megabytes (`File.ReadAllBytes`);
  - read and check the alignment file;
  - fitted the corners to the plan;
  - deserialised the map;
  - gave it to ARKit and reset the session.

  The camera picture froze for that frame, and again for every map the rotation tried.
- **Now: the file work runs in the background.** Reading the map, reading the alignment and coverage files, and fitting the corners run on a worker thread (`Task.Run`). The frame waits for nothing.
  - Unity's manual says: "You can use the JsonUtility API from a background thread".
  - The fit is pure core code.
  - The plan's markers are read on the main thread before the work starts.
- **Only the ARKit part stays on the main thread.** Once the bytes are in memory, the frame deserialises the map, applies it and resets the session.
  - `ARWorldMap` and `ApplyWorldMap` are Unity and ARKit objects. Apple's sample applies a saved map by running the session with it and with tracking reset.
  - Unity documents `ApplyWorldMap` as equivalent to setting that configuration's `initialWorldMap`, without saying whether it resets. So the reset stays.
- **Reading starts earlier.**
  - Reading starts as soon as a map is chosen, even before the AR session is ready.
  - While ARKit matches one map, the rotation's next map is read ahead. If the first map is rejected or its time runs out, the next one is applied without waiting for the disk.
  - Trying the same map again reuses what was read. At most the current map and the next one are kept in memory.
  - When a map is recorded again, its cached copy is dropped.
- **A good match counts after 1 s of normal tracking, not 2 s.** This amends decision record 13.
  - The match check still rejects a pose that lies away from the recorded floor or at an implausible height.
  - So the shorter wait only makes a good match count a second sooner.
  - Watch the session log for "rejected a match" lines in the pilot. If wrong matches get through, set `StableTrackingSeconds` back to 2.

## Consequences

- On 4d, the cards no longer change width with the number of results. The chosen card is always in the middle.
- Every screen change, overlay, fold and press now moves. Each motion lasts 0.1–0.26 s and then nothing runs.
- On 2D screens that are left alone, Unity draws half as many frames.
- Applying a map no longer reads the disk on the frame that shows the camera. The frame that applies the map still deserialises it and resets ARKit's session, which the API requires on the main thread.
- A good relocalisation is used about 1 s sooner. Moving to the next map in the rotation no longer waits for its file.

## References

- Unity 6. `ITransitionAnimations.Start` (value animations on a VisualElement). https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/uielements/experimental/itransitionanimations/start
- Unity. `ValueAnimation<T>`: `Ease`, `OnCompleted`, `Stop`, `autoRecycle`. https://docs.unity3d.com/ScriptReference/UIElements.Experimental.ValueAnimation_1.html
- Google. Material Design (2014 guidelines), Motion: Duration and easing. https://m1.material.io/motion/duration-easing.html
- Unity 6. USS transitions (already cited in decision record 22). https://docs.unity.com/en-us/engine/6000.6/manual/uitoolkits/uielements/uie-uss/properties/uie-transitions
- Unity 6. `OnDemandRendering` and `OnDemandRendering.renderFrameInterval`. https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/rendering/ondemandrendering
- Unity 6.3. JSON serialization ("You can use the JsonUtility API from a background thread"). https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/code-reload-serialization/script-serialization/json-serialization
- Apple. ARKit, "Saving and loading world data". https://developer.apple.com/documentation/arkit/saving-and-loading-world-data
- Unity. ARKit XR Plugin, `ARKitSessionSubsystem.ApplyWorldMap`. https://docs.unity3d.com/Packages/com.unity.xr.arkit@6.2/api/UnityEngine.XR.ARKit.ARKitSessionSubsystem.html
- Apple. App Store Connect Help, "Reduced Motion evaluation criteria". https://developer.apple.com/help/app-store-connect/manage-app-accessibility/reduced-motion-evaluation-criteria
- Apple. UIKit, `UIAccessibility` (`isReduceMotionEnabled`; in C, `UIAccessibilityIsReduceMotionEnabled`). https://developer.apple.com/documentation/uikit/uiaccessibility
