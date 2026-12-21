using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Player
{
    /// <summary>
    /// Floppy crew. Built from the humanoid bones the first time the body stands idle: 11 rigid
    /// bodies (hips, chest, head, upper and lower arms and legs) on character joints, kinematic and
    /// switched off until the owner goes down. Then the animator lets go, the hips come off the
    /// player object (so mouse look and network jitter can't drag the corpse around), and physics
    /// takes the body with whatever speed it had plus a shove away from the hit. Laser bolts and
    /// breaching charges knock limp bodies about. When they're revived it blends back into the
    /// animation over half a second. Purely cosmetic and local: each machine runs its own.
    /// </summary>
    [DefaultExecutionOrder(50)] // after CrewBody, so the blend back sits on top of its IK
    public sealed class Ragdoll : MonoBehaviour
    {
        private sealed class Part
        {
            public Transform Bone;
            public Rigidbody Body;
            public Collider[] Colliders;
            public Vector3 LastPos;
            public bool Cut;
        }

        public static readonly List<Ragdoll> All = new();

        /// <summary>Who to revive when you look at the body. Null on bodies that aren't a player's.</summary>
        public PlayerHealth Owner { get; set; }

        public bool Limp { get; private set; }
        public bool Built => _parts.Count > 0;
        public Vector3 Centre => _hips != null ? _hips.position : transform.position;

        private readonly List<Part> _parts = new();
        private Animator _anim;
        private CrewBody _crew;
        private Transform _hips, _hipsParent, _holder;
        private Transform[] _skeleton;
        private Quaternion[] _snapRot;
        private Vector3 _snapHipsPos;
        private float _blend = 1f, _idleFor;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Awake()
        {
            _anim = GetComponent<Animator>();
            _crew = GetComponent<CrewBody>();
            if (_anim != null) _anim.keepAnimatorStateOnDisable = true;
        }

        private void OnDestroy()
        {
            if (_holder != null) Destroy(_holder.gameObject);
        }

        /// <summary>Go limp (with a shove, metres per second) or get back up.</summary>
        public void SetLimp(bool limp, Vector3 shove = default)
        {
            if (limp == Limp || !Built && !Build()) return;
            Limp = limp;
            if (limp) Drop(shove);
            else Rise();
        }

        private void LateUpdate()
        {
            if (!Built)
            {
                // the joints' rest pose is whatever the body is in when they're made: wait for a
                // plain standing idle so the arms hang down instead of being stuck out in a T
                bool idle = _anim != null && _anim.isActiveAndEnabled && Mathf.Abs(_anim.GetFloat("Speed")) < 0.1f &&
                            !_anim.GetBool("Crouch") && !_anim.GetBool("Downed");
                _idleFor = idle ? _idleFor + Time.deltaTime : 0f;
                if (_idleFor > 0.3f) Build();
                return;
            }

            if (Limp) return;

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (_blend < 1f && _snapRot != null)
            {
                // getting up: ease from where the body lay into the animated pose
                _blend = Mathf.Min(1f, _blend + dt / 0.55f);
                float t = Mathf.SmoothStep(0f, 1f, _blend);
                for (int i = 0; i < _skeleton.Length; i++)
                {
                    if (_skeleton[i] != null) _skeleton[i].localRotation = Quaternion.Slerp(_snapRot[i], _skeleton[i].localRotation, t);
                }

                _hips.localPosition = Vector3.Lerp(_snapHipsPos, _hips.localPosition, t);
                if (_blend >= 1f && _crew != null) _crew.Frozen = false;
            }

            foreach (Part p in _parts) p.LastPos = p.Bone.position;
        }

        // ---------------------------------------------------------------- going down and up

        private void Drop(Vector3 shove)
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (_crew != null) _crew.Frozen = true;
            if (_anim != null) _anim.enabled = false;
            _blend = 1f;

            // off the player object, into a holder of its own in the same scene
            if (_holder == null)
            {
                _holder = new GameObject($"Ragdoll ({name})").transform;
                SceneManager.MoveGameObjectToScene(_holder.gameObject, gameObject.scene);
            }

            _hips.SetParent(_holder, true);
            CharacterController[] movers = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
            foreach (Part p in _parts)
            {
                foreach (Collider c in p.Colliders)
                {
                    c.enabled = !p.Cut;
                    foreach (CharacterController m in movers) Physics.IgnoreCollision(c, m, true);
                }

                p.Body.isKinematic = false;
                Vector3 carried = (p.Bone.position - p.LastPos) / dt;
                p.Body.linearVelocity = Vector3.ClampMagnitude(carried, 8f) + shove;
                p.Body.angularVelocity = Random.insideUnitSphere * 2f;
                p.Body.WakeUp();
            }
        }

        private void Rise()
        {
            foreach (Part p in _parts)
            {
                p.Body.isKinematic = true;
                foreach (Collider c in p.Colliders) c.enabled = false;
            }

            _hips.SetParent(_hipsParent, true);
            _snapRot ??= new Quaternion[_skeleton.Length];
            for (int i = 0; i < _skeleton.Length; i++)
            {
                if (_skeleton[i] != null) _snapRot[i] = _skeleton[i].localRotation;
            }

            _snapHipsPos = _hips.localPosition;
            _blend = 0f;
            if (_anim != null) _anim.enabled = true;
        }

        // ---------------------------------------------------------------- limbs coming off

        /// <summary>
        /// A limb's gone (Gore hides it in the skin and throws a copy): its pieces from this bone
        /// down stop touching anything and stop hanging off the body, so the stump lies right.
        /// </summary>
        public void Cut(Transform limb)
        {
            foreach (Part p in _parts)
            {
                if (p.Cut || p.Bone != limb && !p.Bone.IsChildOf(limb)) continue;
                p.Cut = true;
                foreach (Collider c in p.Colliders) c.enabled = false;
                p.Body.useGravity = false;
                p.Body.linearDamping = 3f;
                p.Body.angularDamping = 3f;
            }
        }

        /// <summary>Everything grows back (on revive).</summary>
        public void Heal()
        {
            foreach (Part p in _parts)
            {
                if (!p.Cut) continue;
                p.Cut = false;
                p.Body.useGravity = true;
                p.Body.linearDamping = 0.05f;
                p.Body.angularDamping = 0.6f;
            }
        }

        /// <summary>The bone of the body part nearest a point (within reach), and how fast it's moving.</summary>
        public Transform NearestPart(Vector3 point, float reach, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            Transform best = null;
            foreach (Part p in _parts)
            {
                if (p.Cut) continue;
                float d = Vector3.Distance(p.Body.worldCenterOfMass, point);
                if (d < reach)
                {
                    reach = d;
                    best = p.Bone;
                    velocity = p.Body.linearVelocity;
                }
            }

            return best;
        }

        /// <summary>Velocity of the part on a bone, zero if it isn't one.</summary>
        public Vector3 VelocityOf(Transform bone)
        {
            foreach (Part p in _parts)
            {
                if (p.Bone == bone) return p.Body.isKinematic ? Vector3.zero : p.Body.linearVelocity;
            }

            return Vector3.zero;
        }

        /// <summary>Is this collider one of this body's?</summary>
        public bool Owns(Collider c) => c != null && c.TryGetComponent(out RagdollTarget t) && t.Ragdoll == this;

        // ---------------------------------------------------------------- pushes

        /// <summary>A laser bolt landing at a point, travelling along a direction: shoves any limp body it hits.</summary>
        public static void Impact(Vector3 point, Vector3 direction, float speed)
        {
            foreach (Ragdoll r in All)
            {
                if (!r.Limp) continue;
                Part best = null;
                float bestD = 0.45f;
                foreach (Part p in r._parts)
                {
                    float d = Vector3.Distance(p.Body.worldCenterOfMass, point);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = p;
                    }
                }

                if (best == null) continue;
                Vector3 kick = direction.normalized * speed + Vector3.up * speed * 0.35f;
                best.Body.AddForceAtPosition(kick * best.Body.mass, point, ForceMode.Impulse);
                foreach (Part p in r._parts) p.Body.AddForce(kick * 0.25f, ForceMode.VelocityChange); // the rest of them comes along
            }
        }

        /// <summary>An explosion: every limp body in range gets thrown, harder the closer it was.</summary>
        public static void Blast(Vector3 point, float radius, float speed)
        {
            foreach (Ragdoll r in All)
            {
                if (!r.Limp) continue;
                foreach (Part p in r._parts)
                {
                    Vector3 away = p.Body.worldCenterOfMass - point;
                    float k = 1f - away.magnitude / radius;
                    if (k <= 0f) continue;
                    p.Body.AddForce((away.normalized + Vector3.up * 0.8f).normalized * speed * k, ForceMode.VelocityChange);
                }
            }
        }

        // ---------------------------------------------------------------- building

        private bool Build()
        {
            if (Built) return true;
            if (_anim == null) _anim = GetComponent<Animator>(); // Awake doesn't run on editor-made bodies
            if (_crew == null) _crew = GetComponent<CrewBody>();
            if (_anim == null || !_anim.isHuman) return false;
            Transform B(HumanBodyBones b) => _anim.GetBoneTransform(b);
            _hips = B(HumanBodyBones.Hips);
            Transform spine = B(HumanBodyBones.Spine), chest = B(HumanBodyBones.Chest) ?? spine, neck = B(HumanBodyBones.Neck), head = B(HumanBodyBones.Head);
            Transform lul = B(HumanBodyBones.LeftUpperLeg), lll = B(HumanBodyBones.LeftLowerLeg), lf = B(HumanBodyBones.LeftFoot);
            Transform rul = B(HumanBodyBones.RightUpperLeg), rll = B(HumanBodyBones.RightLowerLeg), rf = B(HumanBodyBones.RightFoot);
            Transform lua = B(HumanBodyBones.LeftUpperArm), lla = B(HumanBodyBones.LeftLowerArm), lh = B(HumanBodyBones.LeftHand);
            Transform rua = B(HumanBodyBones.RightUpperArm), rla = B(HumanBodyBones.RightLowerArm), rh = B(HumanBodyBones.RightHand);
            if (_hips == null || chest == null || head == null || lul == null || lll == null || lf == null || rul == null || rll == null || rf == null ||
                lua == null || lla == null || lh == null || rua == null || rla == null || rh == null)
            {
                return false;
            }

            _hipsParent = _hips.parent;
            Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
            Vector3 neckPos = neck != null ? neck.position : head.position;
            float shoulders = Vector3.Distance(lua.position, rua.position);

            // hips across the pelvis; the chest a box from the bottom of the spine to the neck
            Part hips = Add(_hips, null, 14f);
            Capsule(hips, lul.position - right * 0.04f, rul.position + right * 0.04f, 0.11f);
            Part torso = Add(chest, hips, 20f);
            Vector3 lo = (spine != null ? spine.position : _hips.position) + up * 0.04f;
            Box(torso, (lo + neckPos) * 0.5f, new Vector3(shoulders * 0.85f, Vector3.Distance(lo, neckPos), 0.22f));
            Joint(torso, right, fwd, -25f, 25f, 15f);
            Part h = Add(head, torso, 5f);
            Ball(h, head.position + up * 0.09f, 0.11f);
            Joint(h, right, fwd, -40f, 30f, 30f);

            foreach ((Transform ul, Transform ll, Transform foot) in new[] { (lul, lll, lf), (rul, rll, rf) })
            {
                Part thigh = Add(ul, hips, 7.5f);
                Capsule(thigh, ul.position, ll.position, 0.075f);
                Joint(thigh, right, fwd, -100f, 25f, 35f); // forward up to the chest, a little back, splays out
                Part shin = Add(ll, thigh, 4f);
                Capsule(shin, ll.position, foot.position - up * 0.04f, 0.055f);
                Joint(shin, right, fwd, -5f, 135f, 0f); // knees only bend the one way
            }

            foreach ((Transform ua, Transform la, Transform hand) in new[] { (lua, lla, lh), (rua, rla, rh) })
            {
                Part upper = Add(ua, torso, 2.5f);
                Capsule(upper, ua.position, la.position, 0.05f);
                Joint(upper, (la.position - ua.position).normalized, right, -60f, 60f, 85f);
                Part lower = Add(la, upper, 2f);
                Vector3 forearm = hand.position - la.position;
                Capsule(lower, la.position, hand.position + forearm * 0.45f, 0.045f); // takes the hand in too
                Joint(lower, right, fwd, -135f, 5f, 0f);
            }

            var bones = new List<Transform>();
            _hips.GetComponentsInChildren(true, bones);
            _skeleton = bones.ToArray();
            foreach (Part p in _parts) p.LastPos = p.Bone.position;
            return true;
        }

        private Part Add(Transform bone, Part parent, float mass)
        {
            Rigidbody rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.6f;
            rb.solverIterations = 12;
            rb.maxAngularVelocity = 25f;
            var p = new Part { Bone = bone, Body = rb, Colliders = System.Array.Empty<Collider>() };
            p.LastPos = bone.position;
            _parts.Add(p);
            if (parent != null)
            {
                CharacterJoint j = bone.gameObject.AddComponent<CharacterJoint>();
                j.connectedBody = parent.Body;
                j.enablePreprocessing = false;
                j.enableProjection = true;
            }

            return p;
        }

        /// <summary>A collider on a child of the bone, so it can sit at any angle whatever way the bone's axes point.</summary>
        private T Shape<T>(Part p, Vector3 centre, Quaternion rot) where T : Collider
        {
            var go = new GameObject("RagdollShape");
            go.transform.SetParent(p.Bone, false);
            go.transform.SetPositionAndRotation(centre, rot);
            Vector3 s = p.Bone.lossyScale;
            go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z); // world sized
            go.AddComponent<RagdollTarget>().Ragdoll = this;
            T c = go.AddComponent<T>();
            c.enabled = false;
            var list = new List<Collider>(p.Colliders) { c };
            p.Colliders = list.ToArray();
            return c;
        }

        private void Capsule(Part p, Vector3 from, Vector3 to, float radius)
        {
            CapsuleCollider c = Shape<CapsuleCollider>(p, (from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, to - from));
            c.direction = 1;
            c.radius = radius;
            c.height = Vector3.Distance(from, to) + radius * 2f;
        }

        private void Box(Part p, Vector3 centre, Vector3 size)
        {
            BoxCollider c = Shape<BoxCollider>(p, centre, transform.rotation);
            c.size = size;
        }

        private void Ball(Part p, Vector3 centre, float radius)
        {
            SphereCollider c = Shape<SphereCollider>(p, centre, Quaternion.identity);
            c.radius = radius;
        }

        private static void Joint(Part p, Vector3 twistAxis, Vector3 swingAxis, float low, float high, float swing)
        {
            CharacterJoint j = p.Bone.GetComponent<CharacterJoint>();
            j.axis = p.Bone.InverseTransformDirection(twistAxis).normalized;
            j.swingAxis = p.Bone.InverseTransformDirection(swingAxis).normalized;
            j.lowTwistLimit = new SoftJointLimit { limit = low };
            j.highTwistLimit = new SoftJointLimit { limit = high };
            j.swing1Limit = new SoftJointLimit { limit = swing };
            j.swing2Limit = new SoftJointLimit { limit = swing * 0.6f };
        }
    }

    /// <summary>
    /// On each ragdoll collider: looking at a limp body offers the revive, and shots at it count as
    /// hitting someone (sparks, not a burn mark left hanging in the air) without hurting them.
    /// </summary>
    public sealed class RagdollTarget : MonoBehaviour, IInteractable, IDamageable
    {
        public Ragdoll Ragdoll;

        private PlayerHealth Owner => Ragdoll != null ? Ragdoll.Owner : null;
        public string GetInteractPrompt() => Owner != null ? Owner.GetInteractPrompt() : null;
        public bool CanInteract() => Owner != null && Owner.CanInteract();
        public void Interact(PlayerInteractor interactor) => Owner?.Interact(interactor);
        public void TakeDamage(float amount, Vector3 point, Vector3 direction) { }
    }
}
