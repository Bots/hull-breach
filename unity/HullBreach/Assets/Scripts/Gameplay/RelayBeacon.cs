using Fusion;
using HullBreach.Comms;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 3.6 (the item half). Spawned by PlayerItemUser when
    /// a player uses a relay beacon from their Inventory. Acts as a
    /// temporary ClarityOverrideZone (on the same GameObject) for a
    /// fixed duration, then despawns itself. "Until picked back up" per
    /// the plan is left for a later pickup-system pass -- MVP just uses
    /// a duration, which is enough to validate the mechanic feels good
    /// at the Phase 3.7 checkpoint.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(ClarityOverrideZone))]
    public class RelayBeacon : NetworkBehaviour
    {
        [SerializeField] private float _durationSeconds = 45f;
        [SerializeField] private Collider _overrideCollider;

        [Networked] private TickTimer ExpireAt { get; set; }

        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                ExpireAt = TickTimer.CreateFromSeconds(Runner, _durationSeconds);
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority && ExpireAt.Expired(Runner))
            {
                Runner.Despawn(Object);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            // Guarantee nobody is left stuck "overridden" if this beacon
            // disappears while a listener is still standing in range --
            // OnTriggerExit isn't guaranteed to fire for every
            // overlapping collider on every despawn path (e.g. the
            // whole scene unloading at once).
            if (_overrideCollider != null)
            {
                Collider[] overlapping = Physics.OverlapBox(
                    _overrideCollider.bounds.center,
                    _overrideCollider.bounds.extents);
                ClarityOverrideZone.ClearAllOverridesFrom(overlapping);
            }
        }
    }
}
