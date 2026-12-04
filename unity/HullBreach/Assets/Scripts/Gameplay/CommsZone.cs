using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 2.4. Trigger volume tagging which ship section
    /// (A/B/C) a player occupies while standing in it -- the input
    /// Phase 3's clarity calculation needs per-player. Place one of
    /// these (as a trigger Collider) over each section's floor area in
    /// the Phase 2 layout; sections should NOT overlap, but corridors
    /// between them are deliberately left uncovered so a player in
    /// transit reads as "no section" rather than a stale one.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CommsZone : MonoBehaviour
    {
        [SerializeField] private string _sectionId = "A";

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            other.GetComponentInParent<PlayerSectionTracker>()?.SetSection(_sectionId);
        }

        private void OnTriggerExit(Collider other)
        {
            PlayerSectionTracker tracker = other.GetComponentInParent<PlayerSectionTracker>();
            if (tracker != null && tracker.CurrentSection == _sectionId)
            {
                // Only clear if we're still the section they were last
                // tagged with -- if they already walked straight into an
                // adjacent CommsZone this frame, that zone's OnTriggerEnter
                // already overwrote it and this exit must not stomp it.
                tracker.SetSection(string.Empty);
            }
        }
    }
}
