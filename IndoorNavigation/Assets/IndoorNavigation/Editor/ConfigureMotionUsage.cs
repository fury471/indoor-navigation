#if UNITY_EDITOR && UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace IndoorNavigation.Editor
{
    /// <summary>
    /// The barometer (IndoorNavigationAltimeter.mm) needs a Motion and Fitness usage description in
    /// Info.plist; without it iOS stops the app when the altimeter starts. Apple, CMAltimeter: "To use
    /// this API, you must include the NSMotionUsageDescription key in your app's Info.plist file".
    /// Also links Core Motion to the framework target the plug-in is built into.
    /// </summary>
    public static class ConfigureMotionUsage
    {
        public const string UsageText =
            "Indoor Navigation uses the barometer to notice when you change floors by lift or stairs.";

        public const string CameraUsageFallback =
            "Indoor Navigation uses the camera to track your position and display AR directions.";

        [PostProcessBuild(210)]
        public static void Configure(BuildTarget target, string exportPath)
        {
            if (target != BuildTarget.iOS) return;

            string plistPath = Path.Combine(exportPath, "Info.plist");
            if (!File.Exists(plistPath)) throw new BuildFailedException("Exported Info.plist was not found: " + plistPath);
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("NSMotionUsageDescription", UsageText);
            if (!plist.root.values.ContainsKey("NSCameraUsageDescription")
                || string.IsNullOrWhiteSpace(plist.root["NSCameraUsageDescription"].AsString()))
            {
                plist.root.SetString("NSCameraUsageDescription", CameraUsageFallback);
            }

            // Lock the exported iOS app strictly to portrait, matching PlayerSettings and Screen.orientation.
            PlistElementArray orientations = plist.root.CreateArray("UISupportedInterfaceOrientations");
            orientations.AddString("UIInterfaceOrientationPortrait");
            PlistElementArray ipadOrientations = plist.root.CreateArray("UISupportedInterfaceOrientations~ipad");
            ipadOrientations.AddString("UIInterfaceOrientationPortrait");
            plist.root.SetBoolean("UIRequiresFullScreen", true);
            plist.WriteToFile(plistPath);

            string projectPath = PBXProject.GetPBXProjectPath(exportPath);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            string frameworkTarget = project.GetUnityFrameworkTargetGuid();
            project.AddFrameworkToProject(frameworkTarget, "CoreMotion.framework", false);
            project.AddFrameworkToProject(frameworkTarget, "AVFoundation.framework", false);
            project.AddFrameworkToProject(frameworkTarget, "UIKit.framework", false);
            project.WriteToFile(projectPath);
            UnityEngine.Debug.Log("[MotionUsage] NSMotionUsageDescription & NSCameraUsageDescription checked, CoreMotion, AVFoundation & UIKit linked");
        }
    }
}
#endif
