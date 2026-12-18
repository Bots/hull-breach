using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Pipework that looks installed by people, not extruded: round runs that settle a little
    /// between their clamps, flanged joints, a branch dropping down the wall to a valve, and a
    /// low cable drooping between clips. Replaces the straight box conduits the kit used to lay.
    /// </summary>
    internal static partial class ShipWear
    {
        private static System.Func<float, Vector3> Span(Vector3 a, Vector3 b, float sag) =>
            u => Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u));

        private static System.Func<float, Vector3> Ring(Vector3 centre, Vector3 axis, float radius)
        {
            Vector3 x = Vector3.Cross(axis, Vector3.up).normalized;
            if (x.sqrMagnitude < 1e-4f)
            {
                x = Vector3.right;
            }

            Vector3 y = Vector3.Cross(axis, x).normalized;
            return u => centre + (Mathf.Cos(u * Mathf.PI * 2f) * x + Mathf.Sin(u * Mathf.PI * 2f) * y) * radius;
        }

        /// <summary>
        /// A run along z at a fixed x/height, clamped every `pitch` metres, sagging between clamps.
        /// Adds a flange at every other clamp and a clamp block on the wall.
        /// </summary>
        private static void PipeRun(List<(System.Func<float, Vector3> P, float radius)> tubes, List<(System.Func<float, Vector3> P, float radius)> flanges,
            List<(Vector3 c, Vector3 size, Quaternion rot, int mat)> clamps, float x, float y, float z0, float z1, float radius, float pitch,
            float sag, float wallX, System.Random r)
        {
            int spans = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / pitch));
            float step = (z1 - z0) / spans;
            for (int i = 0; i < spans; i++)
            {
                // fitted by hand: every span sits a few mm off the next
                var a = new Vector3(x + Range(r, -0.006f, 0.006f), y, z0 + i * step);
                var b = new Vector3(x + Range(r, -0.006f, 0.006f), y, z0 + (i + 1) * step);
                tubes.Add((Span(a, b, sag * Range(r, 0.6f, 1.3f)), radius));
            }

            for (int i = 0; i <= spans; i++)
            {
                float z = z0 + i * step;
                if (i % 2 == 1)
                {
                    flanges.Add((Span(new Vector3(x, y, z - 0.03f), new Vector3(x, y, z + 0.03f), 0f), radius * 1.45f));
                }

                // a strap round the pipe and a block back to the wall
                float depth = Mathf.Abs(wallX - x);
                clamps.Add((new Vector3((wallX + x) / 2f, y, z), new Vector3(depth, radius * 0.9f, 0.05f), Quaternion.identity, 0));
                clamps.Add((new Vector3(x, y, z), new Vector3(radius * 2.3f, radius * 2.3f, 0.045f), Quaternion.identity, 2));
            }
        }

        private static void BuildPipes(Transform parent, string assetName, List<(System.Func<float, Vector3> P, float radius)> tubes,
            List<(System.Func<float, Vector3> P, float radius)> flanges, List<(System.Func<float, Vector3> P, float radius)> cables,
            List<(Vector3 c, Vector3 size, Quaternion rot, int mat)> clamps)
        {
            BuildTubes(parent, $"{assetName}_Pipe", tubes, ShipInteriorKit.HullDark, "Pipes", segs: 12, sides: 10, vScale: 5f);
            BuildTubes(parent, $"{assetName}_Flange", flanges, ShipInteriorKit.Structural, "Flanges", segs: 1, sides: 10);
            if (cables.Count > 0)
            {
                BuildTubes(parent, $"{assetName}_Cable", cables, ShipInteriorKit.Rubber, "LowCable", segs: 14, sides: 6, vScale: 3f)
                    .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            BuildBoxes(parent, $"{assetName}_Clamps", clamps);
        }

        /// <summary>Pipes under the chamfer of both side walls of a room, plus a valve drop per wall where there's room.
        /// Call after the room's props exist: the drops dodge them.</summary>
        internal static void PipeRoom(Transform section, float cz, char letter, int windowSide)
        {
            const float w = ShipInteriorKit.RoomInner;
            Physics.SyncTransforms();
            var r = new System.Random(letter * 3301 + 7);
            Transform root = new GameObject("Pipework").transform;
            root.SetParent(section, false);
            var tubes = new List<(System.Func<float, Vector3> P, float radius)>();
            var flanges = new List<(System.Func<float, Vector3> P, float radius)>();
            var cables = new List<(System.Func<float, Vector3> P, float radius)>();
            var clamps = new List<(Vector3 c, Vector3 size, Quaternion rot, int mat)>();

            var signs = new List<Vector3>();
            foreach (DecalProjector p in section.GetComponentsInChildren<DecalProjector>(true))
            {
                if (p.transform.parent != null && p.transform.parent.name == "Botsone")
                {
                    signs.Add(p.transform.position);
                }
            }

            foreach (int s in new[] { -1, 1 })
            {
                float wall = s * w;
                PipeRun(tubes, flanges, clamps, s * (w - 0.2f), 2.62f, cz - w - 0.3f, cz + w + 0.3f, 0.065f, 2f, 0.018f, wall, r);
                PipeRun(tubes, flanges, clamps, s * (w - 0.4f), 2.72f, cz - w - 0.3f, cz + w + 0.3f, 0.085f, 2f, 0.012f, wall, r);

                // low cable clipped every 1.5m, drooping between clips
                for (float z = cz - w - 0.3f; z < cz + w + 0.2f; z += 1.5f)
                {
                    float z2 = Mathf.Min(z + 1.5f, cz + w + 0.3f); // ends run into the end walls: no open tube ends
                    cables.Add((Span(new Vector3(s * (w - 0.1f), 0.52f, z), new Vector3(s * (w - 0.1f), 0.52f, z2), Range(r, 0.025f, 0.06f)), 0.04f));
                    clamps.Add((new Vector3(s * (w - 0.06f), 0.55f, z), new Vector3(0.12f, 0.05f, 0.06f), Quaternion.identity, 2));
                }

                // a branch off the lower pipe down to a valve on the wall
                foreach (float along in new[] { Range(r, -4.5f, -1.5f), Range(r, 1.5f, 4.5f) })
                {
                    float zd = cz + along;
                    if (s == windowSide && along > -4.6f && along < 0.6f)
                    {
                        continue; // window bay
                    }

                    if (signs.Exists(p => Mathf.Sign(p.x) == s && Mathf.Abs(p.x) > w - 0.5f && Mathf.Abs(p.z - zd) < 1.2f))
                    {
                        continue;
                    }

                    if (Occupied(section, new Bounds(new Vector3(s * (w - 0.25f), 1.55f, zd), new Vector3(0.45f, 1.9f, 0.6f))))
                    {
                        continue;
                    }

                    BuildDrop(root, $"Pipe_Drop_{letter}_{(s > 0 ? 'E' : 'W')}", s * (w - 0.2f), wall, zd, r);
                    break; // one per wall
                }
            }

            BuildPipes(root, $"Pipes_Room_{letter}", tubes, flanges, cables, clamps);
        }

        /// <summary>A tee off the run, down the wall into a valve body with a handwheel.</summary>
        private static void BuildDrop(Transform root, string name, float x, float wallX, float z, System.Random r)
        {
            int s = (int)Mathf.Sign(wallX);
            var go = new GameObject("ValveDrop").transform;
            go.SetParent(root, false);
            var pipe = new List<(System.Func<float, Vector3> P, float radius)>();
            var rings = new List<(System.Func<float, Vector3> P, float radius)>();
            var boxes = new List<(Vector3 c, Vector3 size, Quaternion rot, int mat)>();

            const float top = 2.62f, valveY = 0.95f;
            // a slight dog-leg on the way down so it isn't ruler straight
            float kink = Range(r, -0.04f, 0.04f);
            pipe.Add((u => new Vector3(x, Mathf.Lerp(top, valveY + 0.2f, u), z + kink * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.4f) * 3f))), 0.05f));
            rings.Add((Span(new Vector3(x, top - 0.1f, z), new Vector3(x, top - 0.16f, z), 0f), 0.072f));
            rings.Add((Span(new Vector3(x, valveY + 0.26f, z + kink), new Vector3(x, valveY + 0.2f, z + kink), 0f), 0.072f));

            // valve body, bonnet, and a strap to the wall
            boxes.Add((new Vector3(x, valveY, z + kink), new Vector3(0.2f, 0.24f, 0.22f), Quaternion.identity, 2));
            boxes.Add((new Vector3(x - s * 0.14f, valveY, z + kink), new Vector3(0.1f, 0.08f, 0.08f), Quaternion.identity, 0));
            boxes.Add((new Vector3((x + wallX) / 2f, 1.8f, z + kink * 0.5f), new Vector3(Mathf.Abs(wallX - x), 0.04f, 0.05f), Quaternion.identity, 0));

            // handwheel facing into the room, a few degrees off true
            Vector3 hub = new(x - s * 0.21f, valveY, z + kink);
            Vector3 axis = Quaternion.Euler(Range(r, -8f, 8f), Range(r, -8f, 8f), 0f) * new Vector3(-s, 0f, 0f);
            var wheel = new List<(System.Func<float, Vector3> P, float radius)> { (Ring(hub, axis, 0.12f), 0.012f) };
            float spin = Range(r, 0f, 1f);
            for (int i = 0; i < 3; i++)
            {
                System.Func<float, Vector3> rim = Ring(hub, axis, 0.12f);
                Vector3 end = rim(spin + i / 3f);
                wheel.Add((Span(hub, end, 0f), 0.008f));
            }

            BuildTubes(go, $"{name}_Pipe", pipe, ShipInteriorKit.HullDark, "Pipe", segs: 12, sides: 10, vScale: 4f);
            BuildTubes(go, $"{name}_Flange", rings, ShipInteriorKit.Structural, "Flanges", segs: 1, sides: 10);
            BuildTubes(go, $"{name}_Wheel", wheel, ShipInteriorKit.Paint(new Color(0.55f, 0.12f, 0.08f)), "Handwheel", segs: 24, sides: 6);
            BuildBoxes(go, $"{name}_Body", boxes);

            // Most valves weep: a wet run down the wall from the gland, a glossy pool under it,
            // and a slow drip you can watch fall.
            if (r.NextDouble() < 0.75)
            {
                char wall = s > 0 ? 'E' : 'W';
                Decal(go, $"decal_grime_damp_{r.Next(4)}", new Vector3(wallX, valveY / 2f, z + kink), Into(wall), new Vector2(0.45f, valveY + 0.1f), 0.4f, smoothness: 0.8f);
                // rust carried down the paint from the gland
                Decal(go, $"decal_grime_rust_{r.Next(4)}", new Vector3(wallX, valveY - 0.1f - 0.45f, z + kink), Into(wall), new Vector2(0.35f, 0.9f), 0.4f, smoothness: 0.5f);
                float sz = Range(r, 0.9f, 1.4f);
                Decal(go, $"decal_grime_puddle_{r.Next(2)}", new Vector3(x - s * 0.25f, 0f, z + kink), Quaternion.Euler(90f, Range(r, 0f, 360f), 0f),
                    new Vector2(sz, sz * Range(r, 0.6f, 0.9f)), 0.3f, smoothness: 0.95f);
                Drips(go, new Vector3(x - s * 0.02f, valveY - 0.13f, z + kink), Range(r, 0.5f, 1.1f));
            }
        }

        /// <summary>Water drops falling from a point, one every so often.</summary>
        private static void Drips(Transform parent, Vector3 from, float perSecond)
        {
            var go = new GameObject("Drips");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(from, Quaternion.identity);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = 0.5f;
            main.startSpeed = 0f;
            main.startSize = 0.012f;
            main.gravityModifier = 1f;
            main.maxParticles = 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            // a drop swells for a while, then lets go: bursts at an uneven beat, not a steady stream
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 1, 0, 1f / perSecond) });
            var shape = ps.shape;
            shape.enabled = false;
            // die on the deck instead of falling through it
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.Planes;
            var floor = new GameObject("DeckPlane").transform;
            floor.SetParent(go.transform, false);
            floor.position = new Vector3(from.x, 0.01f, from.z);
            collision.SetPlane(0, floor);
            collision.lifetimeLoss = 1f;
            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = MoteMaterial();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = 0.025f;
            rend.lengthScale = 1f;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        /// <summary>Corridor conduits: a pipe and a cable low on both walls, sagging between clips.</summary>
        internal static void PipeCorridor(Transform corridor, string name, float cz, float length, float half)
        {
            var r = new System.Random(Mathf.RoundToInt(cz * 17f) + 11);
            Transform root = new GameObject("Pipework").transform;
            root.SetParent(corridor, false);
            var tubes = new List<(System.Func<float, Vector3> P, float radius)>();
            var flanges = new List<(System.Func<float, Vector3> P, float radius)>();
            var cables = new List<(System.Func<float, Vector3> P, float radius)>();
            var clamps = new List<(Vector3 c, Vector3 size, Quaternion rot, int mat)>();
            float z0 = cz - length / 2f, z1 = cz + length / 2f;
            foreach (int s in new[] { -1, 1 })
            {
                PipeRun(tubes, flanges, clamps, s * (half - 0.09f), 0.42f, z0 - 0.25f, z1 + 0.25f, 0.05f, 2f, 0.012f, s * half, r);
                for (float z = z0 - 0.25f; z < z1 + 0.15f; z += 2f)
                {
                    float z2 = Mathf.Min(z + 2f, z1 + 0.25f);
                    cables.Add((Span(new Vector3(s * (half - 0.07f), 0.6f, z), new Vector3(s * (half - 0.07f), 0.6f, z2), Range(r, 0.03f, 0.07f)), 0.035f));
                }
            }

            BuildPipes(root, $"Pipes_{name}", tubes, flanges, cables, clamps);
        }
    }
}
