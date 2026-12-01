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
