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
    ///   if the LISTENER is standing in an active ClarityOverrideZone
    ///   (Phase 3.6's relay beacon), clarity is forced back to 1.0,
    ///   overriding both distance falloff and interference penalties --
    ///   that's the beacon's whole point.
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
            bool listenerOverridden = false,
            float clearRadius = DefaultClearRadius,
            float silentRadius = DefaultSilentRadius,
            float perZonePenalty = DefaultZonePenalty)
        {
            if (listenerOverridden)
            {
                return 1f;
            }

            float distance = Vector3.Distance(speakerPos, listenerPos);
            float clarity = DistanceFalloff(distance, clearRadius, silentRadius);

            if (listenerActiveZoneCount > 0)
            {
                clarity -= listenerActiveZoneCount * perZonePenalty;
            }

            return Mathf.Clamp01(clarity);
        }

        /// <summary>Overload taking the listener's actual zones and GameObject, for call sites that already have the GameObject (e.g. Phase 3.4's per-listener voice drive) rather than a precomputed count/flag.</summary>
        public static float GetClarity(
            Vector3 speakerPos,
            Vector3 listenerPos,
            GameObject listenerRoot,
            float clearRadius = DefaultClearRadius,
            float silentRadius = DefaultSilentRadius,
            float perZonePenalty = DefaultZonePenalty)
        {
            int zoneCount = InterferenceZone.ActiveZoneCountFor(listenerRoot);
            bool overridden = ClarityOverrideZone.IsOverridden(listenerRoot);
            return GetClarity(speakerPos, listenerPos, zoneCount, overridden, clearRadius, silentRadius, perZonePenalty);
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
