namespace HullBreach.Gameplay
{
    /// <summary>MVP_PLAN Phase 4.1. Generic puzzle room lifecycle, shared by every puzzle type.</summary>
    public enum PuzzleState
    {
        Idle,
        InProgress,
        Solved,
        Failed,
    }

    /// <summary>
    /// MVP_PLAN Phase 4.1. Generic framework every puzzle room
    /// implements. Deliberately no Fusion dependency on the interface
    /// itself (same reasoning as IInteractable) -- implementations that
    /// need networked state are NetworkBehaviours and check authority
    /// themselves.
    /// </summary>
    public interface IPuzzleRoom
    {
        PuzzleState State { get; }

        /// <summary>Called once when a player first engages with the puzzle (e.g. reads the console).</summary>
        void OnEnter();

        /// <summary>Called on every player input toward solving it (e.g. a lever pull) -- implementations decide what "an attempt" means.</summary>
        void OnAttempt();

        void OnSolve();

        void OnFail();
    }
}
