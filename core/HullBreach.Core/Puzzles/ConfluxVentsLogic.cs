using System;

namespace HullBreach.Core.Puzzles
{
    /// <summary>
    /// Pure logic for the "Conflux Vents" puzzle (MVP_PLAN Phase 4.2 /
    /// Vault of Glass confluxes reskin). A console shows a sequence of
    /// vent ids; the player must pull vents matching that sequence,
    /// in order, within a time limit.
    /// </summary>
    public class ConfluxVentsLogic
    {
        private readonly int[] _targetSequence;
        private readonly float _timeLimitSeconds;
        private int _nextIndex;
        private float _elapsedSeconds;

        public PuzzleOutcome Outcome { get; private set; } = PuzzleOutcome.InProgress;

        public ConfluxVentsLogic(int[] targetSequence, float timeLimitSeconds)
        {
            if (targetSequence is null || targetSequence.Length == 0)
                throw new ArgumentException("targetSequence must be non-empty.", nameof(targetSequence));
            if (timeLimitSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(timeLimitSeconds), "must be > 0.");

            _targetSequence = targetSequence;
            _timeLimitSeconds = timeLimitSeconds;
        }

        /// <summary>Call every frame/tick with the elapsed delta time.</summary>
        public PuzzleOutcome Tick(float deltaSeconds)
        {
            if (Outcome != PuzzleOutcome.InProgress)
                return Outcome;

            _elapsedSeconds += deltaSeconds;
            if (_elapsedSeconds >= _timeLimitSeconds)
                Outcome = PuzzleOutcome.Failed;

            return Outcome;
        }

        /// <summary>A player pulled the vent with the given id.</summary>
        public PuzzleOutcome PullVent(int ventId)
        {
            if (Outcome != PuzzleOutcome.InProgress)
                return Outcome;

            if (ventId != _targetSequence[_nextIndex])
            {
                Outcome = PuzzleOutcome.Failed;
                return Outcome;
            }

            _nextIndex++;
            if (_nextIndex >= _targetSequence.Length)
                Outcome = PuzzleOutcome.Solved;

            return Outcome;
        }
    }
}
