using HullBreach.Gameplay;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 1.6 checkpoint content: a plain greybox room (floor
    /// + four walls, primitives only -- the real hand-built layout is
    /// Phase 2) plus one networked <see cref="TestButtonProp"/>, so the
    /// human playtest actually has something to walk on and interact
    /// with once "Start Dive" loads the Dive scene. Built via the Editor
    /// API for the same reason every other scaffolder here is: GUIDs and
    /// component wiring stay correct, nothing is hand-authored YAML.
    /// Safe to re-run.
    ///
    /// Also lays down a minimal Phase 2.3/2.4 example -- one
    /// <see cref="Airlock"/> splitting the room into two CommsZone-tagged
    /// halves ("A"/"B") -- purely so those scripts have something real
    /// to compile/wire against ahead of the actual hand-built layout
    /// (Phase 2.1/2.2), which is level-design work, not scripting.
    /// </summary>
    public static class DiveSceneScaffolder
    {
        private const string TestButtonPrefabPath = "Assets/Prefabs/TestButtonProp.prefab";
        private const string AirlockPrefabPath = "Assets/Prefabs/Airlock.prefab";

        [MenuItem("Tools/Hull Breach/Create Dive Test Room")]
        public static void CreateDiveTestRoom()
        {
            CreateTestButtonPrefab();
            CreateAirlockPrefab();
            WireDiveScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("DiveSceneScaffolder: Dive test room done.");
        }

        private static NetworkObject CreateTestButtonPrefab()
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "TestButtonProp";
            root.transform.localScale = new Vector3(0.6f, 0.6f, 0.3f);

            Renderer renderer = root.GetComponent<Renderer>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse"));
            material.color = Color.red;
            renderer.sharedMaterial = material;

            root.AddComponent<NetworkObject>().MasterOwned();
            TestButtonProp prop = root.AddComponent<TestButtonProp>();

            var so = new SerializedObject(prop);
            so.FindProperty("_renderer").objectReferenceValue = renderer;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, TestButtonPrefabPath);
            Object.DestroyImmediate(root);

            NetworkObject savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
            Debug.Log($"DiveSceneScaffolder: wrote {TestButtonPrefabPath}.");
            return savedPrefab;
        }

        private static NetworkObject CreateAirlockPrefab()
        {
            GameObject root = new("Airlock");

            GameObject doorPanel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            doorPanel.name = "DoorPanel";
            doorPanel.transform.SetParent(root.transform, false);
            doorPanel.transform.localScale = new Vector3(4f, 3f, 0.3f);
            Renderer renderer = doorPanel.GetComponent<Renderer>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse"));
            material.color = new Color(0.9f, 0.6f, 0.1f);
            renderer.sharedMaterial = material;
            BoxCollider blockingCollider = doorPanel.GetComponent<BoxCollider>();

            root.AddComponent<NetworkObject>().MasterOwned();
            Airlock airlock = root.AddComponent<Airlock>();

            var so = new SerializedObject(airlock);
            so.FindProperty("_doorPanel").objectReferenceValue = doorPanel.transform;
            so.FindProperty("_blockingCollider").objectReferenceValue = blockingCollider;
            so.FindProperty("_openLocalPosition").vector3Value = new Vector3(0f, 3f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, AirlockPrefabPath);
            Object.DestroyImmediate(root);

            NetworkObject savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(AirlockPrefabPath);
            Debug.Log($"DiveSceneScaffolder: wrote {AirlockPrefabPath}.");
            return savedPrefab;
        }

        private static void WireDiveScene()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Dive.unity");

            // Re-load by path AFTER the scene switch, not the parameter
            // passed in from before it -- see NetworkScaffolder's
            // WireLobbyScene for why (OpenScene can fake-null asset
            // references nothing in the newly-opened scene still holds).
            NetworkObject buttonPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
            NetworkObject airlockPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(AirlockPrefabPath);

            GameObject existingRoom = GameObject.Find("TestRoom");
            if (existingRoom != null)
            {
                Object.DestroyImmediate(existingRoom);
            }

            GameObject existingBootstrap = GameObject.Find("DiveSceneBootstrap");
            if (existingBootstrap != null)
            {
                Object.DestroyImmediate(existingBootstrap);
            }

            GameObject room = new("TestRoom");
            BuildFloor(room.transform);
            BuildWall(room.transform, "Wall_North", new Vector3(0f, 1.5f, 10f), new Vector3(20f, 3f, 0.3f));
            BuildWall(room.transform, "Wall_South", new Vector3(0f, 1.5f, -10f), new Vector3(20f, 3f, 0.3f));
            BuildWall(room.transform, "Wall_East", new Vector3(10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));
            BuildWall(room.transform, "Wall_West", new Vector3(-10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));

            // Phase 2.3/2.4 example: a divider splitting the room into
            // "A" (south) and "B" (north) halves, with a 4m gap at its
            // center for the Airlock prefab instance to occupy.
            BuildWall(room.transform, "Divider_Left", new Vector3(-6f, 1.5f, 0f), new Vector3(8f, 3f, 0.3f));
            BuildWall(room.transform, "Divider_Right", new Vector3(6f, 1.5f, 0f), new Vector3(8f, 3f, 0.3f));

            BuildCommsZone(room.transform, "CommsZone_A", "A", new Vector3(0f, 1f, -5f), new Vector3(20f, 3f, 10f));
            BuildCommsZone(room.transform, "CommsZone_B", "B", new Vector3(0f, 1f, 5f), new Vector3(20f, 3f, 10f));

            GameObject bootstrapGo = new("DiveSceneBootstrap");
            DiveSceneBootstrap bootstrap = bootstrapGo.AddComponent<DiveSceneBootstrap>();
            var so = new SerializedObject(bootstrap);
            so.FindProperty("_testButtonPrefab").objectReferenceValue = buttonPrefab;
            so.FindProperty("_testButtonSpawnPosition").vector3Value = new Vector3(0f, 1f, 3f);
            so.FindProperty("_airlockPrefab").objectReferenceValue = airlockPrefab;
            so.FindProperty("_airlockSpawnPosition").vector3Value = new Vector3(0f, 1.5f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"DiveSceneScaffolder: wired TestRoom + DiveSceneBootstrap into Dive.unity " +
                $"(buttonPrefab={(buttonPrefab == null ? "NULL" : "ok")}, airlockPrefab={(airlockPrefab == null ? "NULL" : "ok")}).");
        }

        private static void BuildCommsZone(Transform parent, string name, string sectionId, Vector3 position, Vector3 scale)
        {
            GameObject zone = new(name);
            zone.transform.SetParent(parent, false);
            zone.transform.localPosition = position;

            BoxCollider collider = zone.AddComponent<BoxCollider>();
            collider.size = scale;
            collider.isTrigger = true;

            CommsZone commsZone = zone.AddComponent<CommsZone>();
            var so = new SerializedObject(commsZone);
            so.FindProperty("_sectionId").stringValue = sectionId;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildFloor(Transform parent)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(parent, false);
            floor.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
        }

        private static void BuildWall(Transform parent, string name, Vector3 position, Vector3 scale)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = position;
            wall.transform.localScale = scale;
        }
    }
}
