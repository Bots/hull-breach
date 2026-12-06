using Fusion;
using UnityEngine;

namespace HullBreach.Networking
{
    public enum InputButton
    {
        Sprint,
        Crouch,
        Jump,
        UseItem,
    }

    /// <summary>
    /// MVP_PLAN Phase 1.1 input payload. Must stay a plain blittable
    /// struct (Fusion ticks/resims this every simulation step) -- no
    /// managed references, no methods beyond simple field access.
    /// </summary>
    public struct NetworkInputData : INetworkInput
    {
        /// <summary>World-space-relative move axes: X = strafe, Y = forward/back. Already clamped to [-1, 1].</summary>
        public Vector2 MoveDirection;

        /// <summary>Accumulated mouse-look delta (yaw, pitch) since the previous tick.</summary>
        public Vector2 LookDelta;

        public NetworkButtons Buttons;
    }
}
