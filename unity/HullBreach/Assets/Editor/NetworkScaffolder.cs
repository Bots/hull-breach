using Fusion;
using HullBreach.Networking;
using HullBreach.Player;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;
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
            NetworkObject relayBeaconPrefab = CreateRelayBeaconPrefab();
            NetworkObject playerPrefab = CreatePlayerPrefab(relayBeaconPrefab);
            CreateRunnerPrefab(playerPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("NetworkScaffolder: done. (Bootstrap.unity's wiring is BootstrapSceneFixer's " +
                "job now, not this method's -- see its doc comment for why re-adding FusionBootstrap " +
                "here would silently reintroduce the blue-screen bug it fixed.)");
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
            root.AddComponent<NetworkObject>().MasterOwned();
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

            // The front end (title, join, crew room). It finds the connector itself, but wire it anyway.
            var menu = connectorGo.AddComponent<HullBreach.UI.MainMenuView>();
            var menuSo = new SerializedObject(menu);
            menuSo.FindProperty("_connector").objectReferenceValue = connector;
            menuSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"NetworkScaffolder: wired LobbyConnector + MainMenuView into Lobby.unity (runnerPrefab={(runnerPrefab == null ? "NULL" : "ok")}, lobbyManagerPrefab={(lobbyManagerPrefab == null ? "NULL" : "ok")}).");
        }

        private static NetworkObject CreatePlayerPrefab(NetworkObject relayBeaconPrefab)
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
            cam.nearClipPlane = 0.02f; // first-person arms and items sit a few centimetres from the eye
            // Temporal AA: stops the panel seams, grating and thin rails from shimmering.
            var hdCam = cameraPivot.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            hdCam.antialiasing = UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            cameraPivot.AddComponent<AudioListener>();

            PlayerController controller = root.AddComponent<PlayerController>();
            PlayerInteractor interactor = root.AddComponent<PlayerInteractor>();
            root.AddComponent<Inventory>();
            root.AddComponent<HullBreach.Gameplay.PlayerSectionTracker>();
            PlayerItemUser itemUser = root.AddComponent<PlayerItemUser>();
            root.AddComponent<PlayerWeapons>();
            root.AddComponent<PlayerAvatar>();
            root.AddComponent<FirstPersonView>();
            root.AddComponent<VoiceNetworkObject>();
            SkillTreeScaffolder.ConfigurePlayerSkills(root.AddComponent<PlayerSkills>()); // skill tree: ghost call, scans

            // Footsteps: four generated metal-deck variants (tools/generate_audio.py).
            PlayerFootsteps footsteps = root.AddComponent<PlayerFootsteps>();
            var footstepsSo = new SerializedObject(footsteps);
            SerializedProperty clips = footstepsSo.FindProperty("_clips");
            clips.arraySize = 4;
            for (int i = 0; i < 4; i++)
            {
                clips.GetArrayElementAtIndex(i).objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/SFX/footstep_metal_{i + 1:00}.ogg");
            }

            footstepsSo.ApplyModifiedPropertiesWithoutUndo();

            // Phase 3.4: Speaker lives as a CHILD of the player's own
            // NetworkObject, not a separate prefab -- VoiceNetworkObject.
            // SetupSpeaker() checks GetComponentsInChildren<Speaker>()
            // before falling back to FusionVoiceClient.SpeakerPrefab, so
            // this is both simpler to wire AND means VoiceClarityDriver
            // can read transform.position directly as the remote
            // speaker's position without any extra lookup.
            GameObject voiceSpeakerGo = new("VoiceSpeaker");
            voiceSpeakerGo.transform.SetParent(root.transform, false);
            AudioSource speakerAudioSource = voiceSpeakerGo.AddComponent<AudioSource>();
            speakerAudioSource.spatialBlend = 1f; // 3D positional -- clarity-driven distortion should still feel like it's coming from the speaking player.
            voiceSpeakerGo.AddComponent<Speaker>();
            voiceSpeakerGo.AddComponent<HullBreach.Comms.VoiceDistortionFilter>();
            voiceSpeakerGo.AddComponent<HullBreach.Comms.VoiceClarityDriver>();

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

            var itemUserSo = new SerializedObject(itemUser);
            itemUserSo.FindProperty("_relayBeaconPrefab").objectReferenceValue = relayBeaconPrefab;
            itemUserSo.ApplyModifiedPropertiesWithoutUndo();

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

            // Phase 3.3/3.4: mic input (Recorder) is one physical device
            // per client regardless of which NetworkObject is "yours",
            // so it lives on the Runner (matches Photon's own
            // RunnerAndVoice.prefab Fusion demo) rather than on each
            // player prefab -- FusionVoiceClient.PrimaryRecorder is how
            // VoiceNetworkObject.SetupRecorder() finds it for whichever
            // player object the local client ends up owning.
            GameObject recorderGo = new("Recorder");
            recorderGo.transform.SetParent(root.transform, false);
            Recorder recorder = recorderGo.AddComponent<Recorder>();
            recorder.TransmitEnabled = true;
            recorder.RecordingEnabled = true;

            FusionVoiceClient voiceClient = root.AddComponent<FusionVoiceClient>();
            voiceClient.PrimaryRecorder = recorder;
            voiceClient.AutoConnectAndJoin = true;
            // UseFusionAppSettings/UseFusionAuthValues default true already.

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, RunnerPrefabPath);
            Object.DestroyImmediate(root);

            NetworkRunner savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkRunner>(RunnerPrefabPath);
            Debug.Log($"NetworkScaffolder: wrote {RunnerPrefabPath}.");
            return savedPrefab;
        }

        private const string RelayBeaconPrefabPath = "Assets/Prefabs/RelayBeacon.prefab";

        private static NetworkObject CreateRelayBeaconPrefab()
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            root.name = "RelayBeacon";
            root.transform.localScale = new Vector3(0.4f, 0.3f, 0.4f);

            SphereCollider overrideCollider = root.AddComponent<SphereCollider>();
            overrideCollider.isTrigger = true;
            overrideCollider.radius = 8f; // matches ClarityCalculator.DefaultClearRadius -- "restores clarity to full within its radius" reads most naturally as "as good as standing next to the speaker".

            root.AddComponent<NetworkObject>();
            root.AddComponent<HullBreach.Comms.ClarityOverrideZone>();
            HullBreach.Gameplay.RelayBeacon beacon = root.AddComponent<HullBreach.Gameplay.RelayBeacon>();

            var so = new SerializedObject(beacon);
            so.FindProperty("_overrideCollider").objectReferenceValue = overrideCollider;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, RelayBeaconPrefabPath);
            Object.DestroyImmediate(root);

            NetworkObject savedPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(RelayBeaconPrefabPath);
            Debug.Log($"NetworkScaffolder: wrote {RelayBeaconPrefabPath}.");
            return savedPrefab;
        }
    }
}
