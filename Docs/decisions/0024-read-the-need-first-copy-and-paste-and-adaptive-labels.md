# 24. Read the need first, copy and paste, and labels that fit their text

Date: 2026-12-02
Status: Accepted. Build 30 (`final-012`), a fix build on top of build 29 (ff6be2e, decision record 23). Amends decision record 20's search. The RQ2 search now has two steps.

## Context

Fury tested `final-011` and reported five problems:

1. **The search misread a situation.**
   - **What happened.** "My phone is dead" was read as **"Print a document"** and answered with the printer on floor 3. The right answer is the Type-C cables and power adapters in the VR lab's vault.
   - **What Fury asked.** Fix it without hardcoding: the on-device model must understand and handle it.
   - **Why it happened.** Build 26–29's instructions said "need: … such as Print a document", and the model copied that example as the need for an unrelated request.
     - A prompt's examples are known to pull a model's answers towards them. Zhao et al. (2021) show few-shot results swinging with the examples and their order, as the model favours answers near the end of the prompt or common in its training.
     - The request also shares no word with the right place. Nothing in "My phone is dead" says *charger*, *cable* or *power*.
     - The vault's items stand at the end of the 27-place list. Models use information in the middle of a long context worse than at its start (Liu et al. 2024).
2. **No copy and paste in the search box.** The fields edit inline with the keyboard's own input hidden (build 27), so iOS's edit menu never appears.
3. **Shared-pin chips (4d and 6).**
   - The "3 places here" row started at the screen's edge.
   - The card under it, "Choose one of the places above.", looked like a text box.
4. **The first fold jumped.** The first time "More ways to find you" opened, it appeared at once instead of growing. Later openings were smooth.
5. **The AR pin's label ran out of its capsule** ("Type-C cables and power adapters · 8 m"). Fury: UI should adapt to its content, not use fixed sizes.

## Decision

### 1. The search reads the request first (`RequestReading`, `PlaceRelevance`)

The model now answers in two steps.

1. **Reading.** The model sees only the request (and the answer to a question, if there was one) and writes:
   - `need`: two to six words for what the visitor needs;
   - `helps`: two to six kinds of things, services or places that would meet it.

   The instructions give no example to copy. They ask the model to "think about the situation behind the request, not only its words".
   - **The schema orders the reasoning.** Apple: "The model generates Generable properties in the order they're declared", so the need comes first and the helpful things follow from it.
   - **For "My phone is dead"** we expect a reading like "Charge a phone" with charger, power adapter and USB-C cable. The phone has to confirm this (see Consequences).
   - **Why it works.** This is query expansion by prompting a language model. Jagerman et al. (2023) find that LLM-generated expansions beat classic expansion and that chain-of-thought prompts help most. Query2doc (Wang et al. 2023) improves BM25 by 3–15 % with generated text.
2. **Ordering.** The places are ordered by how many words they share with the request, the need and the helpful things. Each place counts with its name, type, keywords and recorded facts.
   - The measure is a plain word overlap with a light plural stem, the same for every place and every request. No place or need is named in the code.
   - Places that share no word keep their catalogue order after the others, so the model still sees every place.
   - Matching places now stand at the start of the list, where the model uses information best (Liu et al. 2024).
3. **Decision.** The model decides as before (suggest, ask or none, with catalogue IDs only), with two new lines before the places: "What the visitor needs" and "Things that would help".
   - Each place's line now also gives its other names from the catalogue's keywords, such as "also called print, copier, skrivare, scan". The labelling tool's generic type "place" is left out because it says nothing.
   - The need is no longer illustrated with an example.

**Time.**
- Both steps share the architecture's "about 10 s" before keyword search answers instead.
- The reading gets up to 3 s. A reading that fails, can't be read or comes late is skipped, and the search goes on as in build 29.
- Both steps' sessions are prewarmed when screen 2 opens.
- The session log shows the reading ("model: read: {…}").

**Checking it.** The RQ2 test list gains "My phone is dead" and its Swedish form "Min mobil har dött". Both expect the cables and power adapters.

### 2. An edit menu in every text field (`TextEditMenu`)

- **Opening it.** A long press (0.45 s, moving less than 10 pt) on any text field opens a dark capsule of actions above the field. Near the top of the screen it opens below. This copies iOS's edit menu. Apple: `UIEditMenuInteraction` "displays a menu with edit actions, such as Copy, Cut, Paste, Select, and Select All, above or below the selection".
- **What it offers:**
  - **Paste** when the clipboard holds text;
  - **Select all** when there is text not yet selected (the menu then reopens with Copy and Cut);
  - **Copy** and **Cut** for the selection, or **Copy all** and **Cut all** when nothing is selected, since text cannot be selected by dragging here.
- **Closing it.** Any other touch, typing, or the field losing focus.
- **The keyboard stays up.** The menu is a child of the field, and its buttons take no focus. The keyboard guard leaves it alone.
- **Text and caret stay in step.** Pasting or cutting sets the text and caret on both the field and iOS's keyboard (`TouchScreenKeyboard.text`, `selection`), so the keyboard does not write the old text back.
- **The clipboard** is iOS's general pasteboard through the native bridge.
  - Checking whether it holds text (`hasStrings`) does not notify the user (Apple, UIPasteboard).
  - Reading it may show iOS's "Allow Paste" question. The system notifies the user when an app reads pasteboard content "without user intent", which it establishes from system controls such as its own edit menu. Ours is the app's own.

### 3. Shared-pin chips, and hints that are not cards

- **Margins.** The chip row and its title start at the screen's 16 pt margin.
  - Build 28's rule reached the row's content through a child chain (view > viewport > content) that did not match on the phone. A descendant selector replaces it.
  - The same fix applies to 4d's card strip and screen 1's scroll view.
- **While the chips wait for a choice:**
  - there is no card under them;
  - the row's title says "3 places here · choose one";
  - once a chip is chosen, its card appears.
- **Hints are text, not cards.** With no place chosen, 6's hint ("Tap a pin to see the place", or "No places on this floor") is muted text on the background, with no surface or border, so it cannot be mistaken for a field.

### 4. The fold opens smoothly the first time (`UiMotion.Expand`)

- **Why it jumped.** Build 29 read the fold's height on the next scheduler tick, which can run before the panel's layout pass in the same frame. The first time, the fold had never been laid out, so its height was 0 and it skipped the animation.
- **Now it waits for the layout.** It measures on the layout pass's `GeometryChangedEvent`. If the fold's rectangle did not change (the same size as last time), a short poll reads the height it already has (at least 64 ms, at most 192 ms).

### 5. Labels sized by their text

- **The AR pin** is as wide as its label, up to 72 % of the screen. Its position is the target's point, and `translate: -50% 0` centres it there. A long name wraps inside the capsule. The fixed 180 pt width and the 90 pt offset are gone.
- **The 2D map's room and amenity labels** were placed from an estimate (0.6 × font size per character). They are now measured with the label's own font and size (`TextElement.MeasureTextSize`, "the size needed to display a text string based on element style values such as font, font-size, word-wrap") once their style is known. The estimate stays only for the first frame.
- **The 3D view's destination name** is as wide as the name, up to 60 % of the view (it was a fixed 160 pt). It is centred by its measured width.

## Consequences

- **Search speed.** A model search takes one more short model call, at most 3 s and usually less. The phone must confirm both the reading and the time with the RQ2 test list.
- **RQ2's measures** now cover the two-step search. The reading is in the session log for analysis.
- **Pasting** may ask the visitor to allow it once per source, which is iOS's own question.
- **Tests:**
  - core tests for the reading, the ordering and the prompt (6);
  - adapter tests for the two steps, a failed reading and prewarming (3);
  - the UI test copies and pastes through the menu and photographs it ("edit-menu").

## References

- Zhao, T. Z., Wallace, E., Feng, S., Klein, D., & Singh, S. (2021). Calibrate before use: Improving few-shot performance of language models. *ICML 2021*, PMLR 139. https://proceedings.mlr.press/v139/zhao21c.html
- Liu, N. F., Lin, K., Hewitt, J., Paranjape, A., Bevilacqua, M., Petroni, F., & Liang, P. (2024). Lost in the middle: How language models use long contexts. *TACL*, 12, 157–173. https://aclanthology.org/2024.tacl-1.9/
- Jagerman, R., Zhuang, H., Qin, Z., Wang, X., & Bendersky, M. (2023). Query expansion by prompting large language models. arXiv:2305.03653. https://arxiv.org/abs/2305.03653
- Wang, L., Yang, N., & Wei, F. (2023). Query2doc: Query expansion with large language models. *EMNLP 2023*, 9414–9423. https://aclanthology.org/2023.emnlp-main.585
- Apple. Generating Swift data structures with guided generation ("The model generates Generable properties in the order they're declared"). https://developer.apple.com/documentation/foundationmodels/generating-swift-data-structures-with-guided-generation
- Apple. UIKit, UIPasteboard (user notification without user intent; hasStrings; UIEditMenuInteraction). https://developer.apple.com/documentation/uikit/uipasteboard
- Unity 6. TouchScreenKeyboard.selection. https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/touchscreenkeyboard/selection
- Unity 6. TextElement.MeasureTextSize. https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/uielements/textelement/measuretextsize
