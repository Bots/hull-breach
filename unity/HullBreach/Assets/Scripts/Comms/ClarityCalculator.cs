using System.Collections.Generic;
using UnityEngine;

namespace HullBreach.Comms
{
    /// <summary>
    /// MVP_PLAN Phase 3.2. Pure function, no engine dependencies beyond
    /// Vector3 math -- deliberately not a MonoBehaviour so it's directly
    /// unit-testable (EditMode) without any scene/Play Mode setup, per
    /// the plan's own instruction ("build this early... validate it in
    /// isolation before building puzzles on top of it").
    ///
    /// Formula (Phase 3.1):
    ///   distance <= R1            -> clarity = 1.0 (clear)
    ///   R1 < distance <= R2       -> clarity scales linearly 1.0 -> 0.0
    ///   distance > R2             -> clarity = 0.0 (silent)
    ///   each interference zone the LISTENER stands in subtracts a flat
    ///   penalty from clarity, independent of distance, after the
    ///   distance falloff above -- stacks additively across zones.
    /// Result is always clamped to [0, 1].
    /// </summary>
    public static class ClarityCalculator
    {
        public const float DefaultClearRadius = 8f;
        public const float DefaultSilentRadius = 20f;
        public const float DefaultZonePenalty = 0.3f;

        public static float GetClarity(
            Vector3 speakerPos,
            Vector3 listenerPos,
            int listenerActiveZoneCount,
            float clearRadius = DefaultClearRadius,
            float silentRadius = DefaultSilentRadius,
            float perZonePenalty = DefaultZonePenalty)
        {
            float distance = Vector3.Distance(speakerPos, listenerPos);
            float clarity = DistanceFalloff(distance, clearRadius, silentRadius);

            if (listenerActiveZoneCount > 0)
            {
                clarity -= listenerActiveZoneCount * perZonePenalty;
            }

            return Mathf.Clamp01(clarity);
        }

        /// <summary>Overload taking the listener's actual zones, for call sites that already have the list (e.g. CommsZone/InterferenceZone tracking) rather than a precomputed count.</summary>
        public static float GetClarity(
            Vector3 speakerPos,
            Vector3 listenerPos,
            IReadOnlyCollection<InterferenceZone> listenerActiveZones,
            float clearRadius = DefaultClearRadius,
            float silentRadius = DefaultSilentRadius,
            float perZonePenalty = DefaultZonePenalty)
        {
            int count = listenerActiveZones?.Count ?? 0;
            return GetClarity(speakerPos, listenerPos, count, clearRadius, silentRadius, perZonePenalty);
        }

        private static float DistanceFalloff(float distance, float clearRadius, float silentRadius)
        {
            if (distance <= clearRadius)
            {
                return 1f;
            }

            if (distance >= silentRadius)
            {
                return 0f;
            }

            // Linear 1.0 -> 0.0 across (clearRadius, silentRadius].
            float t = (distance - clearRadius) / (silentRadius - clearRadius);
            return 1f - t;
        }
    }
}
