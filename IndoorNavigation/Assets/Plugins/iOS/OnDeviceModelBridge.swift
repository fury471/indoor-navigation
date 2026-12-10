import Foundation
#if canImport(FoundationModels)
import FoundationModels
#endif

// Project-specific probe of Apple's on-device language model (build 25, the RQ2 search).
// https://developer.apple.com/documentation/foundationmodels/systemlanguagemodel
// "Before you use the model, you need to verify its availability. Model availability depends on
// whether the device and region supports Apple Intelligence."
//
// Returns a new C string (strdup, so the IL2CPP marshaller frees it) of the form
//  "available; English yes; Swedish yes"
//  "unavailable: <reason>"   (deviceNotEligible, appleIntelligenceNotEnabled, modelNotReady, ...)
//  "needs iOS 26"            (the framework is missing on this iOS)
//  "not in this build"       (built with an Xcode whose iOS SDK has no Foundation Models)

@_cdecl("INModel_Availability")
public func INModel_Availability() -> UnsafeMutablePointer<CChar>? {
#if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        let model = SystemLanguageModel.default
        switch model.availability {
        case .available:
            var line = "available"
            if #available(iOS 27.0, *) {
                let english = model.supportsLocale(Locale(identifier: "en_GB")) ? "yes" : "no"
                let swedish = model.supportsLocale(Locale(identifier: "sv_SE")) ? "yes" : "no"
                line += "; English \(english); Swedish \(swedish)"
            }
            return strdup(line)
        case .unavailable(let reason):
            return strdup("unavailable: \(reason)")
        @unknown default:
            return strdup("unknown state")
        }
    }
    return strdup("needs iOS 26")
#else
    return strdup("not in this build")
#endif
}

// ---------------------------------------------------------------------------------------------
// Build 26: the RQ2 search (decision record 20). C# sends the instructions, the prompt (request and
// places with numbered facts), the allowed place IDs and fact IDs, and whether a question is allowed.
// The reply is generated with guided generation against a schema built here, so place IDs and fact
// IDs can only be ones from the catalogue (Apple: "constrained sampling prevents the model from
// producing malformed output"). The answer goes back as JSON through the callback, on whatever
// thread the task ends; C# hands it to the main thread.
// ---------------------------------------------------------------------------------------------

public typealias INModelAnswer = @convention(c) (Int32, UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void

#if canImport(FoundationModels)
@available(iOS 26.0, *)
@MainActor
private enum OnDeviceSearch {
    // Sessions made ahead by prewarm, one per set of instructions (build 30: the reading step and the
    // decision step), each used by the next request with those instructions; a request gets a fresh one
    // otherwise, so no earlier search leaks into the next. Only touched on the main actor.
    static var ready: [String: LanguageModelSession] = [:]

    // Build 34: each request's task, by request id, so C# can cancel one it no longer waits for. Before, a request
    // that passed the 10 s limit kept generating: it heated the phone and held up the next request, which then
    // timed out too (session logs of 10 Dec, 18:59-19:07). Cancelling the task stops the generation.
    static var running: [Int32: Task<Void, Never>] = [:]

    static func start(_ requestId: Int32, _ work: @escaping @MainActor () async -> Void) {
        let task = Task { @MainActor in
            await work()
            running[requestId] = nil
        }
        running[requestId] = task
    }

    static func session(for instructions: String) -> LanguageModelSession {
        if let s = ready.removeValue(forKey: instructions) {
            return s
        }
        return LanguageModelSession(instructions: instructions)
    }

    static func prewarm(_ instructions: String) {
        if ready[instructions] != nil { return }
        let s = LanguageModelSession(instructions: instructions)
        if #available(iOS 26.4, *) {
            s.prewarm(promptPrefix: nil)
        }
        ready[instructions] = s
    }

    // Build 30: the reading step's schema. Apple: "The model generates Generable properties in the
    // order they're declared", so the need is written first and the helpful things follow from it.
    static func readingSchema() throws -> GenerationSchema {
        let text = DynamicGenerationSchema(type: String.self, guides: [])
        let reading = DynamicGenerationSchema(name: "RequestReading", description: "What the visitor is looking to find, borrow or use", properties: [
            DynamicGenerationSchema.Property(name: "need", description: "Two to six words for what item, equipment, service or space the visitor wants, and its purpose", schema: text, isOptional: false),
            DynamicGenerationSchema.Property(name: "helps", description: "Concrete kinds of equipment, items, services or rooms that would meet that need",
                schema: DynamicGenerationSchema(arrayOf: text, minimumElements: 1, maximumElements: 6),
                isOptional: false),
        ])
        return try GenerationSchema(root: reading, dependencies: [])
    }

    static func read(instructions: String, prompt: String) async throws -> String {
        let schema = try readingSchema()
        let s = session(for: instructions)
        let response = try await s.respond(to: prompt, schema: schema, includeSchemaInPrompt: true, options: GenerationOptions(temperature: 0.2))
        return response.content.jsonString
    }

    static func schema(placeIds: [String], factIds: [String], allowQuestion: Bool) throws -> GenerationSchema {
        let text = DynamicGenerationSchema(type: String.self, guides: [])
        let place = DynamicGenerationSchema(name: "PlaceId", description: "The ID of a place in the list", anyOf: placeIds)
        let fact = DynamicGenerationSchema(name: "FactId", description: "The ID of a fact of the chosen place", anyOf: factIds)
        let decision = DynamicGenerationSchema(
            name: "Decision",
            description: "suggest, ask or none",
            anyOf: allowQuestion ? ["suggest", "ask", "none"] : ["suggest", "none"])
        let option = DynamicGenerationSchema(name: "Option", description: "One short answer to the question", properties: [
            DynamicGenerationSchema.Property(name: "label", description: "The answer, two to five words", schema: text, isOptional: false),
            DynamicGenerationSchema.Property(name: "places", description: "The places this answer leads to",
                schema: DynamicGenerationSchema(arrayOf: DynamicGenerationSchema(referenceTo: "PlaceId"), minimumElements: 1, maximumElements: 3),
                isOptional: false),
        ])
        let pick = DynamicGenerationSchema(name: "Pick", description: "A suggested place and the facts that show why", properties: [
            DynamicGenerationSchema.Property(name: "place", description: "The place", schema: DynamicGenerationSchema(referenceTo: "PlaceId"), isOptional: false),
            DynamicGenerationSchema.Property(name: "facts", description: "One or two facts of this place that show why it fits",
                schema: DynamicGenerationSchema(arrayOf: DynamicGenerationSchema(referenceTo: "FactId"), minimumElements: 1, maximumElements: 2),
                isOptional: false),
        ])
        // Build 34: build 33's "candidates" and "choice" are gone again. They made every answer longer, the model
        // still did not ask, and the app now asks "an item or a room?" itself (Clarification).
        let properties: [DynamicGenerationSchema.Property] = [
            DynamicGenerationSchema.Property(name: "need", description: "Two to five words for what the visitor needs", schema: text, isOptional: false),
            DynamicGenerationSchema.Property(name: "decision", description: "suggest, ask or none", schema: DynamicGenerationSchema(referenceTo: "Decision"), isOptional: false),
            DynamicGenerationSchema.Property(name: "question", description: "The one question when asking, else empty", schema: text, isOptional: false),
            DynamicGenerationSchema.Property(name: "questionReason", description: "Why the question matters, one line, else empty", schema: text, isOptional: false),
            DynamicGenerationSchema.Property(name: "options", description: "Two or three answers when asking, else none",
                schema: DynamicGenerationSchema(arrayOf: DynamicGenerationSchema(referenceTo: "Option"), minimumElements: 0, maximumElements: 3),
                isOptional: false),
            DynamicGenerationSchema.Property(name: "suggestions", description: "Up to three places, best first, when suggesting",
                schema: DynamicGenerationSchema(arrayOf: DynamicGenerationSchema(referenceTo: "Pick"), minimumElements: 0, maximumElements: 3),
                isOptional: false),
            DynamicGenerationSchema.Property(name: "tryInstead", description: "Up to two other short searches when nothing fits",
                schema: DynamicGenerationSchema(arrayOf: text, minimumElements: 0, maximumElements: 2),
                isOptional: false),
        ]
        let reply = DynamicGenerationSchema(name: "SearchReply", description: "The answer to a visitor's request", properties: properties)
        return try GenerationSchema(root: reply, dependencies: [place, fact, decision, option, pick])
    }

    static func respond(instructions: String, prompt: String, placeIds: [String], factIds: [String], allowQuestion: Bool) async throws -> String {
        let schema = try schema(placeIds: placeIds, factIds: factIds, allowQuestion: allowQuestion)
        let s = session(for: instructions)
        // A low temperature: the same request should get the same answer in every session of the study.
        let response = try await s.respond(to: prompt, schema: schema, includeSchemaInPrompt: true, options: GenerationOptions(temperature: 0.2))
        return response.content.jsonString
    }
}
#endif

private func lines(_ text: UnsafePointer<CChar>) -> [String] {
    String(cString: text).split(separator: "\n").map(String.init).filter { !$0.isEmpty }
}

@_cdecl("INModel_Prewarm")
public func INModel_Prewarm(_ instructions: UnsafePointer<CChar>) {
#if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        guard SystemLanguageModel.default.isAvailable else { return }
        let text = String(cString: instructions)
        Task { @MainActor in OnDeviceSearch.prewarm(text) }
    }
#endif
}

@_cdecl("INModel_Respond")
public func INModel_Respond(
    _ requestId: Int32,
    _ instructions: UnsafePointer<CChar>,
    _ prompt: UnsafePointer<CChar>,
    _ placeIds: UnsafePointer<CChar>,
    _ factIds: UnsafePointer<CChar>,
    _ allowQuestion: Int32,
    _ callback: INModelAnswer
) {
    let instructionText = String(cString: instructions)
    let promptText = String(cString: prompt)
    let places = lines(placeIds)
    let facts = lines(factIds)
    let ask = allowQuestion != 0
#if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        Task { @MainActor in
            OnDeviceSearch.start(requestId) {
                do {
                    let json = try await OnDeviceSearch.respond(instructions: instructionText, prompt: promptText, placeIds: places, factIds: facts, allowQuestion: ask)
                    json.withCString { callback(requestId, $0, nil) }
                } catch {
                    "\(error)".withCString { callback(requestId, nil, $0) }
                }
            }
        }
        return
    }
#endif
    "the on-device model needs iOS 26".withCString { callback(requestId, nil, $0) }
}

// Build 30: the reading step (decision record 24). The answer is the reading's JSON, {"need", "helps"}.
@_cdecl("INModel_Read")
public func INModel_Read(
    _ requestId: Int32,
    _ instructions: UnsafePointer<CChar>,
    _ prompt: UnsafePointer<CChar>,
    _ callback: INModelAnswer
) {
    let instructionText = String(cString: instructions)
    let promptText = String(cString: prompt)
#if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        Task { @MainActor in
            OnDeviceSearch.start(requestId) {
                do {
                    let json = try await OnDeviceSearch.read(instructions: instructionText, prompt: promptText)
                    json.withCString { callback(requestId, $0, nil) }
                } catch {
                    "\(error)".withCString { callback(requestId, nil, $0) }
                }
            }
        }
        return
    }
#endif
    "the on-device model needs iOS 26".withCString { callback(requestId, nil, $0) }
}

// Build 34: stops a request C# no longer waits for (past the time limit, or a new search began).
@_cdecl("INModel_Cancel")
public func INModel_Cancel(_ requestId: Int32) {
#if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        Task { @MainActor in
            OnDeviceSearch.running.removeValue(forKey: requestId)?.cancel()
        }
    }
#endif
}
