using System;
using System.Linq;

namespace HullBreach.Core.Puzzles
{
    /// <summary>
    /// Pure logic for the "Cipher Lock" puzzle (MVP_PLAN Phase 4.3 / Vow
    /// of the Disciple symbols reskin). A bulkhead display shows a
    /// randomized glyph order; a keypad in another section must be set
    /// to match it before a lockout timer expires.
    /// </summary>
    public class CipherLockLogic
    {
        private readonly int[] _targetGlyphOrder;
        private readonly float _lockoutSeconds;
        private float _elapsedSeconds;

        public PuzzleOutcome Outcome { get; private set; } = PuzzleOutcome.InProgress;

        public CipherLockLogic(int[] targetGlyphOrder, float lockoutSeconds)
        {
            if (targetGlyphOrder is null || targetGlyphOrder.Length == 0)
                throw new ArgumentException("targetGlyphOrder must be non-empty.", nameof(targetGlyphOrder));
            if (lockoutSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(lockoutSeconds), "must be > 0.");

            _targetGlyphOrder = targetGlyphOrder;
            _lockoutSeconds = lockoutSeconds;
        }

        public PuzzleOutcome Tick(float deltaSeconds)
        {
            if (Outcome != PuzzleOutcome.InProgress)
                return Outcome;

            _elapsedSeconds += deltaSeconds;
            if (_elapsedSeconds >= _lockoutSeconds)
                Outcome = PuzzleOutcome.Failed;

            return Outcome;
        }

        /// <summary>
        /// Submit a full attempt at the keypad (one shot, matching the
        /// "set the keypad and confirm" interaction, not per-glyph like
        /// Conflux Vents — these two puzzles deliberately feel different).
        /// </summary>
        public PuzzleOutcome Submit(int[] attempt)
        {
            if (Outcome != PuzzleOutcome.InProgress)
                return Outcome;

            Outcome = attempt.SequenceEqual(_targetGlyphOrder)
                ? PuzzleOutcome.Solved
                : PuzzleOutcome.Failed;

            return Outcome;
        }
    }
}
