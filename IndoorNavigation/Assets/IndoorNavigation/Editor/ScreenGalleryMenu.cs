using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace IndoorNavigation.Editor
{
    public static class ScreenGalleryMenu
    {
        private const string CaptureMenu = "Tools/Indoor Navigation/Capture Screen Gallery";
        private const string OpenMenu = "Tools/Indoor Navigation/Open Screen Gallery";
        private const string CaptureTest = "IndoorNavigation.Tests.UI.BlueprintUiTests.VisitorFlow_BindsControlsAndFitsPhoneScreens";
        private static TestRunnerApi runner;

        [MenuItem(CaptureMenu, false, 100)]
        public static void Capture()
        {
            if (runner == null) runner = ScriptableObject.CreateInstance<TestRunnerApi>();
            runner.Execute(new ExecutionSettings(new Filter
            {
                testMode = TestMode.EditMode,
                testNames = new[] { CaptureTest }
            }));
        }

        [MenuItem(CaptureMenu, true)]
        private static bool CanCapture() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        [MenuItem(OpenMenu, false, 101)]
        private static void Open()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/BlueprintReview/index.html"));
            if (!File.Exists(path))
            {
                EditorUtility.DisplayDialog("Screen Gallery", "Run Capture Screen Gallery first. Unity generates the gallery when the capture test passes.", "OK");
                return;
            }

            Application.OpenURL(new Uri(path).AbsoluteUri);
        }
    }
}
