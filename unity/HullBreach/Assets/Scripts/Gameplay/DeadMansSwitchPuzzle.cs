using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.4, collapsed like the other two puzzles: 3
    /// PressurePlate triggers must all be held simultaneously (this
    /// starts the puzzle attempt and arms a MasterTimer), then all 3
    /// must release within _syncWindowSeconds of each other. Releasing
    /// too early relative to the first release, or any plate going
    /// un-held before all 3 have armed, fails the attempt.
    ///
    /// Unlike the plan's "server-authoritative tick comparison", this
    /// compares Runner.SimulationTime at the moment each plate's
    /// RPC_SetPlateOccupied(false) lands on the state authority --
    /// close enough to authoritative for MVP purposes (the RPC itself
    /// already only executes once, on the state-authority peer) without
    /// needing raw Fusion network ticks wired through from each plate.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class DeadMansSwitchPuzzle : NetworkBehaviour, IPuzzleRoom
    {
        public const int PlateCount = 3;

        [SerializeField] private float _syncWindowSeconds = 0.75f;
        [SerializeField] private float _armedTimeoutSeconds = 30f;
        [SerializeField] private Airlock _gatedAirlock;
        [SerializeField] private AudioClip _solveClip;
        [SerializeField] private AudioClip _failClip;

        public void SetGatedAirlock(Airlock airlock)
        {
            _gatedAirlock = airlock;
            if (Object != null && Object.HasStateAuthority)
            {
                GatedAirlockNet = airlock;
            }
        }

        // The same link, networked, so whoever takes the room over when the host quits can still
        // open the door. The local field above only ever got set on the peer that spawned both.
        [Networked] private Airlock GatedAirlockNet { get; set; }

        private Airlock GatedAirlock => _gatedAirlock != null ? _gatedAirlock : GatedAirlockNet;

        [Networked, Capacity(PlateCount)]
        private NetworkArray<NetworkBool> PlateOccupied => default;

        [Networked, Capacity(PlateCount)]
        private NetworkArray<float> ReleaseTimestamps => default;

        [Networked] private int _releaseCount { get; set; }
        [Networked] private PuzzleState _state { get; set; }
        [Networked] private TickTimer ArmedTimeout { get; set; }
        [Networked] private int FailCount { get; set; }

        public PuzzleState State => _state;

        private PuzzleState _lastRenderedState;
        private int _lastRenderedFailCount;

        public override void Render()
        {
            // See ConfluxVentsPuzzle.Render for why this (not OnSolve/
            // OnFail) is where "every client hears this" audio belongs.
            if (_state == PuzzleState.Solved && _lastRenderedState != PuzzleState.Solved)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(_solveClip, transform.position);
            }
            if (FailCount != _lastRenderedFailCount)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(_failClip, transform.position);
            }
            _lastRenderedState = _state;
            _lastRenderedFailCount = FailCount;
        }

        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                _state = PuzzleState.Idle;
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            if (_state == PuzzleState.Idle && AllPlatesOccupied())
            {
                OnAttempt();
            }
            else if (_state == PuzzleState.InProgress && ArmedTimeout.Expired(Runner))
            {
                OnFail();
            }
        }

        private bool AllPlatesOccupied()
        {
            for (int i = 0; i < PlateCount; i++)
            {
                if (!PlateOccupied[i])
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Called by a PressurePlate trigger when a player steps on/off it.</summary>
        public void RequestSetPlateOccupied(int plateIndex, bool occupied) => RPC_SetPlateOccupied(plateIndex, occupied);

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetPlateOccupied(int plateIndex, bool occupied)
        {
            if (plateIndex < 0 || plateIndex >= PlateCount)
            {
                return;
            }

            bool wasOccupied = PlateOccupied[plateIndex];
            PlateOccupied.Set(plateIndex, occupied);

            if (_state != PuzzleState.InProgress)
            {
                return; // Not armed yet -- plates toggling before everyone's on just builds toward OnAttempt, no release tracking.
            }

            if (wasOccupied && !occupied)
            {
                RegisterRelease();
            }
            else if (!wasOccupied && occupied)
            {
                // Someone stepped back on after releasing mid-attempt --
                // treat as a botched attempt rather than let them rejoin
                // the sync window later with a stale timestamp.
                OnFail();
            }
        }

        private void RegisterRelease()
        {
            if (_state != PuzzleState.InProgress)
            {
                return;
            }

            ReleaseTimestamps.Set(_releaseCount, Runner.SimulationTime);
            _releaseCount++;

            if (_releaseCount < PlateCount)
            {
                return;
            }

            float min = ReleaseTimestamps[0];
            float max = ReleaseTimestamps[0];
            for (int i = 1; i < PlateCount; i++)
            {
                float t = ReleaseTimestamps[i];
                if (t < min) min = t;
                if (t > max) max = t;
            }

            if ((max - min) <= _syncWindowSeconds)
            {
                OnSolve();
            }
            else
            {
                OnFail();
            }
        }

        public void OnEnter()
        {
            // No distinct "approached the plates" state needed -- same reasoning as the other two puzzles.
        }

        public void OnAttempt()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            if (_state == PuzzleState.Idle)
            {
                _state = PuzzleState.InProgress;
                _releaseCount = 0;
                ArmedTimeout = TickTimer.CreateFromSeconds(Runner, _armedTimeoutSeconds);
            }
        }

        public void OnSolve()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            _state = PuzzleState.Solved;
            Airlock gate = GatedAirlock;
            if (gate != null)
            {
                gate.Unlock();
            }
        }

        public void OnFail()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            AlarmBus.RaiseAlert(0.5f, transform.position);
            FailCount++;
            _releaseCount = 0;
            for (int i = 0; i < PlateCount; i++)
            {
                ReleaseTimestamps.Set(i, 0f);
            }
            _state = PuzzleState.Idle;
        }

        public bool IsPlateOccupied(int plateIndex) => PlateOccupied[plateIndex];

        private void OnGUI()
        {
            if (PlayerController.Local == null)
            {
                return;
            }

            float distance = Vector3.Distance(PlayerController.Local.transform.position, transform.position);
            if (distance > 6f)
            {
                return;
            }

            GUI.Box(new Rect(Screen.width / 2f - 150f, 20f, 300f, 90f), "");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 25f, 280f, 20f), $"DEAD MAN'S SWITCH -- state: {_state}");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 50f, 280f, 20f),
                $"Plates held: {CountOccupied()}/{PlateCount}  Released: {_releaseCount}/{PlateCount}");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 75f, 280f, 20f),
                $"Call the release together within {_syncWindowSeconds:F1}s of each other.");
        }

        private int CountOccupied()
        {
            int count = 0;
            for (int i = 0; i < PlateCount; i++)
            {
                if (PlateOccupied[i]) count++;
            }
            return count;
        }
    }
}
