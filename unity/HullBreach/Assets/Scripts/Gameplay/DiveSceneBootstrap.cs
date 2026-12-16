using System.Linq;
using Fusion;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// Placed directly in the Dive scene (not spawned itself -- a plain
    /// MonoBehaviour that already exists when the scene loads). Mirrors
    /// the same "whichever peer is scene authority spawns the shared
    /// networked objects" pattern <see cref="HullBreach.Networking.LobbyConnector"/>
    /// uses for the LobbyManager singleton: the session/runner already
    /// exists by the time players arrive here (it was created back in
    /// the Lobby), so this just needs to find it and spawn the ship
    /// layout's networked props once, from whichever peer actually has
    /// authority. Also doubles as PlayerNetworkSpawner's "has Dive
    /// content actually loaded" marker -- see that class's doc comment.
    /// </summary>
    public class DiveSceneBootstrap : MonoBehaviour
    {
        [Tooltip("Rolls this run's ship condition (space or crashed); spawned before anything else.")]
        [SerializeField] private NetworkObject _shipConditionPrefab;
        [SerializeField] private NetworkObject _testButtonPrefab;
        [SerializeField] private Vector3 _testButtonSpawnPosition = new(0f, 1f, 3f);
        [SerializeField] private NetworkObject _airlockPrefab;
        [SerializeField] private Vector3 _airlockSpawnPosition = Vector3.zero;

        [SerializeField] private NetworkObject _gatedAirlockPrefab;
        [SerializeField] private Vector3 _gatedAirlockSpawnPosition = Vector3.zero;
        [SerializeField] private NetworkObject _puzzleRoomPrefab;
        [SerializeField] private Vector3 _puzzleRoomSpawnPosition = Vector3.zero;

        [SerializeField] private NetworkObject _cipherLockAirlockPrefab;
        [SerializeField] private Vector3 _cipherLockAirlockSpawnPosition = Vector3.zero;
        [SerializeField] private NetworkObject _cipherLockRoomPrefab;
        [SerializeField] private Vector3 _cipherLockRoomSpawnPosition = Vector3.zero;

        [SerializeField] private NetworkObject _deadMansSwitchAirlockPrefab;
        [SerializeField] private Vector3 _deadMansSwitchAirlockSpawnPosition = Vector3.zero;
        [SerializeField] private NetworkObject _deadMansSwitchRoomPrefab;
        [SerializeField] private Vector3 _deadMansSwitchRoomSpawnPosition = Vector3.zero;

        private async void Start()
        {
            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            if (runner == null || !runner.IsSceneAuthority)
            {
                return;
            }

            await TrySpawn(runner, _shipConditionPrefab, Vector3.zero);
            await TrySpawn(runner, _testButtonPrefab, _testButtonSpawnPosition);
            await TrySpawn(runner, _airlockPrefab, _airlockSpawnPosition);

            NetworkObject gatedAirlock = await TrySpawn(runner, _gatedAirlockPrefab, _gatedAirlockSpawnPosition);
            NetworkObject puzzleRoom = await TrySpawn(runner, _puzzleRoomPrefab, _puzzleRoomSpawnPosition);

            if (gatedAirlock != null && puzzleRoom != null
                && gatedAirlock.TryGetComponent(out Airlock airlock)
                && puzzleRoom.TryGetComponent(out ConfluxVentsPuzzle puzzle))
            {
                puzzle.SetGatedAirlock(airlock);
            }

            NetworkObject cipherAirlock = await TrySpawn(runner, _cipherLockAirlockPrefab, _cipherLockAirlockSpawnPosition);
            NetworkObject cipherRoom = await TrySpawn(runner, _cipherLockRoomPrefab, _cipherLockRoomSpawnPosition);

            if (cipherAirlock != null && cipherRoom != null
                && cipherAirlock.TryGetComponent(out Airlock cipherGate)
                && cipherRoom.TryGetComponent(out CipherLockPuzzle cipherPuzzle))
            {
                cipherPuzzle.SetGatedAirlock(cipherGate);
            }

            NetworkObject dmsAirlock = await TrySpawn(runner, _deadMansSwitchAirlockPrefab, _deadMansSwitchAirlockSpawnPosition);
            NetworkObject dmsRoom = await TrySpawn(runner, _deadMansSwitchRoomPrefab, _deadMansSwitchRoomSpawnPosition);

            if (dmsAirlock != null && dmsRoom != null
                && dmsAirlock.TryGetComponent(out Airlock dmsGate)
                && dmsRoom.TryGetComponent(out DeadMansSwitchPuzzle dmsPuzzle))
            {
                dmsPuzzle.SetGatedAirlock(dmsGate);
            }
        }

        private static async System.Threading.Tasks.Task<NetworkObject> TrySpawn(NetworkRunner runner, NetworkObject prefab, Vector3 position)
        {
            if (prefab == null)
            {
                return null;
            }

            try
            {
                return await runner.SpawnAsync(prefab, position, Quaternion.identity);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{nameof(DiveSceneBootstrap)}: exception spawning '{prefab.name}': {e}");
                return null;
            }
        }
    }
}
