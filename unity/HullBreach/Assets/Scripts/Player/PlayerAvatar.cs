using Fusion;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// The body everyone else sees: a Rocketbox crew suit (Resources/Crew, picked by join order)
    /// walking, running and crouching with the capsule, leaning to aim, and holding the selected
    /// item in both hands. On your own player the body only casts a shadow; FirstPersonView draws
    /// what you see. Also plays other players' weapon effects (shots, swings, light, torch).
    /// </summary>
    [DefaultExecutionOrder(-20)] // before CrewBody's IK, which reads the grips placed here
    public class PlayerAvatar : NetworkBehaviour
    {
        private PlayerController _controller;
        private Inventory _inv;
        private PlayerWeapons _weapons;
        private CrewBody _body;
        private Transform _bodyRoot;
        private HeldItem _held;
        private ItemId _heldId;
        private Vector3 _lastPos;
        private float _speed, _strafeYaw;
        private int _shots, _swings;
        private float _swingT = 1f;
        private float _downT;
        private int _hits;
        private float _hitT = 9f;
        private PlayerHealth _health;
        private Ragdoll _ragdoll;
        private CrewGore _gore;

        public int Suit { get; private set; }

        /// <summary>This player's floppy body, once the crew suit is in.</summary>
        public Ragdoll Ragdoll => _ragdoll;

        /// <summary>The blood on this player's body.</summary>
        public CrewGore Gore => _gore;

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _inv = GetComponent<Inventory>();
            _weapons = GetComponent<PlayerWeapons>();
            _health = GetComponent<PlayerHealth>();
        }

        public override void Spawned()
        {
            Suit = Mathf.Abs(Object.InputAuthority.PlayerId - 1) % 4;
            _hits = _health != null ? _health.HitCount : 0; // a late joiner shouldn't flinch at old hits
            var prefab = Resources.Load<GameObject>($"Crew/Crew_{Suit}");
            if (prefab == null)
            {
                return; // crew not built yet: stay a capsule
            }

            GameObject go = Instantiate(prefab, transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            _bodyRoot = go.transform;
            _body = go.GetComponent<CrewBody>();
            _body.SetMode(HasInputAuthority ? CrewBody.Mode.ShadowOnly : CrewBody.Mode.Full);
            _ragdoll = go.AddComponent<Ragdoll>();
            _ragdoll.Owner = _health;
            _gore = go.AddComponent<CrewGore>();
            _gore.Ragdoll = _ragdoll;

            // the placeholder capsule
            var capsule = GetComponent<MeshRenderer>();
            if (capsule != null)
            {
                capsule.enabled = false;
            }

            _lastPos = transform.position;
            if (_weapons != null && !HasInputAuthority) _weapons.ShotLanded += OnShotLanded;
            _shots = _weapons != null ? _weapons.ShotCount : 0;
            _swings = _weapons != null ? _weapons.SwingCount : 0;
        }

        private void OnShotLanded(Vector3 end)
        {
            if (_held != null) _held.Bolt(end);
        }

        private void OnDestroy()
        {
            if (_weapons != null) _weapons.ShotLanded -= OnShotLanded;
        }

        private void LateUpdate()
        {
            if (_body == null || Object == null || !Object.IsValid)
            {
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            // ground speed from how the (interpolated) transform actually moved
            Vector3 delta = transform.position - _lastPos;
            _lastPos = transform.position;
            delta.y = 0f;
            Vector3 local = transform.InverseTransformDirection(delta / dt);
            float planar = new Vector2(local.x, local.z).magnitude;
            if (planar > 20f)
            {
                planar = 0f; // teleport
                local = Vector3.zero;
            }

            bool backwards = local.z < -0.1f;
            float signed = backwards ? -planar : planar;
            _speed = Mathf.Lerp(_speed, signed, 1f - Mathf.Exp(-dt * 10f));

            // strafing: turn the legs toward the way you're moving, up to 60 degrees
            float want = planar > 0.3f ? Mathf.Atan2(local.x, Mathf.Abs(local.z)) * Mathf.Rad2Deg * (backwards ? -1f : 1f) : 0f;
            _strafeYaw = Mathf.LerpAngle(_strafeYaw, Mathf.Clamp(want, -60f, 60f), 1f - Mathf.Exp(-dt * 8f));
            // down: the Down state falls onto its back and stays there, already centred on the
            // capsule, so a crewmate looking at the body is looking at something they can revive.
            // Only the strafe twist needs to unwind.
            bool down = _health != null && _health.Downed;
            if (_ragdoll != null && down != _ragdoll.Limp)
            {
                _ragdoll.SetLimp(down, down ? Shove() : default);
                if (down) _gore.Downed();
                else _gore.Revived();
                if (HasInputAuthority)
                {
                    // your own body is only a shadow until you're down: then the death cam wants to see it
                    _body.SetMode(down ? CrewBody.Mode.Full : CrewBody.Mode.ShadowOnly);
                }
            }

            _downT = Mathf.MoveTowards(_downT, down ? 1f : 0f, dt * 3f);
            _bodyRoot.localRotation = Quaternion.Euler(0f, _strafeYaw * (1f - _downT), 0f);
            _bodyRoot.localPosition = Vector3.zero;

            Animator a = _body.Animator;
            a.SetFloat("Speed", _speed);
            a.SetBool("Crouch", _controller != null && _controller.IsCrouching && !down);
            a.SetBool("Downed", down);
            a.SetBool("Fixing", _health != null && _health.Reviving && !down);
            UpdateHit(a, dt, down);
            _body.AimPitch = _controller != null && !down ? _controller.AimPitch : 0f;

            UpdateHeld(dt);
        }

        /// <summary>Going down: thrown away from whatever did it, a bit up, and a bit to one side for flavour.</summary>
        private Vector3 Shove()
        {
            Vector3 away = _health.HitFrom == Vector3.zero ? -transform.forward : transform.position - _health.HitFrom;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : -transform.forward;
            return away * 2.8f + Vector3.up * 1.6f + transform.right * Random.Range(-0.8f, 0.8f);
        }

        /// <summary>A flinch on the upper body layer for each hit landed, faded in and out by hand.</summary>
        private void UpdateHit(Animator a, float dt, bool down)
        {
            if (_health == null) return;
            if (_health.HitCount != _hits)
            {
                bool more = _health.HitCount > _hits;
                _hits = _health.HitCount;
                if (more && !down)
                {
                    // from above the shoulders snaps the head back, anything else folds the chest
                    a.SetBool("HitHead", _health.HitFrom.y > transform.position.y + 1.45f);
                    a.SetTrigger("Hit");
                    _hitT = 0f;
                }
            }

            _hitT += dt;
            float w = _hitT < 0.06f ? _hitT / 0.06f : 1f - Mathf.SmoothStep(0f, 1f, (_hitT - 0.4f) / 0.35f);
            a.SetLayerWeight(1, down ? 0f : Mathf.Clamp01(w));
        }

        private void UpdateHeld(float dt)
        {
            ItemId id = _inv != null && (_health == null || !_health.Downed) ? _inv.Held : ItemId.None;
            if (id != _heldId || (_held == null && id != ItemId.None))
            {
                _heldId = id;
                if (_held != null)
                {
                    Destroy(_held.gameObject);
                }

                _held = HeldItem.Create(id, transform, HasInputAuthority ? HeldItem.View.Shadow : HeldItem.View.World);
                _body.Held = _held;
            }

            _body.HandWeight = Mathf.MoveTowards(_body.HandWeight, _held != null ? 1f : 0f, dt * 4f);
            if (_held == null)
            {
                return;
            }

            // aim frame: from the shoulder, along the body's facing and the networked pitch
            Vector3 shoulder = HoldOrigin(_body, transform);
            Quaternion aim = transform.rotation * Quaternion.Euler(Mathf.Clamp(_body.AimPitch, -70f, 70f), 0f, 0f);

            if (_weapons != null && _weapons.SwingCount != _swings)
            {
                _swings = _weapons.SwingCount;
                _swingT = 0f;
                if (!HasInputAuthority)
                {
                    ItemEffects.Sound("swing", _held.transform.position, 0.8f, 15f);
                }
            }

            _swingT += dt / 0.45f;
            Quaternion swing = Quaternion.identity;
            Vector3 swingPos = Vector3.zero;
            if (_swingT < 1f)
            {
                // wind up over the shoulder, then chop down through the target
                float t = _swingT;
                float wind = Mathf.Sin(Mathf.Clamp01(t / 0.35f) * Mathf.PI * 0.5f);
                float strike = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 0.25f));
                float back = Mathf.Clamp01((t - 0.7f) / 0.3f);
                float ang = Mathf.Lerp(Mathf.Lerp(0f, -70f, wind), 45f, strike) * (1f - back);
                swing = Quaternion.Euler(ang, 0f, 0f);
                swingPos = new Vector3(0f, 0.15f * wind * (1f - strike), -0.1f * wind * (1f - strike));
            }

            float reloadDip = _weapons != null && _weapons.Reloading ? Mathf.Sin(_weapons.ReloadProgress * Mathf.PI) : 0f;
            _held.transform.SetPositionAndRotation(
                shoulder + aim * (_held.Def.HoldPos + swingPos + new Vector3(0f, -0.12f, -0.05f) * reloadDip),
                aim * swing * Quaternion.Euler(_held.Def.HoldEuler) * Quaternion.Euler(reloadDip * 35f, 0f, reloadDip * -25f));

            if (_weapons == null)
            {
                return;
            }

            _held.SetLight(_weapons.LightOn && !HasInputAuthority);
            _held.SetFlame(_weapons.Burning && !HasInputAuthority);
            if (_weapons.ShotCount != _shots)
            {
                _shots = _weapons.ShotCount;
                HullBreach.AI.ThreatNoise.Emit(_held.MuzzlePosition, _held.Def.Ammo == AmmoType.Rifle ? HullBreach.AI.ThreatNoise.Rifle : HullBreach.AI.ThreatNoise.Pistol);
                if (!HasInputAuthority)
                {
                    _held.Flash();
                    ItemEffects.Sound(_held.Def.FireSound, _held.MuzzlePosition, 1f, 90f);
                }
            }
        }
    
        /// <summary>
        /// Where a held item's HoldPos is measured from: just outside the right shoulder joint.
        /// Taken from the bone so it fits any body's proportions.
        /// </summary>
        public static Vector3 HoldOrigin(CrewBody body, Transform root)
        {
            Transform s = body != null ? body.RightShoulder : null;
            return s != null ? s.position + root.right * 0.04f : root.position + Vector3.up * 1.45f;
        }
    }
}
