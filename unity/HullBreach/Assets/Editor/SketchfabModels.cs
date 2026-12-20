using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Models from Sketchfab, converted by tools/import_glb.py into Art/ThirdParty/Sketchfab/&lt;name&gt;/
    /// (an .obj, its textures and a materials.json). Builds HDRP/Lit materials from the json and a
    /// prefab with them on, the way ThirdPartyProps does for the Poly Haven models.
    /// </summary>
    public static class SketchfabModels
    {
        public const string Root = "Assets/Art/ThirdParty/Sketchfab";
        private const string PrefabRoot = "Assets/Art/ThirdParty/Prefabs";

        [System.Serializable]
        private class MatInfo
        {
            public string name, baseColorMap, normalMap, maskMap, emissiveMap, alphaMode;
            public float[] baseColor, emissive;
            public float normalScale = 1f, metallic, smoothness, alphaCutoff = 0.5f;
            public bool doubleSided;
        }

        [System.Serializable]
        private class MatList
        {
            public MatInfo[] materials;
        }

        public static GameObject Prefab(string model)
        {
            string dir = $"{Root}/{model}";
            string objPath = $"{dir}/{model}.obj";
            if (!File.Exists(objPath))
            {
                Debug.LogError($"SketchfabModels: no {objPath}, run tools/import_glb.py");
                return null;
            }

            Dictionary<string, Material> mats = Materials(dir);
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(objPath);
            var inst = (GameObject)Object.Instantiate(src);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(slot =>
                    slot != null && mats.TryGetValue(slot.name, out Material m) ? m : mats.Values.First()).ToArray();
            }

            var root = new GameObject(model);
            inst.transform.SetParent(root.transform, false);
            Directory.CreateDirectory(PrefabRoot);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabRoot}/{model}.prefab");
            Object.DestroyImmediate(root);
            return saved;
        }

        private static Dictionary<string, Material> Materials(string dir)
        {
            var list = JsonUtility.FromJson<MatList>(File.ReadAllText($"{dir}/materials.json"));
            string texDir = $"{dir}/textures";
            Directory.CreateDirectory($"{dir}/Materials");
            var outMats = new Dictionary<string, Material>();
            foreach (MatInfo mi in list.materials)
            {
                string path = $"{dir}/Materials/{mi.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("HDRP/Lit"));
                    AssetDatabase.CreateAsset(mat, path);
                }

                Color baseColor = mi.baseColor != null && mi.baseColor.Length == 4 ? new Color(mi.baseColor[0], mi.baseColor[1], mi.baseColor[2], mi.baseColor[3]) : Color.white;
                mat.SetColor("_BaseColor", baseColor);
                mat.SetTexture("_BaseColorMap", Tex(texDir, mi.baseColorMap, TextureImporterType.Default, srgb: true));
                Texture normal = Tex(texDir, mi.normalMap, TextureImporterType.NormalMap, srgb: false);
                mat.SetTexture("_NormalMap", normal);
                mat.SetFloat("_NormalScale", mi.normalScale);
                Texture mask = Tex(texDir, mi.maskMap, TextureImporterType.Default, srgb: false);
                mat.SetTexture("_MaskMap", mask);
                if (mask != null)
                {
                    mat.SetFloat("_MetallicRemapMin", 0f);
                    mat.SetFloat("_MetallicRemapMax", 1f);
                    mat.SetFloat("_SmoothnessRemapMin", 0f);
                    mat.SetFloat("_SmoothnessRemapMax", 1f);
                    mat.SetFloat("_AORemapMin", 0f);
                    mat.SetFloat("_AORemapMax", 1f);
                }
                else
                {
                    mat.SetFloat("_Metallic", mi.metallic);
                    mat.SetFloat("_Smoothness", mi.smoothness);
                }

                // the laser emitters and the sight reticle glow: glTF gives a colour, HDRP wants nits
                Color emissive = mi.emissive != null && mi.emissive.Length == 3 ? new Color(mi.emissive[0], mi.emissive[1], mi.emissive[2]) : Color.black;
                Texture emissiveMap = Tex(texDir, mi.emissiveMap, TextureImporterType.Default, srgb: true);
                bool glows = emissive.maxColorComponent > 0.001f;
                mat.SetTexture("_EmissiveColorMap", emissiveMap);
                mat.SetColor("_EmissiveColor", glows ? emissive.linear * 60f : Color.black);
                mat.SetColor("_EmissiveColorLDR", glows ? emissive : Color.black);
                mat.SetFloat("_UseEmissiveIntensity", 0f);

                bool blend = mi.alphaMode == "BLEND", cut = mi.alphaMode == "MASK";
                mat.SetFloat("_SurfaceType", blend ? 1f : 0f);
                mat.SetFloat("_AlphaCutoffEnable", cut ? 1f : 0f);
                mat.SetFloat("_AlphaCutoff", mi.alphaCutoff);
                mat.SetFloat("_DoubleSidedEnable", mi.doubleSided || blend ? 1f : 0f);
                HDMaterial.ValidateMaterial(mat);
                EditorUtility.SetDirty(mat);
                outMats[mi.name] = mat;
            }

            AssetDatabase.SaveAssets();
            return outMats;
        }

        private static Texture Tex(string dir, string file, TextureImporterType type, bool srgb)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string path = $"{dir}/{file}";
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 2048))
            {
                ti.textureType = type;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = 2048;
                ti.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture>(path);
        }
    }
}
