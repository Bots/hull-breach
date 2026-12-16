using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Turns the Poly Haven CC0 models in Assets/Art/ThirdParty into HDRP-ready
    /// prefabs: sets texture import types, packs metal/roughness into an HDRP
    /// mask map, builds one HDRP/Lit material per model and saves a prefab per
    /// model (and per part, for the modular kits) under ThirdParty/Prefabs.
    /// </summary>
    public static class ThirdPartyProps
    {
        public const string Root = "Assets/Art/ThirdParty/PolyHaven/Models";
        public const string PrefabRoot = "Assets/Art/ThirdParty/Prefabs";

        private static readonly Dictionary<string, GameObject> Cache = new();

        [MenuItem("Hull Breach/Third Party/Dump Model Info")]
        public static void DumpInfo()
        {
            Prepare();
            foreach (string dir in Directory.GetDirectories(Root))
            {
                string name = Path.GetFileName(dir);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/{name}_1k.fbx");
                GameObject model = asset == null ? null : (GameObject)Object.Instantiate(asset);
                if (model == null)
                {
                    Debug.Log($"[TPP] {name}: no fbx");
                    continue;
                }

                var sb = new System.Text.StringBuilder($"[TPP] {name}: {Bounds(model).size:F2}\n");
                foreach (Transform c in model.transform)
                {
                    sb.Append($"    {c.name} pos {c.localPosition:F2} size {Bounds(c.gameObject).size:F2}\n");
                }

                Debug.Log(sb.ToString());
                Object.DestroyImmediate(model);
            }
        }

        private static bool _prepared;

        /// <summary>Import settings, mask maps and materials. Idempotent and cheap after the first run.</summary>
        public static void Prepare()
        {
            if (_prepared)
            {
                return;
            }

            _prepared = true;
            foreach (string dir in Directory.GetDirectories(Root))
            {
                foreach (string set in TextureSets(dir))
                {
                    BuildSetMaterial(dir, set);
                }
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>Texture-set prefixes in a model's textures folder, e.g. ".../textures/foo_body" for foo_body_diff_1k.png.</summary>
        private static IEnumerable<string> TextureSets(string dir)
        {
            string texDir = $"{dir}/textures";
            if (!Directory.Exists(texDir))
            {
                return Enumerable.Empty<string>();
            }

            return Directory.GetFiles(texDir)
                .Where(f => f.Contains("_diff_1k.") && !f.EndsWith(".meta"))
                .Select(f => f.Replace('\\', '/').Substring(0, f.Replace('\\', '/').IndexOf("_diff_1k.")))
                .Distinct()
                .OrderBy(x => x);
        }

        private static string FindTex(string set, string kind) =>
            new[] { "png", "jpg", "exr" }.Select(e => $"{set}_{kind}_1k.{e}").FirstOrDefault(File.Exists);

        private static Material BuildSetMaterial(string dir, string set)
        {
            string setName = Path.GetFileName(set);
            string matPath = $"{dir}/{setName}_HDRP.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null)
            {
                return existing;
            }

            string diff = FindTex(set, "diff"), nor = FindTex(set, "nor_gl"), metalPath = FindTex(set, "metal"), roughPath = FindTex(set, "rough");
            string emis = FindTex(set, "emission") ?? FindTex(set, "emissive");
            if (nor != null) SetImporter(nor, TextureImporterType.NormalMap, false);
            if (metalPath != null) SetImporter(metalPath, TextureImporterType.Default, true, linear: true);
            if (roughPath != null) SetImporter(roughPath, TextureImporterType.Default, true, linear: true);

            string maskPath = $"{set}_mask_1k.png";
            if (!File.Exists(maskPath) && roughPath != null)
            {
                var metal = metalPath == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(metalPath);
                var rough = AssetDatabase.LoadAssetAtPath<Texture2D>(roughPath);
                int w = rough.width, h = rough.height;
                Color[] r = rough.GetPixels();
                Color[] m = metal != null && metal.width == w ? metal.GetPixels() : null;
                var px = new Color[r.Length];
                for (int i = 0; i < r.Length; i++)
                {
                    px[i] = new Color(m != null ? m[i].r : 0f, 1f, 0f, 1f - r[i].r);
                }

                var mask = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                mask.SetPixels(px);
                File.WriteAllBytes(maskPath, mask.EncodeToPNG());
                AssetDatabase.ImportAsset(maskPath);
                SetImporter(maskPath, TextureImporterType.Default, false, linear: true);
            }

            // Foliage ships its cutout as a separate alpha map: fold it into the base colour's alpha.
            string alphaPath = FindTex(set, "alpha");
            bool cutout = false;
            if (alphaPath != null && diff != null)
            {
                string merged = $"{set}_diffalpha_1k.png";
                if (!File.Exists(merged))
                {
                    SetImporter(diff, TextureImporterType.Default, true);
                    SetImporter(alphaPath, TextureImporterType.Default, true, linear: true);
                    var d = AssetDatabase.LoadAssetAtPath<Texture2D>(diff);
                    var a = AssetDatabase.LoadAssetAtPath<Texture2D>(alphaPath);
                    Color[] dp = d.GetPixels(), ap = a.width == d.width ? a.GetPixels() : null;
                    for (int i = 0; i < dp.Length && ap != null; i++)
                    {
                        dp[i].a = ap[i].r;
                    }

                    var t = new Texture2D(d.width, d.height, TextureFormat.RGBA32, false);
                    t.SetPixels(dp);
                    File.WriteAllBytes(merged, t.EncodeToPNG());
                    AssetDatabase.ImportAsset(merged);
                }

                diff = merged;
                cutout = true;
            }

            var mat = new Material(Shader.Find("HDRP/Lit"));
            mat.SetTexture("_BaseColorMap", diff == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(diff));
            if (cutout)
            {
                mat.SetFloat("_AlphaCutoffEnable", 1f);
                mat.SetFloat("_AlphaCutoff", 0.4f);
                mat.SetFloat("_DoubleSidedEnable", 1f); // fronds and leaves are single planes
            }
            mat.SetTexture("_NormalMap", nor == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(nor));
            if (File.Exists(maskPath))
            {
                mat.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
                mat.SetFloat("_MetallicRemapMax", 1f);
                mat.SetFloat("_SmoothnessRemapMax", 1f);
            }

            if (emis != null)
            {
                mat.SetTexture("_EmissiveColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emis));
                mat.SetColor("_EmissiveColor", Color.white * 40f);
            }

            if (setName.Contains("cables") || setName.Contains("rack"))
            {
                mat.SetFloat("_AlphaCutoffEnable", 1f);
                mat.SetFloat("_AlphaCutoff", 0.5f);
            }

            HDMaterial.ValidateMaterial(mat);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
        }

        /// <summary>The kit material for an FBX material slot: the texture set whose name best matches it.</summary>
        private static Material MaterialFor(string model, Material slot)
        {
            string dir = $"{Root}/{model}";
            string[] sets = TextureSets(dir).Select(Path.GetFileName).ToArray();
            string slotName = slot == null ? "" : slot.name.ToLowerInvariant();
            string best = sets.FirstOrDefault(x => x.ToLowerInvariant() == slotName)
                ?? sets.Where(x => slotName.Contains(x.ToLowerInvariant()) || x.ToLowerInvariant().Contains(slotName) && slotName.Length > 0)
                    .OrderByDescending(x => x.Length).FirstOrDefault()
                ?? sets.FirstOrDefault();
            return best == null ? null : AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{best}_HDRP.mat");
        }

        private static void SetImporter(string path, TextureImporterType type, bool readable, bool linear = false)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
            {
                return;
            }

            bool srgb = !linear && type == TextureImporterType.Default;
            if (ti.textureType == type && ti.isReadable == readable && ti.sRGBTexture == srgb)
            {
                return;
            }

            ti.textureType = type;
            ti.isReadable = readable;
            ti.sRGBTexture = srgb;
            ti.SaveAndReimport();
        }

        /// <summary>
        /// Prefab for a whole model, or one named part of a modular kit (child
        /// name). The part is re-centred so its pivot sits at the bottom-centre of
        /// its bounds, and every renderer gets the model's HDRP material.
        /// </summary>
        public static GameObject Prefab(string model, string part = null)
        {
            string key = part == null ? model : $"{model}__{part}";
            if (Cache.TryGetValue(key, out GameObject cached) && cached != null)
            {
                return cached;
            }

            Prepare();
            Directory.CreateDirectory(PrefabRoot);
            string path = $"{PrefabRoot}/{key}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                return Cache[key] = existing;
            }

            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{model}/{model}_1k.fbx");
            var inst = (GameObject)Object.Instantiate(src);
            GameObject content = inst;
            if (part != null)
            {
                Transform t = inst.transform.Find(part) ?? inst.GetComponentsInChildren<Transform>().First(x => x.name == part);
                content = t.gameObject;
                content.transform.SetParent(null, true);
                Object.DestroyImmediate(inst);
            }

            foreach (Renderer r in content.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(slot => MaterialFor(model, slot)).ToArray();
            }

            var root = new GameObject(key);
            Bounds b = Bounds(content);
            content.transform.SetParent(root.transform, true);
            content.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return Cache[key] = saved;
        }

        /// <summary>Place a prefab instance; size of the model's bounds is returned through the out param.</summary>
        public static GameObject Place(Transform parent, string model, string part, Vector3 pos, float yaw, float scale = 1f)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(model, part), parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        // Poly Haven models face +Z. Wall half-extent of the 12m rooms (inner collision face).
        private const float Half = 5.85f;

        /// <summary>
        /// Stand a model against a room wall, facing into the room. wall: N/S/E/W.
        /// `along` is the offset along the wall (x for N/S, z offset from cz for E/W).
        /// Solid props get a box collider so players don't walk through them.
        /// </summary>
        public static GameObject OnWall(Transform parent, string model, string part, char wall, float cz, float along, float y, bool solid, float gap = 0.06f)
        {
            Prefab(model, part);
            float yaw = wall switch { 'N' => 180f, 'S' => 0f, 'E' => -90f, _ => 90f };
            GameObject go = Place(parent, model, part, Vector3.zero, yaw);
            Bounds b = Bounds(go);
            // depth of the prop perpendicular to its wall, after rotation
            float depth = wall is 'N' or 'S' ? b.size.z : b.size.x;
            float inset = Half - gap - depth / 2f;
            Vector3 pos = wall switch
            {
                'N' => new Vector3(along, y, cz + inset),
                'S' => new Vector3(along, y, cz - inset),
                'E' => new Vector3(inset, y, cz + along),
                _ => new Vector3(-inset, y, cz + along),
            };
            go.transform.position = pos - new Vector3(b.center.x, 0f, b.center.z);
            if (solid)
            {
                Bounds wb = Bounds(go);
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(wb.center);
                Vector3 sz = wb.size;
                box.size = wall is 'E' or 'W' ? new Vector3(sz.z, sz.y, sz.x) : sz;
            }

            if (solid && y < 0.01f)
            {
                // Floor-standing kit gets shoved around: a few degrees off square, never parade-ground straight.
                var r = new System.Random(Mathf.RoundToInt(cz * 97f + along * 1009f) ^ wall);
                go.transform.RotateAround(Bounds(go).center, Vector3.up, (float)(r.NextDouble() * 2.0 - 1.0) * 6f);
            }

            return go;
        }

        /// <summary>Photoreal equipment for one 12m section, kept to the walls and clear of doors and puzzles.</summary>
        public static void DressSection(Transform parent, float cz, char letter)
        {
            var root = new GameObject("RealProps").transform;
            root.SetParent(parent, false);

            // Every section: a fuse box and fire alarm beside the north door, an extinguisher by the
            // south door, and a security camera high in a corner watching the room.
            OnWall(root, "power_box_01", null, 'N', cz, 2.0f, 1.1f, false);
            OnWall(root, "fire_alarm", null, 'N', cz, -1.75f, 1.45f, false);
            OnWall(root, "korean_fire_extinguisher_01", null, 'S', cz, 1.9f, 0f, true);
            GameObject cam = Place(root, "security_camera_01", null, new Vector3(-5.55f, 2.55f, cz - 5.55f), 45f);
            cam.transform.rotation = Quaternion.Euler(18f, 45f, 0f);

            // Supply-air duct hung under the ceiling beams down the length of the room, between the
            // light rows (beams bottom out at 3.12m, so the duct clears 2.58m of headroom).
            const string duct = "modular_airduct_rectangular_01";
            for (int i = 0; i < 19; i++)
            {
                float z = cz - 5.4f + i * 0.6f;
                bool grille = i % 6 == 3;
                Place(root, duct, $"{duct}_single_01", new Vector3(-0.9f, 2.58f, z), 0f);
                if (grille)
                {
                    // supply grille on the underside, so it reads as working ventilation
                    GameObject v = Place(root, duct, $"{duct}_vent_01", new Vector3(-0.9f, 2.56f, z), 0f);
                    v.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                }
            }

            // Power feed: cable drops from the overhead conduit down to the fuse box.
            OnWall(root, "modular_electric_cables", "cable_double_alt_long", 'N', cz, 2.0f, 1.6f, false, gap: 0.02f);
            OnWall(root, "modular_electric_cables", "cable_double_alt_long", 'N', cz, 2.0f, 2.21f, false, gap: 0.02f);
            OnWall(root, "modular_electric_cables", "cable_lightswitch_double", 'N', cz, -2.0f, 1.2f, false, gap: 0.02f);

            switch (letter)
            {
                case 'A': // crew staging: storage rack and tool chest across from the lockers' end
                    OnWall(root, "worn_metal_rack", null, 'W', cz, 2.6f, 0f, true);
                    OnWall(root, "metal_tool_chest", null, 'W', cz, 4.2f, 0f, true);
                    OnWall(root, "portable_generator", null, 'S', cz, -2.6f, 0f, true);
                    break;
                case 'B': // coolant plant: real pipework flanking the far door, a compressor on the near wall
                    OnWall(root, "modular_industrial_pipes_01", null, 'N', cz, -3.9f, 0.05f, false);
                    OnWall(root, "modular_industrial_pipes_01", null, 'N', cz, 3.9f, 0.05f, false);
                    OnWall(root, "old_military_compressor", null, 'S', cz, -3.6f, 0f, true);
                    break;
                case 'C': // data core: switchgear cabinets on the far wall, an instrument on top
                    OnWall(root, "utility_box_02", null, 'N', cz, -3.8f, 0f, true);
                    OnWall(root, "utility_box_01", null, 'N', cz, 3.9f, 0f, true);
                    OnWall(root, "vintage_spacecraft_instrument", null, 'N', cz, -3.8f, 1.12f, false, gap: 0.12f);
                    OnWall(root, "utility_box_01", null, 'S', cz, -3.6f, 0f, true);
                    break;
                case 'D': // dead man's switch: tools left where the crew dropped them
                    OnWall(root, "portable_generator", null, 'N', cz, 3.6f, 0f, true);
                    OnWall(root, "metal_tool_chest", null, 'W', cz, -2.6f, 0f, true);
                    OnWall(root, "worn_metal_rack", null, 'E', cz, 1.5f, 0f, true);
                    break;
                case 'E': // extraction: switchgear for the beacon and an equipment rack
                    OnWall(root, "utility_box_02", null, 'W', cz, -1.5f, 0f, true);
                    OnWall(root, "worn_metal_rack", null, 'E', cz, 1.5f, 0f, true);
                    break;
            }
        }

        public static Bounds Bounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0)
            {
                return new Bounds(go.transform.position, Vector3.zero);
            }

            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs)
            {
                b.Encapsulate(r.bounds);
            }

            return b;
        }
    }
}
