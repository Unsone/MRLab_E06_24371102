using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace MRLab.Editor
{
    public static class PCPresentationUpgrade
    {
        // Whole assemblies from render_lab.py: the island and everything resting on it.
        // Background shelves, their bottles, rear cabinets and stools stay intact.
        private static readonly string[] RemovedIslandObjects =
        {
            "Island plinth", "Island body", "Stone top", "Front cabinet", "Brass pull", "Drawer inset",
            "Magnetic stirrer", "Stirrer top", "Control knob", "Small flask on stirrer", "Display",
            "Retort base", "Retort vertical", "Retort clamp", "Clamp joint", "Thermometer",
            "Thermometer mark", "Tube rack", "Rack feet", "Test tube", "Round tube bottom",
            "Tube solution", "Laboratory notes", "Pencil"
        };

        private static bool BelongsToRemovedIsland(string name)
        {
            name = name.Replace('_', ' ');
            return System.Array.Exists(RemovedIslandObjects, part => name == part ||
                name.StartsWith(part + ".", System.StringComparison.Ordinal) ||
                (name.StartsWith(part + " ", System.StringComparison.Ordinal) &&
                 int.TryParse(name.Substring(part.Length + 1), out _)));
        }
        // Work in a review scene until layout and interaction have been verified.
        public static void CreatePreview()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/PC/01_PC_Main.unity");
            var ui = Object.FindObjectOfType<ExperimentUIController>();
            var fluid = ui.experiment.gameObject.AddComponent<LightweightPour>();
            var fluidMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            fluidMaterial.color = new Color(.035f, .49f, .68f);
            fluidMaterial.SetFloat("_Smoothness", .9f);
            fluidMaterial.SetFloat("_Cull", 0);
            const string liquidPath = "Assets/_Project/Materials/FlipLiquid.mat";
            var savedFluidMaterial = AssetDatabase.LoadAssetAtPath<Material>(liquidPath);
            if (!savedFluidMaterial) { AssetDatabase.CreateAsset(fluidMaterial, liquidPath); savedFluidMaterial = fluidMaterial; }
            fluid.material = savedFluidMaterial;
            ui.experiment.flipPour = null;
            ui.experiment.lightweightPour = fluid;
            foreach (var item in ui.experiment.reagents)
            {
                var contents = item.transform.Find("ReagentLiquid");
                if (contents && contents.GetComponent<MeshFilter>()) contents.gameObject.AddComponent<LiquidSurfaceMotion>();
            }
            var canvas = ui.GetComponent<Canvas>();
            var camera = Camera.main;
            camera.transform.position = new Vector3(.65f, 1.85f, -2.05f);
            camera.transform.LookAt(new Vector3(0,1.12f,0));
            camera.rect = new Rect(0, 0, 1, 1);
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler) Object.DestroyImmediate(scaler);
            var root = (RectTransform)canvas.transform;
            root.sizeDelta = new Vector2(640, 800);
            root.position = new Vector3(-1.35f, 1.65f, .05f);
            root.rotation = Quaternion.Euler(0, -15, 0);
            root.localScale = Vector3.one * .0012f;
            // Move live widgets out of the old edge bars, preserving their bindings.
            Place(ui.steps.rectTransform, root, new Vector2(24, -120), new Vector2(590, 330));
            Place(ui.message.rectTransform, root, new Vector2(24, -460), new Vector2(590, 90));
            Place(ui.status.rectTransform, root, new Vector2(24, -555), new Vector2(590, 100));
            Place(ui.selection.rectTransform, root, new Vector2(24, -665), new Vector2(590, 55));
            Place((RectTransform)ui.resetButton.transform, root, new Vector2(390, -735), new Vector2(220, 48));
            Place((RectTransform)ui.progressFill.transform.parent, root, new Vector2(24, -725), new Vector2(590, 5));
            foreach (Transform child in root)
                if (child.name == "StepsPanel" || child.name == "TopBar" || child.name == "BottomBar") child.gameObject.SetActive(false);
            var background = root.gameObject.GetComponent<Image>();
            if (!background) background = root.gameObject.AddComponent<Image>();
            background.color = new Color(.025f, .065f, .09f, .96f);
            var title = new GameObject("PanelTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            var text = title.GetComponent<TextMeshProUGUI>();
            text.font = ui.steps.font;
            text.text = "大象牙膏实验\n实验引导与操作";
            text.fontSize = 30;
            text.raycastTarget = false;
            Place(text.rectTransform, root, new Vector2(24, -20), new Vector2(590, 90));
            var environmentAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/AdvancedLab/AdvancedLab.fbx");
            if (!environmentAsset) throw new System.Exception("Exported laboratory model missing");
            foreach (var t in Object.FindObjectsOfType<Transform>())
                if (t.name == "Floor" || t.name == "BackWall" || t.name == "WallStripe") t.gameObject.SetActive(false);
            var environment = (GameObject)PrefabUtility.InstantiatePrefab(environmentAsset);
            environment.name = "AdvancedLaboratory";
            // Preserve complete furniture assemblies: deleting by renderer centre
            // removed supports while leaving caps, glassware and handles floating.
            environment.transform.position = new Vector3(0, 0, 1.8f);
            Directory.CreateDirectory("Assets/_Project/Materials/AdvancedLab");
            var materials = new System.Collections.Generic.Dictionary<Material, Material>();
            var removed = new System.Collections.Generic.List<string>();
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>())
            {
                if (BelongsToRemovedIsland(renderer.gameObject.name))
                {
                    removed.Add(renderer.gameObject.name);
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                // Preserve the interactive table; omit offline props occupying its working volume.
                var mapped = renderer.sharedMaterials;
                for (int i = 0; i < mapped.Length; i++)
                {
                    var source = mapped[i];
                    if (!source) continue;
                    if (!materials.TryGetValue(source, out var replacement))
                    {
                        string path = "Assets/_Project/Materials/AdvancedLab/Material_" + materials.Count + ".mat";
                        replacement = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!replacement)
                        {
                            replacement = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                            AssetDatabase.CreateAsset(replacement, path);
                        }
                        replacement.color = source.HasProperty("_Color") ? source.color : new Color(.55f, .62f, .65f);
                        replacement.SetFloat("_Smoothness", .35f);
                        materials.Add(source, replacement);
                    }
                    mapped[i] = replacement;
                }
                renderer.sharedMaterials = mapped;
            }
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>())
                if (BelongsToRemovedIsland(renderer.gameObject.name))
                    throw new System.Exception("Old island object still visible: " + renderer.name);
            if (removed.Count < 30) throw new System.Exception("Island cleanup matched too few objects: " + removed.Count);
            File.WriteAllLines("Logs/RemovedIslandObjects.txt", removed);
            foreach (var light in Object.FindObjectsOfType<Light>())
            {
                light.color = new Color(1f, .97f, .93f);
                light.intensity = 1.1f;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(38, -40, 0);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.65f, .66f, .7f);
            RenderSettings.ambientEquatorColor = new Color(.56f, .58f, .60f);
            RenderSettings.ambientGroundColor = new Color(.22f, .23f, .24f);
            camera.backgroundColor = new Color(.48f, .54f, .60f);
            var cameraData = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (cameraData) cameraData.renderPostProcessing = true;
            var volume = new GameObject("WarmLaboratoryGrade").AddComponent<UnityEngine.Rendering.Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var balance = profile.Add<UnityEngine.Rendering.Universal.WhiteBalance>();
            balance.temperature.Override(0);
            var tone = profile.Add<UnityEngine.Rendering.Universal.Tonemapping>();
            tone.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);
            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>();
            bloom.intensity.Override(.12f);
            bloom.threshold.Override(1.2f);
            string profilePath = "Assets/_Project/Materials/AdvancedLab/NeutralDaylightGrade.asset";
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(profilePath);
            if (existing) volume.sharedProfile = existing;
            else
            {
                AssetDatabase.CreateAsset(profile, profilePath);
                foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
                volume.sharedProfile = profile;
            }
            Directory.CreateDirectory("Assets/_Project/Scenes/Test");
            EditorSceneManager.SaveScene(scene, "Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity");
            File.WriteAllText("Logs/PCPresentationUpgrade.txt", "Spatial UI preview scene created. Main PC scene/build not replaced until validation.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Builds/PC_Preview");
            string generatedBindings = "Builds/PC_Preview/RuntimeActionBindings.json";
            if (File.Exists(generatedBindings)) File.Delete(generatedBindings);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity" },
                locationPathName = "Builds/PC_Preview/ElephantToothpaste.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            File.WriteAllText("Logs/PCPresentationBuild.txt", report.summary.result + " errors=" + report.summary.totalErrors);
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        private static void Place(RectTransform widget, Transform parent, Vector2 position, Vector2 size)
        {
            widget.SetParent(parent, false);
            widget.anchorMin = widget.anchorMax = widget.pivot = new Vector2(0, 1);
            widget.anchoredPosition = position;
            widget.sizeDelta = size;
            widget.localScale = Vector3.one;
        }
    }
}
