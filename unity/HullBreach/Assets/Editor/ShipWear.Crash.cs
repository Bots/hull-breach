using System.Collections.Generic;
using System.IO;
using HullBreach.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Dressing for the crashed-on-a-planet variant (see ShipCondition): standing water at the low
    /// side of the list, moss up the walls, roots hanging through the ceiling seams, and in a couple
    /// of rooms a tear in the hull with earth and rock shoved in through it. All of it hangs under a
    /// ShipVariantRoot that is inactive in the saved scene, so a space run never draws any of it.
    /// </summary>
    internal static partial class ShipWear
    {
        private const string ScanRoot = "Assets/Art/ThirdParty/PolyHaven/Textures";

        // The ship came down listing to port (west), so water runs to the west walls.
        private const int LowSide = -1;

        private static Material _water, _vine, _dirt, _planet;

        internal static Transform VariantRoot(Transform parent, string name, ShipVariantRoot.Variant variant)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<ShipVariantRoot>();
            var so = new SerializedObject(v);
            so.FindProperty("_variant").enumValueIndex = (int)variant;
            so.ApplyModifiedPropertiesWithoutUndo();
            go.SetActive(variant == ShipVariantRoot.Variant.Space);
            return go.transform;
        }

        /// <summary>Scene-wide pieces of the crash: the damp air.</summary>
        internal static void CrashScene(Transform layout)
        {
            _breaches = 0;
            Transform root = VariantRoot(layout, "Crashed_Atmosphere", ShipVariantRoot.Variant.Crashed);
            root.gameObject.AddComponent<CrashAtmosphere>();
        }

        // ---------------------------------------------------------------- materials

        private static void Import(string path, bool normal = false, bool readable = false, bool linear = false)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
            {
                return;
            }

            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool srgb = !linear && !normal;
            if (ti.textureType == type && ti.isReadable == readable && ti.sRGBTexture == srgb)
            {
                return;
            }

            ti.textureType = type;
            ti.isReadable = readable;
            ti.sRGBTexture = srgb;
            ti.SaveAndReimport();
        }

        private static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        /// <summary>HDRP/Lit from a Poly Haven scan (diff, nor_gl, rough, ao at 1k).</summary>
        private static Material ScanMaterial(string scan, Vector2 tiling, Color tint, float smoothness = 1f)
        {
            string dir = $"{ScanRoot}/{scan}";
            string diff = $"{dir}/{scan}_diff_1k.jpg", nor = $"{dir}/{scan}_nor_gl_1k.jpg";
            string rough = $"{dir}/{scan}_rough_1k.jpg", ao = $"{dir}/{scan}_ao_1k.jpg", mask = $"{dir}/{scan}_mask_1k.png";
            Import(nor, normal: true);
            if (!File.Exists(mask) && File.Exists(rough))
            {
                Import(rough, readable: true, linear: true);
                if (File.Exists(ao))
                {
                    Import(ao, readable: true, linear: true);
                }

                Texture2D rt = Tex(rough), at = File.Exists(ao) ? Tex(ao) : null;
                Color[] rp = rt.GetPixels(), ap = at != null && at.width == rt.width ? at.GetPixels() : null;
                var px = new Color[rp.Length];
                for (int i = 0; i < rp.Length; i++)
                {
                    px[i] = new Color(0f, ap != null ? ap[i].r : 1f, 0f, 1f - rp[i].r);
                }

                var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true);
                t.SetPixels(px);
                File.WriteAllBytes(mask, t.EncodeToPNG());
                AssetDatabase.ImportAsset(mask);
                Import(mask, linear: true);
            }

            var m = new Material(Shader.Find("HDRP/Lit"));
            m.SetTexture("_BaseColorMap", Tex(diff));
            m.SetColor("_BaseColor", tint);
            m.SetTextureScale("_BaseColorMap", tiling);
            if (File.Exists(nor))
            {
                m.SetTexture("_NormalMap", Tex(nor));
                m.SetFloat("_NormalScale", 1f);
            }

            if (File.Exists(mask))
            {
                m.SetTexture("_MaskMap", Tex(mask));
                m.SetFloat("_MetallicRemapMax", 0f);
                m.SetFloat("_SmoothnessRemapMax", smoothness);
            }

            HDMaterial.ValidateMaterial(m);
            return ShipInteriorKit.SaveMaterial($"Crash_{scan}", m);
        }

        private static Material Water()
        {
            if (_water != null)
            {
                return _water;
            }

            string nor = $"{ShipInteriorKit.KitRoot}/Water_Normal.png";
            Import(nor, normal: true);
            var m = new Material(Shader.Find("HDRP/Lit"));
            // A transparent film: the wet deck shows through, the lights reflect off the top.
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            m.SetFloat("_ZWrite", 0f);
            m.SetColor("_BaseColor", new Color(0.03f, 0.036f, 0.03f, 0.62f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.96f);
            m.SetTexture("_NormalMap", Tex(nor));
            m.SetFloat("_NormalScale", 0.03f); // a skin of ripples: any more and it glitters like foil
            m.SetFloat("_SupportDecals", 0f); // grime decals painted over the floor shouldn't float on the water
            m.SetTextureScale("_BaseColorMap", new Vector2(0.4f, 0.4f));
            HDMaterial.ValidateMaterial(m);
            return _water = ShipInteriorKit.SaveMaterial("Crash_Water", m);
        }

        private static Material Vine() => _vine != null ? _vine
            : _vine = ScanMaterial("roots", new Vector2(1f, 4f), new Color(0.62f, 0.66f, 0.5f), 0.55f);

        private static Material Dirt() => _dirt != null ? _dirt
            : _dirt = ScanMaterial("mud_forest", new Vector2(1f, 1f), new Color(0.8f, 0.8f, 0.78f), 0.8f);

        /// <summary>The view outside after the crash, driven through emission like the space backdrop.</summary>
        internal static Material Planet()
        {
            if (_planet != null)
            {
                return _planet;
            }

            Texture2D tex = Tex($"{ShipInteriorKit.KitRoot}/Planet_Backdrop.png");
            var m = new Material(Shader.Find("HDRP/Unlit"));
            m.SetTexture("_UnlitColorMap", tex);
            m.SetColor("_UnlitColor", Color.black);
            m.SetTexture("_EmissiveColorMap", tex);
            m.SetColor("_EmissiveColor", Color.white * 110f);
            HDMaterial.ValidateMaterial(m);
            return _planet = ShipInteriorKit.SaveMaterial("PlanetBackdrop", m);
        }

        // ---------------------------------------------------------------- mesh helpers

        private static GameObject SaveMesh(Transform parent, string assetName, string objectName, Mesh mesh, Material mat, bool shadows = true)
        {
            mesh.name = assetName;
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
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Flip the winding if the mesh came out facing away from `want`.</summary>
        private static void Face(Mesh mesh, Vector3 want)
        {
            mesh.RecalculateNormals();
            Vector3 sum = Vector3.zero;
            foreach (Vector3 n in mesh.normals)
            {
                sum += n;
            }

            if (Vector3.Dot(sum, want) < 0f)
            {
                int[] t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                }

                mesh.triangles = t;
                mesh.RecalculateNormals();
            }

            mesh.RecalculateTangents();
        }

        /// <summary>A pool of standing water: wobbly outline, cut off square where it meets the walls.</summary>
        private static void WaterPool(Transform parent, string assetName, Vector3 centre, float rx, float rz,
            float xMin, float xMax, float zMin, float zMax, System.Random r)
        {
            const int n = 64;
            float p1 = Range(r, 0f, 6.3f), p2 = Range(r, 0f, 6.3f), p3 = Range(r, 0f, 6.3f);
            var v = new List<Vector3> { centre };
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                float k = 1f + 0.17f * Mathf.Sin(3f * a + p1) + 0.09f * Mathf.Sin(5f * a + p2) + 0.05f * Mathf.Sin(11f * a + p3);
                v.Add(new Vector3(
                    Mathf.Clamp(centre.x + Mathf.Cos(a) * rx * k, xMin, xMax),
                    centre.y,
                    Mathf.Clamp(centre.z + Mathf.Sin(a) * rz * k, zMin, zMax)));
            }

            var t = new List<int>();
            for (int i = 0; i < n; i++)
            {
                t.Add(0);
                t.Add(1 + (i + 1) % n);
                t.Add(1 + i);
            }

            var uv = new List<Vector2>();
            foreach (Vector3 p in v)
            {
                uv.Add(new Vector2(p.x, p.z) * 0.7f);
            }

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            Face(mesh, Vector3.up);
            SaveMesh(parent, assetName, "StandingWater", mesh, Water(), shadows: false);

            // the deck under and around it is soaked: dark, glossy, soft-edged
            Decal(parent, $"decal_grime_puddle_{r.Next(2)}", new Vector3(centre.x, 0f, centre.z), Quaternion.Euler(90f, 90f, 0f),
                new Vector2(rz * 2.7f, rx * 2.7f), 0.3f, smoothness: 0.92f);
        }

        // ---------------------------------------------------------------- placement

        /// <summary>Anything solid or visible already in this box? Ignores the big structure (walls, floor, room shell).</summary>
        private static bool Occupied(Transform section, Bounds want)
        {
            foreach (Collider c in Physics.OverlapBox(want.center, want.extents))
            {
                Vector3 sz = c.bounds.size; // walls are 3m tall, floors and ceilings span the room: neither counts
                if (!c.isTrigger && sz.y < 2.6f && Mathf.Max(sz.x, sz.z) < 5f)
                {
                    return true;
                }
            }

            foreach (Renderer rend in section.GetComponentsInChildren<Renderer>())
            {
                Bounds b = rend.bounds;
                if (b.size.x < 3.5f && b.size.z < 3.5f && b.size.y < 3.5f && b.Intersects(want))
                {
                    return true;
                }
            }

            return false;
        }

        private static GameObject Model(Transform parent, string model, string part, Vector3 pos, float yaw, float scale)
        {
            GameObject go = ThirdPartyProps.Place(parent, model, part, pos, yaw, scale);
            foreach (Renderer rend in go.GetComponentsInChildren<Renderer>())
            {
                if (rend.bounds.size.y < 0.4f)
                {
                    rend.shadowCastingMode = ShadowCastingMode.Off; // ground cover: shadows cost more than they show
                }
            }

            return go;
        }

        // ---------------------------------------------------------------- rooms

        /// <summary>
        /// Crash dressing for one 12m section. Call after the room, its props and debris exist:
        /// placement checks against what's already there.
        /// </summary>
        internal static void CrashRoom(Transform section, float cz, char letter, bool northDoor, bool southDoor, float doorHalf,
            float centreHalfZ, int windowSide)
        {
            const float half = ShipInteriorKit.RoomInner;
            Physics.SyncTransforms();
            var r = new System.Random(letter * 6151 + 29);
            Transform root = VariantRoot(section, "Crashed", ShipVariantRoot.Variant.Crashed);
            root.gameObject.SetActive(true); // placement tests below see what's already been placed
            Transform decals = new GameObject("Growth").transform;
            decals.SetParent(root, false);

            bool DoorLane(char wall, float along) =>
                ((wall == 'N' && northDoor) || (wall == 'S' && southDoor)) && Mathf.Abs(along) < doorHalf + 0.5f;

            bool Clear(Vector3 c, float rad)
            {
                float ax = Mathf.Abs(c.x), az = Mathf.Abs(c.z - cz);
                if (ax < 3.7f && az < centreHalfZ + 0.4f)
                {
                    return false; // puzzles spawn here
                }

                if (ax < doorHalf + 0.4f && az > half - 2.4f && ((c.z > cz && northDoor) || (c.z < cz && southDoor)))
                {
                    return false; // door lanes
                }

                return !Occupied(section, new Bounds(c + Vector3.up * 0.4f, new Vector3(rad * 2f, 0.7f, rad * 2f)));
            }

            // --- the breach (two rooms): earth and rock shoved in through a tear in the hull
            Vector3? breach = null;
            if (_breaches < 2 && letter != 'E' && FindBreach(section, cz, windowSide) is (char breachWall, float breachAlong))
            {
                breach = Breach(section, root, cz, breachWall, breachAlong, r, letter);
                Debug.Log($"[Crash] breach in {letter}, {breachWall} wall at {breachAlong:F1}");
                _breaches++;
            }

            // --- standing water along the low (west) side, plus a smaller pool somewhere else
            float wz = cz + Range(r, -2.5f, 2.5f);
            WaterPool(root, $"Water_Room_{letter}_0", new Vector3(LowSide * (half - Range(r, 1.1f, 1.7f)), 0.018f, wz),
                Range(r, 1.6f, 2.3f), Range(r, 2.6f, 3.8f), -half + 0.02f, half - 0.02f, cz - half + 0.02f, cz + half - 0.02f, r);
            if (r.NextDouble() < 0.7)
            {
                float sx = Range(r, -1.5f, 2.5f), sz = cz + (r.NextDouble() < 0.5 ? -1f : 1f) * Range(r, 3.2f, 4.6f);
                WaterPool(root, $"Water_Room_{letter}_1", new Vector3(sx, 0.018f, sz), Range(r, 0.6f, 1.1f), Range(r, 0.5f, 0.9f),
                    -half + 0.02f, half - 0.02f, cz - half + 0.02f, cz + half - 0.02f, r);
            }

            // damp rim and silt around the big pool
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = new(LowSide * (half - Range(r, 0.6f, 3.4f)), 0f, wz + Range(r, -3.8f, 3.8f));
                Decal(decals, i % 2 == 0 ? $"decal_mud_{r.Next(2)}" : $"decal_grime_damp_{r.Next(4)}", p, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f),
                    new Vector2(Range(r, 1.2f, 2.2f), Range(r, 1f, 1.8f)), 0.3f, smoothness: 0.6f);
            }

            // --- moss climbing the walls from the deck, thicker on the wet side
            foreach (char wall in new[] { 'N', 'S', 'E', 'W' })
            {
                int count = wall == 'W' ? 4 : 2 + r.Next(2);
                for (int i = 0; i < count; i++)
                {
                    float w = Range(r, 1.8f, 3.2f);
                    float along = Range(r, -5.85f + w / 2f, 5.85f - w / 2f);
                    if (((wall == 'N' && northDoor) || (wall == 'S' && southDoor)) && Mathf.Abs(along) - w / 2f < doorHalf + 0.7f)
                    {
                        continue; // the door frame stands proud of the wall: a decal across it smears
                    }

                    bool underWindow = (wall == 'E' && windowSide > 0 || wall == 'W' && windowSide < 0) && along > -4.6f && along < 0.6f;
                    float h = underWindow ? Range(r, 0.7f, 1f) : Range(r, 1.1f, wall == 'W' ? 2.4f : 1.8f);
                    Decal(decals, $"decal_moss_wall_{r.Next(3)}", WallPoint(wall, cz, half, along, h / 2f), Into(wall), new Vector2(w, h), 0.35f,
                        smoothness: 0.3f, flip: r.NextDouble() < 0.5);

                    // the deck in front of it, and maybe a clump of real moss along the join
                    Vector3 floor = WallPoint(wall, cz, half - Range(r, 0.4f, 0.8f), along, 0f);
                    float yaw = wall is 'N' or 'S' ? 0f : 90f;
                    Decal(decals, $"decal_moss_floor_{r.Next(3)}", floor, Quaternion.Euler(90f, yaw + Range(r, -12f, 12f), 0f),
                        new Vector2(w * Range(r, 0.8f, 1.1f), Range(r, 1f, 1.6f)), 0.3f, smoothness: 0.3f);
                    Vector3 clump = WallPoint(wall, cz, half - 0.12f, along + Range(r, -0.8f, 0.8f), 0f);
                    if (r.NextDouble() < 0.6 && !Occupied(section, new Bounds(clump + Vector3.up * 0.15f, new Vector3(0.6f, 0.2f, 0.6f))))
                    {
                        Model(root, "moss_01", null, clump, yaw + Range(r, -15f, 15f), Range(r, 3.5f, 6f));
                    }
                }
            }

            // corners collect the most
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                {
                    Vector3 c = new(sx * (half - 0.9f), 0f, cz + sz * (half - 0.9f));
                    Decal(decals, $"decal_moss_floor_{r.Next(3)}", c, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f),
                        new Vector2(Range(r, 2f, 2.8f), Range(r, 2f, 2.8f)), 0.3f, smoothness: 0.3f);
                }
            }

            // --- roots spreading over the deck from the walls
            string[][] roots = { new[] { "root_cluster_02", null }, new[] { "pine_roots", "pine_roots_a" }, new[] { "pine_roots", "pine_roots_b" },
                new[] { "single_root", "single_root_LOD0" } };
            for (int i = 0, placed = 0; i < 14 && placed < 3; i++)
            {
                char wall = "NSEW"[r.Next(4)];
                float along = Range(r, -4.2f, 4.2f);
                Vector3 p = WallPoint(wall, cz, half - Range(r, 0.7f, 1.1f), along, 0f);
                if (DoorLane(wall, along) || !Clear(p, 0.6f))
                {
                    continue;
                }

                string[] pick = roots[r.Next(roots.Length)];
                float yaw = (wall is 'N' or 'S' ? 90f : 0f) + Range(r, -25f, 25f);
                Model(root, pick[0], pick[1], p, yaw, Range(r, 0.7f, 1f));
                placed++;
            }

            // --- ferns where it's wettest and by the breach
            for (int i = 0, placed = 0; i < 12 && placed < 3; i++)
            {
                Vector3 p = breach.HasValue && i < 4
                    ? breach.Value + new Vector3(Range(r, -1.6f, 1.6f), 0f, Range(r, -2f, 2f))
                    : new Vector3(LowSide * (half - Range(r, 0.4f, 0.9f)), 0f, cz + Range(r, -4.8f, 4.8f));
                p.x = Mathf.Clamp(p.x, -half + 0.35f, half - 0.35f);
                if (!Clear(p, 0.35f))
                {
                    continue;
                }

                Model(root, "fern_02", $"fern_02_{"abcd"[r.Next(4)]}", p, Range(r, 0f, 360f), Range(r, 0.9f, 1.3f));
                placed++;
            }

            // --- roots and creepers hanging through the ceiling seams and down the walls
            var vines = new List<(System.Func<float, Vector3> P, float radius)>();
            for (int clump = 0; clump < 7; clump++)
            {
                int side = r.NextDouble() < 0.6 ? LowSide : -LowSide;
                var top = new Vector3(side * Range(r, 4.0f, 5.25f), 3.39f, cz + Range(r, -5.2f, 5.2f));
                int strands = 2 + r.Next(4);
                for (int s = 0; s < strands; s++)
                {
                    Vector3 o = top + new Vector3(Range(r, -0.15f, 0.15f), 0f, Range(r, -0.25f, 0.25f));
                    float len = Range(r, 0.35f, 1.9f), amp = Range(r, 0.04f, 0.14f), f = Range(r, 4f, 9f), ph = Range(r, 0f, 6.3f);
                    float lean = Range(r, -0.15f, 0.15f);
                    vines.Add((u => o + new Vector3(Mathf.Sin(u * f + ph) * amp * u + lean * u * u, -len * u, Mathf.Cos(u * f * 0.7f + ph) * amp * u),
                        Range(r, 0.006f, 0.02f)));
                }

                // and a slung one across to the next seam
                Vector3 b = top + new Vector3(Range(r, -0.6f, 0.6f), 0f, Range(r, -2f, 2f));
                b.x = Mathf.Clamp(b.x, -5.25f, 5.25f);
                float sag = Range(r, 0.25f, 0.7f);
                Vector3 a0 = top;
                vines.Add((u => Vector3.Lerp(a0, b, u) + Vector3.down * (sag * 4f * u * (1f - u)), Range(r, 0.01f, 0.022f)));
            }

            foreach (char wall in new[] { 'E', 'W', 'W' })
            {
                float along = Range(r, -4.5f, 4.5f);
                int strands = 2 + r.Next(3);
                for (int s = 0; s < strands; s++)
                {
                    float a0 = along + Range(r, -0.3f, 0.3f), f = Range(r, 2f, 5f), ph = Range(r, 0f, 6.3f), amp = Range(r, 0.15f, 0.45f);
                    float drop = Range(r, 1.2f, 2.85f);
                    vines.Add((u => WallPoint(wall, cz, half - 0.03f - 0.02f * Mathf.Sin(u * 13f), a0 + Mathf.Sin(u * f + ph) * amp * u, 2.88f - drop * u),
                        Range(r, 0.008f, 0.018f)));
                }
            }

            GameObject vineGo = BuildTubes(root, $"Vines_Room_{letter}", vines, Vine(), "Vines", segs: 20, sides: 6, tip: 0.3f);
            vineGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            root.gameObject.SetActive(false);
        }

        /// <summary>A tear low in a side wall with a slump of earth and a boulder pushed through it.
        /// Returns the foot of the mound (deck level).</summary>
        private static int _breaches;

        /// <summary>A side-wall spot with nothing in front of it (props, signs, the window), or null.</summary>
        private static (char wall, float along)? FindBreach(Transform section, float cz, int windowSide)
        {
            const float half = ShipInteriorKit.RoomInner;

            // Branding (posters, logos) is decals, so the overlap test can't see it: keep clear by hand.
            var signs = new List<Vector3>();
            foreach (DecalProjector p in section.GetComponentsInChildren<DecalProjector>(true))
            {
                if (p.transform.parent != null && p.transform.parent.name == "Botsone" && Mathf.Abs(p.transform.position.x) > half - 0.5f)
                {
                    signs.Add(p.transform.position);
                }
            }

            foreach (float along in new[] { 0f, -0.5f, 0.5f, -1f, 1f, -1.5f, 1.5f, -2f, 2f, -2.5f, 2.5f, -3f, 3f, -3.5f, 3.5f })
            {
                foreach (int s in new[] { 1, -1 })
                {
                    if (s == windowSide && along > -5f && along < 1.2f)
                    {
                        continue; // window bay
                    }

                    if (signs.Exists(p => Mathf.Sign(p.x) == s && Mathf.Abs(p.z - (cz + along)) < 2.2f))
                    {
                        continue;
                    }

                    bool clear = !Occupied(section, new Bounds(new Vector3(s * (half - 0.4f), 1.7f, cz + along), new Vector3(0.7f, 1.1f, 2.2f)));
                    for (float d = -1.5f; d <= 1.51f && clear; d += 0.5f)
                    {
                        clear = !Occupied(section, new Bounds(new Vector3(s * (half - 1f), 0.8f, cz + along + d), new Vector3(1.8f, 1.2f, 0.4f)));
                    }

                    if (clear)
                    {
                        return (s > 0 ? 'E' : 'W', along);
                    }
                }
            }

            return null;
        }

        private static Vector3 Breach(Transform section, Transform root, float cz, char wall, float best, System.Random r, char letter)
        {
            const float half = ShipInteriorKit.RoomInner;
            int s = wall == 'E' ? 1 : -1;
            float z0 = cz + best;
            Transform b = new GameObject("Breach").transform;
            b.SetParent(root, false);

            // the mound: a heightfield slumped against the wall
            const int gx = 22, gz = 28;
            const float depth = 2.2f, width = 1.9f, height = 1.15f;
            float ph = Range(r, 0f, 6.3f);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            for (int i = 0; i <= gx; i++)
            {
                float t = i / (float)gx * (depth + 0.15f) - 0.15f; // a little into the wall
                for (int j = 0; j <= gz; j++)
                {
                    float a = (j / (float)gz * 2f - 1f) * width;
                    float rad = Mathf.Sqrt(Mathf.Pow(Mathf.Max(t, 0f) / depth, 2f) + Mathf.Pow(a / width, 2f));
                    rad += 0.12f * Mathf.Sin(a * 3.1f + ph) * Mathf.Sin(t * 2.3f + ph * 0.5f);
                    float h = height * Mathf.Pow(Mathf.Clamp01(1f - rad), 0.8f);
                    h += h > 0.02f ? 0.05f * Mathf.Sin(a * 9f + t * 7f + ph) : 0f;
                    var p = new Vector3(s * (half - t), h - 0.02f, z0 + a);
                    v.Add(p);
                    uv.Add(new Vector2(p.z * 0.6f, (t + h) * 0.6f));
                }
            }

            var tris = new List<int>();
            for (int i = 0; i < gx; i++)
            {
                for (int j = 0; j < gz; j++)
                {
                    int k = i * (gz + 1) + j;
                    tris.AddRange(new[] { k, k + 1, k + gz + 1, k + 1, k + gz + 2, k + gz + 1 });
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            Face(mesh, Vector3.up);
            GameObject mound = SaveMesh(b, $"Breach_Mound_{letter}", "Mound", mesh, Dirt());
            mound.AddComponent<MeshCollider>().sharedMesh = mesh;

            // boulder half through the wall, rubble around the foot
            GameObject boulder = Model(b, "boulder_01", "boulder_01_LOD0", new Vector3(s * (half - 0.25f), -0.2f, z0 + Range(r, -0.7f, 0.7f)),
                Range(r, 0f, 360f), Range(r, 0.85f, 1.05f));
            Bounds bb = ThirdPartyProps.Bounds(boulder);
            var box = boulder.AddComponent<BoxCollider>();
            box.center = boulder.transform.InverseTransformPoint(bb.center);
            box.size = Vector3.one * Mathf.Min(bb.size.x, bb.size.z) / boulder.transform.lossyScale.x * 0.8f;

            for (int i = 0; i < 5; i++)
            {
                float a = Range(r, -1.8f, 1.8f), t = Range(r, 1.2f, 2.6f);
                Model(b, "rock_moss_set_01", $"rock_moss_set_01_rock0{1 + r.Next(6)}", new Vector3(s * (half - t), -0.03f, z0 + a),
                    Range(r, 0f, 360f), Range(r, 0.09f, 0.18f));
            }

            Model(b, "root_cluster_01", null, new Vector3(s * (half - 0.9f), 0.05f, z0 + Range(r, -0.4f, 0.4f)),
                (s > 0 ? -90f : 90f) + Range(r, -20f, 20f), Range(r, 0.42f, 0.52f));

            // the tear itself: earth packed into a ragged hole, a sliver of daylight along the top
            Vector3 tc = new(s * (half - 0.012f), 1.6f, z0 + Range(r, -0.3f, 0.3f));
            const int n = 30;
            float tearPh = Range(r, 0f, 6.3f);
            var outline = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                float ang = i * Mathf.PI * 2f / n;
                float k = (0.8f + 0.18f * Mathf.Sin(ang * 3f + tearPh)) * Range(r, 0.82f, 1f);
                outline.Add(new Vector2(Mathf.Cos(ang) * 0.9f * k, Mathf.Sin(ang) * 0.55f * k));
            }

            Mesh Patch(List<Vector2> pts, Vector3 centre, float uvScale, Vector2 uvOrigin)
            {
                var pv = new List<Vector3> { centre };
                var puv = new List<Vector2> { uvOrigin };
                foreach (Vector2 q in pts)
                {
                    pv.Add(centre + new Vector3(0f, q.y, q.x));
                    puv.Add(uvOrigin + q * uvScale);
                }

                var pt = new List<int>();
                for (int i = 0; i < pts.Count; i++)
                {
                    pt.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % pts.Count });
                }

                var m = new Mesh();
                m.SetVertices(pv);
                m.SetUVs(0, puv);
                m.SetTriangles(pt, 0);
                Face(m, new Vector3(-s, 0f, 0f));
                return m;
            }

            SaveMesh(b, $"Breach_Tear_{letter}", "Tear", Patch(outline, tc, 0.8f, new Vector2(0.3f, 0.3f)), Dirt());

            // daylight: a thin crescent between the top of the packed earth and the torn edge (a strip, not a fan)
            var sv = new List<Vector3>();
            var suv = new List<Vector2>();
            var st = new List<int>();
            Vector3 sc = tc + new Vector3(-s * 0.004f, 0f, 0f);
            for (int i = 0; i <= 20; i++)
            {
                float u = i / 20f, x = Mathf.Lerp(-0.66f, 0.66f, u), arch = Mathf.Sin(u * Mathf.PI);
                float top = 0.2f + 0.24f * arch + Range(r, -0.03f, 0.03f);
                float bottom = top - (0.015f + 0.11f * arch) * Range(r, 0.2f, 1.2f); // torn, toothy lower edge
                sv.Add(sc + new Vector3(0f, top, x));
                sv.Add(sc + new Vector3(0f, bottom, x));
                suv.Add(new Vector2(0.45f + x * 0.05f, 0.44f));
                suv.Add(new Vector2(0.45f + x * 0.05f, 0.41f));
                if (i > 0)
                {
                    int k = i * 2;
                    st.AddRange(new[] { k - 2, k - 1, k, k - 1, k + 1, k });
                }
            }

            var sl = new Mesh();
            sl.SetVertices(sv);
            sl.SetUVs(0, suv);
            sl.SetTriangles(st, 0);
            Face(sl, new Vector3(-s, 0f, 0f));
            SaveMesh(b, $"Breach_Daylight_{letter}", "Daylight", sl, Planet(), shadows: false);

            Decal(b, "decal_hole_0", tc + Vector3.up * 0.05f, Into(wall), new Vector2(2.5f, 1.6f), 0.3f, smoothness: 0.2f);
            Decal(b, $"decal_moss_wall_{r.Next(3)}", WallPoint(wall, cz, half, z0 - cz, 1.2f), Into(wall), new Vector2(4.2f, 2.4f), 0.35f, smoothness: 0.3f);

            // dusk coming in through the tear
            Light l = ShipInteriorKit.AreaLight(b, tc + new Vector3(-s * 0.15f, 0f, 0f), new Vector2(1.2f, 0.7f), 900f,
                new Color(1f, 0.8f, 0.58f), shadows: false);
            l.transform.rotation = Quaternion.LookRotation(new Vector3(-s, -0.35f, 0f));
            l.range = 7f;
            l.name = "BreachLight";

            // mud fanning out from the foot
            for (int i = 0; i < 3; i++)
            {
                Decal(b, $"decal_mud_{r.Next(2)}", new Vector3(s * (half - Range(r, 2f, 3.2f)), 0f, z0 + Range(r, -1.6f, 1.6f)),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(Range(r, 1.6f, 2.6f), Range(r, 1.3f, 2f)), 0.3f, smoothness: 0.45f);
            }

            return new Vector3(s * (half - 2.4f), 0f, z0);
        }

        // ---------------------------------------------------------------- corridors

        internal static void CrashCorridor(Transform corridor, string name, float cz, float length)
        {
            const float half = 1.35f, wallTop = 1.95f, ceiling = 2.6f;
            var r = new System.Random(Mathf.RoundToInt(cz * 31f) ^ 0x5a17);
            Transform root = VariantRoot(corridor, "Crashed", ShipVariantRoot.Variant.Crashed);
            float z0 = cz - length / 2f + 1.5f, z1 = cz + length / 2f - 1.5f;

            // moss up both walls, heavier on the low side
            for (float z = z0 + 1f; z < z1 - 1f; z += Range(r, 1.6f, 3.6f))
            {
                char wall = r.NextDouble() < 0.65 ? 'W' : 'E';
                float h = Range(r, 0.7f, 1.6f), w = Range(r, 1.4f, 2.2f);
                Decal(root, $"decal_moss_wall_{r.Next(3)}", WallPoint(wall, 0f, half, z, h / 2f), Into(wall), new Vector2(w, h), 0.35f,
                    smoothness: 0.3f, flip: r.NextDouble() < 0.5);
                if (r.NextDouble() < 0.5)
                {
                    Decal(root, $"decal_moss_floor_{r.Next(3)}", new Vector3((wall == 'E' ? 1 : -1) * (half - 0.45f), 0f, z),
                        Quaternion.Euler(90f, 90f + Range(r, -10f, 10f), 0f), new Vector2(w, Range(r, 0.6f, 0.9f)), 0.3f, smoothness: 0.3f);
                }
            }

            // wet deck: glossy puddles and silt on the grating
            for (int i = 0; i < 4; i++)
            {
                var p = new Vector3(Range(r, -1f, 0.2f), 0f, Range(r, z0, z1));
                Decal(root, $"decal_grime_puddle_{r.Next(2)}", p, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f),
                    new Vector2(Range(r, 1f, 1.8f), Range(r, 0.8f, 1.4f)), 0.3f, smoothness: 0.95f);
                Decal(root, $"decal_mud_{r.Next(2)}", p + new Vector3(Range(r, -0.4f, 0.4f), 0f, Range(r, -0.8f, 0.8f)),
                    Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(Range(r, 0.9f, 1.5f), Range(r, 0.8f, 1.2f)), 0.3f, smoothness: 0.5f);
            }

            // roots through the ceiling seams
            var vines = new List<(System.Func<float, Vector3> P, float radius)>();
            for (float z = z0; z < z1; z += Range(r, 2.5f, 5f))
            {
                float sx = (r.NextDouble() < 0.6 ? -1f : 1f) * Range(r, 0.6f, 0.9f);
                var top = new Vector3(sx, ceiling - 0.02f, z);
                int strands = 1 + r.Next(3);
                for (int s = 0; s < strands; s++)
                {
                    Vector3 o = top + new Vector3(Range(r, -0.08f, 0.08f), 0f, Range(r, -0.2f, 0.2f));
                    float len = Range(r, 0.3f, 1.1f), amp = Range(r, 0.03f, 0.1f), f = Range(r, 4f, 9f), ph = Range(r, 0f, 6.3f);
                    vines.Add((u => o + new Vector3(Mathf.Sin(u * f + ph) * amp * u, -len * u, Mathf.Cos(u * f * 0.7f + ph) * amp * u),
                        Range(r, 0.005f, 0.015f)));
                }

                // creeper down the wall below the seam
                if (r.NextDouble() < 0.5)
                {
                    char wall = sx < 0 ? 'W' : 'E';
                    float f = Range(r, 2f, 5f), ph = Range(r, 0f, 6.3f), drop = Range(r, 0.8f, wallTop);
                    vines.Add((u => WallPoint(wall, 0f, half - 0.03f, z + Mathf.Sin(u * f + ph) * 0.3f * u, wallTop - 0.05f - drop * u),
                        Range(r, 0.007f, 0.014f)));
                }
            }

            GameObject vineGo = BuildTubes(root, $"Vines_{name}", vines, Vine(), "Vines", segs: 18, sides: 6, tip: 0.3f);
            if (vineGo != null)
            {
                vineGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            root.gameObject.SetActive(false);
        }
    }
}
