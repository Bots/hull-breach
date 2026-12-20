using Fusion;
using HullBreach.Networking;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>Anything weapons can hurt: the repo drones (HullBreach.AI.RepoDrone).</summary>
    public interface IDamageable
    {
        void TakeDamage(float amount, Vector3 point, Vector3 direction);
    }

    /// <summary>
    /// What the held item does: switching slots, firing, reloading, swinging, burning, throwing,
    /// toggling the light, placing beacons. Runs on the state authority (the owning peer in Shared
    /// mode), which resolves hits. Everyone else replays the visible part from the networked
    /// counters (shots, swings, throws) and from impact RPCs, see PlayerAvatar and FirstPersonView.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class PlayerWeapons : NetworkBehaviour
    {
        private const float EquipTime = 0.35f;
        private const float MeleeWindup = 0.16f;

        [Networked] public TickTimer NextUse { get; set; }
        [Networked] public TickTimer ReloadTimer { get; set; }
        [Networked] public TickTimer PendingHit { get; set; }
        [Networked] public NetworkBool Reloading { get; set; }
        [Networked] public int ShotCount { get; set; }
        [Networked] public int SwingCount { get; set; }
        [Networked] public int ThrowCount { get; set; }
        [Networked] public int EquipCount { get; set; }
        [Networked] public NetworkBool LightOn { get; set; }
        [Networked] public NetworkBool Burning { get; set; }
        [Networked] public NetworkBool Aiming { get; set; }

        /// <summary>Fired on every peer when a hit lands: point, normal, kind (0 bullet, 1 melee, 2 blast).</summary>
        public static event System.Action<Vector3, Vector3, int> Impact;

        private Inventory _inv;
        private PlayerController _controller;
        private PlayerHealth _health;
        private NetworkButtons _prev;
        private float _burnTick;

        public ItemDef HeldDef => ItemCatalog.Get(_inv.Held);

        /// <summary>0-1: how far through the current reload.</summary>
        public float ReloadProgress
        {
            get
            {
                ItemDef d = HeldDef;
                if (!Reloading || d == null || d.ReloadTime <= 0f) return 0f;
                float left = ReloadTimer.RemainingTime(Runner) ?? 0f;
                return 1f - left / d.ReloadTime;
            }
        }

        private void Awake()
        {
            _inv = GetComponent<Inventory>();
            _controller = GetComponent<PlayerController>();
            _health = GetComponent<PlayerHealth>();
        }

        /// <summary>Eye position and aim direction, the same on every peer (body yaw plus networked pitch).</summary>
        public Ray AimRay()
        {
            Vector3 eye = _controller != null && _controller.CameraPivot != null ? _controller.CameraPivot.position : transform.position + Vector3.up * 1.6f;
            Quaternion rot = transform.rotation * Quaternion.Euler(_controller != null ? _controller.AimPitch : 0f, 0f, 0f);
            return new Ray(eye, rot * Vector3.forward);
        }

        public override void FixedUpdateNetwork()
        {
            if (!GetInput(out NetworkInputData input))
            {
                return;
            }

            NetworkButtons pressed = input.Buttons.GetPressed(_prev);
            _prev = input.Buttons;

            if (_health != null && _health.Downed)
            {
                Aiming = false;
                Burning = false;
                LightOn = false;
                return;
            }

            if (input.SelectSlot > 0)
            {
                Select(input.SelectSlot - 1);
            }

            ItemDef def = HeldDef;
            Aiming = def != null && def.Kind == ItemKind.Gun && input.Buttons.IsSet(InputButton.Aim) && !Reloading;
            Burning = def != null && def.Kind == ItemKind.Cutter && input.Buttons.IsSet(InputButton.Fire) && NextUse.ExpiredOrNotRunning(Runner);

            if (Reloading && ReloadTimer.Expired(Runner))
            {
                FinishReload();
            }

            if (PendingHit.Expired(Runner))
            {
                PendingHit = TickTimer.None;
                MeleeHit(def);
            }

            if (def == null)
            {
                return;
            }

            if (pressed.IsSet(InputButton.Reload))
            {
                StartReload(def);
            }

            bool fireHeld = input.Buttons.IsSet(InputButton.Fire);
            bool firePressed = pressed.IsSet(InputButton.Fire);
            if (!NextUse.ExpiredOrNotRunning(Runner) || Reloading)
            {
                return;
            }

            switch (def.Kind)
            {
                case ItemKind.Gun when firePressed:
                    Shoot(def);
                    break;
                case ItemKind.Melee when fireHeld:
                    SwingCount++;
                    NextUse = TickTimer.CreateFromSeconds(Runner, def.Interval);
                    PendingHit = TickTimer.CreateFromSeconds(Runner, MeleeWindup);
                    break;
                case ItemKind.Cutter when fireHeld:
                    Burn(def);
                    break;
                case ItemKind.Light when firePressed:
                    LightOn = !LightOn;
                    NextUse = TickTimer.CreateFromSeconds(Runner, def.Interval);
                    break;
                case ItemKind.Throwable when firePressed:
                    Throw(def);
                    break;
                case ItemKind.Placeable when firePressed:
                    Place(def);
                    break;
            }
        }

        private void Select(int slot)
        {
            if (slot < 0 || slot >= Inventory.SlotCount || slot == _inv.Selected || _inv.Slots[slot] == ItemId.None)
            {
                return;
            }

            _inv.Selected = slot;
            Reloading = false;
            PendingHit = TickTimer.None;
            EquipCount++;
            NextUse = TickTimer.CreateFromSeconds(Runner, EquipTime);
        }

        // ---------------------------------------------------------------- guns

        private void Shoot(ItemDef def)
        {
            int slot = _inv.Selected;
            if (_inv.Counts[slot] == 0)
            {
                // dry fire, then reload if there's anything to load
                NextUse = TickTimer.CreateFromSeconds(Runner, 0.3f);
                Rpc_DryFire();
                StartReload(def);
                return;
            }

            _inv.SetCount(slot, _inv.Counts[slot] - 1);
            ShotCount++;
            NextUse = TickTimer.CreateFromSeconds(Runner, def.Interval);

            Ray ray = AimRay();
            float spread = Aiming ? def.Spread * 0.25f : def.Spread;
            Vector2 jitter = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
            Vector3 dir = (ray.direction + Quaternion.LookRotation(ray.direction) * new Vector3(jitter.x, jitter.y, 0f)).normalized;
            Vector3 end = ray.origin + dir * def.Range;
            if (FirstHit(ray.origin, dir, def.Range, out RaycastHit hit))
            {
                Hurt(hit, def, dir);
                Rpc_Impact(hit.point, hit.normal, (byte)(Soft(hit.collider) ? 3 : 0));
                end = hit.point;
            }

            Rpc_Shot(end);
        }

        private void StartReload(ItemDef def)
        {
            int slot = _inv.Selected;
            if (def.Kind != ItemKind.Gun || Reloading || _inv.Counts[slot] >= def.MagSize || _inv.Reserve(def.Ammo) <= 0)
            {
                return;
            }

            Reloading = true;
            ReloadTimer = TickTimer.CreateFromSeconds(Runner, def.ReloadTime);
        }

        private void FinishReload()
        {
            Reloading = false;
            ItemDef def = HeldDef;
            if (def == null || def.Kind != ItemKind.Gun)
            {
                return;
            }

            int slot = _inv.Selected;
            int want = def.MagSize - _inv.Counts[slot];
            int take = Mathf.Min(want, _inv.Reserve(def.Ammo));
            _inv.SetCount(slot, _inv.Counts[slot] + take);
            _inv.SetReserve(def.Ammo, _inv.Reserve(def.Ammo) - take);
        }

        // ---------------------------------------------------------------- melee and cutter

        private void MeleeHit(ItemDef def)
        {
            if (def == null || def.Kind != ItemKind.Melee)
            {
                return;
            }

            Ray ray = AimRay();
            int n = Runner.GetPhysicsScene().SphereCast(ray.origin, 0.18f, ray.direction, Hits, def.Range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(Hits, 0, n, HitOrder); // not sorted by Unity
            for (int i = 0; i < n; i++)
            {
                RaycastHit hit = Hits[i];
                if (IsSelf(hit.collider) || hit.distance <= 0f)
                {
                    continue;
                }

                Hurt(hit, def, ray.direction);
                Rpc_Impact(hit.point, hit.normal, (byte)(Soft(hit.collider) ? 3 : 1));
                break;
            }
        }

        private void Burn(ItemDef def)
        {
            Ray ray = AimRay();
            if (FirstHit(ray.origin, ray.direction, def.Range, out RaycastHit hit))
            {
                if (hit.collider.GetComponentInParent<IDamageable>() is IDamageable d)
                {
                    d.TakeDamage(def.Damage * Runner.DeltaTime, hit.point, ray.direction);
                }
            }
        }

        // ---------------------------------------------------------------- throwing and placing

        private void Throw(ItemDef def)
        {
            int slot = _inv.Selected;
            ThrowCount++;
            NextUse = TickTimer.CreateFromSeconds(Runner, def.Interval);
            Ray ray = AimRay();
            Vector3 vel = (ray.direction + Vector3.up * 0.18f).normalized * 11f;
            Rpc_Throw(ray.origin + ray.direction * 0.5f, vel);
            if (_inv.Counts[slot] <= 1)
            {
                _inv.RemoveAt(slot);
                SelectAny();
            }
            else
            {
                _inv.SetCount(slot, _inv.Counts[slot] - 1);
            }
        }

        private void Place(ItemDef def)
        {
            var itemUser = GetComponent<PlayerItemUser>();
            if (itemUser == null || !itemUser.PlaceBeacon())
            {
                return;
            }

            NextUse = TickTimer.CreateFromSeconds(Runner, def.Interval);
            SelectAny();
        }

        private void SelectAny()
        {
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                if (_inv.Slots[i] != ItemId.None)
                {
                    Select(i);
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- hits

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly System.Collections.Generic.Comparer<RaycastHit> HitOrder =
            System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private bool IsSelf(Collider c) => c.transform.IsChildOf(transform);

        /// <summary>Nearest thing along a line that isn't us, in this runner's physics scene.</summary>
        private bool FirstHit(Vector3 origin, Vector3 dir, float range, out RaycastHit hit)
        {
            int n = Runner.GetPhysicsScene().Raycast(origin, dir, Hits, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(Hits, 0, n, HitOrder);
            for (int i = 0; i < n; i++)
            {
                if (!IsSelf(Hits[i].collider))
                {
                    hit = Hits[i];
                    return true;
                }
            }

            hit = default;
            return false;
        }

        /// <summary>Something that moves (a drone, a crewmate): sparks but no bullet hole, which would hang in the air once it moved.</summary>
        private static bool Soft(Collider c) => c.GetComponentInParent<IDamageable>() != null || c.GetComponentInParent<PlayerController>() != null;

        /// <summary>Raised on the attacker's machine when one of their hits lands on something that can be hurt, for the hit marker.</summary>
        public static event System.Action<bool> HitConfirmed;

        private void Hurt(RaycastHit hit, ItemDef def, Vector3 dir)
        {
            if (hit.collider.GetComponentInParent<IDamageable>() is IDamageable d)
            {
                d.TakeDamage(def.Damage, hit.point, dir);
                if (HasInputAuthority) HitConfirmed?.Invoke(d is HullBreach.AI.RepoDrone drone && drone.Health <= 0f);
            }

            if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
            {
                hit.rigidbody.AddForceAtPosition(dir * def.Impulse, hit.point, ForceMode.Impulse);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void Rpc_Impact(Vector3 point, Vector3 normal, byte kind) => Impact?.Invoke(point, normal, kind);

        /// <summary>A gun went off and its bolt ended here, on every peer. The views draw the bolt from their own muzzle.</summary>
        public event System.Action<Vector3> ShotLanded;

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void Rpc_Shot(Vector3 end) => ShotLanded?.Invoke(end);

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void Rpc_DryFire() => ItemEffects.Sound("dry_fire", AimRay().origin, 0.8f, 8f);

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void Rpc_Throw(Vector3 origin, Vector3 velocity)
        {
            // simulated locally everywhere; only the thrower's copy deals damage
            ChargeProjectile.Launch(origin, velocity, HasStateAuthority, gameObject);
        }
    }
}
