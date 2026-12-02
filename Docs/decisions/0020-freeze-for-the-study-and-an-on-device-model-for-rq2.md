# 20. Freeze for the study, and answer RQ2 with Apple's on-device language model

Date: 2026-12-01
Status: Accepted. Builds on the architecture's MVP boundary and decision record 19.

## Context

The test sessions start on 14 Dec, and the test build freezes on 3–9 Dec. Fury and Claude compared the app with the MVP's Must list, which defines the MVP as the smallest system that answers RQ1, RQ2 and RQ3.

- **RQ1 and RQ3: everything they need is built.**
  - RQ1 uses the two study conditions with the same positioning.
  - RQ3 uses Avoid stairs, the floor changes, and the recovery steps: 1b, Fix position and set on the map.
  - All of these are logged. Build 24 still waits for its iPhone test.
- **RQ2 is missing.** It asks how people read *explained suggestions* and answer *clarifying questions*.
  - The app has only the local keyword search, which in the goal document is RQ2's baseline, not its subject.
  - The real language model is a Must, and so is the venue service that was to hold its key.

Constraints:
- No reusable secret goes into a build or a commit.
- Fury does not want a laptop hosting a server during the study.
- The test phone is an iPhone 16 Pro on iOS 27.2, model J/A (Japan), used in Sweden.
- DeepSeek, which Fury asked about, processes requests in China. The Berlin data protection commissioner called its transfer of EU users' data to China unlawful under GDPR (27 Jun 2025).

## Decision

_Amended in build 30 by decision record 24: the search first asks the model to read the request (the need and what would help), orders the places by that reading, and then decides as below._

1. **Freeze the rest; add only RQ2's search and the study instruments.**
   - **The package download stays the on-device placeholder.** The app ships the building and "installs" it with a progress bar and a saved version (build 24). No RQ measures the download, so participants see the same screens either way. The real venue service download, with checksum checking, is future work.
   - **VLM label proposals are out of scope for now.** They were a Should.
2. **The RQ2 search runs on Apple's on-device model** (Foundation Models, `SystemLanguageModel`), behind the existing `IPlaceSearch` port.
   - **It runs on the phone.** No key, no server, no network, and participants' words never leave the phone.
   - **The answer's structure is guaranteed:** a clarifying question with options, or up to three place IDs, each with a reason. Apple: with guided generation, "the framework provides strong guarantees that the model generates instances of your type".
   - **Only the building's records.** The model receives the catalogue and may return only its IDs. Unknown IDs are dropped, as the architecture's "only from the catalogue" rule requires.
   - **Keyword search stays:** as RQ2's baseline in the offline test list, and as the fallback with a banner when the model is unavailable or slow.
3. **Availability checked first.** Apple: "Model availability depends on whether the device and region supports Apple Intelligence."
   - Apple Intelligence has been available in the EU since iOS 18.4. Swedish arrived in iOS 26.1. The one exception Apple marks is mainland China, and the test phone is not a China model.
   - Build 25 therefore only asks the phone whether the model can run (`OnDeviceModelBridge.swift`, `OnDeviceModel`). It writes the answer to the session log (`model: on-device language model: …`) and to the developer panel. The search adapter follows once that answer is "available".
4. **Plan B, if the phone says no:** the same port with a cloud model through an OpenAI-style API.
   - The key is typed into the developer panel on the test phone and kept in the Keychain, never in the build.
   - The provider must be acceptable for an EU study.
5. **Build pipeline.** Foundation Models needs the iOS 26 SDK.
   - The GitHub workflow moves to `macos-26` and the newest Xcode on the host, and checks the SDK first (`Docs/ios-build-runners.md`).
   - The framework is linked weakly, so the app's minimum stays iOS 15.
6. **The study's RQ2 tasks are described needs, not place names.** Fury's example is "I need a document printed now or my document is gone, I need a new one", which should lead to the printer on floor 3.
   - The cable case from the blueprint stays, once Fury labels where cables are.
   - The model handles any need the catalogue's facts cover, so the catalogue's descriptions matter.

## Consequences

- RQ2 can be studied without a server, a key or personal data leaving the phone. The cost is a smaller model than a cloud model. The offline test list, scored against keyword search on the phone, shows whether it is good enough.
- Building needs Xcode 26 or newer, which the old `macos-15` set-up with Xcode 16.4 cannot provide. If Unity's export does not build with the new Xcode, build 25 shows it before the search is written.
- The architecture's venue service is reduced to future work. The report says so.

## References

- Apple. *Foundation Models*. https://developer.apple.com/documentation/foundationmodels
- Apple. `SystemLanguageModel`. https://developer.apple.com/documentation/foundationmodels/systemlanguagemodel
- Apple Newsroom (Feb 2025). Apple Intelligence expands to more languages and regions in April (the EU with iOS 18.4). https://www.apple.com/newsroom/2025/02/apple-intelligence-expands-to-more-languages-and-regions-in-april/
- 9to5Mac (11 Nov 2025). iOS 26.1 brings Apple Intelligence to these eight new languages (Swedish among them). https://9to5mac.com/2025/11/11/ios-26-1-brings-apple-intelligence-to-these-eight-new-languages/
- Apple. iOS feature availability (Apple Intelligence; "not available in China mainland"). https://www.apple.com/ios/feature-availability/
- Berliner Beauftragte für Datenschutz und Informationsfreiheit (27 Jun 2025). Press release on DeepSeek. https://www.datenschutz-berlin.de/fileadmin/user_upload/pdf/pressemitteilungen/2025/20250627-BlnBDI-Press-Release_DeepSeek.pdf
- GitHub changelog (26 Feb 2026). macOS 26 is now generally available for GitHub-hosted runners. https://github.blog/changelog/2026-02-26-macos-26-is-now-generally-available-for-github-hosted-runners/
