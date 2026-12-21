using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Player
{
    /// <summary>
    /// Health, going down and getting back up. The owning peer holds the numbers; the threat
    /// (owned by the master client) hits you through <see cref="Rpc_Hit"/>. Health creeps back
    /// after a few seconds without a hit. At zero you're down: you can't move or use anything
    /// until a crewmate holds E on you for a few seconds. If the whole crew is down the dive is
    /// lost (see UI.EndScreen).
    ///
    /// MVP_PLAN 5.4 said a downed player stays out for the dive; a crewmate revive is in instead
    /// because it gives the others a reason to go back for you.
    /// </summary>
    public class PlayerHealth : NetworkBehaviour, IInteractable
    {
        public const float Max = 100f;
        private const float RegenDelay = 6f;
        private const float RegenRate = 6f;
        private const float ReviveSeconds = 3f;
        private const float ReviveHealth = 40f;

        /// <summary>Every player on this machine, across runners when several share a process.</summary>
        public static readonly List<PlayerHealth> All = new();

        /// <summary>0-1 while the local player is holding E on a downed crewmate.</summary>
        public static float LocalReviveProgress { get; private set; }

        /// <summary>Raised on the local player's machine when they take a hit: amount and where it came from.</summary>
        public static event System.Action<float, Vector3> LocalHit;

        [Networked] public float Health { get; set; } = Max;
        [Networked] public NetworkBool Downed { get; set; }
        [Networked] public int HitCount { get; set; }
        [Networked] public Vector3 HitFrom { get; set; }
        [Networked] public int Revives { get; set; }

        /// <summary>Kneeling over a downed crewmate, holding the revive. Drives the kneel animation.</summary>
        [Networked] public NetworkBool Reviving { get; set; }
        [Networked] private TickTimer RegenAfter { get; set; }

        private int _hits, _revives;
        private bool _downed;
        private PlayerInteractor _interactor;
        private PlayerAvatar _avatar;

        public float Fraction => Health / Max;

        public override void Spawned()
        {
            All.Add(this);
            _hits = HitCount;
            _revives = Revives;
            _downed = Downed;
            _interactor = GetComponent<PlayerInteractor>();
            _avatar = GetComponent<PlayerAvatar>();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            All.Remove(this);
            if (HasInputAuthority) LocalReviveProgress = 0f;
        }

        /// <summary>Hit this player. Call from anywhere; it lands on the owner.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void Rpc_Hit(float amount, Vector3 from)
        {
            if (Downed || amount <= 0f) return;
            Health = Mathf.Max(0f, Health - amount);
            HitCount++;
            HitFrom = from;
            RegenAfter = TickTimer.CreateFromSeconds(Runner, RegenDelay);
            if (Health <= 0f) Downed = true;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void Rpc_Revive()
        {
            if (!Downed) return;
            Downed = false;
            Health = ReviveHealth;
            Revives++;
            RegenAfter = TickTimer.CreateFromSeconds(Runner, RegenDelay);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || Downed || Health >= Max || !RegenAfter.ExpiredOrNotRunning(Runner)) return;
            Health = Mathf.Min(Max, Health + RegenRate * Runner.DeltaTime);
        }

        public override void Render()
        {
            Vector3 chest = transform.position + Vector3.up * 1.1f;
            if (HitCount != _hits)
            {
                bool more = HitCount > _hits;
                _hits = HitCount;
                if (more)
                {
                    ItemEffects.Sound("player_hurt", chest, HasInputAuthority ? 0.9f : 0.7f, 20f);
                    if (_avatar != null && _avatar.Gore != null) _avatar.Gore.Hit(HitFrom);
                    if (HasInputAuthority) LocalHit?.Invoke(0f, HitFrom);
                }
            }

            if (Downed != _downed)
            {
                _downed = Downed;
                ItemEffects.Sound(_downed ? "player_down" : "revive", chest, 0.9f, 30f);
            }
        }

        // ------------------------------------------------------------ reviving someone else (local player only)

        private void Update()
        {
            if (!HasInputAuthority || _interactor == null) return;

            bool holding = LocalInput.GameplayActive && !Downed &&
                           ((Keyboard.current != null && Keyboard.current[Key.E].isPressed) || (LocalInput.Scripted && LocalInput.ScriptInteract));
            PlayerHealth other = Revivable(_interactor.CurrentTarget);
            bool reviving = holding && other != null && other != this && other.Downed;
            if (HasStateAuthority && Reviving != reviving) Reviving = reviving;
            if (reviving)
            {
                LocalReviveProgress += Time.deltaTime / ReviveSeconds;
                if (LocalReviveProgress >= 1f)
                {
                    other.Rpc_Revive();
                    LocalReviveProgress = 0f;
                }
            }
            else
            {
                LocalReviveProgress = 0f;
            }
        }

        /// <summary>Who you're looking at to revive: the player's capsule, or their ragdoll lying somewhere near it.</summary>
        private static PlayerHealth Revivable(IInteractable target) => target as PlayerHealth ?? (target as RagdollTarget)?.Ragdoll?.Owner;

        public string GetInteractPrompt() => "PEEL THEM OFF THE FLOOR (HOLD)";

        public bool CanInteract() => Object != null && Object.IsValid && Downed && !HasInputAuthority;

        public void Interact(PlayerInteractor by)
        {
            // holding E is handled in Update; a single press only starts the count
        }

        /// <summary>The local player on this machine, if spawned.</summary>
        public static PlayerHealth Local
        {
            get
            {
                foreach (PlayerHealth h in All)
                {
                    if (h != null && h.Object != null && h.HasInputAuthority) return h;
                }

                return null;
            }
        }
    }
}
