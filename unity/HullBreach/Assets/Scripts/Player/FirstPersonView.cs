using Fusion;
using HullBreach.UI;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// What you see of yourself: the same crew suit as your body, cut down to sleeves and gloves
    /// and fixed to the camera, holding the selected item. Adds weapon sway, walk bob, recoil, the
    /// swing, reload and equip motions, aim-down-sights, camera shake, and your own shot effects.
    /// Only active on the local player.
    /// </summary>
    [DefaultExecutionOrder(-20)] // grips placed before CrewBody's IK
    public class FirstPersonView : NetworkBehaviour
    {
        private static FirstPersonView _local;
        private static float _recoilPending;
        private static float _shake;

        private PlayerController _controller;
        private Inventory _inv;
        private PlayerWeapons _weapons;
        private Camera _cam;
        private Transform _pivot;
        private CrewBody _arms;
        private HeldItem _held;
        private ItemId _heldId;
        private int _shots, _swings, _throws, _equips;
        private float _swingT = 1f, _throwT = 1f, _equipT = 1f, _kick, _ads, _bobPhase, _speed;
        private Vector2 _sway;
        private Vector3 _lastPos;
        private bool _wasReloading;
        private float _baseFov;
        private Hud _hud;
        private PlayerHealth _health;
        private float _down;
        private PlayerAvatar _avatar;
        private bool _deathCam;
        private int _goreVersion;
        private float _orbitYaw, _pickYaw;
        private Vector3 _deathPos, _deathLook, _camRestPos;
        private Quaternion _camRestRot;
        private static readonly RaycastHit[] CamHits = new RaycastHit[16];

        private static void OnLocalHit(float amount, Vector3 from) => _shake = Mathf.Max(_shake, 0.75f);

        /// <summary>Pitch to add this frame from weapon kick (negative is up). PlayerController takes it.</summary>
        public static float TakeRecoil()
        {
            if (Mathf.Abs(_recoilPending) < 0.001f)
            {
                return 0f;
            }

            float take = _recoilPending * (1f - Mathf.Exp(-Time.deltaTime * 30f));
            _recoilPending -= take;
            return take;
        }

        /// <summary>Shake the local camera from something that happened at a point (explosions).</summary>
        public static void Shake(Vector3 at, float strength)
        {
            if (_local == null || _local._cam == null)
            {
                return;
            }

            float d = Vector3.Distance(at, _local._cam.transform.position);
            _shake = Mathf.Max(_shake, strength * Mathf.Clamp01(1f - d / 20f));
        }

        /// <summary>Where the arms rig sits under the camera, given where its head is: the eye just in front of the head.</summary>
        public static Vector3 ArmsOffset(Vector3 head) => -head + new Vector3(0f, -0.06f, 0.02f);

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _inv = GetComponent<Inventory>();
            _weapons = GetComponent<PlayerWeapons>();
            _health = GetComponent<PlayerHealth>();
            _avatar = GetComponent<PlayerAvatar>();
        }

        public override void Spawned()
        {
            if (!HasInputAuthority)
            {
                enabled = false;
                return;
            }

            _local = this;
            if (_weapons != null) _weapons.ShotLanded += OnShotLanded;
            PlayerHealth.LocalHit -= OnLocalHit;
            PlayerHealth.LocalHit += OnLocalHit;
            PauseMenu.Ensure();
            EndScreen.Ensure();
            _hud = Hud.Create(gameObject);
            _pivot = _controller != null ? _controller.CameraPivot : null;
            _cam = _pivot != null ? _pivot.GetComponentInChildren<Camera>(true) : Camera.main;
            if (_cam == null)
            {
                enabled = false;
                return;
            }

            _camRestPos = _cam.transform.localPosition;
            _camRestRot = _cam.transform.localRotation;
            _cam.nearClipPlane = 0.02f; // the viewmodel sits a few centimetres in front of the eye
            _baseFov = GameSettings.FieldOfView;

            int suit = Mathf.Abs(Object.InputAuthority.PlayerId - 1) % 4;
            var prefab = Resources.Load<GameObject>($"Crew/Crew_{suit}");
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab, _cam.transform);
                go.name = "Arms";
                _arms = go.GetComponent<CrewBody>();
                _arms.SetMode(CrewBody.Mode.Arms);
                go.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // put the eye just in front of the head, so shoulders sit a little below and behind the camera
                go.transform.localRotation = Quaternion.identity;
                go.transform.localPosition = Vector3.zero;
                Vector3 head = _arms.Head != null ? _cam.transform.InverseTransformPoint(_arms.Head.position) : new Vector3(0f, 1.65f, 0f);
                go.transform.localPosition = ArmsOffset(head);
            }

            _lastPos = transform.position;
            _shots = _weapons != null ? _weapons.ShotCount : 0;
            _swings = _weapons != null ? _weapons.SwingCount : 0;
            _throws = _weapons != null ? _weapons.ThrowCount : 0;
            _equips = _weapons != null ? _weapons.EquipCount : 0;
        }

        private void OnShotLanded(Vector3 end)
        {
            if (_held != null) _held.Bolt(end);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_weapons != null) _weapons.ShotLanded -= OnShotLanded;
            Scope = 0f;
            if (_local == this)
            {
                _local = null;
            }

            if (_hud != null)
            {
                Destroy(_hud.gameObject);
            }
        }

        private void LateUpdate()
        {
            if (_cam == null || Object == null || !Object.IsValid)
            {
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            bool down = _health != null && _health.Downed;
            ItemId id = down ? ItemId.None : _inv.Held;
            if (id != _heldId || (_held == null && id != ItemId.None))
            {
                _heldId = id;
                if (_held != null)
                {
                    Destroy(_held.gameObject);
                }

                _held = HeldItem.Create(id, _cam.transform, HeldItem.View.FirstPerson);
                if (_arms != null)
                {
                    _arms.Held = _held;
                    _arms.HandWeight = 1f;
                }

                _equipT = 0f;
            }

            if (_arms != null)
            {
                _arms.gameObject.SetActive(_held != null);
                CrewGore gore = _avatar != null ? _avatar.Gore : null;
                if (gore != null && gore.Version != _goreVersion)
                {
                    _goreVersion = gore.Version;
                    gore.Mirror(_arms.GetComponentsInChildren<Renderer>(true)); // your own bloody sleeves
                }
            }

            Track(dt);
            Events();
            Pose(dt);
            CameraFx(dt);
        }

        private void Track(float dt)
        {
            Vector3 v = (transform.position - _lastPos) / dt;
            _lastPos = transform.position;
            v.y = 0f;
            _speed = Mathf.Lerp(_speed, v.magnitude > 20f ? 0f : v.magnitude, 1f - Mathf.Exp(-dt * 10f));
            _bobPhase += dt * Mathf.Lerp(0f, 11f, Mathf.Clamp01(_speed / 3.5f)) * (_speed > 4.5f ? 1.25f : 1f);

            // the item lags a little behind where you're looking
            Vector2 look = UnityEngine.InputSystem.Mouse.current != null && LocalInput.GameplayActive
                ? UnityEngine.InputSystem.Mouse.current.delta.ReadValue() * GameSettings.MouseSensitivity
                : Vector2.zero;
            _sway = Vector2.Lerp(_sway, Vector2.ClampMagnitude(look * 0.04f, 3f), 1f - Mathf.Exp(-dt * 8f));

            bool aiming = _weapons != null && _weapons.Aiming;
            _ads = Mathf.MoveTowards(_ads, aiming ? 1f : 0f, dt * 6f);
        }

        private void Events()
        {
            if (_weapons == null)
            {
                return;
            }

            if (_weapons.ShotCount != _shots)
            {
                _shots = _weapons.ShotCount;
                if (_held != null)
                {
                    _held.Flash();
                    ItemEffects.Sound(_held.Def.FireSound, _cam.transform.position, 1f, 90f);
                    _kick = 1f;
                    _recoilPending -= _held.Def.Recoil * (_ads > 0.5f ? 0.6f : 1f);
                }
            }

            if (_weapons.SwingCount != _swings)
            {
                _swings = _weapons.SwingCount;
                _swingT = 0f;
                ItemEffects.Sound("swing", _cam.transform.position, 0.8f, 10f);
            }

            if (_weapons.ThrowCount != _throws)
            {
                _throws = _weapons.ThrowCount;
                _throwT = 0f;
                ItemEffects.Sound("pin_pull", _cam.transform.position, 0.8f, 8f);
            }

            if (_weapons.EquipCount != _equips)
            {
                _equips = _weapons.EquipCount;
                _equipT = 0f;
            }

            if (_weapons.Reloading && !_wasReloading && _held != null)
            {
                ItemEffects.Sound(_held.Def.ReloadSound, _cam.transform.position, 0.9f, 10f);
            }

            _wasReloading = _weapons.Reloading;
            if (_held != null)
            {
                _held.SetLight(_weapons.LightOn);
                _held.SetFlame(_weapons.Burning);
            }
        }

        /// <summary>0..1, how far the local player is looking through the rifle scope (the HUD draws the scope over it).</summary>
        public static float Scope { get; private set; }

        private void Pose(float dt)
        {
            Scope = 0f;
            if (_held == null)
            {
                return;
            }

            ItemDef d = _held.Def;
            // the rifle's scope lens is solid in the model, so near the end of aiming in the view swaps
            // to a zoomed scope picture and the rifle itself is hidden
            Scope = d.Id == ItemId.Rifle ? Mathf.InverseLerp(0.75f, 1f, _ads) : 0f;
            _held.SetHidden(Scope > 0.5f);
            Vector3 pos = d.ViewPos;
            Quaternion rot = Quaternion.Euler(d.ViewEuler);

            // aim down sights: bring it to the middle and level
            if (d.Kind == ItemKind.Gun && _ads > 0f)
            {
                float e = Mathf.SmoothStep(0f, 1f, _ads);
                // the sights are that much higher off the grip on a scaled-up model
                pos = Vector3.Lerp(pos, new Vector3(d.AdsPos.x, d.AdsPos.y * d.Scale, d.AdsPos.z), e);
                rot = Quaternion.Slerp(rot, Quaternion.identity, e);
            }

            float still = 1f - _ads * 0.85f;

            // walk bob: a figure eight
            if (GameSettings.HeadBob)
            {
                float amp = Mathf.Clamp01(_speed / 3.5f) * still;
                pos += new Vector3(Mathf.Sin(_bobPhase) * 0.012f, -Mathf.Abs(Mathf.Cos(_bobPhase)) * 0.014f, 0f) * amp;
            }

            // idle breathing
            pos.y += Mathf.Sin(Time.time * 1.6f) * 0.0025f * still;

            // sway
            pos += new Vector3(-_sway.x, -_sway.y, 0f) * 0.004f * still;
            rot = Quaternion.Euler(_sway.y * 0.6f * still, -_sway.x * 0.6f * still, -_sway.x * 1.2f * still) * rot;

            // recoil: back and up, snapping home
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 7f);
            float k = _kick * _kick;
            pos += new Vector3(0f, 0.01f, -0.06f) * k * (d.Recoil / 3f);
            rot = Quaternion.Euler(-d.Recoil * 2.2f * k, 0f, 0f) * rot;

            // melee swing: wind up to the right shoulder, chop down and across
            _swingT += dt / Mathf.Max(0.35f, d.Interval * 0.75f);
            if (_swingT < 1f)
            {
                float t = _swingT;
                float wind = Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI * 0.5f);
                float strike = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.2f));
                float back = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.6f) / 0.4f));
                float w = wind * (1f - back);
                pos += Vector3.Lerp(new Vector3(0.06f, 0.12f, -0.08f), new Vector3(-0.2f, -0.12f, 0.12f), strike) * w;
                rot = Quaternion.Euler(Mathf.Lerp(-55f, 60f, strike) * w, Mathf.Lerp(10f, -35f, strike) * w, Mathf.Lerp(15f, -30f, strike) * w) * rot;
            }

            // throw: arm back then forward
            _throwT += dt / 0.5f;
            if (_throwT < 1f)
            {
                float t = _throwT;
                float back = Mathf.Sin(Mathf.Clamp01(t / 0.45f) * Mathf.PI * 0.5f);
                float fwd = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.45f) / 0.3f));
                pos += Vector3.Lerp(new Vector3(0.08f, 0.15f, -0.2f), new Vector3(0f, -0.3f, 0.2f), fwd) * back;
            }

            // reload: tip it down and in
            float r = _weapons != null && _weapons.Reloading ? Mathf.Sin(_weapons.ReloadProgress * Mathf.PI) : 0f;
            pos += new Vector3(-0.05f, -0.07f, -0.04f) * r;
            rot = Quaternion.Euler(r * 30f, r * -15f, r * -35f) * rot;

            // equip: come up from below
            _equipT += dt / 0.35f;
            float down = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_equipT));
            pos += new Vector3(0f, -0.3f, -0.05f) * down;
            rot = Quaternion.Euler(down * 40f, 0f, 0f) * rot;

            _held.transform.localPosition = pos;
            _held.transform.localRotation = rot;
            if (_arms != null)
            {
                _arms.HandWeight = 1f;
            }
        }

        private void CameraFx(float dt)
        {
            float fov = GameSettings.FieldOfView;
            if (Mathf.Abs(fov - _baseFov) > 0.01f)
            {
                _baseFov = fov;
            }

            float zoom = _held != null && _held.Def.Kind == ItemKind.Gun ? (_held.Def.Id == ItemId.Rifle ? Mathf.Lerp(0.55f, 0.28f, Scope) : 0.8f) : 1f;
            _cam.fieldOfView = _baseFov * Mathf.Lerp(1f, zoom, Mathf.SmoothStep(0f, 1f, _ads));

            // down on the deck: the view slumps over to one side
            _down = Mathf.MoveTowards(_down, _health != null && _health.Downed ? 1f : 0f, dt * 1.5f);
            if (_down > 0.001f && _pivot != null)
            {
                _pivot.localRotation *= Quaternion.Euler(0f, 0f, -22f * Mathf.SmoothStep(0f, 1f, _down));
            }

            DeathCam(dt);

            if (_shake > 0.001f && _pivot != null)
            {
                float s = _shake * _shake;
                _pivot.localRotation *= Quaternion.Euler(
                    (Mathf.PerlinNoise(Time.time * 25f, 0f) - 0.5f) * 6f * s,
                    (Mathf.PerlinNoise(0f, Time.time * 25f) - 0.5f) * 6f * s,
                    (Mathf.PerlinNoise(Time.time * 25f, 5f) - 0.5f) * 4f * s);
                _shake = Mathf.MoveTowards(_shake, 0f, dt * 1.5f);
            }
        }

        /// <summary>
        /// Down: the camera pulls out of your head to watch your own ragdoll, orbiting with your
        /// mouse and kept clear of walls, then drops back into your eyes when someone gets you up.
        /// </summary>
        private void DeathCam(float dt)
        {
            Ragdoll rag = _avatar != null ? _avatar.Ragdoll : null;
            if (_pivot == null) return;
            if (rag != null && rag.Limp)
            {
                Vector3 target = rag.Centre + Vector3.up * 0.25f;
                Vector3 look = _pivot.forward;
                look.y = 0f;
                look = look.sqrMagnitude > 1e-4f ? look.normalized : transform.forward;
                Vector3 want = Orbit(target, look);
                _deathPos = _deathCam ? Vector3.Lerp(_deathPos, want, 1f - Mathf.Exp(-dt * 6f)) : want;
                _deathLook = _deathCam ? Vector3.Lerp(_deathLook, target, 1f - Mathf.Exp(-dt * 10f)) : target;
                _deathCam = true;
            }

            if (!_deathCam) return;
            float k = Mathf.SmoothStep(0f, 1f, _down);
            if (k <= 0.001f && (rag == null || !rag.Limp))
            {
                _deathCam = false;
                _cam.transform.localPosition = _camRestPos;
                _cam.transform.localRotation = _camRestRot;
                return;
            }

            Vector3 eye = _pivot.TransformPoint(_camRestPos);
            Quaternion eyeRot = _pivot.rotation * _camRestRot;
            Vector3 pos = Vector3.Lerp(eye, _deathPos, k);
            _cam.transform.SetPositionAndRotation(pos, Quaternion.Slerp(eyeRot, Quaternion.LookRotation(_deathLook - _deathPos), k));
        }

        private static readonly float[] OrbitYaws = { 0f, 40f, -40f, 80f, -80f, 120f, -120f, 160f, -160f };

        /// <summary>
        /// Where to watch the body from: behind it along your mouse direction if there's room, else
        /// whichever angle round it has the most space (a cramped corridor ends up looking down it).
        /// </summary>
        private Vector3 Orbit(Vector3 target, Vector3 look)
        {
            Vector3 best = target + Vector3.up * 1.5f;
            float bestScore = float.MinValue;
            foreach (float yaw in OrbitYaws)
            {
                Vector3 back = Quaternion.Euler(0f, yaw, 0f) * -look;
                float room = Room(target, (back * 2.4f + Vector3.up * 1.4f).normalized, 2.8f);
                float score = Mathf.Min(room, 2.8f) - Mathf.Abs(yaw) * 0.004f + (yaw == _orbitYaw ? 0.25f : 0f); // stick with the last pick unless another is clearly better
                if (score > bestScore)
                {
                    bestScore = score;
                    best = target + (back * 2.4f + Vector3.up * 1.4f).normalized * Mathf.Max(0.6f, room);
                    _pickYaw = yaw;
                }
            }

            _orbitYaw = _pickYaw;
            return best;
        }

        /// <summary>How far a camera-sized ball gets from the body along a direction before it hits something solid.</summary>
        private float Room(Vector3 from, Vector3 dir, float len)
        {
            int n = gameObject.scene.GetPhysicsScene().SphereCast(from, 0.3f, dir, CamHits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = len;
            for (int i = 0; i < n; i++)
            {
                Collider c = CamHits[i].collider;
                if (c is CharacterController || c.GetComponent<RagdollTarget>() != null || c.transform.IsChildOf(transform)) continue;
                if (CamHits[i].distance <= 0f) continue; // started inside it: the body's lying against it, look past
                best = Mathf.Min(best, CamHits[i].distance);
            }

            return best;
        }
    }
}
