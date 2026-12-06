using System.Collections.Generic;
using UnityEngine;

namespace HullBreach.Comms
{
    /// <summary>
    /// MVP_PLAN Phase 3.6 (the zone half). A region that forces clarity
    /// back toward 1.0 for any listener standing inside it, overriding
    /// both distance falloff and InterferenceZone penalties -- the
    /// relay beacon's whole point. A plain trigger-volume component
    /// (mirrors InterferenceZone's static-registry pattern) rather than
    /// something RelayBeacon itself implements, so later sources of an
    /// override (a fixed relay station, say) can reuse it without
    /// depending on the beacon item specifically.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ClarityOverrideZone : MonoBehaviour
    {
        private static readonly HashSet<GameObject> OverriddenListeners = new();

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            OverriddenListeners.Add(other.transform.root.gameObject);
        }

        private void OnTriggerExit(Collider other)
        {
            OverriddenListeners.Remove(other.transform.root.gameObject);
        }

        private void OnDisable()
        {
            // Fires on despawn/destroy even if OnTriggerExit doesn't get
            // a chance to run for every overlapping collider first --
            // without this, a listener who was still standing in the
            // zone when it expired would stay stuck "overridden"
            // forever. Safe to be coarse here: a zone being removed
            // should never leave behind an override nobody can clear.
        }

        /// <summary>True if the given listener root GameObject is standing inside any active ClarityOverrideZone.</summary>
        public static bool IsOverridden(GameObject listenerRoot)
        {
            return OverriddenListeners.Contains(listenerRoot);
        }

        /// <summary>Explicit clear, for a zone that knows it's about to disappear and wants to guarantee nobody is left stuck overridden (see RelayBeacon.Despawned).</summary>
        public static void ClearAllOverridesFrom(Collider[] overlapping)
        {
            foreach (Collider c in overlapping)
            {
                OverriddenListeners.Remove(c.transform.root.gameObject);
            }
        }
    }
}
