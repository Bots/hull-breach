using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Builds what Gore loads from Resources/Gore: four splatter textures and their wet decals,
    /// a pool, a smear, a droplet, and the Blood particle system (one world-space system that
    /// Gore emits every drop into by hand). All procedural, nothing downloaded.
    /// </summary>
    public static class GoreScaffolder
    {
        private const string Dir = "Assets/Resources/Gore";

        private static readonly Color Wet = new(0.55f, 0.02f, 0.015f);
        private static readonly Color Thick = new(0.26f, 0.006f, 0.004f);

        [MenuItem("Tools/Hull Breach/Build Gore")]
        public static void Build()
        {
            Directory.CreateDirectory(Dir);
            for (int i = 0; i < 4; i++)
            {
                int seed = 31 + i * 17;
                DecalMat($"GoreSplat_{i}", Texture($"gore_splat_{i}", 256, seed, Splat), 1f);
            }

            DecalMat("GorePool", Texture("gore_pool", 256, 5, Pool), 1f);
            DecalMat("GoreSmear", Texture("gore_smear", 256, 9, Smear), 0.95f);
            Texture2D drop = Texture("gore_drop", 64, 3, Drop);
            BuildBlood(drop);
            AssetDatabase.SaveAssets();
            Debug.Log("[GoreScaffolder] built Resources/Gore");
        }

        public static void BuildFromCommandLine()
        {
            Build();
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------ particles

        private static void BuildBlood(Texture2D drop)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "BloodDrop" };
            m.SetTexture("_BaseColorMap", drop);
            m.SetColor("_BaseColor", new Color(0.55f, 0.02f, 0.015f, 1f));
            m.SetFloat("_Smoothness", 0.85f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(m);
            m = Save(m, $"{Dir}/BloodDrop.mat");

            var go = new GameObject("Blood");
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 1.2f;
            main.startSpeed = 0f;
            main.startSize = 0.03f;
            main.gravityModifier = 1.3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;
            ParticleSystem.CollisionModule col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Medium;
            col.dampen = 0.9f;
            col.bounce = 0.05f;
            col.lifetimeLoss = 0.6f;
            col.radiusScale = 0.5f;
            ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.7f, 0.7f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            colour.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.03f;
            r.lengthScale = 1.4f;
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            PrefabUtility.SaveAsPrefabAsset(go, $"{Dir}/Blood.prefab");
            Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------ decals

        private static void DecalMat(string name, Texture2D tex, float opacity)
        {
            // a dim red glow off the blood itself, so it still reads as red in the ship's dark corners
            Texture2D glow = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(tex).Replace(".png", "_glow.png"));
            var m = new Material(Shader.Find("HDRP/Decal")) { name = name };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, opacity));
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectSmoothness", 1f);
            m.SetFloat("_Smoothness", 0.6f); // wet, without every lamp turning it into a white puddle
            m.SetFloat("_MaskBlendSrc", 0f); // shine only where there's blood, not the whole box
            m.SetFloat("_DecalBlend", 1f);
            if (glow != null)
            {
                m.SetFloat("_AffectEmission", 1f);
                m.SetTexture("_EmissiveColorMap", glow);
                m.SetColor("_EmissiveColor", new Color(0.5f, 0.02f, 0.01f));
                m.SetFloat("_EmissiveExposureWeight", 0f); // relative to the current exposure: same dim glow in bright rooms and dark ones
            }

            HDMaterial.ValidateMaterial(m);
            Save(m, $"{Dir}/{name}.mat");
        }

        // ------------------------------------------------------------ textures (u, v in -1..1)

        /// <summary>A splat: a lumpy middle, streaks thrown out from it and drops flung further.</summary>
        private static Color Splat(float u, float v, System.Random rnd, float[] k)
        {
            float d = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float edge = 0.3f + 0.05f * Mathf.Sin(ang * 5f + k[0]) + 0.04f * Mathf.Sin(ang * 11f + k[1]) + 0.06f * (Mathf.PerlinNoise(u * 3f + k[2], v * 3f) - 0.5f);
            float a = Mathf.Clamp01((edge - d) * 30f);
            float thick = Mathf.Clamp01((edge - d) / edge);

            // streaks: thin wedges flung outward
            for (int s = 0; s < 7; s++)
            {
                float sa = k[3 + s];
                float len = 0.5f + 0.45f * Frac(k[10 + s]);
                float da = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, sa * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float width = 0.06f * (1f - d / len);
                if (d < len && Mathf.Abs(da) * d < width) a = Mathf.Max(a, Mathf.Clamp01((width - Mathf.Abs(da) * d) * 60f));
            }

            // drops
            for (int s = 0; s < 14; s++)
            {
                float da = k[17 + s] * 6.283f, dd = 0.4f + 0.5f * Frac(k[31 + s]), r = 0.015f + 0.045f * Frac(k[45 + s]);
                float px = Mathf.Cos(da) * dd, py = Mathf.Sin(da) * dd;
                float e = Mathf.Sqrt((u - px) * (u - px) + (v - py) * (v - py));
                if (e < r) a = Mathf.Max(a, Mathf.Clamp01((r - e) * 80f));
            }

            return Blood(a, thick);
        }

        private static Color Pool(float u, float v, System.Random rnd, float[] k)
        {
            float d = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float edge = 0.78f + 0.08f * Mathf.Sin(ang * 3f + k[0]) + 0.05f * Mathf.Sin(ang * 7f + k[1]) + 0.1f * (Mathf.PerlinNoise(u * 2.5f + 4f, v * 2.5f + k[2]) - 0.5f);
            float a = Mathf.Clamp01((edge - d) * 25f);
            return Blood(a, Mathf.Clamp01((edge - d) / edge * 1.6f));
        }

        /// <summary>A drag mark along u: a band with streaky lines through it that thins out toward the end.</summary>
        private static Color Smear(float u, float v, System.Random rnd, float[] k)
        {
            float along = (u + 1f) * 0.5f;
            float half = 0.42f * (1f - along * 0.5f) + 0.05f * Mathf.Sin(u * 5f + k[0]);
            float band = Mathf.Clamp01((half - Mathf.Abs(v)) * 20f);
            float lines = Mathf.PerlinNoise(v * 22f + k[1], 0.5f) * 0.8f + 0.4f;
            float end = Mathf.Clamp01((1f - along) * 6f) * Mathf.Clamp01(along * 10f + 0.4f);
            return Blood(Mathf.Clamp01(band * lines * end), 0.3f * band);
        }

        private static Color Drop(float u, float v, System.Random rnd, float[] k)
        {
            float d = Mathf.Sqrt(u * u + v * v);
            return new Color(1f, 1f, 1f, Mathf.Clamp01((0.85f - d) * 6f));
        }

        private static Color Blood(float a, float thick)
        {
            Color c = Color.Lerp(Wet, Thick, Mathf.SmoothStep(0f, 1f, thick));
            c.a = a;
            return c;
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private static Texture2D Texture(string name, int n, int seed, System.Func<float, float, System.Random, float[], Color> f)
        {
            string path = $"{Dir}/{name}.png";
            var rnd = new System.Random(seed);
            var k = new float[64];
            for (int i = 0; i < k.Length; i++) k[i] = (float)rnd.NextDouble() * 6.283f;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    t.SetPixel(x, y, f((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f, rnd, k));
                }
            }

            File.WriteAllBytes(path, t.EncodeToPNG());

            // the same, premultiplied (black where there's no blood), for decal emission which ignores alpha
            Color[] px = t.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].r * px[i].a, px[i].g * px[i].a, px[i].b * px[i].a, 1f);
            t.SetPixels(px);
            string glowPath = $"{Dir}/{name}_glow.png";
            File.WriteAllBytes(glowPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(glowPath);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material Save(Material m, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(m, existing);
                return existing;
            }

            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
