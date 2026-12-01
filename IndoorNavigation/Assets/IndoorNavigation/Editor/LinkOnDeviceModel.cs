#if UNITY_EDITOR && UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace IndoorNavigation.Editor
{
    /// <summary>
    /// OnDeviceModelBridge.swift uses Apple's Foundation Models framework, which exists from iOS 26.
    /// The app's minimum stays iOS 15, so the framework is linked weakly: on an older iOS the app still
    /// starts, and the bridge's availability check reports that the model is missing. Building the
    /// exported project therefore needs Xcode 26 or newer (the iOS 26 SDK); the GitHub workflow checks
    /// for it before it compiles.
    /// </summary>
    public static class LinkOnDeviceModel
    {
        [PostProcessBuild(220)]
        public static void Configure(BuildTarget target, string exportPath)
        {
            if (target != BuildTarget.iOS) return;
            string projectPath = PBXProject.GetPBXProjectPath(exportPath);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "FoundationModels.framework", true);
            project.WriteToFile(projectPath);
            UnityEngine.Debug.Log("[OnDeviceModel] FoundationModels linked weakly");
        }
    }
}
#endif
