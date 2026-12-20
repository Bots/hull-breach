using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// One hand on an item, in the item's own space (+Z where it points, +Y up, +X right; see
    /// Screenshots/hands/geom_* from Tools/Hull Breach/Render Hand Shots for where its parts are).
    /// </summary>
    public struct HandGrip
    {
        public bool On;
        public Vector3 Palm;     // the middle of the palm, on the skin
        public Vector3 Normal;   // the way the palm faces
        public Vector3 Fingers;  // wrist to knuckles, before the fingers curl
        public Vector4 Curl;     // index, middle, ring, little: 0 straight, 1 a closed fist
        public float Thumb;      // thumb curl, 0 to 1
        public float ThumbIn;    // thumb across the palm, -1 out to the side, 1 tucked in
        public Vector3 Elbow;    // which way the elbow points, body space with +X away from the body (zero: out and down)

        public HandGrip WithElbow(Vector3 elbow)
        {
            HandGrip g = this;
            g.Elbow = elbow;
            return g;
        }

        public static HandGrip Make(Vector3 palm, Vector3 normal, Vector3 fingers, Vector4 curl, float thumb, float thumbIn) => new()
        {
            On = true, Palm = palm, Normal = normal.normalized, Fingers = fingers.normalized, Curl = curl, Thumb = thumb, ThumbIn = thumbIn,
        };
    }

    public sealed class GripPose
    {
        public HandGrip Right, Left;
    }

    /// <summary>How the crew hold each item. Read off the geom_* renders.</summary>
    public static class GripPoses
    {
        // properties, not static fields: Poses below is built by a static initializer, and field
        // initializers run top to bottom, so fields declared after it would still be zero in Build()
        // (they were, for a while: every palm built from L or R faced nowhere and fell back to up)
        private static Vector3 L => Vector3.left;
        private static Vector3 R => Vector3.right;

        private static readonly GripPose[] Poses = Build();

        public static GripPose For(ItemId id) => (int)id < Poses.Length ? Poses[(int)id] : null;

        private static Vector3 Down(float tilt) => Quaternion.Euler(tilt, 0f, 0f) * Vector3.forward;

        // the bar sits in the crease at the base of the fingers, not mid-palm: the palm centre
        // is this far back from it toward the wrist, so the fingers curl around the bar
        private const float Crease = 0.03f;

        // a fist around a bar that runs forward. Fingers curl about the palm's across axis, so the
        // bar has to lie along that axis: tilt is how far the fingers point down from forward,
        // 90 being straight down with the bar square across the palm. A real power grip runs the
        // bar on a slant, base of the index to the heel of the hand, about 70. Thumb wrapped over.
        private static HandGrip BarR(Vector3 at, float radius, float tilt = 72f, float curl = 0.95f) => HandGrip.Make(
            at + R * radius - Down(tilt) * Crease, L, Down(tilt), new Vector4(curl - 0.05f, curl, curl + 0.02f, curl + 0.04f), 0.85f, 0.25f);

        private static HandGrip BarL(Vector3 at, float radius, float tilt = 72f, float curl = 0.95f) => HandGrip.Make(
            at + L * radius - Down(tilt) * Crease, R, Down(tilt), new Vector4(curl - 0.05f, curl, curl + 0.02f, curl + 0.04f), 0.85f, 0.25f);

        private static GripPose[] Build()
        {
            var p = new GripPose[9];

            // pistol (origin mid-grip, the grip 3.2cm wide, 4.5 deep, raked back 12 degrees): the
            // shooting hand high on the backstrap, index straight along the frame; the support hand
            // fills the left side and wraps the front of the shooting fingers, thumbs forward
            p[(int)ItemId.Pistol] = new GripPose
            {
                Right = HandGrip.Make(new Vector3(0.018f, 0.016f, -0.014f), new Vector3(-1f, 0f, 0.3f), new Vector3(0f, -0.2f, 1f),
                    new Vector4(0.3f, 0.85f, 0.88f, 0.9f), 0.45f, 0.4f),
                Left = HandGrip.Make(new Vector3(-0.036f, -0.004f, 0.004f), new Vector3(1f, 0.2f, 0.1f), new Vector3(0f, -0.45f, 1f),
                    new Vector4(0.75f, 0.8f, 0.82f, 0.85f), 0.2f, -0.3f),
            };

            // bolt rifle (origin under the trigger guard): the shooting hand round the wrist of the
            // stock behind the trigger, index forward onto it; the support hand under the forend
            // past the magazine, palm up, fingers over the right side
            p[(int)ItemId.Rifle] = new GripPose
            {
                Right = HandGrip.Make(new Vector3(0.022f, 0.062f, -0.055f), L, Quaternion.Euler(40f, 0f, 0f) * Vector3.forward,
                    new Vector4(0.35f, 0.85f, 0.88f, 0.9f), 0.6f, 0.6f).WithElbow(new Vector3(0.6f, -0.8f, -0.2f)),
                Left = HandGrip.Make(new Vector3(-0.012f, 0.046f, 0.22f), new Vector3(0.4f, 1f, 0f), new Vector3(0.75f, 0f, 0.65f),
                    new Vector4(0.62f, 0.66f, 0.7f, 0.74f), 0.3f, -0.3f).WithElbow(new Vector3(-0.15f, -1f, 0f)),
            };

            p[(int)ItemId.Crowbar] = new GripPose { Right = BarR(new Vector3(0f, -0.035f, 0.06f), 0.012f) };
            // right-handed, like a batter: the left hand at the end of the handle, the right up toward the head
            p[(int)ItemId.Sledgehammer] = new GripPose { Right = BarR(new Vector3(0f, 0.005f, 0.165f), 0.016f), Left = BarL(new Vector3(0f, 0.005f, 0.02f), 0.016f) };
            p[(int)ItemId.Charge] = new GripPose { Right = BarR(new Vector3(0f, 0f, -0.01f), 0.015f) };
            // the gas can is the handle, held underhand: palm up under it, the fingers wrapping up its
            // left side and the thumb along the top pointing forward, so the wrist and forearm drop
            // away below it instead of standing up in front of the eye
            p[(int)ItemId.Cutter] = new GripPose
            {
                Right = HandGrip.Make(new Vector3(Crease, -0.029f, 0f), Vector3.up, new Vector3(-1f, 0.35f, 0f),
                    new Vector4(0.6f, 0.64f, 0.68f, 0.72f), 0.5f, 0.1f),
            };

            // the lantern torch by the bar on top (origin is inside the body, below it, the bar about
            // 4.3cm up): overhand, palm down on the bar and the fingers wrapping it from the right, so
            // the forearm runs back and out to the side rather than standing up in front of the eye
            p[(int)ItemId.Flashlight] = new GripPose
            {
                Right = HandGrip.Make(new Vector3(Crease, 0.043f - 0.024f, -0.02f), Vector3.down, new Vector3(-1f, -0.35f, 0f),
                    new Vector4(0.9f, 0.95f, 0.97f, 0.99f), 0.85f, 0.25f),
            };

            // relay beacon: one hand either side of the can
            p[(int)ItemId.RelayBeacon] = new GripPose
            {
                Right = HandGrip.Make(new Vector3(0.058f, 0.02f, 0.065f), L, new Vector3(0f, 0.2f, 1f), new Vector4(0.62f, 0.64f, 0.68f, 0.72f), 0.3f, -0.2f),
                Left = HandGrip.Make(new Vector3(-0.058f, 0.02f, 0.065f), R, new Vector3(0f, 0.2f, 1f), new Vector4(0.62f, 0.64f, 0.68f, 0.72f), 0.3f, -0.2f),
            };
            return p;
        }
    }
}
