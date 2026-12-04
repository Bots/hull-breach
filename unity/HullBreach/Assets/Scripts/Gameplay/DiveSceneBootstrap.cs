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
    /// the Lobby), so this just needs to find it and spawn the test
    /// room's props once, from whichever peer actually has authority.
    /// </summary>
    public class DiveSceneBootstrap : MonoBehaviour
    {
        [SerializeField] private NetworkObject _testButtonPrefab;
        [SerializeField] private Vector3 _testButtonSpawnPosition = new(0f, 1f, 3f);
        [SerializeField] private NetworkObject _airlockPrefab;
        [SerializeField] private Vector3 _airlockSpawnPosition = Vector3.zero;

        private async void Start()
        {
            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            if (runner == null || !runner.IsSceneAuthority)
            {
                return;
            }

            await TrySpawn(runner, _testButtonPrefab, _testButtonSpawnPosition);
            await TrySpawn(runner, _airlockPrefab, _airlockSpawnPosition);
        }

        private static async System.Threading.Tasks.Task TrySpawn(NetworkRunner runner, NetworkObject prefab, Vector3 position)
        {
            if (prefab == null)
            {
                return;
            }

            try
            {
                await runner.SpawnAsync(prefab, position, Quaternion.identity);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{nameof(DiveSceneBootstrap)}: exception spawning '{prefab.name}': {e}");
            }
        }
    }
}
