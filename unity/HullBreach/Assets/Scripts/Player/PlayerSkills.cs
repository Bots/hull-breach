using Fusion;
using HullBreach.AI;
using HullBreach.Gameplay;
using HullBreach.SkillTree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 6.4/6.5, the active half of the skill tree. Lives on the player prefab. The
    /// owner reads its own save (SkillEffects) and keys:
    ///   G  Ghost Call   once per dive, your voice is clear to everyone for a few seconds
    ///   F  Threat Ping  marks every repo drone on your visor for a few seconds, through walls
    ///   X  Wall Sight   crew and drones show through walls for a few seconds
    /// Pattern Read is passive: the first step of each unsolved sequence puzzle sits on your visor.
    ///
    /// Only Ghost Call is networked (other players' VoiceClarityDriver has to see it). The scans
    /// are local: they only change what this player sees. UI.SkillHud draws all of it.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerSkills : NetworkBehaviour
    {
        public const float PingCooldown = 30f;
        public const float WallSightCooldown = 45f;

        [SerializeField] private AudioClip _ghostCallClip;
        [SerializeField] private AudioClip _pingClip;
        [SerializeField] private AudioClip _wallSightClip;

        [Networked] private TickTimer GhostCallTimer { get; set; }

        public static PlayerSkills Local { get; private set; }

        /// <summary>True while this player's ghost call is open. Read by every listener's VoiceClarityDriver.</summary>
        public bool GhostCallActive => Object != null && Object.IsValid && Runner != null && !GhostCallTimer.ExpiredOrNotRunning(Runner);

        public bool GhostCallUsed => _ghostCallUsed;
        public float PingReadyIn => Mathf.Max(0f, _pingReadyAt - Time.time);
        public float WallSightReadyIn => Mathf.Max(0f, _sightReadyAt - Time.time);
        public bool PingShowing => Time.time < _pingShowUntil;
        public bool WallSightShowing => Time.time < _sightShowUntil;

        private bool _ghostCallRequested;
        private bool _ghostCallUsed;
        private float _pingReadyAt;
        private float _pingShowUntil;
        private float _sightReadyAt;
        private float _sightShowUntil;
        private bool _renderedGhostCall;

        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                Local = this;
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Local == this)
            {
                Local = null;
            }
        }

        private void Update()
        {
            if (Object == null || !Object.IsValid || !HasStateAuthority || Keyboard.current == null || !LocalInput.GameplayActive || LocalInput.Scripted)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb[Key.G].wasPressedThisFrame)
            {
                TryGhostCall();
            }
            if (kb[Key.F].wasPressedThisFrame)
            {
                TryPing();
            }
            if (kb[Key.X].wasPressedThisFrame)
            {
                TryWallSight();
            }
        }

        public bool TryGhostCall()
        {
            if (!HasStateAuthority || _ghostCallUsed || !SkillEffects.Has(SkillEffect.GhostCall))
            {
                return false;
            }
            _ghostCallUsed = true;
            _ghostCallRequested = true;
            return true;
        }

        public bool TryPing()
        {
            if (!SkillEffects.Has(SkillEffect.ThreatPing) || Time.time < _pingReadyAt)
            {
                return false;
            }
            _pingReadyAt = Time.time + PingCooldown;
            _pingShowUntil = Time.time + SkillEffects.Total(SkillEffect.ThreatPing);
            HullBreach.Audio.SfxPlayer.PlayOneShot(_pingClip, transform.position);
            return true;
        }

        public bool TryWallSight()
        {
            if (!SkillEffects.Has(SkillEffect.WallSight) || Time.time < _sightReadyAt)
            {
                return false;
            }
            _sightReadyAt = Time.time + WallSightCooldown;
            _sightShowUntil = Time.time + SkillEffects.Total(SkillEffect.WallSight);
            HullBreach.Audio.SfxPlayer.PlayOneShot(_wallSightClip, transform.position);
            return true;
        }

        public override void FixedUpdateNetwork()
        {
            if (_ghostCallRequested && HasStateAuthority)
            {
                _ghostCallRequested = false;
                GhostCallTimer = TickTimer.CreateFromSeconds(Runner, SkillEffects.Total(SkillEffect.GhostCall));
            }
        }

        public override void Render()
        {
            bool active = GhostCallActive;
            if (active && !_renderedGhostCall)
            {
                // Everyone hears the squelch open, so they know to listen.
                HullBreach.Audio.SfxPlayer.PlayOneShot(_ghostCallClip, transform.position);
            }
            _renderedGhostCall = active;
        }

        /// <summary>Should this drone be marked on the local visor right now.</summary>
        public bool Marks(RepoDrone drone) =>
            (PingShowing || WallSightShowing) && drone != null && drone.Object != null && drone.Object.IsValid && !drone.Dead && drone.Runner == Runner;

        /// <summary>Pattern Read: one line per unsolved sequence puzzle, empty when there's nothing to show.</summary>
        public string PatternText()
        {
            if (!SkillEffects.Has(SkillEffect.PatternRead))
            {
                return "";
            }

            if (_patternFrame == Time.frameCount)
            {
                return _patternText;
            }

            _patternFrame = Time.frameCount;
            string text = "";
            foreach (ConfluxVentsPuzzle vents in FindObjectsByType<ConfluxVentsPuzzle>(FindObjectsSortMode.None))
            {
                if (vents.Object != null && vents.Object.IsValid && vents.State != PuzzleState.Solved)
                {
                    text += $"VENTS    LEVER {vents.RequiredSequence[0] + 1} FIRST\n";
                }
            }
            foreach (CipherLockPuzzle cipher in FindObjectsByType<CipherLockPuzzle>(FindObjectsSortMode.None))
            {
                if (cipher.Object != null && cipher.Object.IsValid && cipher.State != PuzzleState.Solved)
                {
                    text += $"CIPHER   FIRST GLYPH {cipher.TargetSequence[0]}\n";
                }
            }
            _patternText = text.TrimEnd();
            return _patternText;
        }

        private int _patternFrame = -1;
        private string _patternText = "";

        /// <summary>Test hook: what the visor would show right now.</summary>
        public bool DebugPingVisible => PingShowing;
        public bool DebugWallSightVisible => WallSightShowing;
    }
}
