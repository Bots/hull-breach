using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Traces of people and time: boot prints through the dust along the routes the last crew
    /// walked, dust settled on top of things, soot above the lamps, water stains overhead, and
    /// paper on the deck.
    /// </summary>
    internal static partial class ShipWear
    {
        private const float CeilingY = 3.4f;

        // Roots whose contents are our own dressing or variant-only: never dust them.
        private static readonly HashSet<string> NoDust = new() { "Wear", "Pipework", "Crashed", "Debris", "Botsone", "Traces", "View_Space", "View_Planet" };

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t) =>
            0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);

        /// <summary>Lay a dusty walked trail along a smooth path through the waypoints.</summary>
        private static void Trail(Transform parent, List<Vector3> pts, System.Random r, float opacity = 1f)
        {
            var line = new List<Vector3>();
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, pts.Count - 1)];
                for (int k = 0; k < 12; k++)
                {
                    line.Add(CatmullRom(p0, p1, p2, p3, k / 12f));
                }
            }

            line.Add(pts[pts.Count - 1]);
            var cum = new List<float> { 0f };
            for (int i = 1; i < line.Count; i++)
            {
                cum.Add(cum[i - 1] + Vector3.Distance(line[i - 1], line[i]));
            }

            Vector3 At(float d)
            {
                int i = cum.FindIndex(c => c >= d);
                if (i <= 0)
                {
                    return i == 0 ? line[0] : line[line.Count - 1];
                }

                return Vector3.Lerp(line[i - 1], line[i], (d - cum[i - 1]) / Mathf.Max(cum[i] - cum[i - 1], 1e-4f));
            }

            float total = cum[cum.Count - 1];
            for (float d = 0f; d < total - 0.5f; d += 2.4f)
            {
                float seg = Mathf.Min(3f, total - d);
                Vector3 a = At(d), b = At(d + seg);
                Vector3 dir = b - a;
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                DecalProjector p = ShipInteriorKit.Decal(parent, $"decal_trace_prints_{r.Next(3)}", (a + b) / 2f, Quaternion.Euler(90f, yaw, 0f),
                    new Vector2(1.1f, seg + 0.6f), 0.25f, null, 0.15f);
                if (p != null)
                {
                    p.fadeFactor = opacity * Range(r, 0.75f, 1f);
                    p.drawDistance = 25f;
                }
            }
        }

        internal static void TracesRoom(Transform section, float cz, char letter, bool northDoor, bool southDoor)
        {
            const float half = ShipInteriorKit.RoomInner;
            var r = new System.Random(letter * 1777 + 5);
            Transform root = new GameObject("Traces").transform;
            root.SetParent(section, false);
            float side = r.NextDouble() < 0.5 ? -1f : 1f;
            Vector3 P(float x, float z) => new(x, 0f, cz + z);

            // the route the crew walked: round the middle of the room, door to door
            var route = new List<Vector3>();
            if (southDoor && northDoor)
            {
                route.AddRange(new[] { P(0f, -half + 0.2f), P(side * 1.2f, -3.6f), P(side * 4.1f, -1.2f), P(side * 4.3f, 1f), P(side * 1.4f, 3.7f), P(0f, half - 0.2f) });
            }
            else if (northDoor)
            {
                route.AddRange(new[] { P(0f, half - 0.2f), P(side * 0.8f, 3f), P(side * 3.6f, 0.5f), P(side * 4.2f, -3.2f) });
            }
            else
            {
                route.AddRange(new[] { P(0f, -half + 0.2f), P(side * 1f, -3f), P(side * 2.4f, 0f), P(side * 0.6f, 2.2f) });
            }

            Trail(root, route, r);

            // and a fainter one somebody took the other way round, once
            if (southDoor && northDoor && r.NextDouble() < 0.7)
            {
                Trail(root, new List<Vector3> { P(0.3f, -half + 0.2f), P(-side * 2f, -3f), P(-side * 4f, 0f), P(-side * 1.6f, 3.4f), P(0.2f, half - 0.2f) }, r, 0.5f);
            }

            // dust settled on top of the kit
            var done = new List<Vector3>();
            foreach (Renderer rend in section.GetComponentsInChildren<Renderer>())
            {
                if (done.Count >= 30 || InSkipped(rend.transform, section))
                {
                    continue;
                }

                Bounds b = rend.bounds;
                if (b.size.x < 0.25f || b.size.z < 0.25f || b.size.x > 2.6f || b.size.z > 2.6f || b.max.y < 0.35f || b.max.y > 2.3f || b.size.y < 0.2f)
                {
                    continue;
                }

                var top = new Vector3(b.center.x, b.max.y, b.center.z);
                if (done.Exists(d => (d - top).sqrMagnitude < 0.15f))
                {
                    continue;
                }

                done.Add(top);
                Decal(root, $"decal_trace_dust_{r.Next(2)}", top, Quaternion.Euler(90f, 0f, 0f), new Vector2(b.size.x * 0.95f, b.size.z * 0.95f), 0.1f, smoothness: 0.1f);
            }

            // soot over the lamps, burnt or not; damp blooms on the ceiling panels
            foreach (float fz in new[] { -3f, 3f, -1f, 1f })
            {
                foreach (float fx in new[] { -2.6f, 2.6f })
                {
                    if (Mathf.Abs(fz) < 2f && fx < 0)
                    {
                        continue;
                    }

                    Decal(root, $"decal_trace_soot_{r.Next(2)}", new Vector3(fx, CeilingY, cz + fz), Quaternion.Euler(-90f, Range(r, -6f, 6f), 0f),
                        new Vector2(Range(r, 2.8f, 3.6f), Range(r, 1.1f, 1.6f)), 0.1f, smoothness: 0.05f, flip: r.NextDouble() < 0.5);
                }
            }

            for (int i = 0, n = 2 + r.Next(2); i < n; i++)
            {
                float sz = Range(r, 1.2f, 2.2f);
                Decal(root, $"decal_grime_stain_{r.Next(4)}", new Vector3(Range(r, -4.5f, 4.5f), CeilingY, cz + Range(r, -4.5f, 4.5f)),
                    Quaternion.Euler(-90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz * Range(r, 0.7f, 1.1f)), 0.1f, smoothness: 0.1f);
            }

            // paper: blown into corners and along the walls, a couple dropped mid-floor
            for (int i = 0, n = 3 + r.Next(3); i < n; i++)
            {
                Vector3 p = i < 2
                    ? new Vector3(Range(r, -3f, 3f), 0f, cz + Range(r, -4f, 4f))
                    : new Vector3((r.NextDouble() < 0.5 ? -1 : 1) * Range(r, 3.8f, 5.3f), 0f, cz + Range(r, -5f, 5f));
                Decal(root, $"decal_trace_papers_{r.Next(3)}", p, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), Vector2.one * Range(r, 1.2f, 1.5f), 0.2f, smoothness: 0.1f);
            }
        }

        private static bool InSkipped(Transform t, Transform stop)
        {
            for (; t != null && t != stop; t = t.parent)
            {
                if (NoDust.Contains(t.name))
                {
                    return true;
                }
            }

            return false;
        }

        internal static void TracesCorridor(Transform corridor, float cz, float length)
        {
            var r = new System.Random(Mathf.RoundToInt(cz * 7f) + 303);
            Transform root = new GameObject("Traces").transform;
            root.SetParent(corridor, false);
            float z0 = cz - length / 2f + 0.3f, z1 = cz + length / 2f - 0.3f;
            var route = new List<Vector3>();
            for (float z = z0; z < z1; z += 4f)
            {
                route.Add(new Vector3(Mathf.Sin(z * 0.23f + Range(r, 0f, 1f)) * 0.25f, 0f, z));
            }

            route.Add(new Vector3(0f, 0f, z1));
            Trail(root, route, r, 0.85f);

            for (int i = 0, n = 1 + r.Next(2); i < n; i++)
            {
                Decal(root, $"decal_trace_papers_{r.Next(3)}", new Vector3(Range(r, -0.9f, 0.9f), 0f, Range(r, z0 + 2f, z1 - 2f)),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), Vector2.one * Range(r, 1.1f, 1.4f), 0.2f, smoothness: 0.1f);
            }
        }
    }
}
