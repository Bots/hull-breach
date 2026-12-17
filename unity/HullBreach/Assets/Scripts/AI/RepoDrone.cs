using System.Collections.Generic;
using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.AI
{
    public enum DroneState : byte { Patrol, Investigate, Chase, Windup, Lunge, Recover, Search, Stunned, Dead }

    /// <summary>
    /// A Botsone asset recovery drone, still guarding the hull it was built for. MVP_PLAN Phase 5:
    /// it patrols its section, turns toward anything it half sees, goes to look at noises
    /// (gunshots, clangs, blasts, a failed puzzle's alarm) and hunts anyone it gets a proper look
    /// at. Up close it winds up a stun prod, lunges and zaps.
    ///
    /// The master client owns every drone and runs all of that in FixedUpdateNetwork; everyone
    /// else just sees the networked result (NetworkTransform plus a few counters) and draws it in
    /// Render. Hits from other players reach the owner through <see cref="Rpc_Damage"/>.
    ///
    /// Being seen is not instant: a meter fills faster the closer and clearer you are, so you get
    /// a moment (the eye turning from amber to red, a chirp) to break line of sight. Crouching
    /// shortens how far it sees you, a lit flashlight lengthens it, sprinting near it is heard.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class RepoDrone : NetworkBehaviour, IDamageable
    {
        public const float MaxHealth = 140f;
        private const float Radius = 0.45f;
        private const float SightRange = 18f;
        private const float SightHalfAngle = 55f;
        private const float CloseSense = 2.4f;
        private const float PatrolSpeed = 1.8f;
        private const float InvestigateSpeed = 3.2f;
        private const float ChaseSpeed = 4.4f;
        private const float LungeSpeed = 10f;
        private const float AttackRange = 2.5f;
        private const float ZapRange = 1.8f;
        private const float ZapDamage = 30f;
        private const float WindupTime = 0.6f;
        private const float LungeTime = 0.38f;
        private const float RecoverTime = 0.9f;
        private const float StunTime = 0.8f;

        /// <summary>Every drone on this machine.</summary>
        public static readonly List<RepoDrone> All = new();

        [Networked] public DroneState State { get; set; }
        [Networked] public float Health { get; set; } = MaxHealth;
        [Networked] public Vector3 Focus { get; set; }
        [Networked] public float Alert { get; set; }
        [Networked] public int Zaps { get; set; }
        [Networked] public Vector3 ZapAt { get; set; }
        [Networked] public int Hits { get; set; }
        [Networked] public Vector3 LastHit { get; set; }
        [Networked] public int Home { get; set; }
        [Networked] private TickTimer StateTimer { get; set; }

        public bool Dead => State == DroneState.Dead;
        public bool Hunting => State is DroneState.Chase or DroneState.Windup or DroneState.Lunge or DroneState.Recover or DroneState.Stunned;

        // ------------------------------------------------------------ owner-only working state

        private PhysicsScene _physics;
        private Vector3 _vel, _want;
        private float _wantY = ThreatNav.Height;
        private readonly List<Vector3> _path = new();
        private int _pathIdx;
        private Vector3 _pathGoal;
        private float _repathAt;
        private bool _pathFailed;
        private PlayerHealth _target;
        private Vector3 _lastSeen;
        private float _sinceSeen = 99f;
        private float _suspicion;
        private Vector3 _noiseAt;
        private float _pause;
        private float _searchLeft;
        private Vector3 _lungeDir;
        private bool _zapped;
        private float _pendingDamage;
        private Vector3 _pendingPoint, _pendingDir;
        private float _flushAt;

        public override void Spawned()
        {
            All.Add(this);
            _physics = Runner.GetPhysicsScene();
            Focus = transform.position + transform.forward * 4f;
            ThreatNoise.Heard += OnHeard;
            SpawnedVisuals();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            All.Remove(this);
            ThreatNoise.Heard -= OnHeard;
        }

        private Vector3 Eye => _eye != null ? _eye.position : transform.position;
        private Vector3 HomeCenter => new(0f, ThreatNav.Height, Home * ThreatNav.SectionStep);

        /// <summary>Log the owner's state changes (dev runs).</summary>
        public static bool Verbose;

        private void Enter(DroneState s, float seconds = 0f)
        {
            if (Verbose && s != State) Debug.Log($"[RepoDrone] home {Home} {State} -> {s} at {transform.position:F1}, target {(_target != null ? _target.Object.InputAuthority.ToString() : "none")}, seen {_sinceSeen:F1}s ago");
            State = s;
            StateTimer = seconds > 0f ? TickTimer.CreateFromSeconds(Runner, seconds) : TickTimer.None;
            _path.Clear();
            _pathFailed = false;
            _pause = 0f;
        }

        // ------------------------------------------------------------ damage

        public void TakeDamage(float amount, Vector3 point, Vector3 direction)
        {
            if (Object == null || Dead) return;
            if (HasStateAuthority)
            {
                ApplyDamage(amount, point, direction, Runner.LocalPlayer);
                return;
            }

            // the cutter calls this every tick: batch it rather than send sixty RPCs a second
            _pendingDamage += amount;
            _pendingPoint = point;
            _pendingDir = direction;
            if (_pendingDamage >= 8f) FlushDamage();
        }

        private void FlushDamage()
        {
            if (_pendingDamage <= 0f) return;
            Rpc_Damage(_pendingDamage, _pendingPoint, _pendingDir, Runner.LocalPlayer);
            _pendingDamage = 0f;
            _flushAt = Time.time + 0.12f;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void Rpc_Damage(float amount, Vector3 point, Vector3 direction, PlayerRef attacker) => ApplyDamage(amount, point, direction, attacker);

        private void ApplyDamage(float amount, Vector3 point, Vector3 direction, PlayerRef attacker)
        {
            if (Dead) return;
            Health -= amount;
            Hits++;
            LastHit = point;
            if (Health <= 0f)
            {
                Health = 0f;
                Enter(DroneState.Dead);
                _vel = direction.normalized * 2.5f + Vector3.up * 1.5f;
                DropLoot();
                return;
            }

            if (amount >= 55f)
            {
                _vel += direction.normalized * 7f;
                Enter(DroneState.Stunned, StunTime);
            }

            // you shot it: it knows roughly where from
            PlayerHealth by = Find(attacker);
            if (by != null && !by.Downed)
            {
                _target = by;
                _lastSeen = Chest(by);
                _sinceSeen = Mathf.Min(_sinceSeen, 0.6f);
                _suspicion = 1f;
                if (!Hunting) Enter(DroneState.Chase);
            }
        }

        private PlayerHealth Find(PlayerRef p)
        {
            foreach (PlayerHealth h in PlayerHealth.All)
            {
                if (h != null && h.Object != null && h.Runner == Runner && h.Object.InputAuthority == p) return h;
            }

            return null;
        }

        private void DropLoot()
        {
            var prefab = Resources.Load<NetworkObject>("Items/Pickup");
            if (prefab == null || !_physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)) return;
            bool rifle = Random.value < 0.35f;
            Runner.Spawn(prefab, hit.point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), null, (_, obj) =>
            {
                var p = obj.GetComponent<ItemPickup>();
                p.Ammo = rifle ? AmmoType.Rifle : AmmoType.Pistol;
                p.Amount = rifle ? 5 : 12;
            });
        }

        // ------------------------------------------------------------ hearing

        private void OnHeard(Vector3 at, float radius)
        {
            if (Object == null || !HasStateAuthority || Dead || Hunting) return;
            if ((at - transform.position).sqrMagnitude > radius * radius) return;
            _noiseAt = new Vector3(at.x, Mathf.Clamp(at.y + 1.2f, 1.1f, 2.2f), at.z);
            _suspicion = Mathf.Max(_suspicion, 0.45f);
            Enter(DroneState.Investigate);
        }

        // ------------------------------------------------------------ the brain

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            float dt = Runner.DeltaTime;

            if (Dead)
            {
                Fall(dt);
                return;
            }

            if (DevFrozen) return;
            Perceive(dt);
            _want = Vector3.zero;
            _wantY = ThreatNav.Height;
            Vector3 pos = transform.position;

            switch (State)
            {
                case DroneState.Patrol:
                    Alert = Mathf.MoveTowards(Alert, _suspicion * 0.6f, dt * 2f);
                    if (_pause > 0f)
                    {
                        _pause -= dt;
                        LookAround(dt, 70f);
                    }
                    else if (_path.Count == 0 && !_pathFailed)
                    {
                        ThreatNav nav = ThreatNav.For(_physics);
                        int n = nav.RandomNear(HomeCenter, 19f);
                        if (n >= 0) _pathGoal = nav[n];
                        if (n < 0 || !Go(_pathGoal, PatrolSpeed)) _pause = 2f;
                    }
                    else if (Go(_pathGoal, PatrolSpeed))
                    {
                        _path.Clear();
                        _pause = Random.Range(1.5f, 3.5f);
                    }

                    break;

                case DroneState.Investigate:
                    Alert = Mathf.MoveTowards(Alert, Mathf.Max(0.5f, _suspicion * 0.6f), dt * 2f);
                    if (_pause > 0f)
                    {
                        _pause -= dt;
                        LookAround(dt, 110f);
                        if (_pause <= 0f) Enter(DroneState.Patrol);
                    }
                    else if (Go(_noiseAt, InvestigateSpeed) || _pathFailed)
                    {
                        _path.Clear();
                        _pause = 4f;
                    }

                    break;

                case DroneState.Chase:
                    Alert = 1f;
                    if (_target == null || _target.Downed)
                    {
                        Enter(DroneState.Search);
                        _searchLeft = 6f;
                        break;
                    }

                    if (_sinceSeen < 0.25f)
                    {
                        Vector3 chest = Chest(_target);
                        _wantY = Mathf.Clamp(chest.y + 0.25f, 1.1f, 2.1f);
                        Vector3 flat = chest - pos;
                        flat.y = 0f;
                        float d = flat.magnitude;
                        Focus = chest;
                        if (d < AttackRange)
                        {
                            Enter(DroneState.Windup, WindupTime);
                            break;
                        }

                        if (ThreatNav.Clear(_physics, pos, chest, Radius * 0.8f))
                        {
                            _want = flat / d * ChaseSpeed;
                        }
                        else
                        {
                            Go(chest, ChaseSpeed);
                        }
                    }
                    else if (_sinceSeen > 7f || Go(_lastSeen, ChaseSpeed) || _pathFailed)
                    {
                        Enter(DroneState.Search);
                        _searchLeft = 8f;
                    }

                    break;

                case DroneState.Windup:
                    Alert = 1f;
                    if (_target != null) Focus = Chest(_target);
                    if (StateTimer.Expired(Runner))
                    {
                        Vector3 aim = (_target != null ? Chest(_target) : Focus) - pos;
                        _lungeDir = aim.normalized;
                        _zapped = false;
                        Enter(DroneState.Lunge, LungeTime);
                    }

                    break;

                case DroneState.Lunge:
                    _vel = _lungeDir * LungeSpeed;
                    _want = _vel;
                    if (!_zapped && _target != null && Vector3.Distance(pos, Chest(_target)) < ZapRange && ThreatNav.Clear(_physics, pos, Chest(_target)))
                    {
                        Zap(_target);
                    }

                    if (_zapped || StateTimer.Expired(Runner))
                    {
                        if (!_zapped) Zap(null);
                        _vel *= 0.2f;
                        Enter(DroneState.Recover, RecoverTime);
                    }

                    break;

                case DroneState.Recover:
                    _want = -_lungeDir * 1.4f;
                    if (_target != null) Focus = Chest(_target);
                    if (StateTimer.Expired(Runner))
                    {
                        Enter(_sinceSeen < 2f ? DroneState.Chase : DroneState.Search);
                        _searchLeft = 8f;
                    }

                    break;

                case DroneState.Stunned:
                    if (StateTimer.Expired(Runner)) Enter(DroneState.Chase);
                    break;

                case DroneState.Search:
                    Alert = Mathf.MoveTowards(Alert, 0.7f, dt);
                    _searchLeft -= dt;
                    if (_searchLeft <= 0f)
                    {
                        _suspicion = 0f;
                        Enter(DroneState.Patrol);
                        break;
                    }

                    if (_pause > 0f)
                    {
                        _pause -= dt;
                        LookAround(dt, 140f);
                    }
                    else if (_path.Count == 0 || _pathFailed)
                    {
                        ThreatNav nav = ThreatNav.For(_physics);
                        int n = nav.RandomNear(_lastSeen, 9f);
                        _pathGoal = n >= 0 ? nav[n] : HomeCenter;
                        _pathFailed = false;
                        Go(_pathGoal, InvestigateSpeed);
                    }
                    else if (Go(_pathGoal, InvestigateSpeed))
                    {
                        _path.Clear();
                        _pause = 1.2f;
                    }

                    break;
            }

            Fly(dt);
        }

        private static Vector3 Chest(PlayerHealth h)
        {
            var pc = h.GetComponent<PlayerController>();
            return h.transform.position + Vector3.up * (pc != null && pc.IsCrouching ? 0.85f : 1.3f);
        }

        private void Perceive(float dt)
        {
            PlayerHealth best = null;
            float bestScore = 0f;
            Vector3 eye = Eye;
            foreach (PlayerHealth h in PlayerHealth.All)
            {
                if (h == null || h.Object == null || h.Runner != Runner || h.Downed) continue;
                var pc = h.GetComponent<PlayerController>();
                var w = h.GetComponent<PlayerWeapons>();
                bool crouch = pc != null && pc.IsCrouching;
                Vector3 chest = Chest(h);
                Vector3 to = chest - eye;
                float d = to.magnitude;
                float range = SightRange * (crouch ? 0.55f : 1f) * (w != null && w.LightOn ? 1.4f : 1f);
                bool cone = Vector3.Angle(transform.forward, to) < SightHalfAngle || d < CloseSense;
                if (d < range && cone && ThreatNav.Clear(_physics, eye, chest))
                {
                    float score = 1.2f - d / range;
                    if (h == _target) score += 0.3f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = h;
                    }
                }
                else if (pc != null && pc.IsSprinting && d < 9f && !Hunting)
                {
                    OnHeard(h.transform.position, 9f);
                }
            }

            if (best != null)
            {
                float closeness = Mathf.Clamp01(bestScore);
                _suspicion += dt * (Hunting ? 10f : Mathf.Lerp(0.9f, 5f, closeness));
                if (!Hunting) Focus = Chest(best);
                if (_suspicion >= 1f || Hunting)
                {
                    _suspicion = 1f;
                    _target = best;
                    _lastSeen = Chest(best);
                    _sinceSeen = 0f;
                    if (!Hunting) Enter(DroneState.Chase);
                }
            }
            else
            {
                _sinceSeen += dt;
                if (!Hunting) _suspicion = Mathf.Max(0f, _suspicion - dt * 0.3f);
            }
        }

        private void Zap(PlayerHealth target)
        {
            _zapped = true;
            Zaps++;
            if (target != null)
            {
                ZapAt = Chest(target);
                target.Rpc_Hit(ZapDamage, transform.position);
            }
            else
            {
                ZapAt = transform.position + _lungeDir * 1.3f;
            }
        }

        private void LookAround(float dt, float degreesPerSecond)
        {
            Vector3 f = Quaternion.Euler(0f, degreesPerSecond * dt * (Mathf.PerlinNoise(Time.time * 0.3f, Home) > 0.5f ? 1f : -1f), 0f) * (Focus - transform.position);
            f.y = Mathf.Lerp(f.y, -0.4f, dt);
            Focus = transform.position + f.normalized * 4f;
        }

        /// <summary>Follow a graph path to a point. True on arrival. Sets _pathFailed when there's no way there.</summary>
        private bool Go(Vector3 goal, float speed)
        {
            Vector3 pos = transform.position;
            if (_path.Count == 0 || (goal - _pathGoal).sqrMagnitude > 1f || Time.time > _repathAt)
            {
                _pathGoal = goal;
                _repathAt = Time.time + 1.2f;
                _pathIdx = 0;
                _pathFailed = !ThreatNav.For(_physics).Path(pos, goal, _path);
                if (_pathFailed) return false;
            }

            Vector3 wp = _path[_pathIdx];
            while (_pathIdx < _path.Count - 1 && (wp - pos).sqrMagnitude < 0.5f) wp = _path[++_pathIdx];
            Vector3 to = wp - pos;
            bool last = _pathIdx == _path.Count - 1;
            if (last && to.magnitude < 0.6f) return true;
            float s = last ? Mathf.Min(speed, to.magnitude * 2f + 0.4f) : speed;
            _want = to.normalized * s;
            _wantY = wp.y;
            if (!Hunting || _sinceSeen > 0.25f) Focus = pos + new Vector3(to.x, 0f, to.z).normalized * 4f + Vector3.down * 0.6f;
            return false;
        }

        private void Fly(float dt)
        {
            Vector3 pos = transform.position;
            if (State != DroneState.Lunge)
            {
                _want.y = Mathf.Clamp((_wantY - pos.y) * 2.5f, -2f, 2f);
                foreach (RepoDrone o in All)
                {
                    if (o == this || o.Runner != Runner || o.Dead) continue;
                    Vector3 away = pos - o.transform.position;
                    if (away.sqrMagnitude < 2.6f) _want += away.normalized * 2f;
                }

                float accel = State == DroneState.Stunned ? 3f : 10f;
                _vel = Vector3.MoveTowards(_vel, _want, accel * dt);
            }

            Vector3 step = _vel * dt;
            for (int i = 0; i < 2 && step.sqrMagnitude > 1e-8f; i++)
            {
                if (!ThreatNav.Cast(_physics, pos, pos + step + step.normalized * 0.02f, Radius, out RaycastHit hit)) break;
                step = Vector3.ProjectOnPlane(step, hit.normal);
                _vel = Vector3.ProjectOnPlane(_vel, hit.normal);
            }

            transform.position = pos + step;

            Vector3 look = Focus - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
            {
                float turn = Hunting ? 360f : 130f;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), turn * dt);
            }
        }

        private void Fall(float dt)
        {
            Vector3 pos = transform.position;
            if (_vel.sqrMagnitude < 1e-6f) return;
            _vel += Vector3.down * 9.81f * dt;
            _vel.x *= 1f - dt;
            _vel.z *= 1f - dt;
            Vector3 step = _vel * dt;
            if (ThreatNav.Cast(_physics, pos, pos + step, 0.25f, out RaycastHit hit))
            {
                if (hit.normal.y > 0.6f)
                {
                    transform.position = pos + step.normalized * Mathf.Max(0f, hit.distance - 0.01f);
                    _vel = Vector3.zero;
                    return;
                }

                step = Vector3.ProjectOnPlane(step, hit.normal);
                _vel = Vector3.ProjectOnPlane(_vel, hit.normal) * 0.5f;
            }

            transform.position = pos + step;
        }

        // ------------------------------------------------------------ what everyone sees

        private Transform _visual, _eye, _pivot;
        private readonly List<Transform> _rotors = new();
        private Material _lens, _prong, _led;
        private Light _spot, _glow, _zapLight;
        private LineRenderer[] _arcs;
        private Transform _prongL, _prongR;
        private ParticleSystem _smoke;
        private AudioSource _hum;
        private DroneState _shownState;
        private int _shownZaps, _shownHits;
        private float _zapShow, _hitFlash, _rotorSpin = 1f, _seed, _scanAt;
        private Vector3 _lastPos, _rv;
        private Quaternion _deadTilt;

        private static readonly Color Calm = new(1f, 0.52f, 0.12f);
        private static readonly Color Hostile = new(1f, 0.06f, 0.04f);
        private static readonly Color Arc = new(0.55f, 0.75f, 1f);

        private void SpawnedVisuals()
        {
            _visual = transform.Find("Visual");
            _seed = Random.value * 10f;
            _lastPos = transform.position;
            _shownState = State;
            _shownZaps = Zaps;
            _shownHits = Hits;
            if (_visual == null) return;
            _pivot = Child("EyePivot");
            _eye = Child("Eye");
            _spot = Child("Spot")?.GetComponent<Light>();
            _glow = Child("Glow")?.GetComponent<Light>();
            _zapLight = Child("ZapLight")?.GetComponent<Light>();
            _prongL = Child("ProngL");
            _prongR = Child("ProngR");
            _smoke = Child("Smoke")?.GetComponent<ParticleSystem>();
            foreach (Transform t in _visual.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Rotor")) _rotors.Add(t);
            }

            _lens = Own("Lens");
            _prong = Own("ProngTipL", "ProngTipR");
            _led = Own("Led");
            var arcs = new List<LineRenderer>();
            foreach (LineRenderer l in _visual.GetComponentsInChildren<LineRenderer>(true))
            {
                arcs.Add(l);
                l.enabled = false;
            }

            _arcs = arcs.ToArray();
            if (_zapLight != null) _zapLight.enabled = false;

            _hum = gameObject.AddComponent<AudioSource>();
            _hum.clip = ItemEffects.Clip("drone_hum");
            _hum.loop = true;
            _hum.spatialBlend = 1f;
            _hum.rolloffMode = AudioRolloffMode.Linear;
            _hum.minDistance = 1.5f;
            _hum.maxDistance = 22f;
            _hum.dopplerLevel = 0.3f;
            _hum.volume = 0.55f * Audio.AudioVolumes.Get(Audio.AudioCategory.Sfx);
            _hum.time = Random.Range(0f, 0.9f);
            if (!Dead) _hum.Play();
            if (Dead) ShowDead(false);
        }

        private Transform Child(string name)
        {
            foreach (Transform t in _visual.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }

            return null;
        }

        /// <summary>One shared instance of the material on these children, so this drone's glow is its own.</summary>
        private Material Own(params string[] names)
        {
            Material m = null;
            foreach (string n in names)
            {
                Transform t = Child(n);
                if (t == null || !t.TryGetComponent(out Renderer r)) continue;
                m ??= new Material(r.sharedMaterial);
                r.sharedMaterial = m;
            }

            return m;
        }

        private void Update()
        {
            if (!HasStateAuthority && _pendingDamage > 0f && Time.time > _flushAt) FlushDamage();
        }

        private static int _syncedFrame = -1;

        /// <summary>
        /// Each runner's ship sits in a physics scene nothing steps, so a moved transform only
        /// reaches PhysX at an explicit sync. Without this a drone's collider (and a remote
        /// player's) stays where it spawned and shots go straight through it. Once a frame, after
        /// everything has moved and interpolated.
        /// </summary>
        private void LateUpdate()
        {
            if (_syncedFrame == Time.frameCount) return;
            _syncedFrame = Time.frameCount;
            Physics.SyncTransforms();
        }

        public override void Render()
        {
            if (_visual == null) return;
            float dt = Time.deltaTime;
            float t = Time.time + _seed;
            Vector3 pos = transform.position;
            if (dt > 0f) _rv = Vector3.Lerp(_rv, (pos - _lastPos) / dt, Mathf.Clamp01(dt * 8f));
            _lastPos = pos;

            if (State != _shownState) OnStateShown(_shownState, State);
            if (Zaps != _shownZaps)
            {
                _shownZaps = Zaps;
                ShowZap();
            }

            if (Hits != _shownHits)
            {
                bool more = Hits > _shownHits;
                _shownHits = Hits;
                if (more)
                {
                    ItemEffects.Sound($"drone_hit_{Random.Range(1, 4):00}", LastHit, 0.9f, 35f);
                    ItemEffects.Spark(LastHit, (LastHit - pos).normalized, 1.4f);
                    _hitFlash = 1f;
                }
            }

            if (Dead)
            {
                _rotorSpin = Mathf.MoveTowards(_rotorSpin, 0f, dt * 0.6f);
                SpinRotors(dt);
                _visual.localRotation = Quaternion.Slerp(_visual.localRotation, _deadTilt, dt * 3f);
                _visual.localPosition = Vector3.Lerp(_visual.localPosition, Vector3.zero, dt * 3f);
                Arcs(false);
                return;
            }

            // hover bob, lean into the direction of travel, wobble when stunned
            Vector3 local = transform.InverseTransformDirection(_rv);
            float wobble = State == DroneState.Stunned ? 1f : 0f;
            _visual.localPosition = new Vector3(0f, Mathf.Sin(t * 2.1f) * 0.035f + Mathf.Sin(t * 3.7f) * 0.012f, 0f);
            _visual.localRotation = Quaternion.Slerp(_visual.localRotation,
                Quaternion.Euler(Mathf.Clamp(local.z * 5f, -28f, 28f) + Mathf.Sin(t * 23f) * 14f * wobble,
                    0f, Mathf.Clamp(-local.x * 5f, -24f, 24f) + Mathf.Sin(t * 19f) * 18f * wobble), dt * 6f);
            _rotorSpin = 1f + _rv.magnitude * 0.08f;
            SpinRotors(dt);

            // the eye follows what it's looking at
            if (_pivot != null)
            {
                Vector3 to = Focus - _pivot.position;
                if (to.sqrMagnitude > 0.01f)
                {
                    Quaternion want = Quaternion.LookRotation(to, Vector3.up);
                    Quaternion rel = Quaternion.Inverse(_visual.rotation) * want;
                    Vector3 e = rel.eulerAngles;
                    float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -25f, 65f);
                    float yaw = Mathf.Clamp(Mathf.DeltaAngle(0f, e.y), -50f, 50f);
                    _pivot.localRotation = Quaternion.Slerp(_pivot.localRotation, Quaternion.Euler(pitch, yaw, 0f), dt * (Hunting ? 14f : 5f));
                }
            }

            // colour: amber and calm, red once it has you
            _hitFlash = Mathf.MoveTowards(_hitFlash, 0f, dt * 5f);
            Color c = Color.Lerp(Calm, Hostile, Mathf.SmoothStep(0f, 1f, Alert));
            float flicker = 1f - _hitFlash * (0.5f + 0.5f * Mathf.Sin(t * 90f)) - (Health < MaxHealth * 0.35f && Mathf.PerlinNoise(t * 6f, 0f) > 0.8f ? 0.7f : 0f);
            flicker = Mathf.Clamp01(flicker);
            if (_lens != null) _lens.SetColor("_EmissiveColor", c * (60f * flicker + 4f));
            if (_led != null) _led.SetColor("_EmissiveColor", c * (Mathf.Sin(t * (Hunting ? 18f : 4f)) > 0f ? 30f : 2f));
            if (_spot != null)
            {
                _spot.color = c;
                _spot.intensity = (Hunting ? 2600f : 1600f) * flicker;
            }

            if (_glow != null)
            {
                _glow.color = c;
                _glow.intensity = 120f * flicker;
            }

            bool charging = State == DroneState.Windup;
            if (_prong != null)
            {
                float k = charging ? 0.4f + 0.6f * Mathf.PerlinNoise(t * 30f, 1f) : 0.05f;
                _prong.SetColor("_EmissiveColor", Arc * (charging ? 120f * k : 2f));
            }

            Arcs(charging || _zapShow > 0f);
            if (_zapLight != null)
            {
                _zapLight.enabled = charging || _zapShow > 0f;
                _zapLight.intensity = _zapShow > 0f ? 9000f * _zapShow : 900f * Mathf.PerlinNoise(t * 40f, 2f);
            }

            _zapShow = Mathf.MoveTowards(_zapShow, 0f, dt * 5f);

            if (_smoke != null)
            {
                ParticleSystem.EmissionModule em = _smoke.emission;
                em.rateOverTime = Health < MaxHealth * 0.5f ? Mathf.Lerp(18f, 4f, Health / (MaxHealth * 0.5f)) : 0f;
                if (!_smoke.isPlaying) _smoke.Play();
            }

            if (_hum != null)
            {
                _hum.pitch = 0.92f + _rv.magnitude * 0.05f + (charging ? 0.15f : 0f);
            }

            if (State == DroneState.Patrol && _rv.magnitude < 0.3f && Time.time > _scanAt)
            {
                _scanAt = Time.time + Random.Range(2.5f, 5f);
                ItemEffects.Sound("drone_scan", pos, 0.5f, 14f);
            }
        }

        private void SpinRotors(float dt)
        {
            for (int i = 0; i < _rotors.Count; i++)
            {
                _rotors[i].localRotation *= Quaternion.Euler(0f, (i % 2 == 0 ? 1f : -1f) * 2400f * _rotorSpin * dt, 0f);
            }
        }

        private void OnStateShown(DroneState from, DroneState to)
        {
            _shownState = to;
            Vector3 pos = transform.position;
            bool wasHunting = from is DroneState.Chase or DroneState.Windup or DroneState.Lunge or DroneState.Recover or DroneState.Stunned;
            if (to == DroneState.Chase && !wasHunting) ItemEffects.Sound("drone_alert", pos, 1f, 40f);
            if (to == DroneState.Windup) ItemEffects.Sound("drone_charge", pos, 0.9f, 25f);
            if (to == DroneState.Patrol && from == DroneState.Search) ItemEffects.Sound("drone_lost", pos, 0.8f, 30f);
            if (to == DroneState.Dead) ShowDead(true);
        }

        private void ShowDead(bool fresh)
        {
            if (fresh)
            {
                ItemEffects.Sound("drone_die", transform.position, 1f, 45f);
                var fx = Resources.Load<GameObject>("Fx/Explosion");
                if (fx != null)
                {
                    GameObject e = Instantiate(fx, transform.position, Quaternion.identity);
                    e.transform.localScale = Vector3.one * 0.5f;
                    foreach (Light l in e.GetComponentsInChildren<Light>()) l.intensity *= 0.25f;
                    Destroy(e, 6f);
                }

                FirstPersonView.Shake(transform.position, 0.5f);
            }

            _deadTilt = Quaternion.Euler(Random.Range(-25f, 25f), 0f, Random.Range(-35f, 35f));
            if (_hum != null) _hum.Stop();
            if (_lens != null) _lens.SetColor("_EmissiveColor", Color.black);
            if (_led != null) _led.SetColor("_EmissiveColor", Color.black);
            if (_spot != null) _spot.enabled = false;
            if (_glow != null) _glow.enabled = false;
            if (_zapLight != null) _zapLight.enabled = false;
            if (_smoke != null)
            {
                ParticleSystem.EmissionModule em = _smoke.emission;
                em.rateOverTime = 14f;
                _smoke.Play();
            }
        }

        private void ShowZap()
        {
            _zapShow = 1f;
            ItemEffects.Sound("drone_zap", ZapAt, 1f, 30f);
            ItemEffects.Spark(ZapAt, (transform.position - ZapAt).normalized, 1.5f);
            FirstPersonView.Shake(ZapAt, 0.7f);
        }

        /// <summary>Jagged lightning: between the prongs while charging, to the zap point when it fires.</summary>
        private void Arcs(bool on)
        {
            if (_arcs == null || _prongL == null || _prongR == null) return;
            for (int i = 0; i < _arcs.Length; i++)
            {
                LineRenderer l = _arcs[i];
                bool show = on && (_zapShow > 0f || i == 0 || Random.value < 0.4f);
                l.enabled = show;
                if (!show) continue;
                Vector3 a = (i % 2 == 0 ? _prongL : _prongR).position;
                Vector3 b = _zapShow > 0f ? ZapAt + Random.insideUnitSphere * 0.15f : (i % 2 == 0 ? _prongR : _prongL).position;
                int n = l.positionCount;
                float jag = Vector3.Distance(a, b) * 0.12f;
                for (int k = 0; k < n; k++)
                {
                    float f = k / (float)(n - 1);
                    Vector3 p = Vector3.Lerp(a, b, f);
                    if (k > 0 && k < n - 1) p += Random.insideUnitSphere * jag;
                    l.SetPosition(k, p);
                }
            }
        }

        // ------------------------------------------------------------ dev hooks for scripted shots

        /// <summary>Put the drone somewhere and have it look at a point, without the brain moving it on that tick.</summary>
        public void DevPlace(Vector3 at, Vector3 lookAt, DroneState state, float alert)
        {
            if (!HasStateAuthority) return;
            var nt = GetComponent<NetworkTransform>();
            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(lookAt - at, Vector3.up).normalized + Vector3.forward * 1e-4f);
            if (nt != null) nt.Teleport(at, rot);
            else transform.SetPositionAndRotation(at, rot);
            Focus = lookAt;
            Alert = alert;
            _vel = Vector3.zero;
            Enter(state, state == DroneState.Windup ? WindupTime : 0f);
        }

        /// <summary>Stop thinking (the brain idles in place) for scripted shots.</summary>
        public static bool DevFrozen;
    }
}
