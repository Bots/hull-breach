using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// A crew suit (Rocketbox avatar) on top of its locomotion animation. After the Animator runs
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

        /// <summary>Degrees, positive looks down.</summary>
        [System.NonSerialized] public float AimPitch;
        [System.NonSerialized] public Transform RightGrip;
        [System.NonSerialized] public Transform LeftGrip;
        [System.NonSerialized] public float HandWeight;

        public Animator Animator { get; private set; }

        private Transform _rUpper, _rLower, _rHand, _lUpper, _lLower, _lHand;
        private Transform _spine, _chest, _upperChest, _head;
        private Quaternion _rHandFix, _lHandFix;
        private HumanPoseHandler _poser;
        private HumanPose _pose;
        private int[] _rFingers, _lFingers, _rThumb, _lThumb;
        private Mode _mode = Mode.Full;

        public Transform Head => _head;
        public Transform RightShoulder => _rUpper;

        private void Awake() => Init();

        /// <summary>Finds the bones and records the hand corrections from the bind pose. Awake does it; editor tools call it directly.</summary>
        public void Init()
        {
            Animator = GetComponent<Animator>();
            _rUpper = Bone(HumanBodyBones.RightUpperArm);
            _rLower = Bone(HumanBodyBones.RightLowerArm);
            _rHand = Bone(HumanBodyBones.RightHand);
            _lUpper = Bone(HumanBodyBones.LeftUpperArm);
            _lLower = Bone(HumanBodyBones.LeftLowerArm);
            _lHand = Bone(HumanBodyBones.LeftHand);
            _spine = Bone(HumanBodyBones.Spine);
            _chest = Bone(HumanBodyBones.Chest);
            _upperChest = Bone(HumanBodyBones.UpperChest);
            _head = Bone(HumanBodyBones.Head);

            // Hand corrections from the bind T-pose: there, a pistol held in the right hand would point
            // along the arm (body right) with its top toward the thumb (body forward); mirrored for the left.
            Transform root = transform;
            if (_rHand != null)
            {
                _rHandFix = Quaternion.Inverse(Quaternion.LookRotation(root.right, root.forward)) * _rHand.rotation;
            }

            if (_lHand != null)
            {
                _lHandFix = Quaternion.Inverse(Quaternion.LookRotation(-root.right, root.forward)) * _lHand.rotation;
            }

            Animator.SetBool("Female", Female);

            if (Animator.isHuman && Animator.avatar != null && _poser == null)
            {
                _poser = new HumanPoseHandler(Animator.avatar, transform);
                _rFingers = Muscles("Right", false);
                _lFingers = Muscles("Left", false);
                _rThumb = Muscles("Right", true);
                _lThumb = Muscles("Left", true);
            }
        }

        private void OnDestroy() => _poser?.Dispose();

        /// <summary>The "Stretched" muscles of one hand's fingers (or its thumb).</summary>
        private static int[] Muscles(string side, bool thumb)
        {
            var list = new System.Collections.Generic.List<int>();
            string[] names = HumanTrait.MuscleName;
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                if (!n.StartsWith(side + " ") || !n.EndsWith("Stretched")) continue;
                bool isThumb = n.Contains("Thumb");
                bool isFinger = n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little");
                if (thumb ? isThumb : isFinger) list.Add(i);
            }

            return list.ToArray();
        }

        /// <summary>Close the hands that hold something around it.</summary>
        private void Grip()
        {
            float r = RightGrip != null ? HandWeight : 0f;
            float l = LeftGrip != null ? HandWeight : 0f;
            if (_poser == null || (r <= 0.001f && l <= 0.001f))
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
            Curl(_rFingers, -0.62f, r);
            Curl(_rThumb, -0.15f, r);
            Curl(_lFingers, -0.5f, l);
            Curl(_lThumb, -0.1f, l);
            _poser.SetHumanPose(ref _pose);
            hips.localPosition = hipPos;
            hips.localRotation = hipRot;
        }

        private void Curl(int[] muscles, float to, float w)
        {
            foreach (int i in muscles)
            {
                _pose.muscles[i] = Mathf.Lerp(_pose.muscles[i], to, w);
            }
        }

        private Transform Bone(HumanBodyBones b) => Animator != null && Animator.isHuman ? Animator.GetBoneTransform(b) : null;

        public void SetMode(Mode mode)
        {
            _mode = mode;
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

        private void LateUpdate() => Solve();

        /// <summary>Lean and hand IK on top of the animated pose. Public so editor tools can pose a body outside Play Mode.</summary>
        public void Solve()
        {
            Grip();
            if (_mode == Mode.Arms)
            {
                // nothing but sleeves and gloves: collapse everything the camera could clip into.
                // Not the neck: on these Biped rigs the clavicles hang off it.
                Collapse(_head);
                Collapse(Bone(HumanBodyBones.LeftUpperLeg));
                Collapse(Bone(HumanBodyBones.RightUpperLeg));
            }
            else
            {
                Bend();
            }

            if (HandWeight > 0.001f)
            {
                if (RightGrip != null)
                {
                    Reach(_rUpper, _rLower, _rHand, RightGrip, _rHandFix, transform.right, HandWeight);
                }

                if (LeftGrip != null)
                {
                    Reach(_lUpper, _lLower, _lHand, LeftGrip, _lHandFix, -transform.right, HandWeight);
                }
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

        /// <summary>Two-bone IK: elbow bends toward the outside and down, hand takes the grip's orientation.</summary>
        private void Reach(Transform upper, Transform lower, Transform hand, Transform grip, Quaternion fix, Vector3 outward, float w)
        {
            if (upper == null || lower == null || hand == null)
            {
                return;
            }

            Vector3 target = Vector3.Lerp(hand.position, grip.position, w);
            float a = (lower.position - upper.position).magnitude;
            float b = (hand.position - lower.position).magnitude;
            Vector3 toT = target - upper.position;
            float c = Mathf.Clamp(toT.magnitude, 0.02f, a + b - 0.002f);
            Vector3 dir = toT.normalized;

            Vector3 hint = outward * 0.6f - transform.up * 0.8f - transform.forward * 0.15f;
            Vector3 bend = Vector3.ProjectOnPlane(hint, dir).normalized;
            float cosA = Mathf.Clamp((a * a + c * c - b * b) / (2f * a * c), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 elbow = upper.position + (dir * cosA + bend * sinA) * a;

            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
            hand.rotation = Quaternion.Slerp(hand.rotation, grip.rotation * fix, w);
        }
    }
}
