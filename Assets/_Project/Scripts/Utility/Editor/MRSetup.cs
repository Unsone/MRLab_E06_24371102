using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;

namespace MRLab.Editor
{
    public static class MRSetup
    {
        public static void BuildTest()
        {
            var targets = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, targets, true);
            targets.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = targets.SettingsForBuildTarget(BuildTargetGroup.Android);
            var manager = ScriptableObject.CreateInstance<XRManagerSettings>();
            AssetDatabase.AddObjectToAsset(manager, targets);
            general.Manager = manager;
            manager.automaticLoading = true;
            manager.automaticRunning = true;
            XRPackageMetadataStore.AssignLoader(manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(targets);
            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            foreach (var feature in settings.GetFeatures<UnityEngine.XR.OpenXR.Features.OpenXRFeature>())
                if (feature.GetType().Name == "MetaXRFeature" || feature.GetType().Name.Contains("MetaQuest") || feature.GetType().Name.Contains("HandTracking"))
                    feature.enabled = true;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Project/Scenes/MR/00_MR_EnvironmentTest.unity" },
                locationPathName = "Builds/MR/MR_EnvironmentTest.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            File.WriteAllText("Logs/MRBuildResult.txt", report.summary.result + " errors=" + report.summary.totalErrors);
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
        public static void Configure()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Samples/Meta XR Interaction SDK/205.0.0/Example Scenes/HandGrabExamples.unity");
            foreach (var root in scene.GetRootGameObjects())
                if (!root.GetComponentInChildren<OVRManager>(true) && !root.GetComponentsInChildren<MonoBehaviour>(true).Any(c => c && c.GetType().Name == "OVRCameraRigRef"))
                    Object.DestroyImmediate(root);
            foreach (var component in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (!component) continue;
                string type = component.GetType().Name;
                if (type.Contains("RayInteractor") || type.Contains("DistanceHandGrab") || type.Contains("DistanceGrab") || type.Contains("TeleportInteractor") || type.Contains("LocomotionAxisTurner"))
                    component.gameObject.SetActive(false);
            }
            var manager = Object.FindObjectOfType<OVRManager>();
            manager.isInsightPassthroughEnabled = true;
            var passthrough = manager.gameObject.AddComponent<OVRPassthroughLayer>();
            passthrough.overlayType = OVROverlay.OverlayType.Underlay;
            foreach (var camera in Object.FindObjectsOfType<Camera>(true))
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
            }
            RenderSettings.skybox = null;
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "MR_TestBench";
            table.transform.position = new Vector3(0, .75f, .65f);
            table.transform.localScale = new Vector3(1, .05f, .5f);
            var light = new GameObject("MR_TestLight").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40, -30, 0);
            Directory.CreateDirectory("Assets/_Project/Scenes/MR");
            EditorSceneManager.SaveScene(scene, "Assets/_Project/Scenes/MR/00_MR_EnvironmentTest.unity");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            var perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            var general = ScriptableObject.CreateInstance<XRGeneralSettings>();
            var xrManager = ScriptableObject.CreateInstance<XRManagerSettings>();
            AssetDatabase.CreateAsset(general, "Assets/XR/MRAndroidSettings.asset");
            AssetDatabase.AddObjectToAsset(xrManager, general);
            general.Manager = xrManager;
            perTarget.SetSettingsForBuildTarget(BuildTargetGroup.Android, general);
            if (!XRPackageMetadataStore.AssignLoader(xrManager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android))
                throw new System.Exception("OpenXR loader assignment failed");
            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Builds/MR");
            File.WriteAllText("Logs/MRSetupResult.txt", "Environment test scene saved; Android ARM64 IL2CPP API32; OpenXR loader assigned. Device verification pending.");
            EditorApplication.Exit(0);
        }
        public static void Inspect()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Samples/Meta XR Interaction SDK/205.0.0/Example Scenes/HandGrabExamples.unity");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines("Logs/MRExampleStructure.txt", scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(t => t.name + " : " + string.Join(",", t.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name))));
        }
    }
}
