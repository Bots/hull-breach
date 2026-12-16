using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Wear and tear over the clean kit, so the ship looks used instead of fresh
    /// off the printer: dirt tide-marks at the foot of the walls, rust and damp
    /// running down from seams, stains and puddles on the deck, a worn path between
    /// the doors, and cable sagging between the ribs. Seeded per space, so a
    /// rebuild comes out the same, but no two rooms get the same layout.
    /// Decal art comes from tools/generate_textures.py (grime job).
    /// </summary>
    internal static partial class ShipWear
    {
        private const string MeshDir = "Assets/Art/Generated/ShipKit/Meshes";

        private static float Range(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        // Decal projectors look along +Z into the surface they paint.
        private static Quaternion Into(char wall) => wall switch
        {
            'N' => Quaternion.identity,
            'S' => Quaternion.Euler(0f, 180f, 0f),
            'E' => Quaternion.Euler(0f, 90f, 0f),
            _ => Quaternion.Euler(0f, -90f, 0f),
        };

        // `along` is x for the N/S walls and a z offset for E/W.
        private static Vector3 WallPoint(char wall, float cz, float half, float along, float y) => wall switch
        {
            'N' => new Vector3(along, y, cz + half),
            'S' => new Vector3(along, y, cz - half),
            'E' => new Vector3(half, y, cz + along),
            _ => new Vector3(-half, y, cz + along),
        };

        private static void Decal(Transform parent, string tex, Vector3 pos, Quaternion rot, Vector2 size, float depth = 0.4f, float smoothness = 0.15f, bool flip = false,
            bool upsideDown = false)
        {
            DecalProjector p = ShipInteriorKit.Decal(parent, tex, pos, rot, size, depth, null, smoothness);
            if (p != null)
            {
                p.drawDistance = 25f; // grime is detail: no need to draw it two rooms away
                p.fadeScale = 0.8f;
            }

            if (p != null && (flip || upsideDown))
            {
                p.uvScale = new Vector2(flip ? -1f : 1f, upsideDown ? -1f : 1f);
                p.uvBias = new Vector2(flip ? 1f : 0f, upsideDown ? 1f : 0f);
            }
        }

        private static string Streak(System.Random r) => r.NextDouble() < 0.5 ? $"decal_grime_rust_{r.Next(4)}" : $"decal_grime_damp_{r.Next(4)}";

        private static string Stain(System.Random r)
        {
            double d = r.NextDouble();
            return d < 0.12 ? "decal_grime_oil_0" : d < 0.2 ? "decal_grime_coolant_0" : $"decal_grime_stain_{r.Next(4)}";
        }

        internal static void WeatherRoom(Transform room, float cz, char letter, bool northDoor, bool southDoor, float doorHalf)
        {
            const float half = ShipInteriorKit.RoomInner;
            var r = new System.Random(letter * 7919 + 17);
            var root = new GameObject("Wear").transform;
            root.SetParent(room, false);

            // Dirt tide along the foot of every wall, broken into uneven runs.
            foreach (char wall in "NSEW")
            {
                bool door = (wall == 'N' && northDoor) || (wall == 'S' && southDoor);
                foreach (float slot in new[] { -3.9f, 0f, 3.9f })
                {
                    if ((door && Mathf.Abs(slot) < 1f) || r.NextDouble() < 0.15)
                    {
                        continue;
                    }

                    float along = slot + Range(r, -0.4f, 0.4f);
                    float len = Range(r, 3f, 4.3f);
                    float lo = Mathf.Max(along - len / 2f, -half + 0.15f), hi = Mathf.Min(along + len / 2f, half - 0.15f);
                    if (door)
                    {
                        // keep clear of the door reveal
                        if (along < 0f) hi = Mathf.Min(hi, -doorHalf - 0.3f);
                        else lo = Mathf.Max(lo, doorHalf + 0.3f);
                    }

                    float h = Range(r, 0.6f, 1.1f);
                    Decal(root, $"decal_grime_wallbase_{r.Next(3)}", WallPoint(wall, cz, half, (lo + hi) / 2f, h / 2f), Into(wall),
                        new Vector2(hi - lo, h), flip: r.Next(2) == 0);

                    // and soot hanging down from the overhead, where warm air and smoke collect
                    float top = wall is 'E' or 'W' ? 2.6f : 2.9f;
                    float sh = Range(r, 0.5f, 0.9f);
                    Decal(root, $"decal_grime_wallbase_{r.Next(3)}", WallPoint(wall, cz, half, along + Range(r, -0.5f, 0.5f), top - sh / 2f + 0.05f), Into(wall),
                        new Vector2(Mathf.Min(len * 1.1f, 4.5f), sh), flip: r.Next(2) == 0, upsideDown: true);
                }
            }

            // Uneven discolouration across the upper panels, so the 2m panel repeat stops reading as a print.
            foreach (char wall in "NSEW")
            {
                int washes = 1 + r.Next(3);
                for (int i = 0; i < washes; i++)
                {
                    float along = Range(r, -4.4f, 4.4f);
                    float wd = Range(r, 2f, 3.6f), ht = Range(r, 1.2f, 1.9f);
                    float top = wall is 'E' or 'W' ? 2.6f : 2.9f;
                    Decal(root, $"decal_grime_wash_{r.Next(3)}", WallPoint(wall, cz, half, along, Range(r, 1.1f + ht / 2f, top - ht / 2f + 0.3f)), Into(wall),
                        new Vector2(wd, ht), flip: r.Next(2) == 0);
                }
            }

            // Leaks: stains running down from the overhead, where seams and conduit clamps weep.
            int leaks = 3 + r.Next(3);
            for (int i = 0; i < leaks; i++)
            {
                char wall = "NSEW"[r.Next(4)];
                bool door = (wall == 'N' && northDoor) || (wall == 'S' && southDoor);
                float along = Range(r, -5.2f, 5.2f);
                if (door && Mathf.Abs(along) < doorHalf + 0.5f)
                {
                    along = Mathf.Sign(along + 0.01f) * (doorHalf + Range(r, 0.6f, 3f));
                }

                float s = Range(r, 0.7f, 1.3f);
                Vector2 size = new(0.5f * s * Range(r, 0.8f, 1.5f), 2f * s);
                float top = wall is 'E' or 'W' ? 2.55f : 2.85f;
                Decal(root, Streak(r), WallPoint(wall, cz, half, along, top - size.y / 2f), Into(wall), size);
            }

            // Deck: ground-in dirt, the odd spill.
            int stains = 4 + r.Next(4);
            for (int i = 0; i < stains; i++)
            {
                float sz = Range(r, 0.9f, 2.6f);
                Vector3 pos = new(Range(r, -5f, 5f), 0f, cz + Range(r, -5f, 5f));
                Decal(root, Stain(r), pos, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz * Range(r, 0.7f, 1.2f)), 0.3f);
            }

            // Standing water where a leak reaches the deck: glossy, so it catches the lights.
            int puddles = 1 + r.Next(2);
            for (int i = 0; i < puddles; i++)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float along = Range(r, -4.5f, 4.5f);
                Vector3 foot = WallPoint(wall, cz, half - 1.1f, along, 0f);
                float sz = Range(r, 1.2f, 2.2f);
                Decal(root, $"decal_grime_puddle_{r.Next(2)}", foot, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz * 0.8f), 0.3f, smoothness: 0.95f);
                Decal(root, $"decal_grime_damp_{r.Next(4)}", WallPoint(wall, cz, half, along, 1.55f), Into(wall), new Vector2(0.6f, 2.2f));
            }

            if (letter == 'D' || r.NextDouble() < 0.35)
            {
                float sz = Range(r, 1.2f, 2f);
                Decal(root, "decal_grime_scorch_0", new Vector3(Range(r, -4f, 4f), 0f, cz + Range(r, -4f, 4f)),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz), 0.3f, smoothness: 0.05f);
            }

            // Paint worn back toward bare metal by boots, door to door.
            if (northDoor || southDoor)
            {
                float z0 = southDoor ? cz - half : cz - 1f, z1 = northDoor ? cz + half : cz + 1f;
                Decal(root, "decal_grime_wear_0", new Vector3(Range(r, -0.3f, 0.3f), 0f, (z0 + z1) / 2f),
                    Quaternion.Euler(90f, Range(r, -3f, 3f), 0f), new Vector2(2.6f, z1 - z0), 0.3f, smoothness: 0.5f);
            }

            // Cable slung between the ribs under the chamfer, and the odd loose end hanging from the overhead.
            var cables = new List<(Vector3 a, Vector3 b, float sag, float radius)>();
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = -3; i < 3; i++)
                {
                    if (r.NextDouble() < 0.4)
                    {
                        continue;
                    }

                    float x = side * (half - Range(r, 0.42f, 0.55f));
                    Vector3 a = new(x, 2.8f, cz + i * 2f), b = new(x + side * Range(r, -0.08f, 0.08f), 2.8f, cz + (i + 1) * 2f);
                    int n = 1 + r.Next(3);
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 off = new(side * -0.06f * k, 0f, 0f);
                        cables.Add((a + off, b + off, Range(r, 0.12f, 0.5f), Range(r, 0.018f, 0.032f)));
                    }
                }
            }

            if (r.NextDouble() < 0.7)
            {
                float x = r.Next(2) == 0 ? Range(r, 0.4f, 3.4f) : Range(r, -3.4f, -2f); // clear of the duct run
                Vector3 a = new(x, 3.1f, cz + Range(r, -4.5f, 4.5f));
                Vector3 b = a + new Vector3(Range(r, -0.35f, 0.35f), -Range(r, 0.5f, 0.85f), Range(r, -0.35f, 0.35f));
                cables.Add((a, b, 0.12f, 0.025f));
            }

            BuildCables(root, $"Cables_Room_{letter}", cables);
            DamageRoom(root, cz, letter, northDoor, southDoor, r);
            PaintRoom(root, cz, letter, northDoor, southDoor, doorHalf);
        }

        internal static void WeatherCorridor(Transform corridor, string name, float cz, float length, float half, float wallTop, float ceiling)
        {
            int seed = 31;
            foreach (char c in name)
            {
                seed = seed * 131 + c;
            }

            var r = new System.Random(seed);
            var root = new GameObject("Wear").transform;
            root.SetParent(corridor, false);
            float z0 = cz - length / 2f, z1 = cz + length / 2f;

            // Tide-marks along both walls, in uneven runs with gaps.
            foreach (char wall in "EW")
            {
                float z = z0 + Range(r, 0.5f, 2f);
                while (z < z1 - 1.5f)
                {
                    float len = Mathf.Min(Range(r, 2.5f, 4.5f), z1 - 0.5f - z);
                    float h = Range(r, 0.5f, 0.95f);
                    Decal(root, $"decal_grime_wallbase_{r.Next(3)}", new Vector3(wall == 'E' ? half : -half, h / 2f, z + len / 2f), Into(wall),
                        new Vector2(len, h), flip: r.Next(2) == 0);
                    float sh = Range(r, 0.45f, 0.8f);
                    Decal(root, $"decal_grime_wallbase_{r.Next(3)}", new Vector3(wall == 'E' ? half : -half, wallTop - sh / 2f + 0.05f, z + len / 2f + Range(r, -0.5f, 0.5f)), Into(wall),
                        new Vector2(len * 1.1f, sh), flip: r.Next(2) == 0, upsideDown: true);
                    z += len + Range(r, 0.3f, 3f);
                }
            }

            for (int i = 0; i < Mathf.RoundToInt(length / 2.2f); i++)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float wd = Range(r, 1.8f, 3.2f), ht = Range(r, 0.9f, 1.3f);
                Decal(root, $"decal_grime_wash_{r.Next(3)}", new Vector3(wall == 'E' ? half : -half, Range(r, 0.9f, wallTop - ht / 2f), Range(r, z0 + 1f, z1 - 1f)), Into(wall),
                    new Vector2(wd, ht), flip: r.Next(2) == 0);
            }

            int leaks = Mathf.RoundToInt(length / 5f);
            for (int i = 0; i < leaks; i++)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float s = Range(r, 0.6f, 1f);
                Vector2 size = new(0.45f * s * Range(r, 0.8f, 1.4f), 1.7f * s);
                Decal(root, Streak(r), new Vector3(wall == 'E' ? half : -half, wallTop - 0.05f - size.y / 2f, Range(r, z0 + 1f, z1 - 1f)), Into(wall), size);
            }

            int stains = Mathf.RoundToInt(length / 4f);
            for (int i = 0; i < stains; i++)
            {
                float sz = Range(r, 0.6f, 1.6f);
                Decal(root, Stain(r), new Vector3(Range(r, -0.9f, 0.9f), 0f, Range(r, z0 + 0.8f, z1 - 0.8f)),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz * Range(r, 0.7f, 1.2f)), 0.3f);
            }

            if (r.NextDouble() < 0.6)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float z = Range(r, z0 + 2f, z1 - 2f);
                Decal(root, $"decal_grime_puddle_{r.Next(2)}", new Vector3(wall == 'E' ? half - 0.5f : -half + 0.5f, 0f, z),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(1.1f, 0.9f), 0.3f, smoothness: 0.95f);
            }

            // Cable runs looped between the frames along the upper chamfer.
            var cables = new List<(Vector3 a, Vector3 b, float sag, float radius)>();
            foreach (float side in new[] { -1f, 1f })
            {
                for (float z = z0 + 2f; z < z1 - 2.5f; z += 2f)
                {
                    if (r.NextDouble() < 0.35)
                    {
                        continue;
                    }

                    Vector3 a = new(side * 0.86f, ceiling - 0.26f, z), b = new(side * 0.86f, ceiling - 0.26f, z + 2f);
                    int n = 1 + r.Next(2);
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 off = new(side * -0.04f * k, -0.03f * k, 0f);
                        cables.Add((a + off, b + off, Range(r, 0.06f, 0.22f), Range(r, 0.015f, 0.026f)));
                    }
                }
            }

            BuildCables(root, $"Cables_{name}", cables);
            DamageCorridor(root, name, z0, z1, half, wallTop, r);
            PaintCorridor(root, z0, z1, half);
        }

        /// <summary>
        /// Loose junk on the deck: plates and fasteners that shook loose, a wall panel pulled off
        /// and leant against the wall, a cable trailing across the floor. Runs after the room is
        /// dressed so it can stay clear of every collider, and out of the puzzle area in the
        /// middle of the room and the door lanes (puzzles spawn at runtime). Visual only: no colliders.
        /// </summary>
        internal static void ScatterDebris(Transform section, float cz, char letter, bool northDoor, bool southDoor, float centreHalfZ)
        {
            const float half = ShipInteriorKit.RoomInner;
            Physics.SyncTransforms();
            var r = new System.Random(letter * 4099 + 3);
            var root = new GameObject("Debris").transform;
            root.SetParent(section, false);
            var boxes = new List<(Vector3 c, Vector3 size, Quaternion rot, int mat)>();

            bool Clear(Vector3 c, Vector3 size, Quaternion rot)
            {
                float ax = Mathf.Abs(c.x), az = Mathf.Abs(c.z - cz);
                if ((ax < 3.8f && az < centreHalfZ + 0.3f) || ax > half - 0.1f || az > half - 0.1f)
                {
                    return false;
                }

                if (ax < 2.3f && az > half - 2.2f && ((c.z > cz && northDoor) || (c.z < cz && southDoor)))
                {
                    return false;
                }

                // Test from just above the deck so the floor itself never counts.
                Vector3 ext = new(size.x / 2f + 0.06f, Mathf.Max(size.y, 0.3f) / 2f, size.z / 2f + 0.06f);
                foreach (Collider col in Physics.OverlapBox(new Vector3(c.x, 0.06f + ext.y, c.z), ext, rot))
                {
                    if (!col.isTrigger)
                    {
                        return false;
                    }
                }

                return true;
            }

            Vector3 NearWall(char wall, float along, float dist) => wall switch
            {
                'N' => new Vector3(along, 0f, cz + half - dist),
                'S' => new Vector3(along, 0f, cz - half + dist),
                'E' => new Vector3(half - dist, 0f, cz + along),
                _ => new Vector3(-half + dist, 0f, cz + along),
            };

            // Clusters of shaken-loose plates and fasteners.
            int clusters = 2 + r.Next(3);
            for (int c = 0; c < clusters; c++)
            {
                char wall = "NSEW"[r.Next(4)];
                Vector3 centre = NearWall(wall, Range(r, -5f, 5f), Range(r, 0.4f, 1.6f));
                int items = 3 + r.Next(5);
                for (int i = 0; i < items; i++)
                {
                    bool bolt = r.NextDouble() < 0.4;
                    Vector3 size = bolt
                        ? new Vector3(Range(r, 0.02f, 0.04f), Range(r, 0.02f, 0.035f), Range(r, 0.05f, 0.09f))
                        : new Vector3(Range(r, 0.12f, 0.5f), Range(r, 0.008f, 0.02f), Range(r, 0.08f, 0.35f));
                    Vector3 pos = centre + new Vector3(Range(r, -0.7f, 0.7f), size.y / 2f + 0.002f, Range(r, -0.7f, 0.7f));
                    Quaternion rot = Quaternion.Euler(Range(r, -3f, 3f), Range(r, 0f, 360f), Range(r, -3f, 3f));
                    if (Clear(pos, size, rot))
                    {
                        boxes.Add((pos, size, rot, bolt ? 0 : r.Next(3)));
                    }
                }
            }

            // A wall panel that came away, leant against the wall it came off.
            for (int tries = 0; tries < 8 && r.NextDouble() < 0.85; tries++)
            {
                char wall = "NSEW"[r.Next(4)];
                Vector3 n = wall switch { 'N' => Vector3.back, 'S' => Vector3.forward, 'E' => Vector3.left, _ => Vector3.right };
                float h = Range(r, 1.0f, 1.3f), w = Range(r, 0.8f, 1.0f), t = 0.025f;
                float lean = Range(r, 12f, 22f);
                float foot = h * Mathf.Sin(lean * Mathf.Deg2Rad);
                Vector3 baseAt = NearWall(wall, Range(r, -4.8f, 4.8f), 0.06f);
                Vector3 centre = baseAt + n * (foot / 2f + t) + Vector3.up * (h * Mathf.Cos(lean * Mathf.Deg2Rad) / 2f);
                Quaternion rot = Quaternion.LookRotation(-n) * Quaternion.Euler(lean, 0f, 0f);
                Vector3 testAt = baseAt + n * (foot / 2f + 0.2f);
                if (Clear(testAt, new Vector3(w, 0.6f, foot), Quaternion.LookRotation(-n)))
                {
                    boxes.Add((centre, new Vector3(w, h, t), rot, 1));
                    // the dark bay it came out of
                    ShipInteriorKit.Decal(root, "decal_grime_oil_0", baseAt - n * 0.06f + Vector3.up * Range(r, 1.4f, 1.8f), Into(wall), new Vector2(w * 0.9f, h * 0.7f), 0.4f, null, 0.1f);
                    break;
                }
            }

            BuildBoxes(root, $"Debris_Room_{letter}", boxes);

            // A cable trailing across the deck from the wall.
            var tubes = new List<(System.Func<float, Vector3> P, float radius)>();
            for (int tries = 0; tries < 6; tries++)
            {
                char wall = "EW"[r.Next(2)];
                Vector3 start = NearWall(wall, Range(r, -4.5f, 4.5f), 0.15f);
                Vector3 dir = wall == 'E' ? Vector3.left : Vector3.right;
                dir = Quaternion.Euler(0f, Range(r, -35f, 35f), 0f) * dir;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                float len = Range(r, 1.2f, 2.2f), amp = Range(r, 0.1f, 0.3f), waves = Range(r, 0.8f, 1.8f), rad = Range(r, 0.014f, 0.022f);
                Vector3 P(float u) => start + dir * (len * u) + side * (Mathf.Sin(u * Mathf.PI * waves) * amp) + Vector3.up * rad;
                bool ok = true;
                for (float u = 0.2f; u <= 1f && ok; u += 0.2f)
                {
                    ok = Clear(P(u), new Vector3(0.1f, 0.05f, 0.1f), Quaternion.identity);
                }

                if (ok)
                {
                    tubes.Add((P, rad));
                    break;
                }
            }

            BuildTubes(root, $"Debris_Cable_{letter}", tubes);
        }

        private static void BuildBoxes(Transform parent, string assetName, List<(Vector3 c, Vector3 size, Quaternion rot, int mat)> boxes)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            Material[] mats = { ShipInteriorKit.Structural, ShipInteriorKit.Hull, ShipInteriorKit.HullDark };
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>[] { new(), new(), new() };
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach ((Vector3 c, Vector3 size, Quaternion rot, int mat) in boxes)
            {
                foreach (Vector3 fn in normals)
                {
                    // two axes spanning the face, ordered so the winding faces outward
                    Vector3 a1 = Mathf.Abs(fn.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 a2 = Vector3.Cross(fn, a1);
                    Vector3 S(Vector3 d) => Vector3.Scale(d, size * 0.5f);
                    int start = v.Count;
                    Vector3[] corners = { S(fn - a1 - a2), S(fn + a1 - a2), S(fn + a1 + a2), S(fn - a1 + a2) };
                    foreach (Vector3 k in corners)
                    {
                        Vector3 world = c + rot * k;
                        v.Add(world);
                        n.Add(rot * fn);
                        uv.Add(new Vector2(Vector3.Dot(world, rot * a1), Vector3.Dot(world, rot * a2)));
                    }

                    // a1 x a2 = fn, so (k0,k1,k2) has its cross product pointing out of the face
                    tris[mat].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                }
            }

            var mesh = new Mesh { name = assetName };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                mesh.SetTriangles(tris[i], i);
            }

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            string path = $"{MeshDir}/{assetName}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("Debris");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        }

        /// <summary>Round cable with smooth normals, hung as a parabola between its ends.</summary>
        private static void BuildCables(Transform parent, string assetName, List<(Vector3 a, Vector3 b, float sag, float radius)> cables)
        {
            var curves = new List<(System.Func<float, Vector3> P, float radius)>();
            foreach ((Vector3 a, Vector3 b, float sag, float radius) in cables)
            {
                curves.Add((u => Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u)), radius));
            }

            BuildTubes(parent, assetName, curves);
        }

        /// <summary>Round tubes with smooth normals along arbitrary curves (u in 0..1).</summary>
        private static GameObject BuildTubes(Transform parent, string assetName, List<(System.Func<float, Vector3> P, float radius)> curves,
            Material material = null, string objectName = "Cables", int segs = 16, int sides = 7, float tip = 1f, float vScale = 1f)
        {
            if (curves.Count == 0)
            {
                return null;
            }

            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            foreach ((System.Func<float, Vector3> P, float radius) in curves)
            {
                int start = v.Count;
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    Vector3 p = P(u);
                    Vector3 tan = (P(Mathf.Min(u + 0.01f, 1f)) - P(Mathf.Max(u - 0.01f, 0f))).normalized;
                    Vector3 side = Vector3.Cross(tan, Vector3.up);
                    if (side.sqrMagnitude < 1e-4f)
                    {
                        side = Vector3.Cross(tan, Vector3.right);
                    }

                    side.Normalize();
                    Vector3 up = Vector3.Cross(side, tan);
                    for (int k = 0; k < sides; k++)
                    {
                        float ang = k * Mathf.PI * 2f / sides;
                        Vector3 dir = Mathf.Cos(ang) * side + Mathf.Sin(ang) * up;
                        v.Add(p + dir * radius * Mathf.Lerp(1f, tip, u));
                        n.Add(dir);
                        uv.Add(new Vector2(k / (float)sides, u * vScale));
                    }
                }

                for (int i = 0; i < segs; i++)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        int a0 = start + i * sides + k, a1 = start + i * sides + (k + 1) % sides;
                        int b0 = a0 + sides, b1 = a1 + sides;
                        t.Add(a0); t.Add(b0); t.Add(a1);
                        t.Add(a1); t.Add(b0); t.Add(b1);
                    }
                }
            }

            var mesh = new Mesh { name = assetName };
            if (v.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            string path = $"{MeshDir}/{assetName}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material != null ? material : ShipInteriorKit.Rubber;
            return go;
        }
    }
}
