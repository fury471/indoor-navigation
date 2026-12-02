// Project-specific native bridge for iOS.
// Pattern: Unity documentation, "Create a native plug-in for iOS" (extern "C" functions for DllImport).
// Camera authorisation: Apple, AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo (iOS 7.0+).
// Unity's Application.HasUserAuthorization(UserAuthorization.WebCam) always returns false on iOS when the
// legacy WebCam module is unused/stripped under AR Foundation, so we read AVFoundation's ground-truth
// status directly without triggering an early permission prompt before screen 1.

#import <AVFoundation/AVFoundation.h>
#import <UIKit/UIKit.h>
#import <dispatch/dispatch.h>
#include <stdlib.h>
#include <string.h>

// Keyboard frame (build 28): UIKit posts UIKeyboardWillChangeFrameNotification when the keyboard starts to
// move, with its end frame and the animation's duration (Apple, UIResponder keyboard notifications). The
// app reads the part of the screen the keyboard will cover, and moves the focused field above it with the
// same duration, so the field rides on the keyboard instead of being covered by it.
static float inKeyboardCover = 0.0f;     // fraction of the screen's height covered from the bottom, 0 to 1
static float inKeyboardDuration = 0.25f; // seconds of the keyboard's animation

@interface INKeyboardObserver : NSObject
@end

@implementation INKeyboardObserver
+ (void)load
{
    NSNotificationCenter *centre = [NSNotificationCenter defaultCenter];
    [centre addObserverForName:UIKeyboardWillChangeFrameNotification object:nil queue:[NSOperationQueue mainQueue]
                    usingBlock:^(NSNotification *note) {
        CGRect end = [note.userInfo[UIKeyboardFrameEndUserInfoKey] CGRectValue];
        CGFloat height = UIScreen.mainScreen.bounds.size.height;
        CGFloat covered = height > 0 ? MAX(0, height - end.origin.y) : 0;
        inKeyboardCover = (float)MIN(1.0, covered / MAX(height, 1));
        NSNumber *duration = note.userInfo[UIKeyboardAnimationDurationUserInfoKey];
        if (duration != nil) inKeyboardDuration = duration.floatValue;
    }];
    [centre addObserverForName:UIKeyboardWillHideNotification object:nil queue:[NSOperationQueue mainQueue]
                    usingBlock:^(NSNotification *note) {
        inKeyboardCover = 0.0f;
        NSNumber *duration = note.userInfo[UIKeyboardAnimationDurationUserInfoKey];
        if (duration != nil) inKeyboardDuration = duration.floatValue;
    }];
}
@end

extern "C"
{
    // The part of the screen's height the keyboard covers, or will cover once its animation ends.
    float INUI_KeyboardCover()
    {
        return inKeyboardCover;
    }

    // The duration of the keyboard's current animation, in seconds.
    float INUI_KeyboardDuration()
    {
        return inKeyboardDuration;
    }

    // Build 29: the Accessibility setting Reduce Motion (UIKit, UIAccessibilityIsReduceMotionEnabled). With it on,
    // the app's motion only fades: nothing slides or grows (Apple, "Reduced Motion evaluation criteria").
    int INUI_ReduceMotion()
    {
        return UIAccessibilityIsReduceMotionEnabled() ? 1 : 0;
    }

    // Build 30: the app's own edit menu (TextEditMenu.cs) uses the general pasteboard. hasStrings does not
    // notify the user (Apple, UIPasteboard); reading string may show iOS's "Allow Paste" question, since the
    // menu is not a system control. Strings cross as UTF-8; a returned copy is freed with INUI_FreeText.
    int INUI_ClipboardHasText()
    {
        return [UIPasteboard generalPasteboard].hasStrings ? 1 : 0;
    }

    char* INUI_ClipboardText()
    {
        NSString *text = [UIPasteboard generalPasteboard].string;
        if (text == nil) return NULL;
        const char *utf8 = [text UTF8String];
        return utf8 == NULL ? NULL : strdup(utf8);
    }

    void INUI_SetClipboardText(const char *utf8)
    {
        if (utf8 == NULL) return;
        NSString *text = [NSString stringWithUTF8String:utf8];
        if (text != nil) [UIPasteboard generalPasteboard].string = text;
    }

    void INUI_FreeText(char *text)
    {
        free(text);
    }

    int INBridge_GetVersion()
    {
        return 1;
    }

    // Returns AVAuthorizationStatus: 0 = NotDetermined, 1 = Restricted, 2 = Denied, 3 = Authorized.
    int INCamera_AuthorizationStatus()
    {
        return (int)[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
    }

    // Resigns UIKit first responder across all windows so the software keyboard and any mobile input
    // accessory bar close immediately when a UI Toolkit view hides or submits a TextField.
    void INUI_DismissKeyboard()
    {
        void (^dismiss)(void) = ^{
            [[UIApplication sharedApplication] sendAction:@selector(resignFirstResponder)
                                                       to:nil
                                                     from:nil
                                                 forEvent:nil];
        };
        if ([NSThread isMainThread]) dismiss();
        else dispatch_async(dispatch_get_main_queue(), dismiss);
    }
}
