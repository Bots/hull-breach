using System;
using System.Collections.Generic;

namespace HullBreach.Core.Puzzles
{
    /// <summary>
    /// Pure logic for the "Dead Man's Switch" puzzle (MVP_PLAN Phase 4.4 /
    /// King's Fall "pay respect" sync reskin). N plates must all report a
    /// release within a tight sync window of each other. Timestamps are
    /// meant to come from the network's authoritative tick (e.g. Photon
    /// Fusion's tick), not client-local time — this class just compares
    /// whatever float timestamps it's given, so the caller owns that
    /// authority decision.
    /// </summary>
    public class DeadMansSwitchLogic
    {
        private readonly int _plateCount;
        private readonly float _syncWindowSeconds;
        private readonly List<float> _releaseTimestamps = new List<float>();

        public PuzzleOutcome Outcome { get; private set; } = PuzzleOutcome.InProgress;

        public DeadMansSwitchLogic(int plateCount, float syncWindowSeconds)
        {
            if (plateCount < 2)
                throw new ArgumentOutOfRangeException(nameof(plateCount), "needs at least 2 plates to be a sync puzzle.");
            if (syncWindowSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(syncWindowSeconds), "must be > 0.");

            _plateCount = plateCount;
            _syncWindowSeconds = syncWindowSeconds;
        }

        /// <summary>A plate was released at the given authoritative timestamp.</summary>
        public PuzzleOutcome RegisterRelease(float timestamp)
        {
            if (Outcome != PuzzleOutcome.InProgress)
                return Outcome;

            _releaseTimestamps.Add(timestamp);

            if (_releaseTimestamps.Count < _plateCount)
                return Outcome;

            float min = _releaseTimestamps[0];
            float max = _releaseTimestamps[0];
            foreach (float t in _releaseTimestamps)
            {
                if (t < min) min = t;
                if (t > max) max = t;
            }

            Outcome = (max - min) <= _syncWindowSeconds
                ? PuzzleOutcome.Solved
                : PuzzleOutcome.Failed;

            return Outcome;
        }
    }
}
