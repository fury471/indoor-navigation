# 18. Straighten the route, guide by manoeuvres, name the doors, and finish the blueprint's remaining screens

Date: 2026-11-28
Status: Accepted. Builds on decision records 11, 12, 16 and 17.

## Context

Fury tested build 22 on the iPhone 16 Pro (28 Nov) and sent four screenshots. He had also finished labelling the plans on the "IKDC plan labels" page (walls, door symbols, guard rails, a printer, and names for the doors Fix position offers).

1. **The route bent where it should not.**
   - In the floor 3 lift lobby, the AR track went straight, then turned sharply left.
   - In the floor 3 corridor to room 308, it wove towards the right wall and back.
   - In the VR lab, it went sideways and hooked back. The minimap showed a short stub sideways from the dot.
   - Causes, checked on package 1.6.2 offline:
     - Junctions placed by hand are not in line. Corridor centring (decision record 17) moves some and leaves others, so a chain of them weaves.
     - Every junction on the route is a bend, even where the corridor runs straight.
     - The line from the user went to their place on the route (build 22's lead-in) and only then along it. When the route's first leg ran sideways, so did the drawing.
2. **The instruction card was unfinished.** It said "Walk to the next turn · In 6 m" with the same arrow for every step. The blueprint (pages 7 and 15) asks for the manoeuvre as the title ("Turn right"), the distance and what to pass as the detail ("In 20 m, through the open door"), an icon that matches the manoeuvre, and the text steps (5c) from the same list.
3. **The door list for Fix position was messy.** Doors were called d1, d2 and so on. The same doorway showed twice when two maps held it. Old test maps on the phone added more.
4. **The rest of the blueprint.** Screens 0, 0b, 1b, 1c, 4d, 6, 6b, B4, E2, F's toast, G's photo, H and V3b were not built (`Docs/blueprint-refinement.md`, "Remaining blueprint work"). Fury asked for a minimum viable product without the language model, and for every remaining screen.

Fury's standing rule applies: nothing hard-coded or coupled; methods from published work; light and efficient.

## Decision

1. **Straighten the planned route** (`RouteSmoothing.Straighten`, once per plan).
   - A run of plain junctions is replaced by one straight line wherever that line crosses no wall. This is path post-smoothing (Botea, Müller and Schaeffer 2004). Daniel et al. (2010) compare it with any-angle planning.
   - A shortcut must also stay as far from the walls as the legs it replaces, up to `NavigationTuning.SmoothingClearanceMetres` (0.75 m, a chosen value). So a route in the middle of a corridor stays there (decision record 17), and corners are not cut close.
   - Doors, stairs, lifts, places and the user's own start are never dropped.
   - On package 1.6.2:
     - From the floor 3 lifts to room 308, the route goes from 11 nodes to 4.
     - From the VR lab to room 308, it goes from 22 nodes to 13.
     - The weave along the floor 3 corridor is gone.
     - The lobby keeps one small bend, where a straight line would pass within 0.6 m of the stairwell's guard rail.
2. **Join the user straight to where they are going** (`RouteProgress.Join`, every frame, the same for the 2D map and the camera view).
   - When the user can see the next node, the drawing runs from their feet to the farthest node ahead that they can walk to in a line, under the same clearance rule.
   - Otherwise it uses build 22's short line to their place on the route. Through a wall, the drawing starts on the route.
   - The progress and the off-route check still use the user's place on the route (decision record 17). Only the drawing changes.
3. **Guide by manoeuvres** (`Manoeuvres.Of`, with the route).
   - Route directions name the decision points and what to do at each (Allen 2000; Daniel and Denis 2004). So only these become steps:
     - a change of direction;
     - a door;
     - a floor change, one step for the whole ride;
     - the arrival.
   - Turns use the categories people use: straight, slight, left/right and sharp (Klippel et al. 2004). The limits are chosen values, kept as constants: under 25° straight on, up to 60° slight, up to 135° a turn, up to 165° sharp, beyond that turn around.
   - A door within 3 m after a turn, or before the arrival, joins that step ("Turn right · In 30 m, through the door").
   - The card shows the next step's title and icon (new arrow icons for each turn, a door, stairs up and down, the lift, the pin). The distance is measured along the route. It reads "Now" under 2 m, then whole metres to 10 m, then to the nearest 5 m, and past 50 m to the nearest 10 m, since the position itself errs by about a metre.
   - The text steps (5c) list the same steps.
   - The camera view stands a bent arrow at the next turn while it is within 15 m and in sight (blueprint A).
4. **Door names from the package** (package 1.6.2, `AreaInfo.Doors`, `DoorList.FromArea`, `DoorList.Distinct`).
   - Each map's door carries the name Fury gave its doorway, whether it opens into a room, and whether to offer it.
   - Fix position offers only the package's maps, which share one plan. Labels saved on the phone fill in names the package lacks.
   - A doorway in several maps is offered once: the same floor, the same side, both corners within 0.3 m.
   - IKDC now offers 15 named doors, down from 17 entries with d1 to d3 names. Old test maps on the phone, which have their own frames, are no longer listed.
5. **Package 1.6.2** (`tools/apply_labels_162.py`). Everything Fury labelled up to 28 Nov:
   - **Walls:**
     - Floor 2: 18 lines removed, 44 walls added.
     - Floor 3: 55 lines removed, 52 walls added.
     - The door symbols he drew, on 7 doors on floor 2 and 9 on floor 3.
   - **The floor 3 printer**, as a place by room 308.
   - **The door names.**
   - **Links where the new walls block the old ones.** Each is replaced by the shortest way through the free space: Dijkstra on a 0.1 m grid, 0.3 m from walls, pulled straight between its corners. This covers the WC north, room 294, and stairs S1 on floors 2 and 3.
   - **Stairs S1.** Fury's guard rails ring the stairwell on floors 2 and 3, so the stairs node there is moved to the nearest spot outside the rail. That is 1.3 m on floor 2 and 2.2 m on floor 3, on different sides. **Check on site** where the stairs are entered on each floor.
   - **The lifts.** Lift shafts stack, so the lift nodes stay where floors 1 and 3 have them. Floor 2's pins and drawn lift fronts are 0.5–0.8 m north of floors 1 and 3. The lift door legs on floor 2 cross the drawn lift front by that much. **Check on site.**
6. **The remaining screens**, each from the session, none with a service it does not have:
   - **0 Welcome.** First start only, with the three numbered steps and camera privacy note.
   - **0b Camera access off.** Checked natively on iOS with `AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo` (`IndoorNavigationBridge.mm`, `AVFoundation.framework` in `ConfigureMotionUsage.cs`) rather than `Application.HasUserAuthorization(UserAuthorization.WebCam)`, which returned `false` on stripped IL2CPP builds without the WebCam module and ran before Screen 1. ARKit prompts when Screen 1 starts; `IPositionSource.CameraChanged` updates the session immediately if permission changes in Settings. Open Settings, or continue without the camera: 1c accepts a single tap (direction optional), AR tilt-switching and the first-start AR tip stay off, and the dot stays where it is put.
   - **1b Can't recognise this room yet.** The reminder screen says so plainly, with door fixes and setting the position on the map.
   - **1c Set your position on the map.**
     - With the camera on, the user taps where they stand, then a spot ahead; with the camera off, one tap is enough (or a second tap for direction).
     - With the phone held upright that way, one point and one heading fix the alignment (`PlanAlignment.FromPose`).
     - The floor height comes from the floor plane under the phone, or 1.3 m below the camera.
     - Tracking carries on from there when the camera is on. Also reachable directly from F3 during navigation.
   - **4d / 6 / 6b, and 5b.** The current places as pins on one floor at a time (`Show on map` returns to the list; `Choose on map` returns to Screen 2; `Back` from Preview restores the map when picked from a pin). A tap shows the details with Route here and Report wrong information. On 5b (no step-free route), `Show step-free places` offers step-free places of the same type.
   - **B4, E2, F, G and H toasts.** These are short notices for 4 s (`SessionNotice`). "Position found" shows only after a loss of at least 2 s, so a tracking flicker gives no toast.
   - **G** shows the place's photo when the package has one (`Place.Photo`, read only inside the package folder). Otherwise it shows the map, as before.
   - **H Report a problem.** A category and a few words, kept in the session log on the phone. No server receives it.
   - **V3b.** When the update check or the download fails before anything was loaded, the version already on the phone is offered.
   - The clarifying question (3) and the description search (3b) keep the local catalogue search. The language model is left for later.

## Consequences

- Routes have far fewer bends, and each remaining bend is a real one. The cost is a few hundred segment-to-wall distances when a route is planned, and a few dozen per frame for the join.
- Where the plan's walls are missing or wrong, a straight line may skip a corner the walker cannot cut. The clearance rule limits this to lines no closer to a drawn wall than the original route.
- The card and the text steps name real manoeuvres. The thresholds are chosen values, not measured ones.
- Fix position lists one entry per doorway, with Fury's names.
- 1c is rougher than a door fix: the tap and the arrow err by about a metre and some degrees. Wall correction (decision record 17) then pulls the plan into register while walking.
- Without the camera, the app is a map with a hand-set dot. It does not track.
- Reports stay on the phone in the session log.
- Open checks on site:
  - where stairs S1 is entered on floors 2 and 3;
  - floor 2's lift fronts against floors 1 and 3.

## References

- Botea, A., Müller, M. and Schaeffer, J. (2004). Near optimal hierarchical path-finding. *Journal of Game Development*, 1(1), 1–22.
- Daniel, K., Nash, A., Koenig, S. and Felner, A. (2010). Theta*: Any-angle path planning on grids. *Journal of Artificial Intelligence Research*, 39, 533–579. doi:10.1613/jair.2994
- Allen, G. L. (2000). Principles and practices for communicating route knowledge. *Applied Cognitive Psychology*, 14(4), 333–359.
- Daniel, M.-P. and Denis, M. (2004). The production of route directions: investigating conditions that favour conciseness in spatial discourse. *Applied Cognitive Psychology*, 18(1), 57–75. doi:10.1002/acp.941
- Klippel, A., Dewey, C., Knauff, M., Richter, K.-F., Montello, D. R., Freksa, C. and Loeliger, E.-A. (2004). Direction concepts in wayfinding assistance systems. In J. Baus, C. Kray and R. Porzel (eds.), *Workshop on Artificial Intelligence in Mobile Systems (AIMS'04)*, 1–8. SFB 378 Memo 84, Saarbrücken.
- Apple Inc. `AVCaptureDevice.authorizationStatusForMediaType:` (AVFoundation, camera access on iOS). https://developer.apple.com/documentation/avfoundation/avcapturedevice/authorizationstatus(for:)
- Dijkstra, E. W. (1959), already cited in `RoutePlanner`: the grid search that links new places in the package tool.
