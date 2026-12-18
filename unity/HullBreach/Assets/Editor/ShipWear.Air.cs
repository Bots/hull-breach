using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Making the air visible. The ceiling lamps are rectangle area lights, which HDRP's
    /// volumetric fog ignores, so the haze around them never lit up and the rooms read as a
    /// vacuum. Each lit lamp gets a fog-only spot light pointing down (it lights the haze and
    /// nothing else) and a slow cloud of dust motes drifting through its beam.
    /// </summary>
    internal static partial class ShipWear
    {
        private static Material _moteMaterial;

        internal static Material MoteMaterial()
        {
            if (_moteMaterial != null)
            {
                return _moteMaterial;
            }

            string texPath = $"{KitRoot}/fx_mote.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) == null)
            {
                const int n = 64;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                        float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                        t.SetPixel(x, y, new Color(a, a, a, a));
                    }
                }

                System.IO.File.WriteAllBytes(texPath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(texPath);
            }

            var m = new Material(Shader.Find("HDRP/Unlit")) { name = "DustMote" };
            m.SetTexture("_UnlitColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.SetColor("_UnlitColor", new Color(0.55f, 0.52f, 0.47f, 1f));
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f); // additive: motes only ever brighten what is behind them
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(m);
            _moteMaterial = SaveAsset(m, $"{KitRoot}/Materials/DustMote.mat");
            return _moteMaterial;
        }

        private static Material SaveAsset(Material m, string path)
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

        /// <summary>Fog-only spot light under a lamp, plus motes in its beam. Returns the spot so a flicker can drive it too.</summary>
        internal static Light LampHaze(Transform parent, Vector3 lampPos, Color tint, float lumens, float drop, Vector2 footprint, int motes)
        {
            var go = new GameObject("LampHaze");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(lampPos + Vector3.down * 0.02f, Quaternion.Euler(90f, 0f, 0f));
            HDAdditionalLightData hd = go.AddHDLight(LightType.Spot);
            Light l = go.GetComponent<Light>();
            l.color = tint;
            l.lightUnit = LightUnit.Lumen;
            l.intensity = lumens;
            l.spotAngle = 96f;
            l.innerSpotAngle = 30f;
            l.range = drop + 0.6f;
            l.shadows = LightShadows.None;
            hd.affectDiffuse = false;
            hd.affectSpecular = false;
            hd.volumetricDimmer = 16f; // the derelict fog has a dark albedo (0.055): lift scattering here, not globally

            if (motes > 0)
            {
                Motes(go.transform, lampPos + Vector3.down * (drop * 0.45f), new Vector3(footprint.x + 0.6f, drop * 0.8f, footprint.y + 0.6f), motes, tint);
            }

            return l;
        }

        /// <summary>A box of slowly drifting motes. Swells in and out of view instead of popping.</summary>
        internal static ParticleSystem Motes(Transform parent, Vector3 centre, Vector3 box, int count, Color tint)
        {
            var go = new GameObject("Motes");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.identity);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 13f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.022f);
            main.startColor = tint;
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.rateOverTime = count / 10f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.015f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.04f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.25f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = MoteMaterial();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            rend.maxParticleSize = 0.02f;
            return ps;
        }
    }
}
