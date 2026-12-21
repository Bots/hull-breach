using System.Linq;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// A crew body (any humanoid with finger bones) on top of its locomotion animation. After the Animator runs
    /// it bends the spine toward the aim pitch and pins the hands to whatever is held, with a plain
    /// two-bone IK solve (Rocketbox has no weapon-holding clips, so the arms are posed here).
    ///
    /// Modes: Full (other players), ShadowOnly (your own body: you see its shadow, not its inside),
    /// Arms (the first-person copy parented to your camera: head and legs collapsed to nothing).
    /// </summary>
    public class CrewBody : MonoBehaviour
    {
        public enum Mode { Full, ShadowOnly, Arms }

        public bool Female;

        /// <summary>Optional meshes for the first-person arms (slimmer forearms, so they don't fill the screen), one per renderer listed.</summary>
        public SkinnedMeshRenderer[] ArmsRenderers = System.Array.Empty<SkinnedMeshRenderer>();
        public Mesh[] ArmsMeshes = System.Array.Empty<Mesh>();

        /// <summary>Degrees, positive looks down.</summary>
        [System.NonSerialized] public float AimPitch;
        /// <summary>What the hands are on; GripPoses says where.</summary>
        [System.NonSerialized] public HeldItem Held;
        [System.NonSerialized] public float HandWeight;

        public Animator Animator { get; private set; }

        /// <summary>
        /// One arm and what the bind pose says about its hand, in the hand bone's own space: where
        /// the palm is and which ways it and the knuckles face. Holding something is then a matter
        /// of putting that frame where the item's GripPoses entry says.
        /// </summary>
        private sealed class Arm
        {
            public Transform Upper, Lower, Hand;
            public Transform Collar; // the clavicle, when the rig has one: first person slides this
            public Vector3 CollarRest;
            public Vector3 Palm;
            public Quaternion Frame; // forward: wrist to knuckles, up: out of the palm
            public Vector3 UpperRest, LowerRest, HandRest;
            public int[][] Fingers;  // index, middle, ring, little: the 3 "Stretched" muscles each
            public int[] Spread, Thumb;
            public int ThumbSpread;
        }

        private Arm _right, _left;
        private Transform _spine, _chest, _upperChest, _head;
        private HumanPoseHandler _poser;
        private HumanPose _pose;
        private Mode _mode = Mode.Full;

        public Transform Head => _head;

        /// <summary>Diagnostics: where this body thinks a palm faces and its knuckles point, world space.</summary>
        public (Vector3 palm, Vector3 knuckles) HandFrame(bool right)
        {
            Arm arm = right ? _right : _left;
            if (arm == null) return (Vector3.zero, Vector3.zero);
            Quaternion q = arm.Hand.rotation * arm.Frame;
            return (q * Vector3.up, q * Vector3.forward);
        }
        public Transform RightShoulder => _right?.Upper;

        private void Awake() => Init();

        /// <summary>Finds the bones and measures the hands in the bind pose. Awake does it; editor tools call it directly.</summary>
        public void Init()
        {
            Animator = GetComponent<Animator>();
            _spine = Bone(HumanBodyBones.Spine);
            _chest = Bone(HumanBodyBones.Chest);
            _upperChest = Bone(HumanBodyBones.UpperChest);
            _head = Bone(HumanBodyBones.Head);
            Animator.SetBool("Female", Female);

            if (Animator.isHuman && Animator.avatar != null && _poser == null)
            {
                _poser = new HumanPoseHandler(Animator.avatar, transform);
            }

            _right = MakeArm(true);
            _left = MakeArm(false);

            // extra deform bones in the chest that the first-person camera would look straight down at
            _chestExtras = GetComponentsInChildren<Transform>().Where(t => t.name.Contains("breast")).ToArray();
        }

        private Transform[] _chestExtras = System.Array.Empty<Transform>();

        private Arm MakeArm(bool right)
        {
            string side = right ? "Right" : "Left";
            var arm = new Arm
            {
                Upper = Bone(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm),
                Lower = Bone(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm),
                Hand = Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand),
                Collar = Bone(right ? HumanBodyBones.RightShoulder : HumanBodyBones.LeftShoulder),
            };
            Transform index = Bone(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform middle = Bone(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform little = Bone(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            if (arm.Upper == null || arm.Lower == null || arm.Hand == null || index == null || middle == null || little == null)
            {
                return null;
            }

            Transform h = arm.Hand;
            Vector3 knuckles = h.InverseTransformDirection(middle.position - h.position).normalized;
            Vector3 across = h.InverseTransformDirection(index.position - little.position).normalized;
            Vector3 palmOut = Vector3.Cross(knuckles, across).normalized * (right ? 1f : -1f);
            arm.Frame = Quaternion.LookRotation(knuckles, palmOut);
            float len = h.InverseTransformPoint(middle.position).magnitude;
            arm.Palm = knuckles * len * 0.62f + palmOut * len * 0.16f;
            if (arm.Collar != null) arm.CollarRest = arm.Collar.localPosition;
            arm.UpperRest = arm.Upper.localPosition;
            arm.LowerRest = arm.Lower.localPosition;
            arm.HandRest = arm.Hand.localPosition;

            string[] names = HumanTrait.MuscleName;
            int M(string n) => System.Array.IndexOf(names, n);
            string[] fingers = { "Index", "Middle", "Ring", "Little" };
            arm.Fingers = new int[4][];
            arm.Spread = new int[4];
            for (int f = 0; f < 4; f++)
            {
                arm.Fingers[f] = new[] { M($"{side} {fingers[f]} 1 Stretched"), M($"{side} {fingers[f]} 2 Stretched"), M($"{side} {fingers[f]} 3 Stretched") };
                arm.Spread[f] = M($"{side} {fingers[f]} Spread");
            }

            arm.Thumb = new[] { M($"{side} Thumb 1 Stretched"), M($"{side} Thumb 2 Stretched"), M($"{side} Thumb 3 Stretched") };
            arm.ThumbSpread = M($"{side} Thumb Spread");
            return arm;
        }

        private void OnDestroy() => _poser?.Dispose();

        private GripPose Pose => Held != null && Held.Def != null ? GripPoses.For(Held.Def.Id) : null;

        /// <summary>Close each holding hand around the item the way its grip says.</summary>
        private void Grip()
        {
            GripPose g = Pose;
            if (_poser == null || g == null || HandWeight <= 0.001f)
            {
                return;
            }

            // The round trip through muscle space can shift the whole body (it re-derives the hips
            // from the root), which on the camera-mounted arms throws them out of view: put the
            // hips back where the animation had them, only the fingers should change.
            Transform hips = Animator.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 hipPos = hips.localPosition;
            Quaternion hipRot = hips.localRotation;
            _poser.GetHumanPose(ref _pose);
            if (g.Right.On) Fingers(_right, g.Right);
            if (g.Left.On) Fingers(_left, g.Left);
            _poser.SetHumanPose(ref _pose);
            hips.localPosition = hipPos;
            hips.localRotation = hipRot;
        }

        private void Fingers(Arm arm, HandGrip grip)
        {
            if (arm == null) return;
            float w = HandWeight;
            for (int f = 0; f < 4; f++)
            {
                // 0 is a flat hand, 1 a fist; the last joint curls a little less than the first two
                float c = grip.Curl[f];
                Set(arm.Fingers[f][0], Mathf.Lerp(0.5f, -1f, c), w);
                Set(arm.Fingers[f][1], Mathf.Lerp(0.6f, -1f, c), w);
                Set(arm.Fingers[f][2], Mathf.Lerp(0.6f, -0.8f, c), w);
                Set(arm.Spread[f], 0f, w);
            }

            Set(arm.Thumb[0], Mathf.Lerp(0.4f, -0.8f, grip.Thumb), w);
            Set(arm.Thumb[1], Mathf.Lerp(0.4f, -1f, grip.Thumb), w);
            Set(arm.Thumb[2], Mathf.Lerp(0.4f, -1f, grip.Thumb), w);
            Set(arm.ThumbSpread, grip.ThumbIn, w);
        }

        private void Set(int muscle, float to, float w)
        {
            if (muscle >= 0)
            {
                _pose.muscles[muscle] = Mathf.Lerp(_pose.muscles[muscle], to, w);
            }
        }

        private Transform Bone(HumanBodyBones b) => Animator != null && Animator.isHuman ? Animator.GetBoneTransform(b) : null;

        public void SetMode(Mode mode)
        {
            _mode = mode;
            if (mode == Mode.Arms)
            {
                for (int i = 0; i < ArmsRenderers.Length && i < ArmsMeshes.Length; i++)
                {
                    if (ArmsRenderers[i] != null && ArmsMeshes[i] != null)
                    {
                        ArmsRenderers[i].sharedMesh = ArmsMeshes[i];
                    }
                }
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = mode switch
                {
                    Mode.ShadowOnly => UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly,
                    Mode.Arms => UnityEngine.Rendering.ShadowCastingMode.Off,
                    _ => UnityEngine.Rendering.ShadowCastingMode.On,
                };
            }
        }

        /// <summary>Set while the body is a ragdoll (and getting back up): the IK and finger poses keep off it.</summary>
        public bool Frozen { get; set; }

        private void LateUpdate()
        {
            if (!Frozen) Solve();
        }

        /// <summary>Lean and hand IK on top of the animated pose. Public so editor tools can pose a body outside Play Mode.</summary>
        public void Solve()
        {
            Grip();
            if (_mode == Mode.Arms)
            {
                // nothing but sleeves and gloves: collapse everything the camera could clip into.
                // Not the neck or chest: the shoulders hang off them.
                Collapse(_head);
                Collapse(Bone(HumanBodyBones.LeftUpperLeg));
                Collapse(Bone(HumanBodyBones.RightUpperLeg));
                foreach (Transform t in _chestExtras)
                {
                    Collapse(t);
                }
            }
            else
            {
                Bend();
            }

            GripPose g = Pose;
            ReachShort = float.MinValue;
            SlideWanted = 0f;
            if (HandWeight > 0.001f && g != null)
            {
                if (g.Right.On) Reach(_right, g.Right, transform.right);
                if (g.Left.On) Reach(_left, g.Left, -transform.right);
            }
        }

        private static void Collapse(Transform t)
        {
            if (t != null)
            {
                t.localScale = Vector3.one * 0.0001f;
            }
        }

        private void Bend()
        {
            // a long gun turns the shoulders: the left one comes forward to reach the forend
            float blade = Held != null && Held.Def != null && Held.Def.Id == ItemId.Rifle ? 26f * HandWeight : 0f;
            if (blade > 0f)
            {
                Vector3 up = transform.up;
                Turn(_spine, up, blade * 0.35f);
                Turn(_chest, up, blade * 0.35f);
                Turn(_upperChest != null ? _upperChest : _chest, up, blade * 0.3f);
                Turn(_head, up, -blade * 0.8f);
            }

            float p = Mathf.Clamp(AimPitch, -70f, 70f);
            Vector3 axis = transform.right;
            Turn(_spine, axis, p * 0.3f);
            Turn(_chest, axis, p * 0.3f);
            Turn(_upperChest != null ? _upperChest : _chest, axis, p * 0.25f);
            Turn(_head, axis, p * 0.15f);
        }

        private static void Turn(Transform t, Vector3 axis, float deg)
        {
            if (t != null)
            {
                t.rotation = Quaternion.AngleAxis(deg, axis) * t.rotation;
            }
        }

        /// <summary>
        /// Two-bone IK that puts the palm where the grip says, facing the way it says. The elbow
        /// bends out and down. Most of the wrist's roll goes into the forearm, which is where a
        /// real arm turns (the rig has no twist bones, so a roll in the wrist alone pinches it).
        /// The first-person arms may stretch a little to reach: they're never seen whole.
        /// </summary>
        /// <summary>How far the last solve's hands fell short of their grips, metres (0 or less: reached). Diagnostics.</summary>
        public float ReachShort { get; private set; }

        /// <summary>First person: how far the last solve wanted to slide a shoulder, metres. Diagnostics.</summary>
        public float SlideWanted { get; private set; }

        private void Reach(Arm arm, HandGrip grip, Vector3 outward)
        {
            if (arm == null) return;
            float w = HandWeight;
            Transform item = Held.transform;
            Vector3 n = item.TransformDirection(grip.Normal);
            Vector3 f = Vector3.ProjectOnPlane(item.TransformDirection(grip.Fingers), n);
            Quaternion handRot = Quaternion.LookRotation(f, n) * Quaternion.Inverse(arm.Frame);
            Vector3 palm = item.TransformPoint(grip.Palm);
            Vector3 handPos = palm - handRot * Vector3.Scale(arm.Palm, arm.Hand.lossyScale);

            Transform upper = arm.Upper, lower = arm.Lower, hand = arm.Hand;
            if (arm.Collar != null) arm.Collar.localPosition = arm.CollarRest;
            upper.localPosition = arm.UpperRest;
            lower.localPosition = arm.LowerRest;
            hand.localPosition = arm.HandRest;
            Vector3 target = Vector3.Lerp(hand.position, handPos, w);

            // First person: the arms are never seen whole, so slide the shoulder (up to a limit) to
            // where the upper arm can put the elbow straight back along the hand. Then the forearm
            // runs on from the knuckles and the wrist stays near its resting angle, instead of
            // folding over and dragging the cuff across the hand.
            Vector3 elbowWant = Vector3.zero;
            bool elbowPlaced = false;
            if (_mode == Mode.Arms)
            {
                float fore = (hand.position - lower.position).magnitude, up = (lower.position - upper.position).magnitude;
                // straight back along the hand, but give the wrist a little room so the forearm leans
                // toward where the shoulder is (a real grip has the wrist bent 20-30 degrees)
                Vector3 shoulder = upper.position;
                Vector3 run = Vector3.RotateTowards(f.normalized, (target - shoulder).normalized, WristGive * Mathf.Deg2Rad, 0f);
                elbowWant = target - run * fore;
                Vector3 slideTo = elbowWant + (shoulder - elbowWant).normalized * up;
                // slide the collarbone, not the upper arm on its own, so the shoulder skin travels
                // with the arm instead of stretching (the first-person mesh has no torso to tear)
                Transform slider = arm.Collar != null ? arm.Collar : upper;
                slider.position += Vector3.ClampMagnitude(slideTo - shoulder, MaxShoulderSlide * w);
                elbowPlaced = w > 0.999f && (slideTo - shoulder).magnitude <= MaxShoulderSlide;
                SlideWanted = Mathf.Max(SlideWanted, (slideTo - shoulder).magnitude);
            }

            float a = (lower.position - upper.position).magnitude;
            float b = (hand.position - lower.position).magnitude;
            Vector3 toT = target - upper.position;
            if (_mode == Mode.Arms && toT.magnitude > (a + b) * 0.995f)
            {
                float k = Mathf.Min(toT.magnitude / ((a + b) * 0.995f), 1.18f);
                lower.localPosition = arm.LowerRest * k;
                hand.localPosition = arm.HandRest * k;
                a *= k;
                b *= k;
            }

            float c = Mathf.Clamp(toT.magnitude, 0.02f, a + b - 0.002f);
            ReachShort = Mathf.Max(ReachShort, toT.magnitude - (a + b));
            Vector3 dir = toT.normalized;
            Vector3 e = grip.Elbow == Vector3.zero ? new Vector3(0.55f, -0.8f, -0.2f) : grip.Elbow;
            Vector3 hint = outward * e.x + transform.up * e.y + transform.forward * e.z;
            Vector3 bend = Vector3.ProjectOnPlane(hint, dir).normalized;

            // A wrist that stays near straight: the elbow goes where the forearm would be if it ran
            // on behind the hand (back along wrist-to-knuckles), so the hand doesn't fold over at the
            // wrist and drag the cuff across it. The fixed hint only settles which way round.
            Vector3 behind = Vector3.ProjectOnPlane((_mode == Mode.Arms ? elbowWant : target - f.normalized * b) - upper.position, dir);
            if (behind.sqrMagnitude > 1e-6f)
            {
                Vector3 straight = behind.normalized;
                if (_mode == Mode.Arms)
                {
                    bend = straight; // first person: no real shoulder to argue with
                }
                else if (Vector3.Dot(straight, bend) > -0.3f)
                {
                    bend = (straight * StraightWrist + bend * (1f - StraightWrist)).normalized;
                }
            }

            float cosA = Mathf.Clamp((a * a + c * c - b * b) / (2f * a * c), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            // first person with the shoulder slid into place, the elbow goes exactly behind the hand
            Vector3 elbow = elbowPlaced ? elbowWant : upper.position + (dir * cosA + bend * sinA) * a;

            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;

            Quaternion want = Quaternion.Slerp(hand.rotation, handRot, w);
            Vector3 axis = (hand.position - lower.position).normalized;
            float roll = Twist(want * Quaternion.Inverse(hand.rotation), axis);
            lower.rotation = Quaternion.AngleAxis(roll * 0.65f, axis) * lower.rotation;
            hand.rotation = want;
        }

        /// <summary>How much the elbow follows the hand (straight wrist) rather than the grip's fixed elbow hint.</summary>
        public static float StraightWrist = 0.75f;

        /// <summary>First person: how far a shoulder may slide to keep its wrist straight, metres.</summary>
        public static float MaxShoulderSlide = 0.2f;

        /// <summary>First person: how far the wrist may bend toward the shoulder, degrees.</summary>
        public static float WristGive = 35f;

        /// <summary>How far a rotation turns about an axis (the twist of a swing-twist split), in degrees.</summary>
        private static float Twist(Quaternion q, Vector3 axis)
        {
            Vector3 v = new Vector3(q.x, q.y, q.z);
            Vector3 p = Vector3.Project(v, axis);
            var t = new Quaternion(p.x, p.y, p.z, q.w);
            float mag = Mathf.Sqrt(t.x * t.x + t.y * t.y + t.z * t.z + t.w * t.w);
            if (mag < 1e-6f) return 0f;
            t.x /= mag; t.y /= mag; t.z /= mag; t.w /= mag;
            t.ToAngleAxis(out float angle, out Vector3 ax);
            if (angle > 180f) angle -= 360f;
            return Vector3.Dot(ax, axis) < 0f ? -angle : angle;
        }
    }
}
