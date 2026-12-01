# 21. Understanding the request, route options, and items on the map

Date: 2026-12-01
Status: Accepted. Builds on decision record 20 (the on-device model for RQ2) and the blueprint's pages 4–5 ("Understanding the request").

## Context

Fury tested build 25 (final-007) on the iPhone 16 Pro. The phone reports the on-device model as available, for English and for Swedish. His feedback listed eight items:

1. Screen 0 should open on every start, not only the first time.
2. The model is available, so the search can be built.
3. The building chip on screen 1 should go back to V1.
4. The 3D miniature flashes purple when it opens.
5. The fold arrow on screen 1 points the wrong way, and the "Start at a door or room" button has no bottom line.
6. The preview should offer more than one route, as Google Maps does. The chosen route turns active, and Avoid stairs removes every route with stairs.
7. He wants to label things visitors look for (cables, Meta Quest headsets), and where each staircase is entered, up or down.
8. The blueprint's "Understanding the request" should be finished: complete and correct, with no missing logic.

## Decision

### 1. Quick fixes (items 1, 3, 4, 5)

- **Screen 0 on every start.** The "seen it" flag is gone, and `RunConfig.rememberBuilding` is off, so every start is 0, then V1, V2, V3.
- **The building chip on screen 1 is a button** labelled "Change", which goes back to V1. The statechart gains Locating + ChangeBuilding → ChoosingBuilding. The chip is disabled while the position is being found again during a visit.
- **No purple flash.** When the miniature's render texture is created, it is cleared to the background colour and drawn at once. A new texture holds undefined pixels until it is first drawn.
- **Fold arrow:** points up when folded and down when open. The fold's content has room for its last button's border.

### 2. Understanding the request (items 2, 8)

The search follows the architecture's "LLM answers only from the catalogue" rule. The model's answer is checked against the catalogue before any screen shows it.

**What the model sees.**
- Each routable place, with numbered facts copied word for word from the catalogue: its description, where exactly (hint), how to get or use it (`rules`, new in this build), and what it is in ("In 308 Datorsal").
- With Avoid stairs on, only places with a step-free route.

**What it may answer** (guided generation, `DynamicGenerationSchema`):
- `suggest`: up to three place IDs, each with the IDs of its own facts that show why;
- `ask`: one question, a one-line reason, and two or three answers, each leading to places;
- `none`: up to two things to search for instead.
- It always gives `need`: two to five words naming the need as understood.
- The schema allows only catalogue IDs. `ModelReply.ToAnswer` checks them again:
  - unknown places and other places' facts are dropped;
  - a place cited with no valid fact gets its first fact.

**The blueprint's rules, each enforced in code, not left to the model:**
- **Show why** (Amershi et al. 2019, G11 "Make clear why the system did what it did"). Every suggestion lists the recorded facts it matches. The card shows them with ticks and the record's check date.
- **Ask only when it matters** (G10 "Scope services when in doubt"). There is at most one question.
  - A question is kept only if at least two answers lead to *different* places. Otherwise its places become suggestions.
  - After the visitor answers, no second question: one is turned into "show every place the answers lead to".
- **"Not sure, show both" is always offered.** It shows every place the answers lead to, at once, without asking the model again.
- **A typed detail counts as an answer.** The visitor can type it instead of tapping an option.
- **Name the need, and let the visitor widen it.** Screen 4 shows the need as a chip. Removing it searches again for every place that could fit, and adds them to the list.
- **Refine search** reopens the question if there was one, and otherwise the request, with the words kept.
- **Nothing matches (4b)** names the need ("Nothing in this building's records matches “Gym”"). It offers the model's try-instead words, or else the catalogue's most common types.
- **Fallback.** If the model is unavailable, gives no answer within 10 s (the architecture's "about 10 s"), fails, or answers in an unreadable form, keyword search answers instead. Screen 4 then shows the keyword-search banner.
- **Prewarm.** The model is loaded when screen 2 opens (Apple: `prewarm(promptPrefix:)` "loads the resources required for this session into memory ahead of a request").

**Logged for RQ2:**
- each request, answer and question with its options;
- the decision and the time it took;
- the need, the places and their facts;
- whether keyword search answered, and why;
- which suggestion was chosen, by rank, from the list or the map.

### 3. Route options (item 6)

Screen 5 lists up to three routes, fastest first, each with its name, what sets it apart and its time ("Via Stairs S1 · Fastest · Uses stairs · 1 min · 42 m"). The map draws the other routes in grey, each with a time tag. Tapping a row, a grey line or a tag chooses that route, and it turns active in the route colour.

**How the options are found** (`RouteAlternatives`):
- **By staircase or lift bank.** Indoors, the real choice between floors is often which stairs or lift. The best route that changes floor only by each staircase or lift bank is a candidate. Lifts side by side (within 4 m) are one bank.
- **The step-free route is always offered** when the fastest uses stairs, whatever its length. Avoid stairs therefore never hides the only way someone can take. With Avoid stairs on, every option is step-free, and the routes with stairs are gone. With no step-free route, 5b shows as before.
- **Other ways on one floor** come from the penalty method (Bader et al. 2011): the edges of the routes found so far cost more, and the shortest route is found again.
- **Filters.** A candidate is kept only with bounded stretch and limited sharing (Abraham et al. 2013):
  - its cost is at most 1.5 × the fastest's;
  - it shares at most 80 % of the shorter route's walked metres with any option already kept;
  - between floors, at most one option per staircase or lift bank.

  Abraham et al. used ε = 25 % on the detour for road networks. Indoor routes are tens of metres, so 1.5 on the whole route is the starting value, to check in the pilot. Their third condition, local optimality, is left out: each candidate is already a shortest route under its own rule. All values are in `RouteChoiceSettings`, not in the code.
- **The choice stays.** When the route is planned again from a new position (moving while previewing, Start, leaving the route), the new option most like the chosen one is chosen: the same stairs or lift first, then the most shared metres.
  - Choosing a new destination resets to the fastest.
  - Changing Avoid stairs also resets to the fastest, because it makes a new set of options.
- **Logged:** the options ("*fastest 42 m stairs; stepfree 60 m lift"), and each choice ("chose option 2 of 2 | stepfree | 60 m").

### 4. Items and stairs entries on the map (item 7)

The "IKDC plan labels" page gains two pin types:
- **Place or item** (cables, Meta Quest, a printer). The pin records:
  - the name visitors search for;
  - what is there, in a visitor's words;
  - where exactly;
  - how to get or use it;
  - other words people may use.

  Notes for the team stay in a separate box the app never shows.
- **Stairs entry.** Where a flight is entered, and whether it leads up, down or both, for one of the app's staircases.

`apply_labels_170.py` turns the labels into a package:
- **Place or item:** a catalogue entry with a route to the pin. A pin inside a room the catalogue lists gets that room as its parent.
- **Stairs entry:** floor N's "up" entries are linked to floor N+1's "down" entries, in place of the old single link. A route then enters and leaves the stairs where people really do.

**Package 1.7.0** is built from today's labels. It has no new items yet, but its descriptions are visitor-facing:
- authoring notes such as "(Fury, 21 Nov 2026)" or "from the floor 2 screen plan" move to `note`, which the app does not read;
- screen 4 shows facts as reasons, and those notes are not facts for a visitor.

When Fury has labelled items and stairs entries, the same tool builds the next package.

## Consequences

- The search's rules hold whatever the model answers, and the core tests check them without a phone (`SearchReplyTests`, `AppSessionTests`). The model's quality can only be judged on the phone: the offline test list, scored against keyword search, is the next study tool.
- The preview may show two or three routes where it showed one. On a single floor in the IKDC graph, alternatives are rare, because the corridors seldom form loops. Between floors, the stairs and the lift are usually the two options.
- With stairs entries, a staircase over three floors becomes one flight per pair of floors in the graph. The app treats flights entered within 4 m of each other on the same floor as one staircase.

## References

- Abraham, I., Delling, D., Goldberg, A. V., & Werneck, R. F. (2013). Alternative routes in road networks. *ACM Journal of Experimental Algorithmics*, 18. https://doi.org/10.1145/2444016.2444019
- Bader, R., Dees, J., Geisberger, R., & Sanders, P. (2011). Alternative route graphs in road networks. In *Theory and Practice of Algorithms in (Computer) Systems (TAPAS 2011)*, LNCS 6595. Springer. https://ae.iti.kit.edu/english/1805.php
- Amershi, S., Weld, D., Vorvoreanu, M., et al. (2019). Guidelines for human-AI interaction. *Proceedings of CHI 2019*, 1–13. https://doi.org/10.1145/3290605.3300233
- Lewis, P., Perez, E., Piktus, A., et al. (2020). Retrieval-augmented generation for knowledge-intensive NLP tasks. *NeurIPS 2020*. https://papers.nips.cc/paper/2020/hash/6b493230205f780e1bc26945df7481e5-Abstract.html
- Apple. `DynamicGenerationSchema`. https://developer.apple.com/documentation/foundationmodels/dynamicgenerationschema
- Apple. `LanguageModelSession.prewarm(promptPrefix:)`. https://developer.apple.com/documentation/foundationmodels/languagemodelsession/prewarm(promptprefix:)
