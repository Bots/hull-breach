using Fusion;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// What state this run's derelict is in. Most runs it is adrift in space; about one in ten
    /// it has come down on a planet: water pooled in the rooms, moss and roots through the
    /// seams, a planet outside the viewports. The host rolls it once at dive start and every
    /// client toggles the baked dressing (ShipVariantRoot) to match.
    ///
    /// Dev overrides on the command line: -hbcrash forces the crash, -hbspace forces space.
    /// </summary>
    public class ShipCondition : NetworkBehaviour
    {
        public const int CrashOdds = 10; // one run in this many

        /// <summary>This run's variant, once known. Space until the networked value arrives.</summary>
        public static bool IsCrashed { get; private set; }

        [Networked] private NetworkBool Crashed { get; set; }

        private bool _applied;
        private bool _appliedValue;

        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                Crashed = Roll();
            }

            Apply();
            Debug.Log($"[ShipCondition] this run the ship is {(Crashed ? "crashed on a planet" : "adrift in space")}");
        }

        public override void Render()
        {
            if (!_applied || _appliedValue != Crashed)
            {
                Apply();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsCrashed = false;
            ShipVariantRoot.ApplyAll(false);
        }

        private static bool Roll()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-hbcrash") >= 0)
            {
                return true;
            }

            if (System.Array.IndexOf(args, "-hbspace") >= 0)
            {
                return false;
            }

            return new System.Random().Next(CrashOdds) == 0;
        }

        private void Apply()
        {
            _applied = true;
            _appliedValue = Crashed;
            IsCrashed = Crashed;
            ShipVariantRoot.ApplyAll(Crashed);
        }
    }
}
