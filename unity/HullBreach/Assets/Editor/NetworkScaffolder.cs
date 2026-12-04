using Fusion;
using HullBreach.Networking;
using HullBreach.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// One-shot scaffolding for MVP_PLAN Phase 0.7/1.1-1.4: builds the
    /// NetworkRunner prefab and the NetworkPlayer prefab via the Editor
    /// API (never hand-authored YAML, so GUIDs/component wiring are
    /// always correct), and wires FusionBootstrap into the Bootstrap
    /// scene so two local peers can be started for the Phase 0.7 smoke
    /// test. Safe to re-run -- overwrites existing prefabs/wiring with
    /// the current component set rather than erroring.
    /// </summary>
    public static class NetworkScaffolder
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/NetworkPlayer.prefab";
        private const string RunnerPrefabPath = "Assets/Prefabs/NetworkRunnerPrefab.prefab";

        [MenuItem("Tools/Hull Breach/Create Network Prefabs + Wire Bootstrap")]
        public static void CreateNetworkPrefabsAndWireBootstrap()
        {
            NetworkObject playerPrefab = CreatePlayerPrefab();
            NetworkRunner runnerPrefab = CreateRunnerPrefab(playerPrefab);
            WireBootstrapScene(runnerPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("NetworkScaffolder: done.");
        }

        private const string LobbyManagerPrefabPath = "Assets/Prefabs/LobbyManagerSingleton.prefab";

        [MenuItem("Tools/Hull Breach/Create Lobby Prefab + Wire Lobby Scene")]
        public static void CreateLobbyPrefabAndWireLobbyScene()
        {
            CreateLobbyManagerPrefab();
            if (AssetDatabase.LoadAssetAtPath<NetworkRunner>(RunnerPrefabPath) == null)
            {
                Debug.LogError($"{nameof(NetworkScaffolder)}: {RunnerPrefabPath} doesn't exist yet -- run " +
                    "'Create Network Prefabs + Wire Bootstrap' first.");
                return;
            }

            WireLobbyScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("NetworkScaffolder: lobby wiring done.");
        }

        private static NetworkObject CreateLobbyManagerPrefab()
        {
            GameObject root = new("LobbyManagerSingleton");
            root.AddComponent<NetworkObject>();
            root.AddComponent<LobbyManager>();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, LobbyManagerPrefabPath);
            Object.DestroyImmediate(root);

            NetworkObject savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(LobbyManagerPrefabPath);
            Debug.Log($"NetworkScaffolder: wrote {LobbyManagerPrefabPath}.");
            return savedPrefab;
        }

        private static void WireLobbyScene()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");

            // Re-load by path AFTER the scene switch rather than trusting
            // the parameters passed in from before it -- OpenScene can
            // unload/fake-null previously-loaded asset references that
            // nothing else in the open scene still holds onto.
            NetworkRunner runnerPrefab = AssetDatabase.LoadAssetAtPath<NetworkRunner>(RunnerPrefabPath);
            NetworkObject lobbyManagerPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(LobbyManagerPrefabPath);

            GameObject existing = GameObject.Find("LobbyConnector");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject connectorGo = new("LobbyConnector");
            LobbyConnector connector = connectorGo.AddComponent<LobbyConnector>();

            var so = new SerializedObject(connector);
            so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;
            so.FindProperty("_lobbyManagerPrefab").objectReferenceValue = lobbyManagerPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Minimal IMGUI lobby UI (create/join/ready-up) so a human
            // can actually click through this in Play Mode -- real
            // Canvas/TMP UI is Phase 8, but Phase 1.6's human playtest
            // checkpoint needs *something* clickable now.
            LobbyDebugUI debugUi = connectorGo.AddComponent<LobbyDebugUI>();
            var debugUiSo = new SerializedObject(debugUi);
            debugUiSo.FindProperty("_connector").objectReferenceValue = connector;
            debugUiSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"NetworkScaffolder: wired LobbyConnector + LobbyDebugUI into Lobby.unity (runnerPrefab={(runnerPrefab == null ? "NULL" : "ok")}, lobbyManagerPrefab={(lobbyManagerPrefab == null ? "NULL" : "ok")}).");
        }

        private static NetworkObject CreatePlayerPrefab()
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "NetworkPlayer";
            // Capsule primitive comes with a CapsuleCollider we don't want alongside CharacterController.
            Object.DestroyImmediate(root.GetComponent<CapsuleCollider>());

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            NetworkObject netObj = root.AddComponent<NetworkObject>();

            NetworkTransform netTransform = root.AddComponent<NetworkTransform>();

            GameObject cameraPivot = new("CameraPivot");
            cameraPivot.transform.SetParent(root.transform, false);
            cameraPivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Camera cam = cameraPivot.AddComponent<Camera>();
            cameraPivot.AddComponent<AudioListener>();

            PlayerController controller = root.AddComponent<PlayerController>();
            PlayerInteractor interactor = root.AddComponent<PlayerInteractor>();
            root.AddComponent<Inventory>();
            root.AddComponent<HullBreach.Gameplay.PlayerSectionTracker>();

            // Wire the serialized private fields via SerializedObject
            // (these are [SerializeField] private, not public setters --
            // this is the correct, supported way to set them from an
            // Editor script without changing their access level).
            var so = new SerializedObject(controller);
            so.FindProperty("_cameraPivot").objectReferenceValue = cameraPivot.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("_eyeCamera").objectReferenceValue = cam;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);

            NetworkObject savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(PlayerPrefabPath);
            Debug.Log($"NetworkScaffolder: wrote {PlayerPrefabPath}.");
            return savedPrefab;
        }

        private static NetworkRunner CreateRunnerPrefab(NetworkObject playerPrefab)
        {
            GameObject root = new("NetworkRunnerPrefab");
            NetworkRunner runner = root.AddComponent<NetworkRunner>();
            runner.ProvideInput = true;

            PlayerNetworkSpawner spawner = root.AddComponent<PlayerNetworkSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("_playerPrefab").objectReferenceValue = playerPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, RunnerPrefabPath);
            Object.DestroyImmediate(root);

            NetworkRunner savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkRunner>(RunnerPrefabPath);
            Debug.Log($"NetworkScaffolder: wrote {RunnerPrefabPath}.");
            return savedPrefab;
        }

        private static void WireBootstrapScene(NetworkRunner runnerPrefab)
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Bootstrap.unity");

            GameObject existing = GameObject.Find("FusionBootstrap");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject bootstrapGo = new("FusionBootstrap");
            FusionBootstrap bootstrap = bootstrapGo.AddComponent<FusionBootstrap>();
            bootstrap.RunnerPrefab = runnerPrefab;
            bootstrap.StartMode = FusionBootstrap.StartModes.Automatic;
            bootstrap.AutoStartAs = GameMode.Shared;
            bootstrap.AutoClients = 2; // Multi-peer + Shared mode: AutoClients IS the total peer count here (no separate "host" peer exists in Shared mode), so 2 = both smoke-test peers.
            bootstrap.DefaultRoomName = "HullBreach-SmokeTest";

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("NetworkScaffolder: wired FusionBootstrap into Bootstrap.unity.");
        }
    }
}
