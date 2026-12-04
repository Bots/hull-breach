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

        private async void Start()
        {
            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            if (runner == null || !runner.IsSceneAuthority || _testButtonPrefab == null)
            {
                return;
            }

            try
            {
                await runner.SpawnAsync(_testButtonPrefab, _testButtonSpawnPosition, Quaternion.identity);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{nameof(DiveSceneBootstrap)}: exception spawning test button prop: {e}");
            }
        }
    }
}
