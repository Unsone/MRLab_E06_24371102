#if UNITY_EDITOR_WIN
using System;
using System.Linq;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace MRLab.Editor
{
    public static class CAVEBuild
    {
        const string Main = "Assets/_Project/Scenes/CAVE/01_CAVE_Main.unity";
        const string Preview = "Assets/_Project/Scenes/CAVE/02_CAVE_Preview.unity";

        public static void BuildDesktopVariants()
        {
            Compile("Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity", "Builds/PC/ElephantToothpaste.exe");
            Build();
        }

        public static void Build()
        {
            try
            {
                Generate(true);
                Generate(false);
                Compile(Main, "Builds/CAVE/ElephantToothpasteCAVE.exe");
                Compile(Preview, "Builds/CAVE_Preview/CavePreview.exe");
                Debug.Log("CAVE and preview builds succeeded");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        static void Compile(string path, string exe)
        {
            // Meta XR copies this generated file without overwrite on Windows.
            var bindings = Path.Combine(Path.GetDirectoryName(exe), "RuntimeActionBindings.json");
            var previous = File.Exists(bindings) ? File.ReadAllBytes(bindings) : null;
            if (previous != null) File.Delete(bindings);
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { path }, locationPathName = exe, target = BuildTarget.StandaloneWindows64
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Build failed: " + path);
            }
            finally
            {
                if (previous != null && !File.Exists(bindings)) File.WriteAllBytes(bindings, previous);
            }
        }

        static void Generate(bool useRoom)
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity");
            var experiment = Object.FindObjectOfType<ElephantToothpasteExperiment>();
            if (!experiment || experiment.reagents.Length != 4 || !experiment.lightweightPour ||
                experiment.reagents.Select(c => c.reagent).Distinct().Count() != 4)
                throw new Exception("Check lab references");
            foreach (var panel in Object.FindObjectsOfType<Canvas>()) panel.gameObject.SetActive(false);
            foreach (var events in Object.FindObjectsOfType<EventSystem>()) events.gameObject.SetActive(false);
            foreach (var script in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (!script) continue;
                switch (script.GetType().Name)
                {
                    case "PCInteractionController": case "PCOrbitCamera": case "ExperimentUIController":
                    case "HunyuanModelingPanel": case "PCDemoVerification": case "PCInteractionVerification":
                        Object.DestroyImmediate(script);
                        break;
                }
            }

            if (useRoom)
            {
#if MRLAB_NSPACE
                foreach (var camera in Object.FindObjectsOfType<Camera>()) camera.gameObject.SetActive(false);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.archifiction.nspace/Runtime/Prefab/NSpaceRoom.prefab");
                var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                room.transform.position = new Vector3(0, 1.25f, -1.45f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(room.transform);
                // Character still applies gravity in movement mode None. Only track the viewer.
                var character = room.GetComponentInChildren<NSpaceSimpleMovement>().gameObject;
                character.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(character);
                var tool = room.GetComponentInChildren<NSpaceTool>();
                tool.ResetGamePadRotationButton = ENControllerButtons.STICKBUTTON;
                PrefabUtility.RecordPrefabInstancePropertyModifications(tool);
                var cameras = room.GetComponentsInChildren<Camera>();
                if (cameras.Length != 5 || cameras.Select(c => c.targetDisplay).Distinct().Count() != 5)
                    throw new Exception("Invalid display mapping");
                Debug.Log("CAVE displays: " + string.Join(", ", cameras.Select(c => c.name + "=" + c.targetDisplay)));
#else
                throw new Exception("Enable MRLAB_NSPACE before regenerating the room.");
#endif
            }
            else
            {
                var camera = Camera.main;
                camera.transform.position = new Vector3(-.22f, 1.55f, -1.78f);
                camera.transform.LookAt(new Vector3(-.27f, 1.14f, 0));
                camera.fieldOfView = 50;
            }

            var driver = new GameObject("CAVE Experiment").AddComponent<CaveExperiment>();
            driver.useRoom = useRoom;
            driver.experiment = experiment;
            driver.display = CreatePanel();
            if (!EditorSceneManager.SaveScene(scene, useRoom ? Main : Preview))
                throw new Exception("Cannot save scene");
        }

        static TMP_Text CreatePanel()
        {
            var panel = new GameObject("CAVE Guide", typeof(RectTransform), typeof(Canvas), typeof(Image));
            panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            panel.GetComponent<Image>().color = new Color(.025f,.09f,.15f,.95f);
            var rect = (RectTransform)panel.transform;
            rect.sizeDelta = new Vector2(570, 350);
            rect.position = new Vector3(-.89f, 1.49f, .31f);
            rect.rotation = Quaternion.Euler(0,-22,0);
            rect.localScale = Vector3.one * .00145f;
            var text = new GameObject("Instructions", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.sizeDelta = new Vector2(515, 315);
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/SourceHanSansSC-Bold SDF.asset");
            if (!text.font) throw new Exception("Missing Chinese font");
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.fontSize = 31;
            text.text = "大象牙膏实验";
            return text;
        }
    }
}
#endif
