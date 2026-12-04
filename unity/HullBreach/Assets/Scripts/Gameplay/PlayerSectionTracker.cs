using Fusion;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 2.4 (per-player half). Tracks which ship section
    /// (A/B/C, or empty while in a connecting corridor) the local player
    /// currently occupies, replicated so everyone can see it -- this is
    /// the per-player input Phase 3's clarity calculation needs. Lives
    /// on the player prefab alongside PlayerController.
    ///
    /// Only the owning peer ever writes this (CommsZone trigger
    /// detection is driven by the LOCAL player's own collider, and only
    /// that peer has state authority over its own networked fields in
    /// Shared mode) -- SetSection no-ops for anyone else.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerSectionTracker : NetworkBehaviour
    {
        [Networked] public NetworkString<_8> CurrentSection { get; private set; }

        /// <summary>Called by CommsZone on trigger enter/exit. No-ops if this isn't the local, state-authoritative player.</summary>
        public void SetSection(string sectionId)
        {
            if (!HasStateAuthority)
            {
                return;
            }

            CurrentSection = sectionId ?? string.Empty;
        }
    }
}
