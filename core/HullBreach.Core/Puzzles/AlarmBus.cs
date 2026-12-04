using System;

namespace HullBreach.Core.Puzzles
{
    /// <summary>
    /// Minimal pub-sub so puzzle failures can notify the threat AI
    /// (MVP_PLAN Phase 5.3) without puzzles knowing anything about AI.
    /// The MonoBehaviour wrapper will be the one actual static/singleton
    /// instance in the Unity project; this class itself has no notion of
    /// singletons so it stays trivially testable.
    /// </summary>
    public class AlarmBus
    {
        /// <summary>Raised with an alert "amount" (0-1 severity) plus an
        /// opaque source identifier the AI can path toward.</summary>
        public event Action<float, string>? AlertRaised;

        public void RaiseAlert(float amount, string sourceId)
        {
            AlertRaised?.Invoke(amount, sourceId);
        }
    }
}
