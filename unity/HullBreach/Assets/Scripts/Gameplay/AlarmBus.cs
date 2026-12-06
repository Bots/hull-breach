using System;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.1. A shared event any puzzle's fail state raises,
    /// and anything that cares about rising danger subscribes to --
    /// Phase 5's ThreatAI is the real intended subscriber, but nothing
    /// implements that yet. Kept deliberately tiny (a static C# event,
    /// no Fusion dependency) so puzzle code can depend on and raise it
    /// now without waiting on Phase 5 to exist first.
    /// </summary>
    public static class AlarmBus
    {
        /// <summary>Raised with an alert amount (0-1-ish scale, not yet calibrated against anything) and the world position the alert originated from.</summary>
        public static event Action<float, UnityEngine.Vector3> Alerted;

        public static void RaiseAlert(float amount, UnityEngine.Vector3 sourcePosition)
        {
            Alerted?.Invoke(amount, sourcePosition);
        }
    }
}
