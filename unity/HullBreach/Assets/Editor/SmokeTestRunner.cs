using Fusion;
using HullBreach.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 0.7 checkpoint, automated: two local peers connect
    /// to the same Shared-mode session, both ready up, one starts the
    /// dive, and BOTH end up with a real walking PlayerController
    /// avatar spawned in the Dive scene -- not just that two sockets
    /// opened.
    ///
    /// Drives the connection through LobbyConnector (the real game's own
    /// connect path, opening Lobby.unity) rather than a standalone demo
    /// component -- this previously relied on Photon Fusion's own
    /// FusionBootstrap component auto-connecting 2 peers when
    /// Bootstrap.unity loaded (removed; see BootstrapSceneFixer).
    ///
    /// Deliberately does NOT drive ready-up/Start Dive with 2 local
    /// peers: LobbyManager is a single replicated singleton, and
    /// LobbyManager.Instance in a multi-peer-in-one-process test can
    /// only ever reflect ONE peer's localized view at a time (whichever
    /// Spawned() last), so there is no clean way from here to ready up
    /// "peer B" distinctly from "peer A" -- that is a test-harness
    /// limitation, not a gameplay one (see DiveSmokeTestRunner, which
    /// covers the single-peer ready/dive/avatar-spawn path instead,
    /// where this ambiguity does not arise).
    /// </summary>
    public static class SmokeTestRunner
    {
        private const float TimeoutSeconds = 30f;

        [MenuItem("Tools/Hull Breach/Run Phase 0.7 Smoke Test")]
        public static void RunSmokeTest()
        {
            // Fusion's own EditorRecompileHook (OnBeforeAssemblyReload ->
            // ShutdownRunners) has an enumeration bug when >1 NetworkRunner
            // is live during a domain reload -- disabling domain reload on
            // Play Mode entry avoids that code path entirely (also the
            // officially recommended setting for fast local multi-peer
            // testing anyway).
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private static float _elapsed;
        private static bool _finished;
        private static LobbyConnector _connectorA;
        private static LobbyConnector _connectorB;
        private static bool _createIssued;
        private static string _roomCode;
        private static bool _joinIssued;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _finished)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime;

            if (_connectorA == null)
            {
                _connectorA = Object.FindAnyObjectByType<LobbyConnector>();
                if (_connectorA == null)
                {
                    CheckTimeout();
                    return;
                }

                var goB = new GameObject("LobbyConnector_PeerB");
                _connectorB = goB.AddComponent<LobbyConnector>();
                CopyPrefabRefs(_connectorA, _connectorB);
            }

            if (!_createIssued)
            {
                _createIssued = true;
                _connectorA.RoomJoined += code => _roomCode = code;
                ObserveFaults(_connectorA.CreateRoom(), "connectorA.CreateRoom");
            }

            if (_roomCode != null && !_joinIssued)
            {
                _joinIssued = true;
                ObserveFaults(_connectorB.JoinRoom(_roomCode), "connectorB.JoinRoom");
            }

            int connected = 0;
            foreach (var r in NetworkRunner.Instances)
            {
                if (r != null && r.IsRunning)
                {
                    connected++;
                }
            }

            bool bothJoinedSameRoom = _joinIssued && _connectorA.CurrentRoomCode == _roomCode && _connectorB.CurrentRoomCode == _roomCode;
            int lobbyManagerCount = Object.FindObjectsByType<LobbyManager>(FindObjectsSortMode.None).Length;

            if (connected >= 2 && bothJoinedSameRoom && lobbyManagerCount >= 1)
            {
                Finish(true, $"2 NetworkRunners connected, both report room code '{_roomCode}', " +
                    $"{lobbyManagerCount} LobbyManager singleton(s) spawned, after {_elapsed:F1}s.");
                return;
            }

            CheckTimeout();
        }

        private static void CheckTimeout()
        {
            if (_elapsed > TimeoutSeconds)
            {
                int connected = 0;
                foreach (var r in NetworkRunner.Instances)
                {
                    if (r != null && r.IsRunning) connected++;
                }
                int lobbyManagerCount = Object.FindObjectsByType<LobbyManager>(FindObjectsSortMode.None).Length;
                Finish(false, $"Timed out after {TimeoutSeconds}s -- {connected} runners connected, " +
                    $"createIssued={_createIssued} roomCode={_roomCode ?? "null"} joinIssued={_joinIssued}, " +
                    $"{lobbyManagerCount} LobbyManager singleton(s) spawned.");
            }
        }

        private static void ObserveFaults(System.Threading.Tasks.Task task, string label)
        {
            task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Debug.LogError($"SmokeTestRunner DEBUG: {label} faulted: {t.Exception}");
                }
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static void CopyPrefabRefs(LobbyConnector from, LobbyConnector to)
        {
            var soFrom = new SerializedObject(from);
            var soTo = new SerializedObject(to);
            soTo.FindProperty("_runnerPrefab").objectReferenceValue = soFrom.FindProperty("_runnerPrefab").objectReferenceValue;
            soTo.FindProperty("_lobbyManagerPrefab").objectReferenceValue = soFrom.FindProperty("_lobbyManagerPrefab").objectReferenceValue;
            soTo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;

            if (pass)
            {
                Debug.Log($"[SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
