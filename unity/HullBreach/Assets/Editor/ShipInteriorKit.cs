using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Procedural ship interior: the visible structure of every section
    /// room and corridor (deck plating, panelled bulkheads with painted
    /// colour bands, structural ribs and ceiling beams, chamfered
    /// overheads, conduits, light fixtures with real area lights,
    /// pressure-door frames and painted wayfinding decals).
    ///
    /// Purely visual: ShipLayoutScaffolder's invisible primitive colliders
    /// stay the gameplay geometry, so nothing here can change movement or
    /// the smoke tests. Textures come from tools/generate_textures.py;
    /// meshes are generated here and saved under ShipKit/Meshes so the
    /// scene can reference them.
    ///
    /// All UVs are planar in world metres, so a texture's tile size in
    /// metres is set once on its material and every surface lines up.
    /// </summary>
    internal static class ShipInteriorKit
    {
        internal const string KitRoot = "Assets/Art/Generated/ShipKit";
        private const string MaterialDir = KitRoot + "/Materials";
        private const string MeshDir = KitRoot + "/Meshes";

        // Room interior (matches the collision walls' inner faces at +/-5.85m).
        internal const float RoomInner = 5.85f;
        private const float RoomWallTop = 2.9f;
        private const float RoomCeiling = 3.4f;
        private const float RoomChamfer = 0.5f;

        // Corridor interior (collision walls' inner faces at +/-1.35m).
        private const float CorridorHalf = 1.35f;
        private const float CorridorWallTop = 1.95f;
        private const float CorridorCeiling = 2.6f;
        private const float CorridorCeilingHalf = 0.95f;

        // Painted colour blocking on every wall: dark lower band, a stripe in the
        // section's colour, light upper panels.
        private const float KickTop = 0.25f;
        private const float BandBottom = 0.95f;
        private const float BandTop = 1.1f;

        private static Material _hull, _hullDark, _hullMid, _deck, _structural, _grate, _rubber, _lightOn, _lightOff, _lightOnWarm, _hullCorridor;
        private static readonly Dictionary<Color, Material> PaintCache = new();
        private static readonly Dictionary<string, Material> DecalCache = new();

        internal static Material Hull => _hull;
        internal static Material HullDark => _hullDark;
        internal static Material Structural => _structural;
        internal static Material Grate => _grate;
        internal static Material Rubber => _rubber;

        // ------------------------------------------------------------ setup

        internal static bool Prepare()
        {
            _glass = null;
            _space = null;
            PropCache.Clear();
            if (AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/HullPanel_Albedo.png") == null)
            {
                Debug.LogWarning("ShipInteriorKit: textures missing -- run tools/generate_textures.py. Falling back to the old kit art.");
                return false;
            }

            System.IO.Directory.CreateDirectory(MaterialDir);
            System.IO.Directory.CreateDirectory(MeshDir);
            ConfigureTextureImports();
            PaintCache.Clear();
            DecalCache.Clear();

            _hull = LitMaterial("Hull_Light", "HullPanel", 2f, new Color(0.74f, 0.75f, 0.76f));
            _hullMid = LitMaterial("Hull_Mid", "HullPanel", 2f, new Color(0.42f, 0.44f, 0.46f));
            _hullDark = LitMaterial("Hull_Dark", "HullPanel", 2f, new Color(0.2f, 0.21f, 0.23f));
            _deck = LitMaterial("Deck", "DeckPlate", 2f, new Color(1.25f, 1.25f, 1.25f), maxMetallic: 0.35f); // coated deck plate: mostly diffuse, so it reads lit, not as a black mirror
            _structural = LitMaterial("Structural", "Structural", 1f, Color.white);
            _grate = LitMaterial("Grate", "Grate", 1f, Color.white);
            _rubber = PlainMaterial("Rubber", new Color(0.03f, 0.03f, 0.035f), 0f, 0.25f);
            _lightOn = EmissiveMaterial("LightPanel_On", new Color(0.92f, 0.96f, 1f), 18f);
            _lightOff = EmissiveMaterial("LightPanel_Off", new Color(0.92f, 0.96f, 1f), 0.02f);
            _lightOnWarm = EmissiveMaterial("LightPanel_OnWarm", new Color(1f, 0.84f, 0.66f), 16f);
            _hullCorridor = LitMaterial("Hull_Corridor", "HullPanel", 2f, new Color(0.5f, 0.49f, 0.47f));
            return true;
        }

        private static void ConfigureTextureImports()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { KitRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                bool changed = false;

                void Set<T>(T current, T wanted, System.Action<T> apply)
                {
                    if (!EqualityComparer<T>.Default.Equals(current, wanted))
                    {
                        apply(wanted);
                        changed = true;
                    }
                }

                if (file.EndsWith("_Normal"))
                {
                    Set(importer.textureType, TextureImporterType.NormalMap, v => importer.textureType = v);
                }
                else if (file.EndsWith("_Mask"))
                {
                    Set(importer.sRGBTexture, false, v => importer.sRGBTexture = v);
                }

                bool isDecal = file.StartsWith("decal_") && file != "decal_hazard_band"; // the hazard band is a seamless repeat, tiled by projectors
                Set(importer.wrapMode, isDecal ? TextureWrapMode.Clamp : TextureWrapMode.Repeat, v => importer.wrapMode = v);
                Set(importer.alphaIsTransparency, isDecal, v => importer.alphaIsTransparency = v);
                Set(importer.anisoLevel, 8, v => importer.anisoLevel = v);
                Set(importer.maxTextureSize, 2048, v => importer.maxTextureSize = v);
                if (changed)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        internal static Material SaveMaterial(string name, Material material)
        {
            string path = $"{MaterialDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = material.shader;
                existing.CopyPropertiesFromMaterial(material);
                existing.shaderKeywords = material.shaderKeywords;
                HDMaterial.ValidateMaterial(existing);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Material LitMaterial(string name, string set, float tileMetres, Color tint, float maxMetallic = 1f)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{set}_Albedo.png"));
            m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{set}_Normal.png"));
            m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{set}_Mask.png"));
            m.SetFloat("_NormalScale", 1f);
            m.SetColor("_BaseColor", tint);
            m.SetTextureScale("_BaseColorMap", Vector2.one / tileMetres);
            m.SetFloat("_MetallicRemapMax", maxMetallic);
            m.SetFloat("_SmoothnessRemapMax", 1f);
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(name, m);
        }

        private static Material PlainMaterial(string name, Color color, float metallic, float smoothness)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(name, m);
        }

        private static Material EmissiveMaterial(string name, Color color, float nits)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", color * 0.8f);
            m.SetTexture("_EmissiveColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/LightPanel_Emissive.png"));
            m.SetColor("_EmissiveColor", color * nits);
            m.SetColor("_EmissiveColorLDR", color);
            m.SetFloat("_EmissiveIntensity", nits);
            m.SetFloat("_Smoothness", 0.8f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(name, m);
        }

        /// <summary>Wall panels painted in a section's colour (same textures, tinted).</summary>
        internal static Material Paint(Color color)
        {
            if (!PaintCache.TryGetValue(color, out Material m))
            {
                string name = $"Paint_{ColorUtility.ToHtmlStringRGB(color)}";
                m = LitMaterial(name, "HullPanel", 2f, Color.Lerp(color, Color.white, 0.08f));
                PaintCache[color] = m;
            }

            return m;
        }

        /// <summary>A plain emissive colour, saved as an asset so prefabs can reference it.</summary>
        internal static Material Glow(Color color, float intensity, string screenTexture = null)
        {
            var m = new Material(Shader.Find("HDRP/Lit"));
            m.SetColor("_BaseColor", screenTexture == null ? color : Color.black);
            m.SetColor("_EmissiveColor", color * intensity);
            if (screenTexture != null)
            {
                m.SetTexture("_EmissiveColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{screenTexture}.png"));
                m.SetTextureScale("_EmissiveColorMap", Vector2.one * 1.6f);
                m.SetFloat("_Smoothness", 0.9f); // glass over the panel
            }

            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial($"Glow_{ColorUtility.ToHtmlStringRGB(color)}_{intensity:0}{(screenTexture == null ? "" : "_" + screenTexture)}", m);
        }

        private static Material DecalMaterial(string texture, float smoothness = 0.35f)
        {
            string key = smoothness == 0.35f ? texture : $"{texture}_s{smoothness * 100f:0}";
            if (DecalCache.TryGetValue(key, out Material m))
            {
                return m;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/{texture}.png");
            if (tex == null)
            {
                return null;
            }

            m = new Material(Shader.Find("HDRP/Decal")) { name = "Decal_" + key };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectSmoothness", 1f);
            m.SetFloat("_SmoothnessRemapMin", smoothness);
            m.SetFloat("_SmoothnessRemapMax", smoothness);
            m.SetFloat("_DecalBlend", 1f);
            HDMaterial.ValidateMaterial(m);
            m = SaveMaterial(m.name, m);
            DecalCache[key] = m;
            return m;
        }

        // ------------------------------------------------------------ mesh building

        /// <summary>Accumulates quads per material into one multi-submesh mesh.</summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _v = new();
            private readonly List<Vector3> _n = new();
            private readonly List<Vector2> _uv = new();
            private readonly List<Material> _materials = new();
            private readonly List<List<int>> _tris = new();

            private List<int> Tris(Material m)
            {
                int i = _materials.IndexOf(m);
                if (i < 0)
                {
                    _materials.Add(m);
                    _tris.Add(new List<int>());
                    i = _materials.Count - 1;
                }

                return _tris[i];
            }

            /// <summary>
            /// a,b,c,d go bottom-left, top-left, top-right, bottom-right as seen from
            /// the visible side. UVs are planar world metres along (d-a) and (b-a), so
            /// textures run continuously across neighbouring quads.
            /// </summary>
            /// <summary>Where shell surfaces should face (the inside of the room or tube).</summary>
            public System.Func<Vector3, Vector3> Target;

            /// <summary>A quad turned to face `toward` (or this builder's interior Target).</summary>
            public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material m, Vector3? toward = null)
            {
                Vector3 centroid = (a + b + c + d) * 0.25f;
                Vector3 t = toward ?? Target(centroid);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, t - centroid) < 0f)
                {
                    Quad(d, c, b, a, m);
                }
                else
                {
                    Quad(a, b, c, d, m);
                }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material m)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (n.sqrMagnitude < 0.5f)
                {
                    return;
                }

                Vector3 uAxis, vAxis;
                if (Mathf.Abs(n.y) > 0.7f)
                {
                    // Floors and ceilings: world X/Z, so deck plates line up between pieces.
                    uAxis = Vector3.right * Mathf.Sign(Vector3.Dot(Vector3.right, d - a) + 1e-4f);
                    vAxis = Vector3.Cross(n, uAxis) * -1f;
                }
                else
                {
                    // Walls: V is world up, so panel rows sit at fixed heights everywhere.
                    vAxis = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
                    uAxis = Vector3.Cross(vAxis, n);
                }

                int start = _v.Count;
                foreach (Vector3 p in new[] { a, b, c, d })
                {
                    _v.Add(p);
                    _n.Add(n);
                    _uv.Add(new Vector2(Vector3.Dot(p, uAxis), Vector3.Dot(p, vAxis)));
                }

                List<int> t = Tris(m);
                t.Add(start);
                t.Add(start + 1);
                t.Add(start + 2);
                t.Add(start);
                t.Add(start + 2);
                t.Add(start + 3);
            }

            /// <summary>Axis-aligned box (optionally skipping faces that sit against something).</summary>
            public void Box(Vector3 center, Vector3 size, Material m, bool bottom = true, bool top = true)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), m); // -Z
                Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), m); // +Z
                Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), m); // -X
                Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), m); // +X
                if (top)
                {
                    Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), m);
                }

                if (bottom)
                {
                    Quad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), m);
                }
            }

            /// <summary>Divide positions by this at build time: lets a prop be modelled in metres but
            /// fit a primitive's unit cube, so the GameObject's existing scale and collider still apply.</summary>
            public Vector3 UnitScale = Vector3.one;

            public (Mesh mesh, Material[] materials) BuildMesh(string assetName)
            {
                var mesh = new Mesh { name = assetName };
                var verts = new List<Vector3>(_v.Count);
                foreach (Vector3 p in _v)
                {
                    verts.Add(new Vector3(p.x / UnitScale.x, p.y / UnitScale.y, p.z / UnitScale.z));
                }

                mesh.SetVertices(verts);
                mesh.SetNormals(_n);
                mesh.SetUVs(0, _uv);
                mesh.subMeshCount = _tris.Count;
                for (int i = 0; i < _tris.Count; i++)
                {
                    mesh.SetTriangles(_tris[i], i);
                }

                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                string path = $"{MeshDir}/{assetName}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
                {
                    AssetDatabase.DeleteAsset(path);
                }

                AssetDatabase.CreateAsset(mesh, path);
                return (mesh, _materials.ToArray());
            }

            public GameObject Build(string assetName, Transform parent, string objectName, bool castShadows = true)
            {
                var mesh = new Mesh { name = assetName };
                if (_v.Count > 65000)
                {
                    mesh.indexFormat = IndexFormat.UInt32;
                }

                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetUVs(0, _uv);
                mesh.subMeshCount = _tris.Count;
                for (int i = 0; i < _tris.Count; i++)
                {
                    mesh.SetTriangles(_tris[i], i);
                }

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
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = _materials.ToArray();
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic |
                    StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                return go;
            }
        }

        // A wall run, seen from inside the space: from `from` to `to` along the floor,
        // facing `inward`. Builds the colour-blocked panel stack up to `top`.
        private static void WallRun(MeshBuilder mb, Vector3 from, Vector3 to, float top, Material band, float bottom = 0f, Material upper = null)
        {
            void Strip(float y0, float y1, Material m)
            {
                y0 = Mathf.Max(y0, bottom);
                y1 = Mathf.Min(y1, top);
                if (y1 <= y0)
                {
                    return;
                }

                mb.Face(new Vector3(from.x, y0, from.z), new Vector3(from.x, y1, from.z), new Vector3(to.x, y1, to.z), new Vector3(to.x, y0, to.z), m);
            }

            Strip(0f, KickTop, _structural);
            Strip(KickTop, BandBottom, _hullMid);
            Strip(BandBottom, BandTop, band);
            Strip(BandTop, top, upper ?? _hull);
        }

        // ------------------------------------------------------------ rooms

        /// <summary>
        /// One section room's structure. Doorways are 2.4m x 2.2m centred in
        /// the north/south walls (matching the collision openings).
        /// </summary>
        internal static void BuildRoom(Transform parent, string name, float cz, bool northDoor, bool southDoor,
            Color accent, Material accentGlow, char letter, float doorHalf, float doorHeight, int deadFixtures, int windowSide = 0)
        {
            var mb = new MeshBuilder { Target = _ => new Vector3(0f, 1.5f, cz) };
            float w = RoomInner;
            Material band = Paint(accent);

            // Deck, with a grated service trench along both side walls.
            mb.Face(new Vector3(-w + 0.6f, 0f, cz - w), new Vector3(-w + 0.6f, 0f, cz + w), new Vector3(w - 0.6f, 0f, cz + w), new Vector3(w - 0.6f, 0f, cz - w), _deck);
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s < 0 ? -w : w - 0.6f;
                float x1 = x0 + 0.6f;
                mb.Face(new Vector3(x0, 0f, cz - w), new Vector3(x0, 0f, cz + w), new Vector3(x1, 0f, cz + w), new Vector3(x1, 0f, cz - w), _grate, new Vector3(x0, 1f, cz));
                // trench edge kerb
                float kx = s < 0 ? -w + 0.6f : w - 0.6f;
                mb.Box(new Vector3(kx, 0.01f, cz), new Vector3(0.05f, 0.02f, 2f * w), _structural, bottom: false);
            }

            // East / west walls (no doors). The east wall gets one full-height bay painted in the
            // section colour -- a bold colour block you can read from the doorway. Some rooms
            // have a viewport cut through one side wall (z = cz-4 .. cz).
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * w;
                Vector3 Z(float dz) => new(x, 0f, cz + dz);
                bool window = windowSide == (int)s;
                if (window)
                {
                    WallRun(mb, Z(-w), Z(-4f), RoomWallTop, band);
                    WallRun(mb, Z(-4f), Z(0f), BandTop, band);
                    WallRun(mb, Z(-4f), Z(0f), RoomWallTop, band, bottom: WindowTop);
                    BuildViewport(mb, s, x, cz - 4f, cz);
                }
                else
                {
                    WallRun(mb, Z(-w), Z(0f), RoomWallTop, band);
                }

                if (s > 0)
                {
                    WallRun(mb, Z(0f), Z(2f), RoomWallTop, band);
                    mb.Face(Z(2f), Z(2f) + Vector3.up * KickTop, Z(4f) + Vector3.up * KickTop, Z(4f), _structural);
                    mb.Face(Z(2f) + Vector3.up * KickTop, Z(2f) + Vector3.up * RoomWallTop, Z(4f) + Vector3.up * RoomWallTop, Z(4f) + Vector3.up * KickTop, band);
                    WallRun(mb, Z(4f), Z(w), RoomWallTop, band);
                }
                else
                {
                    WallRun(mb, Z(0f), Z(w), RoomWallTop, band);
                }
            }

            // North / south walls, split around doorways.
            foreach ((bool door, float s) in new[] { (northDoor, 1f), (southDoor, -1f) })
            {
                float z = cz + s * w;
                // Seen from inside: the north wall (s=+1) runs -X -> +X; the south wall +X -> -X.
                Vector3 L(float x) => new(s * x, 0f, z);
                if (!door)
                {
                    WallRun(mb, L(-w), L(w), RoomWallTop, band);
                    continue;
                }

                WallRun(mb, L(-w), L(-doorHalf), RoomWallTop, band);
                WallRun(mb, L(doorHalf), L(w), RoomWallTop, band);
                WallRun(mb, L(-doorHalf), L(doorHalf), RoomWallTop, band, bottom: doorHeight);

                // Door reveal through the wall thickness to the corridor bulkhead.
                float zOut = cz + s * (w + 0.15f + 0.02f);
                Vector3 opening = new(0f, doorHeight / 2f, (z + zOut) / 2f);
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * doorHalf;
                    Vector3 a = new(x, 0f, z), d = new(x, 0f, zOut);
                    mb.Face(a, a + Vector3.up * doorHeight, d + Vector3.up * doorHeight, d, _structural, opening);
                }

                mb.Face(new Vector3(-doorHalf, doorHeight, z), new Vector3(-doorHalf, doorHeight, zOut),
                    new Vector3(doorHalf, doorHeight, zOut), new Vector3(doorHalf, doorHeight, z), _structural, opening);
                mb.Face(new Vector3(-doorHalf, 0f, z), new Vector3(-doorHalf, 0f, zOut),
                    new Vector3(doorHalf, 0f, zOut), new Vector3(doorHalf, 0f, z), _deck, opening);

                // Heavy pressure-door frame on the room side.
                float fz = z - s * 0.06f;
                mb.Box(new Vector3(-(doorHalf + 0.11f), doorHeight / 2f + 0.06f, fz), new Vector3(0.22f, doorHeight + 0.12f, 0.12f), _structural);
                mb.Box(new Vector3(doorHalf + 0.11f, doorHeight / 2f + 0.06f, fz), new Vector3(0.22f, doorHeight + 0.12f, 0.12f), _structural);
                mb.Box(new Vector3(0f, doorHeight + 0.17f, fz), new Vector3(doorHalf * 2f + 0.44f, 0.22f, 0.12f), _structural);
                // Glowing accent strips on the frame's inner edges, so exits read in the dark.
                float gz = fz - s * 0.065f;
                mb.Box(new Vector3(-(doorHalf + 0.06f), doorHeight / 2f + 0.05f, gz), new Vector3(0.03f, doorHeight - 0.1f, 0.012f), accentGlow);
                mb.Box(new Vector3(doorHalf + 0.06f, doorHeight / 2f + 0.05f, gz), new Vector3(0.03f, doorHeight - 0.1f, 0.012f), accentGlow);
                mb.Box(new Vector3(0f, doorHeight + 0.11f, gz), new Vector3(doorHalf * 2f + 0.15f, 0.03f, 0.012f), accentGlow);
            }

            // Chamfered overhead and ceiling.
            float cw = w - RoomChamfer;
            Vector3 C(float x, float y, float z) => new(x, y, cz + z);
            mb.Face(C(-cw, RoomCeiling, -cw), C(-cw, RoomCeiling, cw), C(cw, RoomCeiling, cw), C(cw, RoomCeiling, -cw), _hullDark);
            mb.Face(C(w, RoomWallTop, -w), C(cw, RoomCeiling, -cw), C(cw, RoomCeiling, cw), C(w, RoomWallTop, w), _hullMid);
            mb.Face(C(-w, RoomWallTop, w), C(-cw, RoomCeiling, cw), C(-cw, RoomCeiling, -cw), C(-w, RoomWallTop, -w), _hullMid);
            mb.Face(C(-w, RoomWallTop, w), C(w, RoomWallTop, w), C(cw, RoomCeiling, cw), C(-cw, RoomCeiling, cw), _hullMid);
            mb.Face(C(w, RoomWallTop, -w), C(-w, RoomWallTop, -w), C(-cw, RoomCeiling, -cw), C(cw, RoomCeiling, -cw), _hullMid);

            // Ribs on the side walls and beams across the ceiling, every 2m.
            for (int i = -2; i <= 2; i++)
            {
                float z = cz + i * 2f;
                foreach (float s in new[] { -1f, 1f })
                {
                    mb.Box(new Vector3(s * (w - 0.08f), RoomWallTop / 2f, z), new Vector3(0.16f, RoomWallTop, 0.22f), _structural);
                    // knee bracket up the chamfer
                    mb.Box(new Vector3(s * (w - 0.3f), RoomWallTop + 0.2f, z), new Vector3(0.6f, 0.4f, 0.2f), _structural);
                }

                mb.Box(new Vector3(0f, RoomCeiling - 0.14f, z), new Vector3(2f * cw + 0.2f, 0.28f, 0.2f), _structural, top: false);
            }

            // Pilasters on the end walls either side of the doors.
            foreach (float s in new[] { -1f, 1f })
            {
                foreach (float x in new[] { -2.45f, 2.45f })
                {
                    mb.Box(new Vector3(x, RoomWallTop / 2f, cz + s * (w - 0.08f)), new Vector3(0.22f, RoomWallTop, 0.16f), _structural);
                }
            }

            // Conduit runs under the chamfer: ShipWear.PipeRoom lays them once the props are in.

            // Ceiling light housings between beams.
            // Old tubes drift apart: every fixture gets its own colour temperature and output, a
            // few run warm on replacement tubes, and one per room is on its way out (flickers).
            var fixtures = new List<(Vector3 pos, bool on, Color color, float lumens)>();
            var lr = new System.Random(letter * 104729);
            int k = 0;
            foreach (float fz in new[] { -3f, 3f, -1f, 1f })
            {
                foreach (float fx in new[] { -2.6f, 2.6f })
                {
                    if (Mathf.Abs(fz) < 2f && fx < 0)
                    {
                        continue; // centre bays: one fixture each, keeps the room from reading as an office.
                    }

                    Vector3 p = new(fx, RoomCeiling, cz + fz);
                    bool on = k >= deadFixtures;
                    k++;
                    bool warm = lr.NextDouble() < 0.3;
                    Color tint = warm
                        ? Color.Lerp(new Color(1f, 0.82f, 0.62f), new Color(1f, 0.9f, 0.76f), (float)lr.NextDouble())
                        : Color.Lerp(new Color(0.86f, 0.93f, 1f), new Color(0.97f, 0.97f, 0.95f), (float)lr.NextDouble());
                    float lumens = 2200f * Mathf.Lerp(0.65f, 1.15f, (float)lr.NextDouble());
                    mb.Box(p + Vector3.down * 0.06f, new Vector3(2.2f, 0.12f, 0.42f), _structural, top: false);
                    mb.Face(p + new Vector3(-1f, -0.125f, -0.15f), p + new Vector3(-1f, -0.125f, 0.15f), p + new Vector3(1f, -0.125f, 0.15f), p + new Vector3(1f, -0.125f, -0.15f),
                        on ? (warm ? _lightOnWarm : _lightOn) : _lightOff, p + Vector3.down * 2f);
                    fixtures.Add((p + Vector3.down * 0.14f, on, tint, lumens));
                }
            }

            GameObject room = mb.Build($"Room_{name}", parent, "RoomStructure");
            if (windowSide != 0)
            {
                SpaceView(room.transform, windowSide, w, cz - 2f);
            }

            // Bounce fill: light off the deck lifting the ceiling out of pure black (what
            // real GI would do; much cheaper than tracing it).
            Light bounce = AreaLight(room.transform, new Vector3(0f, 0.05f, cz), new Vector2(10f, 10f), 160f, new Color(0.84f, 0.82f, 0.79f), shadows: false);
            bounce.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            bounce.name = "BounceFill";

            int flickerAt = lr.Next(deadFixtures, fixtures.Count);
            for (int i = 0; i < fixtures.Count; i++)
            {
                (Vector3 pos, bool on, Color tint, float lumens) = fixtures[i];
                if (!on)
                {
                    continue;
                }

                Light l = AreaLight(room.transform, pos, new Vector2(2f, 0.3f), lumens, tint, shadows: true);
                Light haze = ShipWear.LampHaze(room.transform, pos, tint, lumens * HazeScale, RoomCeiling - 0.2f, new Vector2(2f, 0.3f), 40);
                if (i == flickerAt)
                {
                    var flicker = l.gameObject.AddComponent<HullBreach.Gameplay.LightFlicker>();
                    var so = new SerializedObject(flicker);
                    so.FindProperty("_light").objectReferenceValue = l;
                    so.FindProperty("_follower").objectReferenceValue = haze;
                    so.FindProperty("_baseIntensity").floatValue = lumens;
                    so.FindProperty("_flickerAmount").floatValue = lumens * 0.25f;
                    so.FindProperty("_dropoutChancePerSecond").floatValue = 0.25f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            ShipWear.WeatherRoom(room.transform, cz, letter, northDoor, southDoor, doorHalf);

            ReflectionProbe(room.transform, new Vector3(0f, 1.6f, cz), new Vector3(2f * w, RoomCeiling, 2f * w));

            // Painted wayfinding. Projectors look into the surface they paint.
            float north = cz + w;
            Decal(room.transform, $"decal_sector_{letter}", new Vector3(-4.15f, 1.85f, north), Quaternion.identity, new Vector2(3f, 1.5f));
            char next = (char)(letter + 1);
            if (northDoor)
            {
                Decal(room.transform, $"decal_door_{letter}{next}", new Vector3(0f, 2.69f, north), Quaternion.identity, new Vector2(1.6f, 0.4f));
                Decal(room.transform, "decal_hazard_band", new Vector3(0f, 0f, north - 0.3f), Quaternion.Euler(90f, 0f, 0f), new Vector2(2.4f, 0.3f));
                Decal(room.transform, "decal_warn_vacuum", new Vector3(1.95f, 1.5f, north), Quaternion.identity, new Vector2(0.5f, 0.5f));
            }

            if (southDoor)
            {
                Decal(room.transform, "decal_hazard_band", new Vector3(0f, 0f, cz - w + 0.3f), Quaternion.Euler(90f, 0f, 0f), new Vector2(2.4f, 0.3f));
                // the way back, painted on the south wall's right-hand panel
                Decal(room.transform, $"decal_sector_{letter}", new Vector3(-4.15f, 1.85f, cz - w), Quaternion.Euler(0f, 180f, 0f), new Vector2(3f, 1.5f));
            }

            Decal(room.transform, "decal_warn_voltage", new Vector3(w, 1.5f, cz + 3f), Quaternion.Euler(0f, 90f, 0f), new Vector2(0.5f, 0.5f));
        }

        // ------------------------------------------------------------ props

        private static readonly Dictionary<string, (Mesh mesh, Material[] materials)> PropCache = new();

        /// <summary>
        /// Swap a primitive cube prop's mesh for a modelled one of the same
        /// size: the GameObject keeps its scale and collider, so gameplay and
        /// placement don't change. kind: "locker" (front +X), "crate", "rack" (fronts on +/-X).
        /// </summary>
        internal static void Skin(GameObject prop, string kind, Color accent)
        {
            Vector3 size = prop.transform.localScale;
            string key = $"{kind}_{size.x:0.00}x{size.y:0.00}x{size.z:0.00}_{ColorUtility.ToHtmlStringRGB(accent)}";
            if (!PropCache.TryGetValue(key, out var built))
            {
                var mb = new MeshBuilder { UnitScale = size };
                Material glow = Glow(accent, 5f);
                switch (kind)
                {
                    case "locker": LockerMesh(mb, size, glow); break;
                    case "crate": CrateMesh(mb, size, accent); break;
                    case "rack": RackMesh(mb, size, glow); break;
                    case "console": ConsoleMesh(mb, size, Glow(accent, 14f, "Screen_Readout")); break;
                    case "display": DisplayMesh(mb, size, Glow(accent, 14f, "Screen_Glyphs")); break;
                    case "keypad": KeypadMesh(mb, size, glow); break;
                    case "button": ButtonMesh(mb, size, Glow(accent, 10f)); break;
                }

                built = mb.BuildMesh("Prop_" + key.Replace('.', 'p'));
                PropCache[key] = built;
            }

            prop.GetComponent<MeshFilter>().sharedMesh = built.mesh;
            prop.GetComponent<MeshRenderer>().sharedMaterials = built.materials;
        }

        private static void LockerMesh(MeshBuilder mb, Vector3 s, Material glow)
        {
            Vector3 h = s * 0.5f;
            float fx = h.x; // front face plane (+X)
            mb.Box(new Vector3(-0.02f, 0f, 0f), new Vector3(s.x - 0.04f, s.y, s.z), _hullMid);
            mb.Box(new Vector3(0f, -h.y + 0.05f, 0f), new Vector3(s.x, 0.1f, s.z), _structural); // plinth
            mb.Box(new Vector3(0f, h.y - 0.03f, 0f), new Vector3(s.x, 0.06f, s.z + 0.02f), _structural); // cap
            // door with a recessed seam frame
            mb.Box(new Vector3(fx - 0.02f, 0.02f, 0f), new Vector3(0.02f, s.y - 0.22f, s.z - 0.08f), _hull);
            for (int i = 0; i < 4; i++)
            {
                mb.Box(new Vector3(fx - 0.005f, 0.55f + i * 0.05f, 0f), new Vector3(0.012f, 0.018f, s.z * 0.55f), _rubber); // vent slots
            }

            mb.Box(new Vector3(fx + 0.01f, 0f, s.z * 0.32f), new Vector3(0.04f, 0.28f, 0.03f), _structural); // handle
            mb.Box(new Vector3(fx - 0.005f, h.y - 0.22f, 0f), new Vector3(0.012f, 0.06f, s.z * 0.5f), glow); // name plate
        }

        private static void CrateMesh(MeshBuilder mb, Vector3 s, Color accent)
        {
            Vector3 h = s * 0.5f;
            Material panel = Paint(Color.Lerp(accent, new Color(0.3f, 0.32f, 0.3f), 0.55f));
            mb.Box(Vector3.zero, s - Vector3.one * 0.06f, panel);
            float t = 0.07f;
            // 12 frame edges
            foreach (float y in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    mb.Box(new Vector3(0f, y * (h.y - t / 2f), z * (h.z - t / 2f)), new Vector3(s.x, t, t), _structural);
                }

                foreach (float x in new[] { -1f, 1f })
                {
                    mb.Box(new Vector3(x * (h.x - t / 2f), y * (h.y - t / 2f), 0f), new Vector3(t, t, s.z), _structural);
                }
            }

            foreach (float x in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    mb.Box(new Vector3(x * (h.x - t / 2f), 0f, z * (h.z - t / 2f)), new Vector3(t, s.y, t), _structural);
                }
            }

            // latches on the sides
            foreach (float x in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(x * (h.x + 0.005f), h.y * 0.35f, 0f), new Vector3(0.03f, 0.1f, 0.16f), _rubber);
            }
        }

        private static void RackMesh(MeshBuilder mb, Vector3 s, Material glow)
        {
            Vector3 h = s * 0.5f;
            mb.Box(Vector3.zero, new Vector3(s.x - 0.06f, s.y - 0.04f, s.z - 0.04f), _rubber);
            float t = 0.06f;
            foreach (float x in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    mb.Box(new Vector3(x * (h.x - t / 2f), 0f, z * (h.z - t / 2f)), new Vector3(t, s.y, t), _structural);
                }
            }

            mb.Box(new Vector3(0f, h.y - 0.03f, 0f), new Vector3(s.x, 0.06f, s.z), _structural);
            mb.Box(new Vector3(0f, -h.y + 0.04f, 0f), new Vector3(s.x, 0.08f, s.z), _structural);
            // server units on both X faces, each with an LED strip
            foreach (float x in new[] { -1f, 1f })
            {
                float fx = x * (h.x - 0.03f);
                for (int i = 0; i < 9; i++)
                {
                    float y = -h.y + 0.2f + i * 0.21f;
                    mb.Box(new Vector3(fx, y, 0f), new Vector3(0.03f, 0.17f, s.z - 0.16f), i % 3 == 1 ? _hullMid : _structural);
                    mb.Box(new Vector3(fx + x * 0.02f, y + 0.04f, -s.z * 0.28f), new Vector3(0.01f, 0.015f, s.z * 0.2f), glow);
                    if (i % 2 == 0)
                    {
                        mb.Box(new Vector3(fx + x * 0.02f, y - 0.03f, s.z * 0.2f), new Vector3(0.01f, 0.012f, 0.03f), glow);
                    }
                }
            }
        }

        // Puzzle hardware. Fronts face local -Z (toward where players stand).

        private static void ConsoleMesh(MeshBuilder mb, Vector3 s, Material screen)
        {
            Vector3 h = s * 0.5f;
            mb.Box(new Vector3(0f, -0.1f, 0.05f), new Vector3(s.x, s.y - 0.2f, s.z - 0.1f), _hullMid);
            mb.Box(new Vector3(0f, -h.y + 0.05f, 0.05f), new Vector3(s.x + 0.04f, 0.1f, s.z - 0.06f), _structural);
            // angled desk top
            Vector3 a = new(-h.x, h.y - 0.2f, -h.z), b = new(-h.x, h.y, h.z), c = new(h.x, h.y, h.z), d = new(h.x, h.y - 0.2f, -h.z);
            mb.Face(a, b, c, d, _structural, new Vector3(0f, 5f, -5f));
            mb.Face(a + new Vector3(0.08f, 0.012f, 0.08f), b + new Vector3(0.08f, 0.012f, -0.12f), c + new Vector3(-0.08f, 0.012f, -0.12f), d + new Vector3(-0.08f, 0.012f, 0.08f), screen, new Vector3(0f, 5f, -5f));
            mb.Box(new Vector3(0f, -0.15f, -h.z - 0.01f), new Vector3(s.x - 0.2f, 0.06f, 0.02f), _rubber);
            mb.Box(new Vector3(0f, h.y + 0.25f, h.z - 0.05f), new Vector3(s.x * 0.8f, 0.5f, 0.06f), _structural); // upright screen back
            mb.Box(new Vector3(0f, h.y + 0.27f, h.z - 0.085f), new Vector3(s.x * 0.72f, 0.4f, 0.01f), screen);
        }

        private static void DisplayMesh(MeshBuilder mb, Vector3 s, Material screen)
        {
            Vector3 h = s * 0.5f;
            mb.Box(Vector3.zero, s, _structural);
            mb.Box(new Vector3(0f, 0f, -h.z - 0.004f), new Vector3(s.x - 0.16f, s.y - 0.16f, 0.01f), screen);
            foreach (float x in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(x * (h.x + 0.04f), 0f, 0f), new Vector3(0.08f, s.y + 0.1f, s.z + 0.06f), _hullMid); // side brackets
            }
        }

        private static void KeypadMesh(MeshBuilder mb, Vector3 s, Material led)
        {
            Vector3 h = s * 0.5f;
            mb.Box(Vector3.zero, s, _structural);
            mb.Box(new Vector3(0f, -0.04f, -h.z - 0.01f), new Vector3(s.x - 0.12f, s.y - 0.2f, 0.02f), _hull);
            mb.Box(new Vector3(0f, h.y - 0.06f, -h.z - 0.012f), new Vector3(s.x - 0.2f, 0.03f, 0.01f), led);
        }

        private static void ButtonMesh(MeshBuilder mb, Vector3 s, Material cap)
        {
            Vector3 h = s * 0.5f;
            mb.Box(new Vector3(0f, 0f, 0.03f), new Vector3(s.x, s.y, s.z - 0.06f), _structural);
            mb.Box(new Vector3(0f, 0f, -h.z + 0.02f), new Vector3(s.x * 0.62f, s.y * 0.62f, 0.06f), cap);
            mb.Box(new Vector3(0f, 0f, -h.z + 0.04f), new Vector3(s.x * 0.8f, s.y * 0.8f, 0.03f), _rubber);
        }

        // ------------------------------------------------------------ viewports

        private const float WindowTop = 2.5f;
        private static Material _glass, _space;

        /// <summary>Opening through the side wall at x, from z0 to z1 between BandTop and WindowTop.</summary>
        private static void BuildViewport(MeshBuilder mb, float s, float x, float z0, float z1)
        {
            float depth = 0.35f;
            float xo = x + s * depth;
            Vector3 centre = new(x + s * depth / 2f, (BandTop + WindowTop) / 2f, (z0 + z1) / 2f);
            mb.Face(new Vector3(x, BandTop, z0), new Vector3(xo, BandTop, z0), new Vector3(xo, BandTop, z1), new Vector3(x, BandTop, z1), _structural, centre); // sill
            mb.Face(new Vector3(x, WindowTop, z0), new Vector3(xo, WindowTop, z0), new Vector3(xo, WindowTop, z1), new Vector3(x, WindowTop, z1), _structural, centre); // head
            foreach (float z in new[] { z0, z1 })
            {
                mb.Face(new Vector3(x, BandTop, z), new Vector3(x, WindowTop, z), new Vector3(xo, WindowTop, z), new Vector3(xo, BandTop, z), _structural, centre);
            }

            // Heavy frame on the room side and a centre mullion.
            float fx = x - s * 0.06f;
            float len = z1 - z0 + 0.3f;
            mb.Box(new Vector3(fx, BandTop - 0.04f, (z0 + z1) / 2f), new Vector3(0.14f, 0.12f, len), _structural);
            mb.Box(new Vector3(fx, WindowTop + 0.06f, (z0 + z1) / 2f), new Vector3(0.14f, 0.14f, len), _structural);
            foreach (float z in new[] { z0, z1 })
            {
                mb.Box(new Vector3(fx, (BandTop + WindowTop) / 2f, z), new Vector3(0.14f, WindowTop - BandTop + 0.2f, 0.16f), _structural);
            }

            // Thick glazing near the outer face.
            _glass ??= GlassMaterial();
            float gx = x + s * (depth - 0.05f);
            mb.Face(new Vector3(gx, BandTop, z0), new Vector3(gx, WindowTop, z0), new Vector3(gx, WindowTop, z1), new Vector3(gx, BandTop, z1), _glass, centre - new Vector3(s, 0f, 0f));
        }

        private static Material GlassMaterial()
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "ViewportGlass" };
            HDMaterial.SetSurfaceType(m, transparent: true);
            m.SetColor("_BaseColor", new Color(0.55f, 0.65f, 0.75f, 0.12f));
            m.SetFloat("_Smoothness", 0.97f);
            m.SetFloat("_Metallic", 0f);
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial("ViewportGlass", m);
        }

        /// <summary>
        /// A huge emissive backdrop far outside the window: far enough that it
        /// parallaxes like real distance when you move past the glass.
        /// </summary>
        private static void SpaceView(Transform parent, int side, float w, float z)
        {
            if (_space == null)
            {
                var m = new Material(Shader.Find("HDRP/Unlit")) { name = "SpaceBackdrop" };
                m.SetTexture("_UnlitColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/Space_Backdrop.png"));
                m.SetColor("_UnlitColor", Color.black);
                // Drive it through emission in nits so it holds up under the interior's
                // auto-exposure (unlit colour alone is ~1 nit and vanishes).
                m.SetTexture("_EmissiveColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{KitRoot}/Space_Backdrop.png"));
                m.SetColor("_EmissiveColor", Color.white * 90f);
                HDMaterial.ValidateMaterial(m);
                _space = SaveMaterial("SpaceBackdrop", m);
            }

            const float distance = 45f;
            Transform spaceRoot = ShipWear.VariantRoot(parent, "View_Space", HullBreach.Gameplay.ShipVariantRoot.Variant.Space);
            Transform planetRoot = ShipWear.VariantRoot(parent, "View_Planet", HullBreach.Gameplay.ShipVariantRoot.Variant.Crashed);
            Backdrop(spaceRoot, "SpaceBackdrop", _space, new Vector3(side * (w + distance), 1.8f, z), side, new Vector2(150f, 75f));
            // The planet's near ridgeline sits about a third of the way up its image: drop
            // it to eye height so the window frames the ground, not just sky.
            Backdrop(planetRoot, "PlanetBackdrop", ShipWear.Planet(), new Vector3(side * (w + distance), 9.1f, z), side, new Vector2(100f, 50f));

            // Dusk light falling in through the glass.
            Light glow = AreaLight(planetRoot, new Vector3(side * (w - 0.3f), (BandTop + WindowTop) / 2f, z), new Vector2(3.6f, 1.2f), 1400f,
                new Color(1f, 0.82f, 0.62f), shadows: false);
            glow.transform.rotation = Quaternion.LookRotation(new Vector3(-side, -0.3f, 0f));
            glow.name = "WindowDaylight";
        }

        private static void Backdrop(Transform parent, string name, Material mat, Vector3 pos, int side, Vector2 size)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.position = pos;
            // Quad faces -Z; turn it to face back toward the room.
            quad.transform.rotation = Quaternion.Euler(0f, side > 0 ? 90f : -90f, 0f);
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ------------------------------------------------------------ corridors

        // Right half of the corridor cross-section, floor centre to ceiling centre.
        private static readonly Vector2[] CorridorProfile =
        {
            new(CorridorHalf, 0f), new(CorridorHalf, CorridorWallTop), new(CorridorCeilingHalf, CorridorCeiling), new(0f, CorridorCeiling),
        };

        /// <summary>
        /// A corridor: chamfered tube with structural frames every 2m, a
        /// grated walkway, conduits, ceiling light strips (some dead), and
        /// pressure-door bulkheads at both ends.
        /// </summary>
        internal static void BuildCorridor(Transform parent, string name, float cz, float length, float doorHalf, float doorHeight,
            Color fromAccent, Color toAccent, char toLetter, int frameBase)
        {
            var mb = new MeshBuilder { Target = c => new Vector3(0f, 1.3f, c.z) };
            float z0 = cz - length / 2f, z1 = cz + length / 2f;
            Material bandMat = _hullMid;

            // Floor: deck with a grated centre walkway and kerbs.
            mb.Face(new Vector3(-CorridorHalf, 0f, z0), new Vector3(-CorridorHalf, 0f, z1), new Vector3(-0.5f, 0f, z1), new Vector3(-0.5f, 0f, z0), _deck);
            mb.Face(new Vector3(0.5f, 0f, z0), new Vector3(0.5f, 0f, z1), new Vector3(CorridorHalf, 0f, z1), new Vector3(CorridorHalf, 0f, z0), _deck);
            mb.Face(new Vector3(-0.5f, 0f, z0), new Vector3(-0.5f, 0f, z1), new Vector3(0.5f, 0f, z1), new Vector3(0.5f, 0f, z0), _grate);
            foreach (float s in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(s * 0.52f, 0.01f, cz), new Vector3(0.04f, 0.02f, length), _structural, bottom: false);
            }

            // Walls, chamfers, ceiling.
            foreach (float s in new[] { -1f, 1f })
            {
                // Wall: seen from inside, the east wall (s=+1) runs -Z -> +Z.
                Vector3 a = new(s * CorridorHalf, 0f, s > 0 ? z0 : z1);
                Vector3 b = new(s * CorridorHalf, 0f, s > 0 ? z1 : z0);
                WallRun(mb, a, b, CorridorWallTop, bandMat, upper: _hullCorridor); // grubbier than the rooms: no one cleans the crawlways

                Vector3 lo0 = new(s * CorridorHalf, CorridorWallTop, s > 0 ? z0 : z1);
                Vector3 lo1 = new(s * CorridorHalf, CorridorWallTop, s > 0 ? z1 : z0);
                Vector3 hi0 = new(s * CorridorCeilingHalf, CorridorCeiling, s > 0 ? z0 : z1);
                Vector3 hi1 = new(s * CorridorCeilingHalf, CorridorCeiling, s > 0 ? z1 : z0);
                mb.Face(lo0, hi0, hi1, lo1, _hullDark);
            }

            mb.Face(new Vector3(-CorridorCeilingHalf, CorridorCeiling, z1), new Vector3(-CorridorCeilingHalf, CorridorCeiling, z0),
                new Vector3(CorridorCeilingHalf, CorridorCeiling, z0), new Vector3(CorridorCeilingHalf, CorridorCeiling, z1), _hullDark);

            // Structural frames every 2m: a ring following the profile, 0.14m deep into the corridor, 0.22m thick.
            int frames = Mathf.FloorToInt(length / 2f);
            for (int i = 1; i < frames; i++)
            {
                float z = z0 + i * 2f;
                FrameRing(mb, z, 0.14f, 0.22f, _structural);
            }

            // Conduits low on both walls, and a cable tray on the ceiling.
            foreach (float s in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(s * (CorridorHalf - 0.1f), 1.85f, cz), new Vector3(0.14f, 0.1f, length), _structural);
            }

            // Handrails on standoffs along both walls.
            foreach (float s in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(s * (CorridorHalf - 0.1f), 1.0f, cz), new Vector3(0.05f, 0.05f, length - 0.6f), _structural);
                for (float z = z0 + 1f; z < z1 - 0.5f; z += 2f)
                {
                    mb.Box(new Vector3(s * (CorridorHalf - 0.05f), 1.0f, z), new Vector3(0.1f, 0.03f, 0.03f), _structural);
                }
            }

            // Ceiling light strips in every other bay.
            var lights = new List<(Vector3 pos, bool on, bool flicker)>();
            for (int i = 0; i < frames; i++)
            {
                if (i % 2 == 1)
                {
                    continue;
                }

                float z = z0 + i * 2f + 1f;
                int n = i / 2;
                bool dead = n % 3 == 2;
                Vector3 p = new(0f, CorridorCeiling, z);
                mb.Box(p + Vector3.down * 0.05f, new Vector3(0.36f, 0.1f, 1.5f), _structural, top: false);
                mb.Face(p + new Vector3(-0.12f, -0.105f, -0.65f), p + new Vector3(-0.12f, -0.105f, 0.65f), p + new Vector3(0.12f, -0.105f, 0.65f), p + new Vector3(0.12f, -0.105f, -0.65f),
                    dead ? _lightOff : _lightOn, p + Vector3.down * 2f);
                lights.Add((p + Vector3.down * 0.12f, !dead, n % 3 == 1));
            }

            // Pressure-door bulkheads at both ends: a plate with the 2.4 x 2.2 opening cut out.
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s < 0 ? z0 : z1;
                Bulkhead(mb, z, -s, doorHalf, doorHeight);
            }

            GameObject corridor = mb.Build($"Corridor_{name}", parent, "CorridorStructure");

            int lseed = 7;
            foreach (char c in name)
            {
                lseed = lseed * 31 + c;
            }

            var lr = new System.Random(lseed);
            foreach ((Vector3 pos, bool on, bool flicker) in lights)
            {
                if (!on)
                {
                    continue;
                }

                float warmth = (float)lr.NextDouble();
                Color tint = warmth < 0.3f ? new Color(1f, 0.86f, 0.7f) : Color.Lerp(new Color(0.85f, 0.92f, 1f), new Color(0.96f, 0.96f, 0.94f), warmth);
                Light l = AreaLight(corridor.transform, pos, new Vector2(0.24f, 1.3f), 650f * Mathf.Lerp(0.6f, 1.1f, (float)lr.NextDouble()), tint, shadows: false);
                Light haze = ShipWear.LampHaze(corridor.transform, pos, tint, l.intensity * HazeScale * 1.6f, pos.y - 0.1f, new Vector2(0.24f, 1.3f), 18);
                if (flicker)
                {
                    var f = l.gameObject.AddComponent<HullBreach.Gameplay.LightFlicker>();
                    var so = new SerializedObject(f);
                    so.FindProperty("_light").objectReferenceValue = l;
                    so.FindProperty("_follower").objectReferenceValue = haze;
                    so.FindProperty("_baseIntensity").floatValue = l.intensity;
                    so.FindProperty("_flickerAmount").floatValue = l.intensity * 0.45f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            ReflectionProbe(corridor.transform, new Vector3(0f, 1.3f, cz), new Vector3(2f * CorridorHalf, CorridorCeiling, length));
            foreach (float s in new[] { -1f, 1f })
            {
                Light bounce = AreaLight(corridor.transform, new Vector3(0f, 0.05f, cz + s * length / 4f), new Vector2(2.4f, length / 2f - 0.5f), 70f, new Color(0.84f, 0.82f, 0.79f), shadows: false);
                bounce.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                bounce.name = "BounceFill";
            }

            // Painted wayfinding: arrows toward the next sector, frame numbers, hazard bands at the doors.
            for (float z = z0 + 5f; z < z1 - 4f; z += 8f)
            {
                Decal(corridor.transform, $"decal_floor_to_{toLetter}", new Vector3(0.9f, 0f, z), Quaternion.Euler(90f, 0f, 0f), new Vector2(0.7f, 1.4f));
                Decal(corridor.transform, $"decal_floor_to_{toLetter}", new Vector3(-0.9f, 0f, z), Quaternion.Euler(90f, 0f, 0f), new Vector2(0.7f, 1.4f));
            }

            for (int i = 2; i < frames; i += 4)
            {
                float z = z0 + i * 2f + 0.5f;
                int n = (frameBase + i / 4) % 8 + 1;
                Decal(corridor.transform, $"decal_frame_{n:00}", new Vector3(CorridorHalf, 1.55f, z + 0.55f), Quaternion.Euler(0f, 90f, 0f), new Vector2(0.7f, 0.35f), 0.1f);
                Decal(corridor.transform, $"decal_frame_{n:00}", new Vector3(-CorridorHalf, 1.55f, z - 0.55f), Quaternion.Euler(0f, -90f, 0f), new Vector2(0.7f, 0.35f), 0.1f);
            }

            foreach (float s in new[] { -1f, 1f })
            {
                float z = s < 0 ? z0 + 0.55f : z1 - 0.55f;
                Decal(corridor.transform, "decal_hazard_band", new Vector3(0f, 0f, z), Quaternion.Euler(90f, 0f, 0f), new Vector2(2.7f, 0.34f));
            }

            Decal(corridor.transform, "decal_warn_vacuum", new Vector3(CorridorHalf, 1.45f, z0 + 1.3f), Quaternion.Euler(0f, 90f, 0f), new Vector2(0.45f, 0.45f));
            Decal(corridor.transform, "decal_warn_voltage", new Vector3(-CorridorHalf, 1.45f, z1 - 1.3f), Quaternion.Euler(0f, -90f, 0f), new Vector2(0.45f, 0.45f));
            ShipWear.WeatherCorridor(corridor.transform, name, cz, length, CorridorHalf, CorridorWallTop, CorridorCeiling);
            ShipWear.PipeCorridor(corridor.transform, name, cz, length, CorridorHalf);
            ShipWear.TracesCorridor(corridor.transform, cz, length);
        }

        private static Vector2[] Offset(Vector2[] profile, float inset)
        {
            // Move each vertex inward along the average of its adjacent segment normals.
            var r = new Vector2[profile.Length];
            for (int i = 0; i < profile.Length; i++)
            {
                Vector2 nPrev = i > 0 ? Inward(profile[i - 1], profile[i]) : Vector2.zero;
                Vector2 nNext = i < profile.Length - 1 ? Inward(profile[i], profile[i + 1]) : Vector2.zero;
                Vector2 n = (nPrev + nNext).normalized;
                float scale = (nPrev != Vector2.zero && nNext != Vector2.zero) ? 1f / Mathf.Max(0.5f, Vector2.Dot(n, nPrev)) : 1f;
                if (i == 0)
                {
                    n = nNext; // floor end: move straight in, stay on the floor
                }

                if (i == profile.Length - 1)
                {
                    n = nPrev; // ceiling centre: move straight down
                }

                r[i] = profile[i] + n * inset * scale;
            }

            return r;
        }

        private static Vector2 Inward(Vector2 a, Vector2 b)
        {
            // Profile runs floor->ceiling on the right half (+X); inward is to the left of travel.
            Vector2 d = (b - a).normalized;
            return new Vector2(-d.y, d.x);
        }

        private static void FrameRing(MeshBuilder mb, float z, float inset, float thickness, Material m)
        {
            Vector2[] outer = CorridorProfile;
            Vector2[] inner = Offset(outer, inset);
            float za = z - thickness / 2f, zb = z + thickness / 2f;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 P(Vector2 p, float zz) => new(s * p.x, p.y, zz);
                for (int i = 0; i < outer.Length - 1; i++)
                {
                    Vector2 o0 = outer[i], o1 = outer[i + 1], i0 = inner[i], i1 = inner[i + 1];
                    mb.Face(P(i0, za), P(i1, za), P(i1, zb), P(i0, zb), m); // inner face, toward the corridor axis
                    Vector3 cA = (P(o0, za) + P(i1, za)) * 0.5f;
                    mb.Face(P(o0, za), P(o1, za), P(i1, za), P(i0, za), m, cA + Vector3.back);
                    Vector3 cB = (P(o0, zb) + P(i1, zb)) * 0.5f;
                    mb.Face(P(o0, zb), P(o1, zb), P(i1, zb), P(i0, zb), m, cB + Vector3.forward);
                }
            }
        }

        /// <summary>End plate of a corridor, facing along `facing` (+1 = +Z), with a door opening.</summary>
        private static void Bulkhead(MeshBuilder mb, float z, float facing, float doorHalf, float doorHeight)
        {
            void Rect(float x0, float y0, float x1, float y1)
            {
                // Visible from the +facing side: for facing +Z the viewer looks -Z, so +X is to their left.
                if (facing > 0)
                {
                    mb.Quad(new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), new Vector3(x0, y0, z), _hullDark);
                }
                else
                {
                    mb.Quad(new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y0, z), _hullDark);
                }
            }

            Rect(-CorridorHalf, 0f, -doorHalf, doorHeight);
            Rect(doorHalf, 0f, CorridorHalf, doorHeight);
            Rect(-CorridorHalf, doorHeight, CorridorHalf, CorridorCeiling);

            // A heavy frame around the opening on the corridor side.
            float fz = z + facing * 0.07f;
            mb.Box(new Vector3(-(doorHalf + 0.07f), doorHeight / 2f, fz), new Vector3(0.14f, doorHeight, 0.14f), _structural);
            mb.Box(new Vector3(doorHalf + 0.07f, doorHeight / 2f, fz), new Vector3(0.14f, doorHeight, 0.14f), _structural);
            mb.Box(new Vector3(0f, doorHeight + 0.09f, fz), new Vector3(2f * doorHalf + 0.28f, 0.18f, 0.14f), _structural);
        }

        // ------------------------------------------------------------ lights, probes, decals

        // Fog-only lumens under each lamp, as a share of the lamp's own output.
        private const float HazeScale = 3.2f;

        internal static Light AreaLight(Transform parent, Vector3 worldPos, Vector2 size, float lumens, Color color, bool shadows)
        {
            var go = new GameObject("CeilingLight");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // emit straight down
            HDAdditionalLightData hd = go.AddHDLight(LightType.Rectangle);
            Light l = go.GetComponent<Light>();
            hd.SetAreaLightSize(size);
            l.color = color;
            l.lightUnit = LightUnit.Lumen;
            l.intensity = lumens;
            l.range = 9f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        private static void ReflectionProbe(Transform parent, Vector3 worldCenter, Vector3 size)
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.SetParent(parent, false);
            go.transform.position = worldCenter;
            var probe = go.AddComponent<UnityEngine.ReflectionProbe>();
            probe.size = size;
            var hd = go.AddComponent<HDAdditionalReflectionData>();
            hd.mode = ProbeSettings.Mode.Realtime;
            hd.realtimeMode = ProbeSettings.RealtimeMode.OnEnable;
            hd.influenceVolume.shape = InfluenceShape.Box;
            hd.influenceVolume.boxSize = size;
            hd.influenceVolume.boxBlendDistancePositive = Vector3.one * 0.5f;
            hd.influenceVolume.boxBlendDistanceNegative = Vector3.one * 0.5f;
        }

        /// <summary>
        /// A painted graphic projected onto whatever surface is at `worldPos`.
        /// The projector looks along its local +Z, so for a wall the rotation
        /// faces INTO the wall, and for the floor it is Euler(90,0,0).
        /// </summary>
        internal static DecalProjector Decal(Transform parent, string texture, Vector3 worldPos, Quaternion rotation, Vector2 size, float depth = 0.3f, Vector2? tiles = null,
            float smoothness = 0.35f)
        {
            Material m = DecalMaterial(texture, smoothness);
            if (m == null)
            {
                return null;
            }

            var go = new GameObject("Decal_" + texture);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = rotation;
            var p = go.AddComponent<DecalProjector>();
            p.material = m;
            p.size = new Vector3(size.x, size.y, depth);
            p.pivot = Vector3.zero;
            p.drawDistance = 60f;
            p.fadeFactor = 1f;
            if (tiles.HasValue)
            {
                p.uvScale = tiles.Value; // repeats the (clamped) texture across the projector via its UV transform
            }

            return p;
        }
    }
}
