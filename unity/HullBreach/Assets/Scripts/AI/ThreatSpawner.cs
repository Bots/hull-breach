using Fusion;
using UnityEngine;

namespace HullBreach.AI
{
    /// <summary>
    /// Puts one repo drone in each section past the first when a dive starts (Section A, where the
    /// crew boards, starts clear). Runs once on the shared-mode master client, which owns the
    /// drones; their objects are flagged master-client objects so a new master takes them over if
    /// that player leaves. Pass -hbnothreat on the command line to dive without them.
    /// </summary>
    public static class ThreatSpawner
    {
        private static NetworkRunner _spawnedFor;

        public static bool Disabled => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hbnothreat") >= 0;

        /// <summary>Forget the last dive, so the next one on the same session gets its drones (PlayerNetworkSpawner.LeaveDive).</summary>
        public static void Reset() => _spawnedFor = null;

        public static void SpawnAll(NetworkRunner runner)
        {
            if (runner == null || _spawnedFor == runner || !runner.IsSharedModeMasterClient || Disabled)
            {
                return;
            }

            var prefab = Resources.Load<NetworkObject>("Threat/RepoDrone");
            if (prefab == null)
            {
                Debug.LogWarning("[ThreatSpawner] Resources/Threat/RepoDrone missing, run Tools/Hull Breach/Build Threat.");
                return;
            }

            _spawnedFor = runner;
            runner.StartCoroutine(SpawnSoon(runner, prefab));
        }

        private static System.Collections.IEnumerator SpawnSoon(NetworkRunner runner, NetworkObject prefab)
        {
            // same wait as the pickups: the ship's colliders need to be in physics before the graph is built
            yield return new WaitForSeconds(2f);
            Physics.SyncTransforms();
            if (runner == null || !runner.IsRunning)
            {
                yield break;
            }

            ThreatNav nav = ThreatNav.For(runner.GetPhysicsScene());
            int placed = 0;
            for (int section = 1; section < ThreatNav.Sections; section++)
            {
                Vector3 centre = new(0f, ThreatNav.Height, section * ThreatNav.SectionStep);
                int n = nav.RandomNear(centre, 5.5f);
                if (n < 0)
                {
                    Debug.Log($"[ThreatSpawner] no clear spot in section {section}");
                    continue;
                }

                int home = section;
                runner.Spawn(prefab, nav[n], Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), null,
                    (_, obj) => obj.GetComponent<RepoDrone>().Home = home);
                placed++;
            }

            Debug.Log($"[ThreatSpawner] {placed} drones out, nav graph {nav.Count} nodes.");
        }
    }
}
