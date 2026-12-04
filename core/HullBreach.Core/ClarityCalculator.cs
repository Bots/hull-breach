using System;

namespace HullBreach.Core
{
    /// <summary>
    /// Pure-logic implementation of the comms-degradation mechanic
    /// (see /docs/MVP_PLAN.md Phase 3). Deliberately has zero UnityEngine
    /// or Photon dependency so it can be unit-tested on its own and only
    /// gets wrapped by a thin MonoBehaviour/Photon Voice adapter later.
    ///
    /// Model:
    ///   distance &lt;= clearRange              -> clarity 1.0 (fully clear)
    ///   clearRange &lt; distance &lt;= silentRange -> linear falloff 1.0 -> 0.0
    ///   distance &gt; silentRange               -> clarity 0.0 (silent)
    ///   each active interference zone the LISTENER stands in subtracts a
    ///   flat penalty from the distance-based result, independent of
    ///   distance.
    ///   an active relay beacon boosts the listener's effective clarity
    ///   back up by a flat amount (MVP_PLAN 3.6), applied after the
    ///   interference penalty.
    /// Everything is clamped to [0, 1].
    ///
    /// clearRange/silentRange/interferencePenaltyPerZone are passed in
    /// rather than hardcoded specifically so Signal skill-tree nodes
    /// (MVP_PLAN Phase 6.4 — range+, interference penalty-) can modify
    /// them per-player without this class knowing anything about the
    /// skill tree.
    /// </summary>
    public static class ClarityCalculator
    {
        public static float GetClarity(
            Vector3D speakerPosition,
            Vector3D listenerPosition,
            float clearRange,
            float silentRange,
            int activeInterferenceZoneCount,
            float interferencePenaltyPerZone = 0.3f,
            float relayClarityBoost = 0f)
        {
            if (clearRange < 0f)
                throw new ArgumentOutOfRangeException(nameof(clearRange), "clearRange must be >= 0.");
            if (silentRange < clearRange)
                throw new ArgumentOutOfRangeException(nameof(silentRange), "silentRange must be >= clearRange.");
            if (activeInterferenceZoneCount < 0)
                throw new ArgumentOutOfRangeException(nameof(activeInterferenceZoneCount), "cannot be negative.");

            float distance = Vector3D.Distance(speakerPosition, listenerPosition);

            float distanceClarity = DistanceClarity(distance, clearRange, silentRange);

            float interferencePenalty = activeInterferenceZoneCount * interferencePenaltyPerZone;
            float afterInterference = distanceClarity - interferencePenalty;

            float afterRelay = afterInterference + relayClarityBoost;

            return Clamp01(afterRelay);
        }

        private static float DistanceClarity(float distance, float clearRange, float silentRange)
        {
            if (distance <= clearRange)
                return 1f;

            if (distance >= silentRange)
                return 0f;

            // silentRange == clearRange is already handled by the two
            // branches above (distance can't be both > clearRange and
            // < silentRange when they're equal), so no divide-by-zero here.
            float t = (distance - clearRange) / (silentRange - clearRange);
            return 1f - t;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
