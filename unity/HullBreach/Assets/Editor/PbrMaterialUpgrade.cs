using System.IO;
using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// HDRP migration Phase 3a (docs/HDRP_ART_UPGRADE_PLAN.md). Wires
    /// the CC0 PBR texture sets under Assets/Art/Generated/Textures/
    /// (sourced from ambientCG, see that folder's own notes) onto the
    /// Kenney/Quaternius kit materials that PR #14's extraction step
    /// pulled out of their FBX files -- those materials currently have
    /// only a flat tint color, no actual surface detail.
    ///
    /// Deliberately conservative about WHICH materials get which
    /// texture: without a live render, there's no way to confirm which
    /// mesh submesh (wall vs floor vs trim) a given material name
    /// actually ends up on, so this only retargets materials whose
    /// NAME already strongly implies the right surface (metalRed ->
    /// hazard stripe is an unambiguous color/concept match; dark.mat
    /// is left untouched because nothing here confirms what it's for).
    /// FloorGrating_DiamondPlate is intentionally NOT blanket-applied
    /// to any existing material for the same reason -- see
    /// AirlockFloorGrating in ShipLayoutScaffolder for where it's used
    /// instead (a new floor decal, so there's no risk of it landing on
    /// a wall by name-guessing wrong).
    ///
    /// Run via -executeMethod HullBreach.Editor.PbrMaterialUpgrade.Run.
    /// Idempotent -- re-running just re-applies the same mapping.
    /// </summary>
    public static class PbrMaterialUpgrade
    {
        private const string TextureRoot = "Assets/Art/Generated/Textures";

        private readonly struct TextureSet
        {
            public readonly string ColorPath;
            public readonly string NormalPath;
            public readonly string MaskMapPath;
            public readonly float TileScale;
            public readonly float MaxMetallic;

            /// <param name="maxMetallic">Caps the MaskMap's metallic channel via HDRP/Lit's
            /// _MetallicRemapMax. A fully metallic surface has no diffuse response and only
            /// shows reflections. The ship has no reflection probes and its ambient sky is
            /// deliberately dark, so a near-1.0 metallic map renders black.</param>
            public TextureSet(string folder, string prefix, float tileScale, float maxMetallic = 1f)
            {
                string dir = $"{TextureRoot}/{folder}";
                ColorPath = $"{dir}/{prefix}_Color.jpg";
                NormalPath = $"{dir}/{prefix}_Normal.jpg";
                MaskMapPath = $"{dir}/{prefix}_MaskMap.png"; // packed locally (R=Metallic, G=AO, B=unused, A=Smoothness) -- ambientCG ships these as separate maps, HDRP/Lit wants one packed texture.
                TileScale = tileScale;
                MaxMetallic = maxMetallic;
            }
        }

        private static readonly TextureSet MetalWallPanel = new("MetalWallPanel", "MetalPlates017A_2K-JPG", 2f);
        private static readonly TextureSet HullPlateWorn = new("HullPlateMetal_Worn", "MetalPlates013_2K-JPG", 2f, maxMetallic: 0.3f); // MetalPlates013's metalness map averages ~0.91; uncapped, every metalDark surface rendered black.
        private static readonly TextureSet HazardStripe = new("HazardStripe_Generated", "HazardStripe_2K-JPG", 1f);
        private static readonly TextureSet FloorGrating = new("FloorGrating_DiamondPlate", "DiamondPlate009_2K-JPG", 1.5f);

        /// <summary>
        /// No existing extracted material is a sensible retarget for
        /// this one (see class doc -- don't guess which submesh a name
        /// lands on). Used instead as a new standalone material for a
        /// purpose-built floor decal at airlock thresholds; see
        /// ShipLayoutScaffolder.BuildFloorGratingDecal.
        /// </summary>
        public const string FloorGratingMaterialPath = "Assets/Art/Generated/Materials/FloorGrating.mat";

        // materialPathGlob-style exact paths -- small, fixed project, not worth a glob matcher for a dozen files.
        private static readonly (string path, TextureSet set)[] Assignments =
        {
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metal.mat", MetalWallPanel),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metal 1.mat", MetalWallPanel),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metal 2.mat", MetalWallPanel),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metal 3.mat", MetalWallPanel),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalDark.mat", HullPlateWorn),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalDark 1.mat", HullPlateWorn),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalDark 2.mat", HullPlateWorn),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalDark 3.mat", HullPlateWorn),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalRed.mat", HazardStripe),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalRed 1.mat", HazardStripe),
            ("Assets/Art/Kenney_SpaceKit/Models/Materials/metalRed 2.mat", HazardStripe),
            ("Assets/Art/Quaternius_ModularSciFi/FBX/Materials/MI_Trim_02.mat", MetalWallPanel),
            ("Assets/Art/Quaternius_ModularSciFi/FBX/Materials/MI_Trim_02 1.mat", MetalWallPanel),
            ("Assets/Art/Quaternius_ModularSciFi/FBX/Materials/MI_Trim_02 2.mat", MetalWallPanel),
        };

        public static void Run()
        {
            FixTextureImportSettings();

            int applied = 0;
            foreach ((string path, TextureSet set) in Assignments)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    Debug.LogWarning($"[PBR UPGRADE] Material not found, skipping: {path}");
                    continue;
                }

                ApplyTextureSet(material, set);
                applied++;
            }

            CreateFloorGratingMaterial();

            AssetDatabase.SaveAssets();
            Debug.Log($"[PBR UPGRADE] Applied PBR texture sets to {applied}/{Assignments.Length} materials.");
        }

        private static void CreateFloorGratingMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(FloorGratingMaterialPath);
            if (material == null)
            {
                Directory.CreateDirectory("Assets/Art/Generated/Materials");
                material = new Material(Shader.Find("HDRP/Lit"));
                AssetDatabase.CreateAsset(material, FloorGratingMaterialPath);
                Debug.Log($"[PBR UPGRADE] Created {FloorGratingMaterialPath}.");
            }

            ApplyTextureSet(material, FloorGrating);
        }


        private static void ApplyTextureSet(Material material, TextureSet set)
        {
            Texture2D color = AssetDatabase.LoadAssetAtPath<Texture2D>(set.ColorPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(set.NormalPath);
            Texture2D maskMap = AssetDatabase.LoadAssetAtPath<Texture2D>(set.MaskMapPath);

            if (color == null || normal == null || maskMap == null)
            {
                Debug.LogWarning($"[PBR UPGRADE] Missing texture(s) for {material.name} " +
                                  $"(color={color != null}, normal={normal != null}, maskMap={maskMap != null}).");
                return;
            }

            material.SetTexture("_BaseColorMap", color);
            material.SetTextureScale("_BaseColorMap", new Vector2(set.TileScale, set.TileScale));

            material.SetTexture("_NormalMap", normal);
            material.EnableKeyword("_NORMALMAP");

            material.SetTexture("_MaskMap", maskMap);
            material.EnableKeyword("_MASKMAP");
            material.SetFloat("_MetallicRemapMin", 0f);
            material.SetFloat("_MetallicRemapMax", set.MaxMetallic);

            // HDRP/Lit's own hidden helper property -- formula given directly in Lit.shader's
            // tooltip for _InvTilingScale: 2 / (abs(tileX) + abs(tileY)).
            float invTilingScale = 2f / (Mathf.Abs(set.TileScale) + Mathf.Abs(set.TileScale));
            if (material.HasProperty("_InvTilingScale"))
            {
                material.SetFloat("_InvTilingScale", invTilingScale);
            }

            EditorUtility.SetDirty(material);
        }

        /// <summary>
        /// Normal maps need TextureImporterType.NormalMap so Unity
        /// converts/compresses them correctly for tangent-space normal
        /// mapping (plain Default-type import would read the raw RGB
        /// as-is, which looks wrong and skips platform-specific normal
        /// map compression). Mask maps are packed data (metallic/AO/
        /// smoothness), not color -- sRGB would wrongly gamma-correct
        /// values a shader is going to read as linear data.
        /// </summary>
        private static void FixTextureImportSettings()
        {
            string[] allTextureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { TextureRoot });
            foreach (string guid in allTextureGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                bool changed = false;
                if (path.EndsWith("_Normal.jpg") && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                else if (Path.GetFileName(path).Contains("_MaskMap") && importer.sRGBTexture)
                {
                    importer.sRGBTexture = false;
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                }
            }
        }
    }
}
