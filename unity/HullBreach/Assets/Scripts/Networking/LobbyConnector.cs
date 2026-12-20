using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Networking
{
    /// <summary>
    /// MVP_PLAN Phase 1.5 (create/join half). Lives in the Lobby scene
    /// from the start, before any Photon session exists -- this is
    /// deliberately a plain MonoBehaviour, not a NetworkBehaviour,
    /// because [Networked] state only works on an object that's already
    /// been spawned INTO a running session, and this is the thing that
    /// creates that session in the first place.
    ///
    /// Once the session starts, the scene-authority peer (effectively
    /// "the host" -- whoever created or first joined the room) spawns
    /// the one networked <see cref="LobbyManager"/> singleton; every
    /// other peer just receives it via normal replication.
    /// </summary>
    public class LobbyConnector : MonoBehaviour, INetworkRunnerCallbacks
    {
        private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I -- easy to read aloud/type
        private const int RoomCodeLength = 5;

        [SerializeField] private NetworkRunner _runnerPrefab;
        [SerializeField] private NetworkObject _lobbyManagerPrefab;

        private NetworkRunner _runner;

        /// <summary>Fired once this peer has successfully joined/created a room (not yet necessarily seeing LobbyManager.Instance -- that can lag one frame for non-authority peers).</summary>
        public System.Action<string> RoomJoined;
        public System.Action<string> JoinFailed;

        public string CurrentRoomCode { get; private set; }

        /// <summary>This peer's runner, once it's started or adopted one. Null before that.</summary>
        public NetworkRunner Runner => _runner;

        private void Awake()
        {
            // Phase 7: the crew came back from a dive. The session is still up; this Lobby scene is
            // a fresh copy, so pick the running session back up instead of offering to start one.
            // With several peers in one process (the tests) each Lobby copy belongs to its own runner.
            NetworkRunner mine = NetworkRunner.GetRunnerForGameObject(gameObject);
            if (mine != null && mine.IsRunning)
            {
                Adopt(mine);
                return;
            }

            foreach (NetworkRunner live in NetworkRunner.Instances)
            {
                if (live != null && live.IsRunning)
                {
                    Adopt(live);
                    break;
                }
            }
        }

        private void OnDestroy()
        {
            if (_runner != null)
            {
                _runner.RemoveCallbacks(this);
            }
        }

        private async void Adopt(NetworkRunner runner)
        {
            _runner = runner;
            _runner.AddCallbacks(this);
            CurrentRoomCode = runner.SessionInfo.IsValid ? runner.SessionInfo.Name : CurrentRoomCode;
            Debug.Log($"[LobbyConnector] Back in the room with crew {CurrentRoomCode}.");

            // The room's LobbyManager rides through the dive (spawned DontDestroyOnLoad). If it's gone
            // anyway, say the host lost it, the host puts a new one up after giving replication a moment.
            await EnsureLobbyManager(400, "the returning crew");

            if (this != null)
            {
                RoomJoined?.Invoke(CurrentRoomCode);
            }
        }

        /// <summary>
        /// Puts a LobbyManager up if this peer is scene authority and the session hasn't got one,
        /// after giving replication (or a master client handover) a moment to deliver it first.
        /// </summary>
        private async Task EnsureLobbyManager(int delayMs, string why)
        {
            await Task.Delay(delayMs);
            if (this == null || _runner == null || !_runner.IsRunning || !_runner.IsSceneAuthority
                || LobbyManager.For(_runner) != null || _lobbyManagerPrefab == null || _respawning)
            {
                return;
            }

            _respawning = true;
            try
            {
                await _runner.SpawnAsync(_lobbyManagerPrefab, flags: NetworkSpawnFlags.DontDestroyOnLoad);
                Debug.Log($"[LobbyConnector] Respawned the LobbyManager for {why}.");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{nameof(LobbyConnector)}: exception while respawning {nameof(LobbyManager)}: {e}");
            }
            finally
            {
                _respawning = false;
            }
        }

        private bool _respawning;

        /// <summary>Generates a short room code and starts a new Shared-mode session under it.</summary>
        public Task CreateRoom()
        {
            return StartSession(GenerateRoomCode());
        }

        public Task JoinRoom(string code)
        {
            return StartSession(code.Trim().ToUpperInvariant());
        }

        private async Task StartSession(string sessionName)
        {
            if (_runner != null)
            {
                Debug.LogWarning($"{nameof(LobbyConnector)}: already connected/connecting, ignoring request for '{sessionName}'.");
                return;
            }

            if (_runnerPrefab == null)
            {
                Debug.LogError($"{nameof(LobbyConnector)}: no runner prefab assigned.");
                return;
            }

            _runner = Instantiate(_runnerPrefab);
            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);

            var sceneManager = _runner.GetComponent<INetworkSceneManager>();
            if (sceneManager == null)
            {
                sceneManager = _runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
            }

            var sceneInfo = new NetworkSceneInfo();
            int lobbyBuildIndex = NetworkSceneLookup.GetBuildIndexByName("Lobby");
            if (lobbyBuildIndex >= 0)
            {
                sceneInfo.AddSceneRef(SceneRef.FromIndex(lobbyBuildIndex), LoadSceneMode.Additive);
            }
            else
            {
                Debug.LogWarning($"{nameof(LobbyConnector)}: couldn't resolve a build index for 'Lobby' -- starting the session without an initial scene ref.");
            }

            StartGameResult result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = sessionName,
                PlayerCount = LobbyManager.MaxPlayers,
                Scene = sceneInfo,
                SceneManager = sceneManager,
            });

            if (!result.Ok)
            {
                Debug.LogError($"{nameof(LobbyConnector)}: failed to start/join session '{sessionName}': {result.ShutdownReason} {result.ErrorMessage}");
                Destroy(_runner.gameObject);
                _runner = null;
                JoinFailed?.Invoke(sessionName);
                return;
            }

            CurrentRoomCode = sessionName;

            if (_runner.IsSceneAuthority && _lobbyManagerPrefab != null)
            {
                // Only the peer that established scene authority (the
                // room's effective host) spawns the lobby singleton;
                // everyone else receives it through normal replication.
                // SpawnAsync, not Spawn -- a direct prefab reference
                // (vs. one resolved through a registered
                // NetworkObjectProvider) can't always load
                // synchronously; Fusion throws
                // NetworkObjectSpawnException otherwise.
                try
                {
                    // DontDestroyOnLoad: the room's state has to outlive the dive. Without it Fusion
                    // clears it out with the Lobby scene and the crew comes back to an empty room.
                    await _runner.SpawnAsync(_lobbyManagerPrefab, flags: NetworkSpawnFlags.DontDestroyOnLoad);
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"{nameof(LobbyConnector)}: exception while spawning {nameof(LobbyManager)}: {e}");
                }
            }

            RoomJoined?.Invoke(sessionName);
        }

        private static string GenerateRoomCode()
        {
            var rng = new System.Random();
            var chars = new char[RoomCodeLength];
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = RoomCodeAlphabet[rng.Next(RoomCodeAlphabet.Length)];
            }

            return new string(chars);
        }

        // --- INetworkRunnerCallbacks: LobbyConnector itself doesn't need
        // any of these (player spawning is PlayerNetworkSpawner's job,
        // ready-state is LobbyManager's job) but AddCallbacks requires
        // implementing the full interface.

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            // The LobbyManager is a master client object, so if the host just quit it should already
            // be on its way over to the new master. Belt and braces: if it isn't there after a
            // moment and we're the one running the room now, put a fresh one up.
            Debug.Log($"[LobbyConnector] {player} left crew {CurrentRoomCode}. Local {runner.LocalPlayer}, scene authority {runner.IsSceneAuthority}, master {runner.IsSharedModeMasterClient}.");
            if (runner == _runner)
            {
                _ = EnsureLobbyManager(1500, "the crew after the host left");
            }
        }
        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, System.ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner)
        {
            // Every peer, not just the host who pressed Start Dive, gets the descent screen.
            // The first scene load (joining the room) happens while the menu says "connecting".
            if (HullBreach.UI.MainMenuView.Instance != null && HullBreach.UI.MainMenuView.Instance.Current == HullBreach.UI.MainMenuView.State.Room)
            {
                HullBreach.UI.LoadingScreen.ShowDive();
            }
        }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    }
}
