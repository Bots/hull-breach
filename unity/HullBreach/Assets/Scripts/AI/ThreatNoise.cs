using System;
using HullBreach.Gameplay;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.AI
{
    /// <summary>
    /// Sounds the threat can hear. Raised on every peer (gunshots come from the networked shot
    /// counters, impacts and blasts from their RPCs), so the drones' owner hears everything that
    /// happens on the ship no matter whose machine it happened on. Only the owner acts on it.
    /// Puzzle alarms (AlarmBus) come through here too, as very loud noises.
    /// </summary>
    public static class ThreatNoise
    {
        /// <summary>Where, and how far it carries in metres.</summary>
        public static event Action<Vector3, float> Heard;

        public const float Pistol = 28f;
        public const float Rifle = 40f;
        public const float Melee = 12f;
        public const float Blast = 45f;
        public const float Alarm = 80f;

        public static void Emit(Vector3 at, float radius) => Heard?.Invoke(at, radius);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            PlayerWeapons.Impact -= OnImpact;
            PlayerWeapons.Impact += OnImpact;
            AlarmBus.Alerted -= OnAlarm;
            AlarmBus.Alerted += OnAlarm;
        }

        private static void OnImpact(Vector3 point, Vector3 normal, int kind)
        {
            if (kind == 1) Emit(point, Melee);
            else if (kind == 2) Emit(point, Blast);
        }

        private static void OnAlarm(float amount, Vector3 at) => Emit(at, Alarm * Mathf.Clamp(amount, 0.3f, 1.5f));
    }
}
