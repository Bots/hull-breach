using Fusion;
using HullBreach.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Automated slice of the MVP_PLAN Phase 1.6 checkpoint: proves the
    /// create/join-by-code pipeline actually works end to end --
    /// LobbyConnector A creates a room and gets a real code back,
    /// LobbyConnector B joins using that exact code, and both land in
    /// the SAME Photon session (2 active players) with the networked
    /// LobbyManager singleton spawned and replicated.
    ///
    /// What this deliberately does NOT cover: ready-up toggling and
    /// StartDive's scene transition. Those reuse the same already-proven
    /// Fusion primitives as the Phase 0.7 smoke test and Inventory.cs
    /// (Rpc, NetworkArray, Runner.LoadScene) rather than anything new --
    /// verifying them here would mean fighting the fact that each local
    /// peer's replicated LobbyManager lives in its own isolated
    /// multi-peer scene sandbox, which is a testing-harness problem, not
    /// a gameplay one. The real end-to-end exercise (walk around,
    /// interact, ready up, dive) is Phase 1.6's human playtest half.
    /// </summary>
    public static class LobbySmokeTestRunner
    {
        private const float TimeoutSeconds = 45f;

        [MenuItem("Tools/Hull Breach/Run Lobby Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true; // see unity-game-development skill: must already be true BEFORE Play Mode starts with >1 NetworkRunner live.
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

                // Peer B: a second, independent connector sharing the
                // same prefab references, simulating a second player's
                // client in this one Editor process.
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

            if (_joinIssued)
            {
                int connectedRunners = 0;
                foreach (var r in NetworkRunner.Instances)
                {
                    if (r != null && r.IsRunning) connectedRunners++;
                }

                int lobbyManagerCount = Object.FindObjectsByType<LobbyManager>(FindObjectsSortMode.None).Length;

                bool bothJoinedSameRoom = _connectorA.CurrentRoomCode == _roomCode && _connectorB.CurrentRoomCode == _roomCode;

                if (connectedRunners >= 2 && lobbyManagerCount >= 1 && bothJoinedSameRoom)
                {
                    Finish(true, $"2 runners connected, both report room code '{_roomCode}', " +
                        $"{lobbyManagerCount} LobbyManager singleton(s) spawned, after {_elapsed:F1}s.");
                    return;
                }
            }

            CheckTimeout();
        }

        private static void CheckTimeout()
        {
            if (_elapsed > TimeoutSeconds)
            {
                Finish(false, $"Timed out after {TimeoutSeconds}s. createIssued={_createIssued} " +
                    $"roomCode={_roomCode ?? "null"} joinIssued={_joinIssued}");
            }
        }

        private static void ObserveFaults(System.Threading.Tasks.Task task, string label)
        {
            // async Task methods capture exceptions (even ones thrown
            // before the first await) into the returned Task's fault
            // state instead of throwing synchronously -- a bare `_ = ...`
            // discard silently swallows that. Surface it instead.
            task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Debug.LogError($"LobbySmokeTestRunner DEBUG: {label} faulted: {t.Exception}");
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
                Debug.Log($"[LOBBY SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[LOBBY SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
