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
    internal static class ShipWear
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
        }

        /// <summary>Round cable with smooth normals, hung as a parabola between its ends.</summary>
        private static void BuildCables(Transform parent, string assetName, List<(Vector3 a, Vector3 b, float sag, float radius)> cables)
        {
            if (cables.Count == 0)
            {
                return;
            }

            const int segs = 16, sides = 7;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            foreach ((Vector3 a, Vector3 b, float sag, float radius) in cables)
            {
                Vector3 P(float u) => Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u));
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
                        v.Add(p + dir * radius);
                        n.Add(dir);
                        uv.Add(new Vector2(k / (float)sides, u));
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
            var go = new GameObject("Cables");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ShipInteriorKit.Rubber;
        }
    }
}
