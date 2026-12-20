using Fusion;
using UnityEngine;

namespace HullBreach.Networking
{
    /// <summary>
    /// MVP_PLAN Phase 1.5 (ready-up + start-dive half). Networked
    /// scene-singleton spawned once per session by <see cref="LobbyConnector"/>
    /// (whichever peer is scene authority spawns it; everyone else just
    /// receives it via normal replication and finds it through <see cref="Instance"/>
    /// once their own <see cref="Spawned"/> fires).
    ///
    /// Tracks a ready flag per connected player in a fixed-size array
    /// indexed by <see cref="PlayerRef.PlayerId"/> -- Fusion assigns that
    /// id per-session in the range [0, PlayerCount), which the lobby caps
    /// at <see cref="MaxPlayers"/>, so the indexing is safe without a
    /// NetworkDictionary.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class LobbyManager : NetworkBehaviour
    {
        public const int MaxPlayers = 4;

        [SerializeField] private string _diveSceneName = "Dive";

        [Networked, Capacity(MaxPlayers)]
        private NetworkArray<NetworkBool> ReadyStates => default;

        /// <summary>The one LobbyManager for the current session, once spawned/replicated to this peer. Null before that.</summary>
        public static LobbyManager Instance { get; private set; }

        /// <summary>Fired locally whenever any player's ready state changes, so lobby UI can refresh.</summary>
        public System.Action<PlayerRef, bool> ReadyStateChanged;

        public override void Spawned()
        {
            Instance = this;
            Debug.Log($"[LobbyManager] Spawned on {Runner.LocalPlayer} (authority {HasStateAuthority}, scene {gameObject.scene.name}).");
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            Debug.Log($"[LobbyManager] Despawned on {runner.LocalPlayer} (hasState {hasState}).");
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Called by the local ready-up UI toggle.</summary>
        public void SetLocalReady(bool ready)
        {
            RPC_SetReady(Runner.LocalPlayer, ready);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetReady(PlayerRef player, NetworkBool ready)
        {
            int slot = player.PlayerId;
            if (slot < 0 || slot >= MaxPlayers)
            {
                return;
            }

            ReadyStates.Set(slot, ready);
        }

        public override void Render()
        {
            // MVP-simple change detection: re-check every render frame and
            // fire the event on any difference. Fine at 4-player scale;
            // revisit if this ever needs to scale up.
            for (int i = 0; i < MaxPlayers; i++)
            {
                bool current = ReadyStates[i];
                if (current != _lastRendered[i])
                {
                    _lastRendered[i] = current;
                    ReadyStateChanged?.Invoke(PlayerRef.FromIndex(i), current);
                }
            }
        }

        private readonly bool[] _lastRendered = new bool[MaxPlayers];

        public bool IsReady(PlayerRef player)
        {
            int slot = player.PlayerId;
            return slot >= 0 && slot < MaxPlayers && ReadyStates[slot];
        }

        /// <summary>True once every currently-connected player has readied up. An empty lobby is never "all ready".</summary>
        public bool AllPlayersReady()
        {
            bool any = false;
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                any = true;
                if (!IsReady(player))
                {
                    return false;
                }
            }

            return any;
        }

        /// <summary>
        /// Only the scene authority peer can actually trigger the scene
        /// transition -- everyone else's NetworkSceneManager follows along
        /// automatically once Fusion propagates the scene change, they
        /// don't need to (and shouldn't) call LoadScene themselves.
        /// </summary>
        public bool CanStartDive => Runner != null && Runner.IsSceneAuthority && AllPlayersReady();

        public void StartDive()
        {
            if (!CanStartDive)
            {
                Debug.LogWarning($"{nameof(LobbyManager)}: StartDive called but {nameof(CanStartDive)} is false -- ignoring.");
                return;
            }

            int buildIndex = NetworkSceneLookup.GetBuildIndexByName(_diveSceneName);
            if (buildIndex < 0)
            {
                Debug.LogError($"{nameof(LobbyManager)}: couldn't resolve a build index for scene '{_diveSceneName}'.");
                return;
            }

            Runner.LoadScene(SceneRef.FromIndex(buildIndex));
        }

        // ---------------------------------------------------------------- Phase 7: back to the room

        /// <summary>
        /// Can this peer call the crew back to the room? Only the scene authority (the host) can load
        /// scenes for the session. Static because the dive can end without a LobbyManager around:
        /// it was spawned into the Lobby scene and Fusion clears runtime objects out of a scene it
        /// unloads.
        /// </summary>
        public static bool CanReturnCrew(NetworkRunner runner) => runner != null && runner.IsRunning && runner.IsSceneAuthority;

        /// <summary>
        /// Ends the dive for everyone and loads the room back up, same session, same crew code.
        /// Each peer tidies its own dive objects (PlayerNetworkSpawner.LeaveDive) and the room
        /// comes back with nobody ready.
        /// </summary>
        public static void ReturnCrew(NetworkRunner runner)
        {
            if (!CanReturnCrew(runner))
            {
                return;
            }

            int lobby = NetworkSceneLookup.GetBuildIndexByName("Lobby");
            if (lobby < 0)
            {
                Debug.LogError($"{nameof(LobbyManager)}: couldn't resolve a build index for 'Lobby'.");
                return;
            }

            if (Instance != null && Instance.Object != null && Instance.Object.IsValid)
            {
                Instance.RPC_ClearReady();
            }

            Debug.Log("[LobbyManager] Calling the crew back to the room.");
            runner.LoadScene(SceneRef.FromIndex(lobby));
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_ClearReady()
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                ReadyStates.Set(i, false);
            }
        }
    }
}
