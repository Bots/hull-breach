using Fusion;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// Scatters weapons, tools and ammo through the ship when a dive starts. Runs once, on the
    /// shared-mode master client, which then owns the pickups. Spots are offsets inside each
    /// section (rooms are 12 m squares along +Z, see ShipLayoutScaffolder) dropped onto the deck by
    /// raycast, skipping any that land inside clutter. Better gear sits deeper in the ship.
    /// </summary>
    public static class PickupSpawner
    {
        private const float SectionStep = 6f + 28f + 6f; // half room + corridor + half room

        private struct Spot
        {
            public int Section;
            public float X, Z;
            public ItemId Item;
            public AmmoType Ammo;
            public int Amount;

            public Spot(int section, float x, float z, ItemId item, int amount = 1)
            {
                Section = section; X = x; Z = z; Item = item; Ammo = AmmoType.None; Amount = amount;
            }

            public Spot(int section, float x, float z, AmmoType ammo, int amount)
            {
                Section = section; X = x; Z = z; Item = ItemId.None; Ammo = ammo; Amount = amount;
            }
        }

        private static readonly Spot[] Spots =
        {
            new(0, -3.5f, 3.5f, AmmoType.Pistol, 16),
            new(0, 3.5f, -2.5f, ItemId.Charge, 1),
            new(1, 3.8f, 2f, ItemId.Sledgehammer),
            new(1, -3.8f, -3f, AmmoType.Pistol, 16),
            new(1, 0f, 0f, ItemId.Charge, 1),
            new(2, -3.6f, 2.5f, ItemId.Cutter),
            new(2, 3.6f, -3.5f, ItemId.Charge, 2),
            new(2, 2.5f, 3.6f, AmmoType.Pistol, 16),
            new(3, 3.8f, 3.2f, ItemId.Rifle),
            new(3, -3.8f, 2f, AmmoType.Rifle, 10),
            new(3, -2.5f, -3.6f, AmmoType.Pistol, 16),
            new(4, 0f, -3.5f, AmmoType.Rifle, 10),
            new(4, -3.5f, 3.5f, ItemId.Charge, 2),
        };

        private static NetworkRunner _spawnedFor;
        private static readonly Collider[] Overlap = new Collider[4];

        /// <summary>Forget the last dive, so the next one on the same session gets its pickups (PlayerNetworkSpawner.LeaveDive).</summary>
        public static void Reset() => _spawnedFor = null;

        public static void SpawnAll(NetworkRunner runner)
        {
            if (runner == null || _spawnedFor == runner || !runner.IsSharedModeMasterClient)
            {
                return;
            }

            var prefab = Resources.Load<NetworkObject>("Items/Pickup");
            if (prefab == null)
            {
                Debug.LogWarning("[PickupSpawner] Resources/Items/Pickup missing, run Tools/Hull Breach/Build Items.");
                return;
            }

            _spawnedFor = runner;
            runner.StartCoroutine(SpawnSoon(runner, prefab));
        }

        private static System.Collections.IEnumerator SpawnSoon(NetworkRunner runner, NetworkObject prefab)
        {
            // the ship's colliders arrive with the scene; give them a moment to settle into physics
            yield return new WaitForSeconds(1.5f);
            Physics.SyncTransforms();
            if (runner == null || !runner.IsRunning)
            {
                yield break;
            }

            PhysicsScene physics = runner.GetPhysicsScene();
            int placed = 0;
            foreach (Spot s in Spots)
            {
                if (!FindDeck(physics, new Vector3(s.X, 0f, s.Section * SectionStep + s.Z), out Vector3 at))
                {
                    Vector3 p = new(s.X, 2.6f, s.Section * SectionStep + s.Z);
                    bool any = physics.Raycast(p, Vector3.down, out RaycastHit h, 10f, ~0, QueryTriggerInteraction.Ignore);
                    Debug.Log($"[PickupSpawner] no deck at {p}: {(any ? h.collider.name + " y " + h.point.y.ToString("0.00") : "nothing below")}");
                    continue;
                }

                Spot spot = s;
                runner.Spawn(prefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), null,
                    (_, obj) =>
                    {
                        var p = obj.GetComponent<ItemPickup>();
                        p.Item = spot.Item;
                        p.Ammo = spot.Ammo;
                        p.Amount = spot.Amount;
                    });
                placed++;
            }

            Debug.Log($"[PickupSpawner] Placed {placed}/{Spots.Length} pickups.");
        }

        /// <summary>Nearest clear bit of deck around a point: tries the point, then a ring around it.</summary>
        private static bool FindDeck(PhysicsScene physics, Vector3 p, out Vector3 at)
        {
            for (int ring = 0; ring < 3; ring++)
            {
                for (int k = 0; k < (ring == 0 ? 1 : 8); k++)
                {
                    float a = k * Mathf.PI / 4f;
                    Vector3 q = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ring * 0.7f;
                    if (physics.Raycast(q + Vector3.up * 2.6f, Vector3.down, out RaycastHit hit, 3.5f, ~0, QueryTriggerInteraction.Ignore)
                        && hit.point.y < 0.25f
                        && physics.OverlapSphere(hit.point + Vector3.up * 0.3f, 0.25f, Overlap, ~0, QueryTriggerInteraction.Ignore) == 0)
                    {
                        at = hit.point;
                        return true;
                    }
                }
            }

            at = default;
            return false;
        }
    }
}
