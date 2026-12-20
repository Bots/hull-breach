using System.Collections.Generic;
using System.Linq;
using Fusion;
using Fusion.Sockets;
using HullBreach.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Networking
{
    /// <summary>
    /// MVP_PLAN Phase 1.2 (PlayerNetworkSpawner) + Phase 0.7 smoke test glue.
    /// Attach to the same GameObject as the <see cref="NetworkRunner"/>
    /// (e.g. the RunnerPrefab) -- Fusion auto-registers sibling
    /// INetworkRunnerCallbacks components, no manual AddCallbacks needed.
    ///
    /// Spawns <see cref="PlayerPrefab"/> with input authority assigned to
    /// the joining player whenever the state-authority runner sees a new
    /// PlayerRef join, and despawns it again on leave. Tracks the
    /// spawned instances so other systems (and Phase 0.7's smoke test)
    /// can query who's currently in the dive.
    /// </summary>
    public class PlayerNetworkSpawner : MonoBehaviour, INetworkRunnerCallbacks
    {
        [SerializeField]
        private NetworkObject _playerPrefab;

        /// <summary>
        /// Spawning must wait until the Dive scene's content has
        /// actually loaded -- a player joining the Fusion session
        /// happens as soon as they hit Create/Join in the Lobby, long
        /// before Ready/Start Dive, and the Lobby scene has no floor for
        /// a walking character to stand on.
        ///
        /// Detected by the presence of DiveSceneBootstrap rather than
        /// checking SceneManager.GetActiveScene().name == "Dive": Fusion
        /// loads Dive additively (see LobbyConnector/LobbyManager) and
        /// never actually calls SceneManager.SetActiveScene on it, so
        /// the "active scene" never becomes "Dive" even once its content
        /// is fully loaded and visible -- a scene-name check here would
        /// just never fire. DiveSceneBootstrap only ever exists inside
        /// Dive.unity's own content, so its presence is a direct,
        /// loading-mode-agnostic signal instead.
        /// </summary>
        private static readonly Vector3[] SpawnSpots =
        {
            new(-1.4f, 0.05f, -1.2f), new(1.4f, 0.05f, -1.2f), new(-1.4f, 0.05f, 1.2f), new(1.4f, 0.05f, 1.2f),
        };

        private readonly Dictionary<PlayerRef, NetworkObject> _spawned = new();
        private readonly HashSet<PlayerRef> _pendingLocalJoin = new();

        /// <summary>Read-only view of currently spawned player objects, keyed by PlayerRef.</summary>
        public IReadOnlyDictionary<PlayerRef, NetworkObject> SpawnedPlayers => _spawned;

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer && runner.GameMode != GameMode.Shared)
            {
                // In Host/Server mode only the authority spawns players;
                // in Shared mode every peer is its own authority and
                // spawns its own avatar (handled by the `player == runner.LocalPlayer` branch below).
                return;
            }

            if (runner.GameMode == GameMode.Shared && player != runner.LocalPlayer)
            {
                // Shared mode: each client spawns only its own avatar.
                return;
            }

            if (Object.FindAnyObjectByType<DiveSceneBootstrap>() != null)
            {
                // Joined directly while Dive's content is already loaded
                // -- e.g. the smoke tests, which don't go through a
                // Lobby at all. Spawn immediately.
                SpawnFor(runner, player);
            }
            else
            {
                // Still in Lobby (or wherever) -- remember this player
                // and spawn once OnSceneLoadDone reports Dive's content
                // has actually arrived.
                _pendingLocalJoin.Add(player);
            }
        }

        public void OnSceneLoadDone(NetworkRunner runner)
        {
            if (_pendingLocalJoin.Count == 0 || Object.FindAnyObjectByType<DiveSceneBootstrap>() == null)
            {
                return;
            }

            foreach (PlayerRef player in _pendingLocalJoin)
            {
                SpawnFor(runner, player);
            }
            _pendingLocalJoin.Clear();
        }

        private void SpawnFor(NetworkRunner runner, PlayerRef player)
        {
            if (_spawned.ContainsKey(player))
            {
                return;
            }

            if (_playerPrefab == null)
            {
                Debug.LogWarning($"{nameof(PlayerNetworkSpawner)}: no PlayerPrefab assigned, skipping spawn for {player}.");
                return;
            }

            // Feet on the deck (the CharacterController's base is the root). Slightly above so it doesn't start embedded.
            // One of four spots in the middle of room A (a 12 m square around the origin). This used to be
            // x = 2 * player along a line, which put the second player inside the east wall at x = 6 and
            // pushed them out of the hull, and the third and fourth outside the ship altogether.
            Vector3 spawnPos = SpawnSpots[Mathf.Abs(player.PlayerId - 1) % SpawnSpots.Length];

            NetworkObject spawned = runner.Spawn(
                _playerPrefab,
                spawnPos,
                Quaternion.identity,
                player);

            _spawned[player] = spawned;
            HullBreach.Player.PickupSpawner.SpawnAll(runner);
            HullBreach.AI.ThreatSpawner.SpawnAll(runner);
            Debug.Log($"[PlayerNetworkSpawner] Spawned player object for {player} at {spawnPos} (total now: {_spawned.Count}).");
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (_spawned.TryGetValue(player, out NetworkObject obj) && obj != null)
            {
                runner.Despawn(obj);
            }

            _spawned.Remove(player);
            Debug.Log($"[PlayerNetworkSpawner] Player {player} left (remaining: {_spawned.Count}).");
        }

        // --- Remaining INetworkRunnerCallbacks members: unused for the
        // MVP smoke test, kept as empty stubs. Fill in as later phases
        // need them (OnInput for Phase 1.1 movement, OnSceneLoadDone for
        // Phase 7's dive state machine, etc).

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            var data = new NetworkInputData();

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // Pitch and slot choice are owned by the local player (camera, hotbar keys). With a menu
            // open or the cursor free, nothing else reaches the simulation.
            data.AimPitch = HullBreach.Player.LocalInput.AimPitch;
            data.SelectSlot = HullBreach.Player.LocalInput.TakeSlotRequest();
            if (!HullBreach.Player.LocalInput.GameplayActive)
            {
                input.Set(data);
                return;
            }

            if (kb != null)
            {
                Vector2 move = Vector2.zero;
                if (kb[Key.W].isPressed) move.y += 1f;
                if (kb[Key.S].isPressed) move.y -= 1f;
                if (kb[Key.D].isPressed) move.x += 1f;
                if (kb[Key.A].isPressed) move.x -= 1f;
                data.MoveDirection = Vector2.ClampMagnitude(move, 1f);

                data.Buttons.Set(InputButton.Sprint, kb[Key.LeftShift].isPressed);
                data.Buttons.Set(InputButton.Crouch, kb[Key.LeftCtrl].isPressed);
                data.Buttons.Set(InputButton.Jump, kb[Key.Space].isPressed);
                data.Buttons.Set(InputButton.UseItem, kb[Key.Q].isPressed);
                data.Buttons.Set(InputButton.Reload, kb[Key.R].isPressed);
            }

            if (mouse != null)
            {
                data.LookDelta = HullBreach.Player.LocalInput.TakeLook() * HullBreach.UI.GameSettings.MouseSensitivity;
                data.Buttons.Set(InputButton.Fire, mouse.leftButton.isPressed);
                data.Buttons.Set(InputButton.Aim, mouse.rightButton.isPressed);
            }

            if (HullBreach.Player.LocalInput.Scripted)
            {
                if (mouse == null)
                {
                    data.LookDelta = HullBreach.Player.LocalInput.TakeLook() * HullBreach.UI.GameSettings.MouseSensitivity;
                }

                data.Buttons.Set(InputButton.Fire, HullBreach.Player.LocalInput.ScriptFire);
                data.Buttons.Set(InputButton.Aim, HullBreach.Player.LocalInput.ScriptAim);
                data.Buttons.Set(InputButton.Reload, HullBreach.Player.LocalInput.ScriptReload);
            }

            input.Set(data);
        }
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
        public void OnSceneLoadStart(NetworkRunner runner)
        {
            // Phase 7: a scene load while the dive is up means the crew is heading back to the room.
            if (Object.FindAnyObjectByType<DiveSceneBootstrap>() != null)
            {
                LeaveDive(runner);
            }
        }

        /// <summary>
        /// Clears out what this peer owns in the dive so the next one starts clean: its avatar, plus
        /// for the master client the drones and pickups, and anything anyone dropped, placed or threw.
        /// Every peer gets OnSceneLoadStart, so each one tidies its own objects and no RPC is needed.
        /// The local player goes back on the waiting list to spawn when the next dive loads.
        /// </summary>
        private void LeaveDive(NetworkRunner runner)
        {
            int gone = 0;
            foreach (NetworkObject obj in runner.GetAllNetworkObjects().ToArray())
            {
                if (obj == null || !obj.IsValid || obj.NetworkTypeId.IsSceneObject || !obj.HasStateAuthority
                    || obj.GetComponent<LobbyManager>() != null)
                {
                    continue;
                }

                runner.Despawn(obj);
                gone++;
            }

            _spawned.Clear();
            _pendingLocalJoin.Add(runner.LocalPlayer);
            HullBreach.Player.PickupSpawner.Reset();
            HullBreach.AI.ThreatSpawner.Reset();
            HullBreach.UI.LoadingScreen.ShowReturn();
            Debug.Log($"[PlayerNetworkSpawner] Leaving the dive: despawned {gone} object(s), {runner.LocalPlayer} spawns again next dive.");
        }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    }
}
