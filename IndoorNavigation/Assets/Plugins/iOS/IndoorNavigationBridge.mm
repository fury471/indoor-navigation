// Project-specific native bridge for iOS.
// Pattern: Unity documentation, "Create a native plug-in for iOS" (extern "C" functions for DllImport).
// Camera authorisation: Apple, AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo (iOS 7.0+).
// Unity's Application.HasUserAuthorization(UserAuthorization.WebCam) always returns false on iOS when the
// legacy WebCam module is unused/stripped under AR Foundation, so we read AVFoundation's ground-truth
// status directly without triggering an early permission prompt before screen 1.

#import <AVFoundation/AVFoundation.h>

extern "C"
{
    int INBridge_GetVersion()
    {
        return 1;
    }

    // Returns AVAuthorizationStatus: 0 = NotDetermined, 1 = Restricted, 2 = Denied, 3 = Authorized.
    int INCamera_AuthorizationStatus()
    {
        return (int)[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
    }
}
