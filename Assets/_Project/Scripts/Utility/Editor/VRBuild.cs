using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MRLab;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using Object = UnityEngine.Object;

namespace MRLab.Editor
{
    public static class VRBuild
    {
        public const string ScenePath = "Assets/_Project/Scenes/MR/01_MR_Main.unity";
        public const float WorkstationScale = .8f;
        private static TMP_FontAsset font;
        private static Material teal, dark;
        private static readonly List<HandGrabPose> poseSources = new List<HandGrabPose>();

        [MenuItem("MRLab/VR/Create experiment scene")]
        public static void CreateScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory("Logs");
            Directory.CreateDirectory("Assets/_Project/Scenes/MR");
            Directory.CreateDirectory("Assets/_Project/Materials/VR");
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/PC/01_PC_Main.unity");
            var experiment = Object.FindObjectOfType<ElephantToothpasteExperiment>();
            if (!experiment) throw new Exception("PC experiment missing");
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/SourceHanSansSC-Bold SDF.asset");
            if (!font) throw new Exception("Chinese TMP font missing");
            teal = Material("Handle", new Color(.04f, .65f, .6f));
            dark = Material("Panel", new Color(.025f, .07f, .11f));
            var liquidEffect = experiment.gameObject.AddComponent<LightweightPour>();
            liquidEffect.material = Material("Liquid", new Color(.035f, .49f, .68f));
            experiment.lightweightPour = liquidEffect;
            experiment.flipPour = null;
            foreach (var reagent in experiment.reagents)
            {
                var contents = reagent.transform.Find("ReagentLiquid");
                if (contents && contents.GetComponent<MeshFilter>()) contents.gameObject.AddComponent<LiquidSurfaceMotion>();
            }

            foreach (var canvas in Object.FindObjectsOfType<Canvas>(true)) canvas.gameObject.SetActive(false);
            foreach (var camera in Object.FindObjectsOfType<Camera>(true)) camera.gameObject.SetActive(false);
            foreach (var c in Object.FindObjectsOfType<MonoBehaviour>(true))
                if (c && (c is PCInteractionController || c is PCOrbitCamera || c is ExperimentUIController ||
                    c is PCDemoVerification || c is PCInteractionVerification || c is HunyuanModelingPanel)) c.enabled = false;

            var table = new GameObject("ExperimentTableRoot").transform;
            table.SetParent(GameObject.Find("_Experiment").transform, false);
            var bench = Object.FindObjectsOfType<Transform>().First(t => t.name == "LabBench");
            bench.SetParent(table, true);
            foreach (var n in new[] { "_Experiment/Devices", "_Experiment/Effects" })
                GameObject.Find(n).transform.SetParent(table, true);
            foreach (var t in Object.FindObjectsOfType<Transform>())
                if (t.name == "Floor" || t.name == "BackWall" || t.name == "WallStripe") t.gameObject.SetActive(false);
            table.position = new Vector3(0, 0, .65f); // Place source children before applying final workstation offset.

            var adapter = new GameObject("MR");
            adapter.transform.SetParent(GameObject.Find("_Interaction").transform, false);
            var controller = adapter.AddComponent<VRExperimentController>();
            controller.experiment = experiment;
            controller.table = table;
            controller.vessel = experiment.pourTarget.parent;
            // Keep all four cups comfortably within reach without rescaling the real vessel meshes.
            for (int i = 0; i < experiment.reagents.Length; i++)
            {
                var cup = experiment.reagents[i].transform;
                var p = cup.position;
                p.x = new[] { -.36f, -.18f, .18f, .36f }[i];
                p.z = .42f;
                cup.position = p;
            }

            var sample = EditorSceneManager.OpenScene("Assets/Samples/Meta XR Interaction SDK/205.0.0/Example Scenes/HandGrabExamples.unity", OpenSceneMode.Additive);
            poseSources.Clear();
            poseSources.AddRange(sample.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HandGrabPose>(true))
                .Where(p => p.HandPose != null));
            File.WriteAllLines("Logs/VRPoseSources.txt", poseSources.Select(p => p.GetComponentInParent<Rigidbody>().name + "/" + p.name + " " + p.HandPose.Handedness));
            foreach (var root in sample.GetRootGameObjects())
                if (root.GetComponentInChildren<OVRManager>(true) || root.GetComponentsInChildren<MonoBehaviour>(true).Any(c => c && c.GetType().Name == "OVRCameraRigRef"))
                {
                    SceneManager.MoveGameObjectToScene(root, scene);
                    root.transform.position = Vector3.zero;
                    root.transform.rotation = Quaternion.identity;
                }

            var xr = new GameObject("_XR").transform;
            foreach (var rig in scene.GetRootGameObjects())
                if (rig != xr.gameObject && (rig.GetComponentInChildren<OVRManager>(true) ||
                    rig.GetComponentsInChildren<MonoBehaviour>(true).Any(c => c && c.GetType().Name == "OVRCameraRigRef")))
                    rig.transform.SetParent(xr, true);
            var debug = GameObject.Find("_Debug");
            if (debug) debug.SetActive(false);
            var interactables = new GameObject("Interactables").transform;
            interactables.SetParent(table, false);
            var labItems = new List<VRLabItem>();
            foreach (var item in experiment.reagents.Concat(new[] { controller.vessel.GetComponent<LabItem>() }))
            {
                if (!item) throw new Exception("Vessel LabItem missing");
                // Remove decorative primitive colliders; retain only the authored root collider.
                foreach (var col in item.GetComponentsInChildren<Collider>(true))
                    if (col.gameObject != item.gameObject) Object.DestroyImmediate(col);
                var component = item.gameObject.AddComponent<VRLabItem>();
                component.item = item;
                component.controller = controller;
                component.grabbable = MakeGrab(item.gameObject, item.transform, out var hand, out var body);
                component.handGrab = hand;
                component.body = body;
                if (!item.isVessel) component.grabbable.InjectOptionalOneGrabTransformer(component);
                body.useGravity = true;
                body.mass = item.isVessel ? .25f : .12f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.drag = 2;
                body.angularDrag = 4;
                item.transform.SetParent(interactables, true);
                if (item.isVessel || item.reagent == Reagent.Peroxide) AddPoses(hand, item.isVessel);
                else hand.InjectOptionalHandGrabPoses(new List<HandGrabPose>());
                hand.enabled = false;
                foreach (var collider in item.GetComponents<Collider>())
                {
                    collider.enabled = true;
                    collider.isTrigger = false;
                }
                Directory.CreateDirectory("Assets/_Project/Prefabs/Interactables/MR");
                PrefabUtility.SaveAsPrefabAsset(item.gameObject, "Assets/_Project/Prefabs/Interactables/MR/" + item.name + ".prefab");
                labItems.Add(component);
            }
            controller.items = labItems.ToArray();
            EditorSceneManager.CloseScene(sample, true);
            poseSources.Clear();
            SceneManager.SetActiveScene(scene);

            var handle = Handle("TableGrabHandles", table, new Vector3(.56f, .92f, -.32f));
            controller.tableGrip = MakeGrab(handle, table, out _, out _);
            var fixedAxis = new TransformerUtils.ConstrainedAxis { ConstrainAxis = true,
                AxisRange = new TransformerUtils.FloatRange { Min = 0, Max = 0 } };
            handle.GetComponent<GrabFreeTransformer>().InjectOptionalRotationConstraints(
                new TransformerUtils.RotationConstraints { XAxis = fixedAxis, YAxis = fixedAxis, ZAxis = fixedAxis });
            Label("移动实验台", handle.transform, new Vector3(0, .055f, 0), .025f, new Vector2(.32f, .06f));
            var dataPanel = new GameObject("ReadOnlyWorldSpaceUI").transform;
            dataPanel.SetParent(table, false);
            dataPanel.localPosition = new Vector3(0, 1.28f, .3f);
            Box("Background", dataPanel, Vector3.zero, new Vector3(.72f, .26f, .018f), dark, false);
            controller.status = Label("实验状态", dataPanel, new Vector3(0, 0, -.015f), .026f, new Vector2(.67f, .23f));

            var panel = new GameObject("NearUIPanelRoot").transform;
            panel.SetParent(GameObject.Find("_UI").transform, false);
            panel.position = new Vector3(-.54f, 1.23f, .24f);
            panel.rotation = Quaternion.Euler(0, -15, 0);
            Box("Background", panel, Vector3.zero, new Vector3(.44f, .44f, .018f), dark, false);
            controller.instructions = Label("操作说明", panel, new Vector3(0, .1f, -.02f), .019f, new Vector2(.4f, .2f));

            controller.confirmButton = Button(panel, new Vector3(-.105f, -.06f, -.02f), "确认位置", controller, VRPokeAction.Action.Confirm);
            controller.repositionButton = Button(panel, new Vector3(0, -.145f, -.02f), "重新定位", controller, VRPokeAction.Action.Reposition);
            controller.resetButton = Button(panel, new Vector3(-.105f, -.06f, -.02f), "重置实验", controller, VRPokeAction.Action.Reset);
            Button(panel, new Vector3(.105f, -.06f, -.02f), "退出程序", controller, VRPokeAction.Action.Quit);
            var panelHandle = Handle("PanelMoveHandle", panel, new Vector3(0, -.25f, 0));
            controller.panelGrip = MakeGrab(panelHandle, panel, out _, out _);

            // Scale the complete workstation after placing all children so vessels,
            // colliders, effects and local reset poses remain in the same frame.
            foreach (Transform child in table)
            {
                child.localPosition *= WorkstationScale;
                child.localScale *= WorkstationScale;
            }
            controller.resetButton.SetActive(false);
            controller.repositionButton.SetActive(false);
            table.position = new Vector3(0, -.03f, .45f);
            controller.ConfigureTableSupport();
            dataPanel.localScale = Vector3.one;
            controller.mouthRadius *= WorkstationScale;
            controller.maximumPourHeight *= WorkstationScale;
            ConfigureRig();
            ConfigureAndroid();
            ValidateScene(controller);
            VRVerification.Run();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("VR_EXPERIMENT_SCENE_CREATED");
        }

        private static Grabbable MakeGrab(GameObject obj, Transform target, out HandGrabInteractable hand, out Rigidbody body)
        {
            body = obj.GetComponent<Rigidbody>();
            if (!body) body = obj.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var grab = obj.AddComponent<Grabbable>();
            grab.InjectOptionalTargetTransform(target);
            grab.InjectOptionalRigidbody(body);
            grab.InjectOptionalThrowWhenUnselected(false);
            grab.MaxGrabPoints = 1;
            var transformer = obj.AddComponent<GrabFreeTransformer>();
            grab.InjectOptionalOneGrabTransformer(transformer);
            hand = obj.AddComponent<HandGrabInteractable>();
            hand.InjectRigidbody(body);
            hand.InjectOptionalPointableElement(grab);
            return grab;
        }

        private static void AddPoses(HandGrabInteractable hand, bool flask)
        {
            if (poseSources.Count == 0) throw new Exception("No official HandGrabPose samples available");
            var authored = new List<HandGrabPose>();
            foreach (var side in new[] { Oculus.Interaction.Input.Handedness.Left, Oculus.Interaction.Input.Handedness.Right })
            {
                var matching = poseSources.Where(p => p.HandPose.Handedness == side).ToArray();
                if (matching.Length == 0) throw new Exception("Official pose missing for " + side);
                string sourceName = flask ? "SimpleGrab4ComboGrab" : "SimpleGrab2PalmGrab";
                var seeds = matching.Where(p => p.GetComponentInParent<Rigidbody>().name == sourceName).ToArray();
                if (seeds.Length == 0) throw new Exception("Missing pose template " + sourceName);
                foreach (var source in seeds.Take(3))
                {
                    var origin = source.GetComponentInParent<Rigidbody>().transform;
                    var offset = Quaternion.Inverse(origin.rotation) * (source.transform.position - origin.position);
                    // Preserve wrist and finger orientation together. Adapt contact to the cup wall or neck.
                    var horizontal = Vector3.ProjectOnPlane(offset, Vector3.up);
                    var grip = new Vector3(0, flask ? .215f : .075f, 0);
                    var wrist = grip + horizontal.normalized * (flask ? .091f : .115f)
                        + Vector3.up * Mathf.Clamp(offset.y, -.055f, .055f);
                    var pose = new GameObject((flask ? "FlaskNeck_" : "BeakerWrap_") + side + "_" + authored.Count).AddComponent<HandGrabPose>();
                    pose.transform.SetParent(hand.transform, false);
                    EditorUtility.CopySerialized(source, pose);
                    pose.InjectRelativeTo(hand.transform);
                    pose.InjectOptionalSurface(null);
                    pose.transform.localPosition = wrist;
                    pose.transform.localRotation = Quaternion.Inverse(origin.rotation) * source.transform.rotation;
                    authored.Add(pose);
                }
            }
            hand.InjectOptionalHandGrabPoses(authored);
        }

        private static GameObject Button(Transform panel, Vector3 position, string title, VRExperimentController controller, VRPokeAction.Action action)
        {
            var obj = new GameObject("Poke_" + action);
            obj.transform.SetParent(panel, false);
            obj.transform.localPosition = position;
            var plane = obj.AddComponent<PlaneSurface>();
            plane.Facing = PlaneSurface.NormalFacing.Backward;
            var bounds = obj.AddComponent<BoundsClipper>();
            bounds.Size = new Vector3(.185f, .065f, .03f);
            var surface = obj.AddComponent<ClippedPlaneSurface>();
            surface.InjectAllClippedPlaneSurface(plane, new[] { bounds });
            var poke = obj.AddComponent<PokeInteractable>();
            poke.InjectSurfacePatch(surface);
            var visual = Box("ButtonFace", obj.transform, new Vector3(0, 0, .012f), new Vector3(.185f, .065f, .02f), teal, false);
            Label(title, visual.transform, new Vector3(0, 0, -.6f), .023f, new Vector2(.18f, .06f), true);
            var handler = obj.AddComponent<VRPokeAction>();
            handler.controller = controller;
            handler.poke = poke;
            handler.action = action;
            handler.visual = visual.transform;
            return obj;
        }

        private static TMP_Text Label(string value, Transform parent, Vector3 position, float size, Vector2 bounds, bool scaledParent = false)
        {
            var obj = new GameObject("WorldCanvas_" + value, typeof(RectTransform), typeof(Canvas));
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            if (scaledParent) obj.transform.localScale = new Vector3(1 / parent.localScale.x, 1 / parent.localScale.y, 1 / parent.localScale.z);
            obj.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)obj.transform).sizeDelta = bounds;
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(obj.transform, false);
            textObject.transform.localScale = Vector3.one * .001f;
            var label = textObject.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = value;
            label.fontSize = size * 1000;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.rectTransform.sizeDelta = bounds * 1000;
            label.raycastTarget = false;
            label.enableWordWrapping = true;
            return label;
        }

        private static GameObject Handle(string name, Transform parent, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = position;
            Box("Grip", root.transform, Vector3.zero, new Vector3(.24f, .035f, .035f), teal);
            return root;
        }

        private static GameObject Box(string name, Transform parent, Vector3 p, Vector3 scale, Material material, bool collider = true)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = p;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider) Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }

        private static Material Material(string name, Color color)
        {
            string path = "Assets/_Project/Materials/VR/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.color = color;
            return material;
        }

        private static void ConfigureRig()
        {
            foreach (var c in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (!c) continue;
                string type = c.GetType().Name;
                if (type.Contains("RayInteractor") || type.Contains("DistanceHandGrab") || type.Contains("DistanceGrab") ||
                    type.Contains("TeleportInteractor") || type.Contains("Locomotion") || type.Contains("Gaze")) c.gameObject.SetActive(false);
            }
            var manager = Object.FindObjectOfType<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;
            var layer = manager.GetComponent<OVRPassthroughLayer>();
            if (!layer) layer = manager.gameObject.AddComponent<OVRPassthroughLayer>();
            layer.overlayType = OVROverlay.OverlayType.Underlay;
            foreach (var camera in manager.GetComponentsInChildren<Camera>(true))
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.nearClipPlane = .03f;
                camera.farClipPlane = 40;
                camera.rect = new Rect(0, 0, 1, 1);
                var urp = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (urp) urp.renderPostProcessing = false;
            }
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.7f, .75f, .8f);
        }

        private static void ConfigureAndroid()
        {
            var targets = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, targets, true);
            targets.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = targets.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (!general.Manager)
            {
                general.Manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                AssetDatabase.AddObjectToAsset(general.Manager, targets);
            }
            general.Manager.automaticLoading = general.Manager.automaticRunning = true;
            if (!XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android)) throw new Exception("OpenXR loader unavailable");
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            foreach (var feature in settings.GetFeatures<UnityEngine.XR.OpenXR.Features.OpenXRFeature>())
                if (feature.GetType().Name == "MetaXRFeature" || feature.GetType().Name.Contains("MetaQuest") || feature.GetType().Name.Contains("HandTracking")) feature.enabled = true;
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(targets);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.Manager);
            var config = AssetDatabase.LoadAssetAtPath<OVRProjectConfig>("Assets/Oculus/OculusProjectConfig.asset");
            if (!config) throw new Exception("Oculus project configuration missing");
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            EditorUtility.SetDirty(config);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.bundleVersionCode = 6;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.Unsone.MRLab.E06.VR");
        }

        private static void ValidateScene(VRExperimentController controller)
        {
            if (controller.items.Length != 5) throw new Exception("Expected 4 cups and 1 flask");
            if (Object.FindObjectsOfType<HandGrabInteractor>().Length < 2 || Object.FindObjectsOfType<PokeInteractor>().Length < 2) throw new Exception("Near hand rig incomplete");
            foreach (var c in Object.FindObjectsOfType<MonoBehaviour>())
                if (c.enabled && (c.GetType().Name.Contains("RayInteractor") || c.GetType().Name.Contains("DistanceGrab") || c.GetType().Name.Contains("DistanceHandGrab"))) throw new Exception("Forbidden interactor active: " + c.name);
            if (!controller.tableGrip || !controller.panelGrip || !controller.Tabletop ||
                controller.items.Any(i => i.handGrab.enabled || !i.transform.IsChildOf(controller.table)))
                throw new Exception("Positioning phase configured incorrectly");
            var special = controller.items.Where(i => i.handGrab.HandGrabPoses.Count > 0).ToArray();
            if (special.Length != 2 || !special.Any(i => i.item.isVessel) ||
                special.Any(i => i.handGrab.HandGrabPoses.Select(p => p.HandPose.Handedness).Distinct().Count() != 2))
                throw new Exception("Expected bilateral dedicated poses on two vessels");
            if (Object.FindObjectsOfType<VRPokeAction>(true).Select(a => a.action).Distinct().Count() != 4 ||
                !controller.status.transform.IsChildOf(controller.table) || controller.panelGrip.transform.IsChildOf(controller.table))
                throw new Exception("Panel separation failed");
            File.WriteAllText("Logs/VRSceneValidation.txt", "PASS: five locked vessels, two bilateral grip sets, independent panel, four actions, tabletop and positioning handle. Hand fit pending.");
        }

        public static void BuildHeadsetVariants()
        {
            ConfigureAndroid();
            AssetDatabase.SaveAssets();
            var oldName = PlayerSettings.productName;
            try
            {
                foreach (var mode in new[] { "VR", "MR" })
                {
                    var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
                    if (!settings || !settings.Manager || !settings.Manager.activeLoaders.Any(loader => loader is OpenXRLoader))
                        throw new Exception("Missing Android OpenXR loader for " + mode);
                    PlayerSettings.productName = "Elephant Toothpaste " + mode;
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                        scenes = new[] { $"Assets/_Project/Scenes/{mode}/01_{mode}_Main.unity" },
                        locationPathName = $"Builds/{mode}/ElephantToothpaste{mode}.apk",
                        target = BuildTarget.Android
                    });
                    if (report.summary.result != BuildResult.Succeeded)
                        throw new Exception(mode + " build failed");
                }
            }
            finally { PlayerSettings.productName = oldName; }
        }

        // 只打包当前 MR 场景，不重新生成器材和手势预制体。
        public static void BuildExistingMR()
        {
            ConfigureAndroid();
            AssetDatabase.SaveAssets();
            var oldName = PlayerSettings.productName;
            try
            {
                PlayerSettings.productName = "Elephant Toothpaste MR";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { ScenePath },
                    locationPathName = "Builds/MR/ElephantToothpasteMR.apk",
                    target = BuildTarget.Android
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new Exception("MR build failed: " + report.summary.result);
            }
            finally { PlayerSettings.productName = oldName; }
        }

        public static void Build()
        {
            try
            {
                CreateScene();
                Directory.CreateDirectory("Builds/MR");
                var previousName = PlayerSettings.productName;
                BuildReport report;
                try
                {
                    PlayerSettings.productName = "Elephant Toothpaste MR";
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = "Builds/MR/ElephantToothpasteMR.apk", target = BuildTarget.Android, options = BuildOptions.None });
                }
                finally { PlayerSettings.productName = previousName; }
                File.WriteAllText("Logs/VRBuildResult.txt", report.summary.result + " errors=" + report.summary.totalErrors);
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/VRBuildResult.txt", e.ToString()); EditorApplication.Exit(1); }
        }
    }
}
