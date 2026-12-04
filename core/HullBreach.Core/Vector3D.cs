using System;

namespace HullBreach.Core
{
    /// <summary>
    /// Minimal engine-independent 3D vector. Mirrors the subset of
    /// UnityEngine.Vector3 this library needs, so the eventual Unity-side
    /// wrapper can convert with a one-line constructor call instead of
    /// this library depending on UnityEngine directly.
    /// </summary>
    public readonly struct Vector3D
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public Vector3D(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static float Distance(Vector3D a, Vector3D b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
