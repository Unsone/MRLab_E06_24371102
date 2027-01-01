using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MRLab.Editor
{
    // 从保存的场景出包，保留手调参数和旧版演示程序。
    public static class LabRelease
    {
        const string Root = "Assets/_Project/Scenes/";
        const string Destination = "Builds/Release/";

        [MenuItem("MRLab/Release/Check rules")]
        public static void Check()
        {
            Directory.CreateDirectory("Logs");
            PCDemoBuilder.VerifyRules();
            VRVerification.Run();
            PCDemoBuilder.VerifyFoamGeometry();
            Debug.Log("LAB_RULES_PASS");
        }

        [MenuItem("MRLab/Release/Quest VR and MR")]
        public static void Headsets()
        {
            RequireTarget(BuildTarget.Android);
            Check();
            var name = PlayerSettings.productName;
            var id = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            var code = PlayerSettings.Android.bundleVersionCode;
            try
            {
                PlayerSettings.Android.bundleVersionCode = 7;
                foreach (var mode in new[] {"MR", "VR"})
                {
                    var path = Root + mode + "/01_" + mode + "_Main.unity";
                    EditorSceneManager.OpenScene(path);
                    var controller = UnityEngine.Object.FindObjectOfType<VRExperimentController>();
                    if (!controller || !controller.table.Find("LabBench/Top") || controller.items.Length != 5)
                        throw new Exception("Check workstation in " + path);
                    foreach (var item in controller.items)
                        if (!item || !item.handGrab || !item.body || !item.grabbable)
                            throw new Exception("Missing grab components in " + path);
                    PlayerSettings.productName = "Elephant Toothpaste " + mode;
                    // MR 沿用已安装的包名，固定台位版使用独立包名。
                    PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android,
                        mode == "MR" ? "com.Unsone.MRLab.E06.VR" : "com.Unsone.MRLab.E06.FixedVR");
                    Build(path, mode + "/ElephantToothpaste" + mode + ".apk", BuildTarget.Android);
                }
            }
            finally
            {
                PlayerSettings.productName = name;
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, id);
                PlayerSettings.Android.bundleVersionCode = code;
            }
            Finish();
        }

        [MenuItem("MRLab/Release/Windows")]
        public static void Desktop()
        {
            RequireTarget(BuildTarget.StandaloneWindows64);
            Check();
            Build(Root + "Test/95_PC_SpatialPanel.unity", "PC/ElephantToothpaste.exe", BuildTarget.StandaloneWindows64);
            Build(Root + "CAVE/02_CAVE_Preview.unity", "CAVE_Preview/CavePreview.exe", BuildTarget.StandaloneWindows64);
            if (File.Exists("Packages/com.archifiction.nspace/package.json"))
                Build(Root + "CAVE/01_CAVE_Main.unity", "CAVE/ElephantToothpasteCAVE.exe", BuildTarget.StandaloneWindows64, true);
            else Debug.LogWarning("Skipping five-screen build: install nSpace 1.2.0 first.");
            Finish();
        }

        static void RequireTarget(BuildTarget target)
        {
            if (EditorUserBuildSettings.activeBuildTarget != target)
                throw new InvalidOperationException("Switch build target to " + target);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException();
        }

        static void Build(string scene, string output, BuildTarget target, bool room = false)
        {
            string dir = Path.GetDirectoryName(Destination + output);
            Directory.CreateDirectory(dir);
            var bindings = Path.Combine(dir, "RuntimeActionBindings.json");
            if (File.Exists(bindings))
            {
                Directory.CreateDirectory("Logs");
                File.Move(bindings, "Logs/Bindings_" + DateTime.UtcNow.Ticks + ".json");
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] {scene}, locationPathName = Destination + output, target = target,
                extraScriptingDefines = room ? new[] {"MRLAB_NSPACE"} : Array.Empty<string>()
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception(output + " " + report.summary.result);
            Debug.Log("LAB_PLAYER_PASS " + output + " " + report.summary.totalErrors + " errors");
        }

        static void Finish()
        {
            Debug.Log("LAB_RELEASE_PASS");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
