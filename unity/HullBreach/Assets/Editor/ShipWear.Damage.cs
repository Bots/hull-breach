using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Damage and repairs on top of the grime: panels swapped out and painted whatever was
    /// to hand, dents and scratches (normal-map decals, so they catch the light), and a ceiling
    /// panel hanging off its last fixing.
    /// </summary>
    internal static partial class ShipWear
    {
        private const string KitRoot = "Assets/Art/Generated/ShipKit";
        private const float RoomWallTop = 2.9f, RoomCeiling = 3.4f;

        private static readonly Dictionary<string, Material> ReliefCache = new();

        // Wall panel rows above the colour band (HullPanel texture: rows split at 0.62 / 1.38 / 2.0 m).
        private static readonly (float y0, float y1)[] PanelRows = { (1.38f, 2.0f), (2.0f, 2.62f) };

        private static void DamageRoom(Transform root, float cz, char letter, bool northDoor, bool southDoor, System.Random r)
        {
            const float half = ShipInteriorKit.RoomInner;

            // Replacement panels, snapped to the panel grid (1m columns on whole world metres).
            int patches = 3 + r.Next(4);
            for (int tries = 0, placed = 0; tries < 40 && placed < patches; tries++)
            {
                char wall = "NSEW"[r.Next(4)];
                bool door = (wall == 'N' && northDoor) || (wall == 'S' && southDoor);
                float lo = wall is 'N' or 'S' ? -half : cz - half, hi = wall is 'N' or 'S' ? half : cz + half;
                float col = Mathf.Floor(Range(r, lo, hi - 1f)) + 0.5f; // world coordinate of the column centre
                if (col - 0.5f < lo + 0.15f || col + 0.5f > hi - 0.15f)
                {
                    continue;
                }

                float rel = wall is 'N' or 'S' ? col : col - cz;
                // keep off doors, the sector graphic, and (E/W) the viewport and colour bay
                if (wall is 'N' or 'S' && ((door && Mathf.Abs(rel) < 2.6f) || (wall == 'N' && rel < -2.4f) || (wall == 'S' && southDoor && rel > 2.4f)))
                {
                    continue;
                }

                if (wall is 'E' or 'W' && ((rel > -4.7f && rel < 0.7f) || (wall == 'E' && rel > 1.5f && rel < 4.5f)))
                {
                    continue;
                }

                (float y0, float y1) = PanelRows[r.Next(PanelRows.Length)];
                Vector3 at = WallPoint(wall, cz, half, rel, (y0 + y1) / 2f);
                Decal(root, $"decal_patch_{r.Next(5)}", at, Into(wall), new Vector2(1f, y1 - y0), 0.3f, smoothness: 0.3f);
                placed++;
            }

            // Dents low on the walls where carts and crates hit, scratches by the doors.
            int dents = 3 + r.Next(3);
            for (int i = 0; i < dents; i++)
            {
                char wall = "NSEW"[r.Next(4)];
                float along = Range(r, -5f, 5f);
                if ((wall == 'N' && northDoor || wall == 'S' && southDoor) && Mathf.Abs(along) < 1.6f)
                {
                    continue;
                }

                float sz = Range(r, 0.35f, 0.8f);
                Relief(root, $"decal_dent_{r.Next(3)}", WallPoint(wall, cz, half, along, Range(r, 0.35f, 1.6f)), Into(wall) * Quaternion.Euler(0f, 0f, Range(r, 0f, 360f)),
                    new Vector2(sz, sz * Range(r, 0.7f, 1.1f)));
            }

            foreach ((bool door, char wall) in new[] { (northDoor, 'N'), (southDoor, 'S') })
            {
                if (!door)
                {
                    continue;
                }

                foreach (float side in new[] { -1f, 1f })
                {
                    Relief(root, $"decal_scratch_{r.Next(2)}", WallPoint(wall, cz, half, side * Range(r, 1.6f, 2.4f), Range(r, 0.5f, 0.9f)), Into(wall),
                        new Vector2(Range(r, 0.9f, 1.4f), 0.7f), albedo: true);
                }

                float z = wall == 'N' ? cz + half - 1.2f : cz - half + 1.2f;
                Relief(root, $"decal_scratch_{r.Next(2)}", new Vector3(Range(r, -0.6f, 0.6f), 0f, z), Quaternion.Euler(90f, Range(r, -20f, 20f), 0f),
                    new Vector2(2.2f, 1.6f), albedo: true);
            }

            // A ceiling panel that let go along one edge and hangs off the other.
            if (r.NextDouble() < 0.7)
            {
                float zc = cz + new[] { -3f, -1f, 1f, 3f }[r.Next(4)];
                float hingeX = Range(r, 0.05f, 0.25f);
                float a = Range(r, 35f, 58f);
                const float w = 0.9f, len = 1.55f, t = 0.02f;
                Vector3 hinge = new(hingeX, RoomCeiling - 0.03f, zc);
                Vector3 centre = hinge + new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * w / 2f, -Mathf.Sin(a * Mathf.Deg2Rad) * w / 2f, 0f);
                BuildBoxes(root, $"Hanging_Panel_{letter}", new List<(Vector3, Vector3, Quaternion, int)>
                {
                    (centre, new Vector3(w, t, len), Quaternion.Euler(0f, 0f, -a), 2),
                });
                ShipInteriorKit.Decal(root, "decal_hole_0", new Vector3(hingeX + w / 2f, RoomCeiling, zc), Quaternion.Euler(-90f, 0f, 0f),
                    new Vector2(w, len), 0.3f, null, 0.05f);
                // wiring that came down with it
                Vector3 from = new(hingeX + w * 0.7f, RoomCeiling - 0.01f, zc + Range(r, -0.5f, 0.5f));
                BuildCables(root, $"Hanging_Wires_{letter}", new List<(Vector3, Vector3, float, float)>
                {
                    (from, from + new Vector3(Range(r, -0.2f, 0.2f), -Range(r, 0.45f, 0.7f), Range(r, -0.2f, 0.2f)), 0.1f, 0.012f),
                    (from + Vector3.forward * 0.08f, from + new Vector3(Range(r, -0.2f, 0.2f), -Range(r, 0.3f, 0.55f), Range(r, -0.2f, 0.2f)), 0.08f, 0.009f),
                });
            }
        }

        private static void DamageCorridor(Transform root, string name, float z0, float z1, float half, float wallTop, System.Random r)
        {
            int patches = 2 + r.Next(3);
            for (int i = 0; i < patches; i++)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float col = Mathf.Floor(Range(r, z0 + 2f, z1 - 3f)) + 0.5f;
                float y0 = 1.38f, y1 = wallTop;
                Decal(root, $"decal_patch_{r.Next(5)}", new Vector3(wall == 'E' ? half : -half, (y0 + y1) / 2f, col), Into(wall), new Vector2(1f, y1 - y0), 0.3f, smoothness: 0.3f);
            }

            int dents = Mathf.RoundToInt((z1 - z0) / 6f);
            for (int i = 0; i < dents; i++)
            {
                char wall = r.Next(2) == 0 ? 'E' : 'W';
                float sz = Range(r, 0.3f, 0.6f);
                Relief(root, $"decal_dent_{r.Next(3)}", new Vector3(wall == 'E' ? half : -half, Range(r, 0.3f, 1.4f), Range(r, z0 + 1f, z1 - 1f)),
                    Into(wall) * Quaternion.Euler(0f, 0f, Range(r, 0f, 360f)), new Vector2(sz, sz));
            }

        }

        /// <summary>A decal that bends the surface normal (dents, scratches), optionally tinting it too.</summary>
        private static void Relief(Transform parent, string tex, Vector3 pos, Quaternion rot, Vector2 size, bool albedo = false)
        {
            string key = tex + (albedo ? "_a" : "");
            if (!ReliefCache.TryGetValue(key, out Material m) || m == null)
            {
                var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{tex}.png");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{tex}_Normal.png");
                if (baseMap == null || normal == null)
                {
                    return;
                }

                m = new Material(Shader.Find("HDRP/Decal")) { name = "DecalRelief_" + key };
                m.SetTexture("_BaseColorMap", baseMap);
                m.SetTexture("_NormalMap", normal);
                m.SetColor("_BaseColor", albedo ? new Color(1f, 1f, 1f, 0.6f) : Color.white);
                m.SetFloat("_AffectAlbedo", albedo ? 1f : 0f);
                m.SetFloat("_AffectNormal", 1f);
                m.SetFloat("_AffectSmoothness", 0f);
                m.SetFloat("_NormalBlendSrc", 0f); // opacity from the base map's alpha
                m.SetFloat("_DecalBlend", 1f);
                HDMaterial.ValidateMaterial(m);
                string path = $"{KitRoot}/Materials/{m.name}.mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(m, existing);
                    m = existing;
                }
                else
                {
                    AssetDatabase.CreateAsset(m, path);
                }

                ReliefCache[key] = m;
            }

            var go = new GameObject("Relief_" + tex);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var p = go.AddComponent<DecalProjector>();
            p.material = m;
            p.size = new Vector3(size.x, size.y, 0.3f);
            p.pivot = Vector3.zero;
            p.drawDistance = 20f;
            p.fadeScale = 0.8f;
        }
    }
}
