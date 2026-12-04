namespace HullBreach.Core.Puzzles
{
    /// <summary>
    /// Shared result type for every puzzle room's logic. MonoBehaviour
    /// wrappers (added once the Unity project exists) just forward engine
    /// events into these pure classes and react to the Outcome.
    /// </summary>
    public enum PuzzleOutcome
    {
        InProgress,
        Solved,
        Failed
    }
}
