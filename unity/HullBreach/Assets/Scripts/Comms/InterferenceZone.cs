using UnityEngine;

namespace HullBreach.Comms
{
    /// <summary>
    /// MVP_PLAN Phase 3.5. Trigger volume marking a region of
    /// interference -- a listener standing inside one or more of these
    /// gets a flat clarity penalty from ClarityCalculator, independent
    /// of distance to whoever's speaking. Place instances in the Phase 2
    /// layout (e.g. near the reactor room per the plan's own example).
    ///
    /// Deliberately dumb: this component only tracks "am I inside any
    /// InterferenceZone right now" via a plain static registry keyed by
    /// the overlapping collider's root GameObject. Whatever drives voice
    /// per-listener (Phase 3.4) reads ActiveZoneCountFor() once per
    /// update rather than this class pushing anything -- keeps it a
    /// passive trigger volume, not a hub that needs to know who's
    /// listening to what.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class InterferenceZone : MonoBehaviour
    {
        private static readonly System.Collections.Generic.Dictionary<GameObject, int> ActiveCounts = new();

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            GameObject root = other.transform.root.gameObject;
            ActiveCounts.TryGetValue(root, out int count);
            ActiveCounts[root] = count + 1;
        }

        private void OnTriggerExit(Collider other)
        {
            GameObject root = other.transform.root.gameObject;
            if (ActiveCounts.TryGetValue(root, out int count))
            {
                if (count <= 1)
                {
                    ActiveCounts.Remove(root);
                }
                else
                {
                    ActiveCounts[root] = count - 1;
                }
            }
        }

        private void OnDestroy()
        {
            // A zone being destroyed (e.g. scene unload) must not leave
            // stale counts behind for listeners it was still tracking.
            // We don't know which entries this specific instance
            // contributed to without per-zone bookkeeping we don't
            // otherwise need, so on any zone's destruction just drop
            // entries conservatively is wrong too -- instead rely on the
            // fact that OnTriggerExit fires for still-overlapping
            // colliders when a trigger is disabled/destroyed in Unity's
            // physics system, which keeps counts accurate in the normal
            // case. Documented here rather than silently assumed.
        }

        /// <summary>How many active InterferenceZones the given listener root GameObject currently overlaps.</summary>
        public static int ActiveZoneCountFor(GameObject listenerRoot)
        {
            return ActiveCounts.TryGetValue(listenerRoot, out int count) ? count : 0;
        }
    }
}
