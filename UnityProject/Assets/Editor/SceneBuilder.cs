using System.IO;
using Electoral.State;
using Electoral.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Electoral.EditorTools
{
    /// <summary>
    /// Builds the whitebox station: URP setup, materials, prefabs (Voter, VerifierTable, Booth, Urn) and
    /// Assets/Scenes/Main.unity. Run from the menu "Polling Station" or in batch mode with
    /// -executeMethod Electoral.EditorTools.SceneBuilder.BuildAll. Layout lives in the scene afterwards:
    /// move the anchors, lanes and prefab instances freely, nothing in code depends on these numbers.
    /// </summary>
    public static class SceneBuilder
    {
        const string Materials = "Assets/Materials";
        const string Prefabs = "Assets/Prefabs";
        const string Settings = "Assets/Settings";
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Polling Station/Build everything (URP, prefabs, Main scene)")]
        public static void BuildAll()
        {
            EnsureTmpEssentials();
            SetupUrp();
            Directory.CreateDirectory(Materials); Directory.CreateDirectory(Prefabs); Directory.CreateDirectory("Assets/Scenes");
            var voter = BuildVoterPrefab();
            var table = BuildVerifierPrefab();
            var booth = BuildBoothPrefab();
            var urn = BuildUrnPrefab();
            BuildMainScene(voter, table, booth, urn);
            AssetDatabase.SaveAssets();
            Debug.Log("[SceneBuilder] done: " + ScenePath);
        }

        // ------------------------------------------------------------------ project setup

        /// <summary>TextMeshPro needs its default font and shaders imported once. Asynchronous, so batch mode
        /// runs this first (see tools/build_unity_scene.sh) and then BuildAll.</summary>
        [MenuItem("Polling Station/Import TextMeshPro essentials")]
        public static void ImportTmpEssentials()
        {
            if (Directory.Exists("Assets/TextMesh Pro")) { if (Application.isBatchMode) EditorApplication.Exit(0); return; }
            const string pkg = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
            AssetDatabase.importPackageCompleted += _ => { if (Application.isBatchMode) EditorApplication.Exit(0); };
            AssetDatabase.importPackageFailed += (_, e) => { Debug.LogError("TMP import failed: " + e); if (Application.isBatchMode) EditorApplication.Exit(1); };
            AssetDatabase.ImportPackage(pkg, false);
        }

        static void EnsureTmpEssentials()
        {
            if (!Directory.Exists("Assets/TextMesh Pro"))
                Debug.LogWarning("TextMeshPro essentials are not imported: run 'Polling Station > Import TextMeshPro essentials' first.");
        }

        static void SetupUrp()
        {
            Directory.CreateDirectory(Settings);
            var rpPath = Settings + "/URP-Pipeline.asset";
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
            if (rp == null)
            {
                var data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, Settings + "/URP-Renderer.asset");
                rp = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(rp, rpPath);
            }
            GraphicsSettings.defaultRenderPipeline = rp;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = rp;
            }
            QualitySettings.SetQualityLevel(current, false);
            PlayerSettings.runInBackground = true;
        }

        // ------------------------------------------------------------------ helpers

        static Material Mat(string name, Color color, float smoothness = 0.2f)
        {
            var path = $"{Materials}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader);
            m.SetColor("_BaseColor", color); m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static GameObject Empty(string name, Transform parent, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            return go;
        }

        static GameObject Save(GameObject root, string name)
        {
            var path = $"{Prefabs}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ prefabs

        static GameObject BuildVoterPrefab()
        {
            var root = new GameObject("Voter");
            Prim(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0, 0.9f, 0), new Vector3(0.55f, 0.9f, 0.55f), Mat("VoterBody", Color.white, 0.4f));
            Prim(PrimitiveType.Cylinder, "ServingRing", root.transform, new Vector3(0, 0.03f, 0), new Vector3(1.0f, 0.01f, 1.0f), Mat("ServingRing", VisualStyle.ResourceBusy));
            // badges above the head, one per priority attribute; VoterView lines up the active ones
            (string n, Color c)[] badges =
            {
                ("Badge_Senior", VisualStyle.BadgeSenior), ("Badge_Mobility", VisualStyle.BadgeMobility),
                ("Badge_Pregnant", VisualStyle.BadgePregnant), ("Badge_Infant", VisualStyle.BadgeInfant),
                ("Badge_Official", VisualStyle.BadgeOfficial),
            };
            foreach (var (n, c) in badges)
                Prim(PrimitiveType.Cube, n, root.transform, new Vector3(0, 2.05f, 0), new Vector3(0.16f, 0.16f, 0.16f), Mat(n, c));
            Prim(PrimitiveType.Sphere, "InvalidMarker", root.transform, new Vector3(0, 2.6f, 0), new Vector3(0.35f, 0.35f, 0.35f), Mat("InvalidMarker", VisualStyle.InvalidDoc));
            root.AddComponent<VoterView>();
            return Save(root, "Voter");
        }

        static GameObject BuildVerifierPrefab()
        {
            // faces -X: voters stand at VoterPoint (-X side), the staff agent sits at +X
            var root = new GameObject("VerifierTable");
            var wood = Mat("Wood", new Color(0.55f, 0.40f, 0.26f));
            Prim(PrimitiveType.Cube, "Desk", root.transform, new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 2.2f), wood);
            Prim(PrimitiveType.Cylinder, "Indicator", root.transform, new Vector3(0, 0.93f, 0), new Vector3(0.6f, 0.03f, 0.6f), Mat("Indicator", VisualStyle.ResourceIdle));
            Prim(PrimitiveType.Capsule, "Staff", root.transform, new Vector3(0.9f, 0.9f, 0), new Vector3(0.55f, 0.9f, 0.55f), Mat("Staff", VisualStyle.ResourceIdle, 0.4f));
            Empty("VoterPoint", root.transform, new Vector3(-1.2f, 0, 0));
            root.AddComponent<ResourceView>().stage = 0;
            return Save(root, "VerifierTable");
        }

        static GameObject BuildBoothPrefab()
        {
            // open toward -X; the voter stands in the middle
            var root = new GameObject("Booth");
            var wall = Mat("BoothWall", new Color(0.35f, 0.30f, 0.50f));
            Prim(PrimitiveType.Cube, "BackWall", root.transform, new Vector3(0.95f, 1.1f, 0), new Vector3(0.12f, 2.2f, 2.0f), wall);
            Prim(PrimitiveType.Cube, "SideWallL", root.transform, new Vector3(0, 1.1f, -1.0f), new Vector3(2.0f, 2.2f, 0.12f), wall);
            Prim(PrimitiveType.Cube, "SideWallR", root.transform, new Vector3(0, 1.1f, 1.0f), new Vector3(2.0f, 2.2f, 0.12f), wall);
            Prim(PrimitiveType.Cylinder, "Indicator", root.transform, new Vector3(0, 0.02f, 0), new Vector3(1.5f, 0.02f, 1.5f), Mat("Indicator", VisualStyle.ResourceIdle));
            Empty("VoterPoint", root.transform, new Vector3(0, 0, 0));
            root.AddComponent<ResourceView>().stage = 1;
            return Save(root, "Booth");
        }

        static GameObject BuildUrnPrefab()
        {
            var root = new GameObject("Urn");
            Prim(PrimitiveType.Cube, "Box", root.transform, new Vector3(0.6f, 0.6f, 0), new Vector3(0.9f, 1.2f, 1.2f), Mat("UrnBox", new Color(0.85f, 0.85f, 0.88f)));
            Prim(PrimitiveType.Cube, "Slot", root.transform, new Vector3(0.6f, 1.21f, 0), new Vector3(0.7f, 0.03f, 0.1f), Mat("UrnSlot", new Color(0.05f, 0.05f, 0.05f)));
            Prim(PrimitiveType.Cylinder, "Indicator", root.transform, new Vector3(-0.2f, 0.02f, 0), new Vector3(1.3f, 0.02f, 1.3f), Mat("Indicator", VisualStyle.ResourceIdle));
            Empty("VoterPoint", root.transform, new Vector3(-0.9f, 0, 0));
            root.AddComponent<ResourceView>().stage = 2;
            return Save(root, "Urn");
        }

        // ------------------------------------------------------------------ scene

        static void BuildMainScene(GameObject voterPrefab, GameObject tablePrefab, GameObject boothPrefab, GameObject urnPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // light + camera
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.15f; light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.10f, 0.12f, 0.15f);
            cam.fieldOfView = 50f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 200f;
            camGo.AddComponent<AudioListener>();

            // floor and walls
            var station = new GameObject("Station").transform;
            var floor = Prim(PrimitiveType.Plane, "Floor", station, new Vector3(1, 0, 0), new Vector3(4.8f, 1, 2.2f), Mat("Floor", new Color(0.30f, 0.32f, 0.36f), 0.1f), collider: true);
            var wallMat = Mat("Wall", new Color(0.82f, 0.80f, 0.74f));
            Prim(PrimitiveType.Cube, "WallBack", station, new Vector3(1, 0.5f, 11), new Vector3(48, 1, 0.3f), wallMat);
            Prim(PrimitiveType.Cube, "WallFront", station, new Vector3(1, 0.5f, -11), new Vector3(48, 1, 0.3f), wallMat);
            Prim(PrimitiveType.Cube, "WallLeft", station, new Vector3(-23, 0.5f, 0), new Vector3(0.3f, 1, 22), wallMat);
            Prim(PrimitiveType.Cube, "WallRight", station, new Vector3(25, 0.5f, 0), new Vector3(0.3f, 1, 22), wallMat);

            // entrance / exit
            var anchors = new GameObject("Anchors").transform;
            var entrance = new GameObject("Entrance").AddComponent<ZoneAnchor>();
            entrance.kind = ZoneKind.Entrance; entrance.transform.SetParent(anchors, false);
            entrance.transform.SetPositionAndRotation(new Vector3(-20f, 0, 7f), Quaternion.Euler(0, 90, 0));
            var exit = new GameObject("Exit").AddComponent<ZoneAnchor>();
            exit.kind = ZoneKind.Exit; exit.transform.SetParent(anchors, false);
            exit.transform.SetPositionAndRotation(new Vector3(23f, 0, 8f), Quaternion.Euler(0, 90, 0));
            Prim(PrimitiveType.Cube, "EntrancePad", entrance.transform, new Vector3(0, 0.01f, 0), new Vector3(2.2f, 0.02f, 2.2f), Mat("PadGreen", new Color(0.25f, 0.7f, 0.35f)));
            Prim(PrimitiveType.Cube, "ExitPad", exit.transform, new Vector3(0, 0.01f, 0), new Vector3(2.2f, 0.02f, 2.2f), Mat("PadRed", new Color(0.75f, 0.3f, 0.3f)));

            // lanes: the transform is the head slot, forward points to the back of the line (-X here)
            MakeLane(anchors, "LaneVerification", Stage0, new Vector3(-9.5f, 0, 0), spacing: 0.8f, perRow: 12);
            MakeLane(anchors, "LaneBooth", 1, new Vector3(4.5f, 0, 0), spacing: 0.8f, perRow: 12);
            MakeLane(anchors, "LaneUrn", 2, new Vector3(17f, 0, 0), spacing: 0.8f, perRow: 10);

            // resources
            for (int i = 0; i < 3; i++) Place(tablePrefab, station, $"Verifier {i}", new Vector3(-7f, 0, (i - 1) * 4f), 0, i);
            for (int i = 0; i < 2; i++) Place(boothPrefab, station, $"Booth {i}", new Vector3(7.5f, 0, (i - 0.5f) * 5f), 1, i);
            Place(urnPrefab, station, "Urn 0", new Vector3(19.6f, 0, 0), 2, 0);

            // zone signs
            Sign(station, "ENTRANCE", new Vector3(-20f, 2.2f, 10.6f)); Sign(station, "EXIT", new Vector3(23f, 2.2f, 10.6f));
            Sign(station, "VERIFICATION", new Vector3(-7f, 2.2f, 10.6f)); Sign(station, "BOOTHS", new Vector3(7.5f, 2.2f, 10.6f)); Sign(station, "URN", new Vector3(19.6f, 2.2f, 10.6f));

            // camera poses
            var poses = new GameObject("CameraPoses").transform;
            var overview = Pose(poses, "Overview", new Vector3(1.5f, 30f, -37f), new Vector3(1.5f, 0f, 1.5f));
            var topDown = Pose(poses, "TopDown", new Vector3(1.5f, 48f, 0f), new Vector3(1.5f, 0f, 0.01f));
            cam.transform.SetPositionAndRotation(overview.position, overview.rotation);

            // controllers
            var app = new GameObject("App");
            var mapper = app.AddComponent<LocationMapper>();
            mapper.entrance = entrance.transform; mapper.exit = exit.transform;
            var poolGo = new GameObject("VoterPool");
            poolGo.transform.SetParent(app.transform, false);
            poolGo.AddComponent<VoterPool>().prefab = voterPrefab.GetComponent<VoterView>();
            app.AddComponent<SimController>();
            app.AddComponent<StationView>();
            var rigGo = new GameObject("CameraRig");
            var rig = rigGo.AddComponent<CameraRig>();
            var so = new SerializedObject(rig);
            so.FindProperty("cam").objectReferenceValue = cam;
            so.FindProperty("overviewPose").objectReferenceValue = overview;
            so.FindProperty("topDownPose").objectReferenceValue = topDown;
            so.ApplyModifiedPropertiesWithoutUndo();
            var hudGo = new GameObject("HudRoot");
            hudGo.AddComponent<UI.Hud>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        const int Stage0 = 0;

        static void MakeLane(Transform parent, string name, int stage, Vector3 head, float spacing, int perRow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(head, Quaternion.Euler(0, 270, 0)); // forward = -X
            var lane = go.AddComponent<Lane>();
            lane.stage = stage; lane.spacing = spacing; lane.slotsPerRow = perRow; lane.rowSpacing = 1f;
        }

        static void Place(GameObject prefab, Transform parent, string name, Vector3 pos, int stage, int index)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.localPosition = pos;
            var rv = go.GetComponent<ResourceView>();
            rv.stage = stage; rv.index = index;
        }

        static void Sign(Transform parent, string text, Vector3 pos)
        {
            var go = new GameObject("Sign " + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = text; t.fontSize = 6; t.alignment = TextAlignmentOptions.Center; t.color = Color.white;
            t.rectTransform.sizeDelta = new Vector2(10, 1.5f);
        }

        static Transform Pose(Transform parent, string name, Vector3 pos, Vector3 lookAt)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(lookAt - pos, Vector3.up);
            return go.transform;
        }
    }
}
