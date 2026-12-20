using System.IO;
using Fusion;
using HullBreach.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Builds everything the item system loads from Resources:
    ///   Items/&lt;Model&gt;   held/pickup models (Poly Haven CC0), origin at the right-hand grip, +Z forward,
    ///                    with GripL / Muzzle markers and their lights and particles
    ///   Items/Pickup     the networked pickup shell
    ///   Fx/*             sparks, explosion, bullet hole and scorch decals
    /// and adds the weapon, avatar and first-person components to the player prefab.
    ///
    /// Each model gets a rotation that turns it so it points down +Z with its top up, then is
    /// moved so the grip point sits at the origin. Grip and marker positions are given as
    /// fractions of the turned model's bounds (0,0,0 = left bottom back, 1,1,1 = right top front).
    /// </summary>
    public static class ItemScaffolder
    {
        private const string ItemDir = "Assets/Resources/Items";
        private const string FxDir = "Assets/Resources/Fx";
        private const string PlayerPrefabPath = "Assets/Prefabs/NetworkPlayer.prefab";

        private sealed class Spec
        {
            public string Name, Model;
            public Vector3 Fwd, Up;               // the raw model's directions that should end up as +Z and +Y
            public string[] Drop;                 // parts of the model file to leave out
            public Vector3 Grip, GripL, Muzzle;   // fractions of the turned bounds
            public bool HasGripL, HasMuzzle;
            public float Scale = 1f;
        }

        private static Spec S(string name, string model, Vector3 fwd, Vector3 up, Vector3 grip, Vector3? gripL = null, Vector3? muzzle = null, string[] drop = null, float scale = 1f) => new()
        {
            Name = name, Model = model, Fwd = fwd, Up = up, Grip = grip, Scale = scale, Drop = drop ?? new string[0],
            GripL = gripL ?? default, HasGripL = gripL.HasValue,
            Muzzle = muzzle ?? default, HasMuzzle = muzzle.HasValue,
        };

        private static readonly Vector3 PX = Vector3.right, NX = Vector3.left, PY = Vector3.up, PZ = Vector3.forward, NZ = Vector3.back;

        // Directions read off the raw renders (Tools/Hull Breach/Render Item Shots, HB_ITEMS=raw).
        private static readonly Spec[] Specs =
        {
            S("Crowbar", "crowbar_01", PY, PZ, new Vector3(0.5f, 0.5f, 0.1f)),
            // the laser guns come from Sketchfab via tools/import_glb.py (see SketchfabModels)
            S("Pistol", "laser_pistol", PZ, PY, new Vector3(0.5f, 0.33f, 0.2f), new Vector3(0.38f, 0.22f, 0.24f), new Vector3(0.5f, 0.75f, 1f)),
            S("Rifle", "laser_rifle", PX, PY, new Vector3(0.5f, 0.2f, 0.27f), new Vector3(0.5f, 0.17f, 0.6f), new Vector3(0.5f, 0.58f, 1f)),
            S("Sledgehammer", "sledgehammer_01", PY, PX, new Vector3(0.5f, 0.5f, 0.08f), new Vector3(0.5f, 0.5f, 0.34f)),
            S("Cutter", "propane_torch", PY, NX, new Vector3(0.5f, 0.6f, 0.3f), null, new Vector3(0.5f, 0.15f, 1f)),
            S("Flashlight", "pastic_torch_6v", PZ, PY, new Vector3(0.5f, 0.88f, 0.42f), null, new Vector3(0.5f, 0.5f, 1f)),
            S("Charge", "stick_grenade", PY, PZ, new Vector3(0.5f, 0.5f, 0.18f)),
            S("AmmoBox", "ammo_box", PZ, PY, new Vector3(0.5f, 0f, 0.5f)),
        };

        [MenuItem("Tools/Hull Breach/Build Items")]
        public static void Build()
        {
            Directory.CreateDirectory(ItemDir);
            Directory.CreateDirectory(FxDir);
            ThirdPartyProps.Prepare();

            foreach (Spec s in Specs)
            {
                BuildItem(s);
            }

            BuildRelayBeacon();
            BuildFx();
            BuildPickup();
            PatchPlayer();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("ItemScaffolder: items built.");
        }

        public static void BuildFromCommandLine()
        {
            Build();
            CrewScaffolder.Build();
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------ items

        private static void BuildItem(Spec s)
        {
            GameObject src = s.Model.StartsWith("laser_") ? SketchfabModels.Prefab(s.Model) : ThirdPartyProps.Prefab(s.Model);
            if (src == null)
            {
                Debug.LogError($"ItemScaffolder: no model {s.Model}");
                return;
            }

            var root = new GameObject(s.Name);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(s.Fwd, s.Up));
            model.transform.localScale = Vector3.one * s.Scale;
            foreach (Collider c in model.GetComponentsInChildren<Collider>())
            {
                Object.DestroyImmediate(c);
            }

            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && System.Array.IndexOf(s.Drop, t.name) >= 0)
                {
                    Object.DestroyImmediate(t.gameObject);
                }
            }

            Bounds b = ThirdPartyProps.Bounds(model);
            Vector3 P(Vector3 f) => b.min + Vector3.Scale(b.size, f);
            model.transform.position -= P(s.Grip);
            b = ThirdPartyProps.Bounds(model);

            if (s.HasGripL)
            {
                Marker(root.transform, "GripL", P(s.GripL) - P(s.Grip) + Vector3.zero);
            }

            Transform muzzle = s.HasMuzzle ? Marker(root.transform, "Muzzle", b.min + Vector3.Scale(b.size, s.Muzzle)) : null;
            switch (s.Name)
            {
                case "Pistol":
                    LaserFlash(muzzle, ItemCatalog.Get(ItemId.Pistol).Bolt);
                    break;
                case "Rifle":
                    LaserFlash(muzzle, ItemCatalog.Get(ItemId.Rifle).Bolt);
                    break;
                case "Flashlight":
                    Beam(muzzle);
                    break;
                case "Cutter":
                    Flame(muzzle);
                    break;
            }

            var held = root.AddComponent<HeldItem>();
            held.Id = s.Name switch
            {
                "Crowbar" => ItemId.Crowbar, "Pistol" => ItemId.Pistol, "Rifle" => ItemId.Rifle,
                "Sledgehammer" => ItemId.Sledgehammer, "Cutter" => ItemId.Cutter, "Flashlight" => ItemId.Flashlight,
                "Charge" => ItemId.Charge, _ => ItemId.None,
            };

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
            }

            PrefabUtility.SaveAsPrefabAsset(root, $"{ItemDir}/{s.Name}.prefab");
            Object.DestroyImmediate(root);
            Debug.Log($"ItemScaffolder: {s.Name} size {b.size.x:0.000} x {b.size.y:0.000} x {b.size.z:0.000}");
        }

        private static Transform Marker(Transform parent, string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            return go.transform;
        }

        /// <summary>The relay beacon you carry: a small hand-held transmitter made from primitives, amber light on top.</summary>
        private static void BuildRelayBeacon()
        {
            var root = new GameObject("RelayBeacon");
            Material body = Lit("RelayBeaconBody", new Color(0.16f, 0.17f, 0.18f), 0.85f, 0.45f);
            Material band = Lit("RelayBeaconBand", new Color(0.75f, 0.42f, 0.08f), 0.2f, 0.4f);
            Material lamp = Lit("RelayBeaconLamp", new Color(1f, 0.55f, 0.15f), 0f, 0.8f, new Color(1f, 0.5f, 0.12f) * 6f);

            Prim(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0.08f), new Vector3(0.11f, 0.09f, 0.11f), body);
            Prim(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0.08f), new Vector3(0.115f, 0.012f, 0.115f), band);
            Prim(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0.12f, 0.08f), new Vector3(0.05f, 0.05f, 0.05f), lamp);
            Prim(root.transform, PrimitiveType.Cylinder, new Vector3(0.03f, 0.17f, 0.08f), new Vector3(0.006f, 0.06f, 0.006f), body);
            Marker(root.transform, "GripL", new Vector3(-0.1f, 0.0f, 0.08f));
            root.AddComponent<HeldItem>().Id = ItemId.RelayBeacon;
            PrefabUtility.SaveAsPrefabAsset(root, $"{ItemDir}/RelayBeacon.prefab");
            Object.DestroyImmediate(root);
        }

        private static void Prim(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        private static Material Lit(string name, Color c, float metal, float smooth, Color? emissive = null)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Smoothness", smooth);
            if (emissive.HasValue)
            {
                m.SetColor("_EmissiveColor", emissive.Value);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }

            HDMaterial.ValidateMaterial(m);
            return Save(m, $"{FxDir}/{name}.mat");
        }

        // ------------------------------------------------------------ lights and particles

        private static Light AddLight(Transform parent, string name, LightType type, Color color, float lumens, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            HDAdditionalLightData hd = go.AddHDLight(type);
            Light l = go.GetComponent<Light>();
            l.color = color;
            l.lightUnit = LightUnit.Lumen;
            l.intensity = lumens;
            l.range = range;
            l.shadows = LightShadows.None;
            hd.volumetricDimmer = 0.6f;
            return l;
        }

        /// <summary>A coloured glow at the emitter when a laser fires (the bolt itself is ItemEffects.Bolt).</summary>
        private static void LaserFlash(Transform muzzle, Color color)
        {
            if (muzzle == null) return;
            AddLight(muzzle, "Flash", LightType.Point, color, 80f, 2.5f); // dim: it sits right next to your own hands
            ParticleSystem ps = Particles(muzzle, "FlashFx", Additive($"LaserFlash_{muzzle.parent.name}", color));
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 0.05f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }

        private static void Beam(Transform muzzle)
        {
            if (muzzle == null) return;
            Light l = AddLight(muzzle, "Beam", LightType.Spot, new Color(1f, 0.94f, 0.82f), 900f, 28f);
            l.spotAngle = 48f;
            l.innerSpotAngle = 18f;
            l.shadows = LightShadows.Hard;
            var hd = l.GetComponent<HDAdditionalLightData>();
            hd.volumetricDimmer = 1.2f;
        }

        private static void Flame(Transform muzzle)
        {
            if (muzzle == null) return;
            Light l = AddLight(muzzle, "Flame", LightType.Point, new Color(0.55f, 0.7f, 1f), 900f, 5f);
            ParticleSystem ps = Particles(l.transform, "FlameFx", Additive("TorchFlame", new Color(0.45f, 0.65f, 1f)));
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 220f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = 0.004f;
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        }

        private static ParticleSystem Particles(Transform parent, string name, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        private static Material Additive(string name, Color tint)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = name };
            m.SetTexture("_UnlitColorMap", ShipWear.MoteMaterial().GetTexture("_UnlitColorMap"));
            m.SetColor("_UnlitColor", tint * 6f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_ZWrite", 0f);
            HDMaterial.ValidateMaterial(m);
            return Save(m, $"{FxDir}/{name}.mat");
        }

        // ------------------------------------------------------------ fx

        private static void BuildFx()
        {
            // sparks: short hot streaks off whatever got hit
            var sparks = new GameObject("Sparks");
            ParticleSystem ps = sparks.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.014f);
            main.gravityModifier = 1.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.01f;
            ParticleSystem.CollisionModule col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.dampen = 0.5f;
            col.bounce = 0.35f;
            col.lifetimeLoss = 0.3f;
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.035f;
            r.lengthScale = 1f;
            r.sharedMaterial = Additive("Spark", new Color(1f, 0.62f, 0.25f));
            r.shadowCastingMode = ShadowCastingMode.Off;
            PrefabUtility.SaveAsPrefabAsset(sparks, $"{FxDir}/Sparks.prefab");
            Object.DestroyImmediate(sparks);

            // explosion: a flash of light, a fireball burst, embers and a smoke puff
            var ex = new GameObject("Explosion");
            Light light = AddLight(ex.transform, "Light", LightType.Point, new Color(1f, 0.6f, 0.3f), 60000f, 14f);
            light.gameObject.AddComponent<FadeLight>().Seconds = 0.45f;
            ParticleSystem fire = Burst(ex.transform, "Fire", Additive("Fireball", new Color(1f, 0.5f, 0.18f)), 26, 0.25f, 0.6f, 2f, 7f, 0.35f, 0.9f, 0f);
            ParticleSystem embers = Burst(ex.transform, "Embers", Additive("Ember", new Color(1f, 0.55f, 0.2f)), 60, 0.6f, 1.6f, 4f, 12f, 0.015f, 0.03f, 1f);
            ParticleSystem.CollisionModule ec = embers.collision;
            ec.enabled = true;
            ec.type = ParticleSystemCollisionType.World;
            ec.bounce = 0.3f;
            Burst(ex.transform, "Smoke", Smoke(), 18, 1.5f, 3.2f, 0.5f, 2.2f, 0.8f, 1.8f, -0.05f);
            PrefabUtility.SaveAsPrefabAsset(ex, $"{FxDir}/Explosion.prefab");
            Object.DestroyImmediate(ex);

            DecalMat("BulletHole", HoleTexture(), 0.9f);
            DecalMat("Scorch", ScorchTexture(), 0.75f);
            LaserBoltMat();
        }

        private static ParticleSystem Burst(Transform parent, string name, Material m, int count, float lifeMin, float lifeMax,
            float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.duration = 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.4f));
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        private static Material Smoke()
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = "ExplosionSmoke" };
            m.SetTexture("_UnlitColorMap", ShipWear.MoteMaterial().GetTexture("_UnlitColorMap"));
            m.SetColor("_UnlitColor", new Color(0.09f, 0.085f, 0.08f, 0.8f));
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(m);
            return Save(m, $"{FxDir}/ExplosionSmoke.mat");
        }

        /// <summary>Additive unlit for the laser bolt lines: a hot core with soft edges across the width. Colour comes per shot.</summary>
        private static void LaserBoltMat()
        {
            Texture2D tex = Texture("fx_laser_bolt", 64, (u, v, rnd) =>
            {
                float a = Mathf.Abs(v);
                float core = Mathf.Clamp01(1f - a / 0.25f);
                float glow = Mathf.Pow(Mathf.Clamp01(1f - a), 2.5f);
                float c = Mathf.Max(core, glow * 0.6f);
                return new Color(Mathf.Lerp(c, 1f, core), Mathf.Lerp(c, 1f, core), Mathf.Lerp(c, 1f, core), c);
            });
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = "LaserBolt" };
            m.SetTexture("_UnlitColorMap", tex);
            m.SetColor("_UnlitColor", Color.white);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            Save(m, $"{FxDir}/LaserBolt.mat");
        }

        private static void DecalMat(string name, Texture2D tex, float opacity)
        {
            var m = new Material(Shader.Find("HDRP/Decal")) { name = name };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, opacity));
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectSmoothness", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0.1f);
            m.SetFloat("_SmoothnessRemapMax", 0.1f);
            m.SetFloat("_DecalBlend", 1f);
            HDMaterial.ValidateMaterial(m);
            Save(m, $"{FxDir}/{name}.mat");
        }

        /// <summary>A dark punched hole with a bright scraped ring and a few radial scratches.</summary>
        private static Texture2D HoleTexture() => Texture("fx_bullet_hole", 128, (u, v, rnd) =>
        {
            float d = new Vector2(u, v).magnitude;
            float ang = Mathf.Atan2(v, u);
            float rough = 1f + 0.12f * Mathf.Sin(ang * 7f + rnd) + 0.06f * Mathf.Sin(ang * 17f);
            float dd = d * rough;
            if (dd < 0.16f) return new Color(0.02f, 0.02f, 0.02f, 1f);
            if (dd < 0.24f) return new Color(0.55f, 0.52f, 0.48f, 0.9f);
            float streak = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 5f + rnd * 2f)), 30f) * Mathf.Clamp01(1f - dd);
            float soot = Mathf.Clamp01(1f - (dd - 0.24f) / 0.5f) * 0.55f;
            return new Color(0.06f, 0.055f, 0.05f, Mathf.Max(soot, streak * 0.6f));
        });

        private static Texture2D ScorchTexture() => Texture("fx_scorch", 256, (u, v, rnd) =>
        {
            float d = new Vector2(u, v).magnitude;
            float ang = Mathf.Atan2(v, u);
            float n = Mathf.PerlinNoise(u * 4f + 3f, v * 4f + 7f) * 0.5f + 0.25f * Mathf.Sin(ang * 9f);
            float a = Mathf.Clamp01((1f - d * (1.2f + 0.5f * n)) * 1.6f);
            return new Color(0.03f, 0.028f, 0.025f, a * 0.9f);
        });

        private static Texture2D Texture(string name, int n, System.Func<float, float, float, Color> f)
        {
            string path = $"{FxDir}/{name}.png";
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            float rnd = 1.7f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    t.SetPixel(x, y, f((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f, rnd));
                }
            }

            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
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

        // ------------------------------------------------------------ network prefabs

        private static void BuildPickup()
        {
            var root = new GameObject("Pickup");
            root.AddComponent<NetworkObject>();
            root.AddComponent<ItemPickup>();
            PrefabUtility.SaveAsPrefabAsset(root, $"{ItemDir}/Pickup.prefab");
            Object.DestroyImmediate(root);
        }

        /// <summary>Adds the new player pieces to the existing player prefab, so the network scaffold doesn't have to run again.</summary>
        private static void PatchPlayer()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root.GetComponent<PlayerWeapons>() == null) root.AddComponent<PlayerWeapons>();
            if (root.GetComponent<PlayerAvatar>() == null) root.AddComponent<PlayerAvatar>();
            if (root.GetComponent<FirstPersonView>() == null) root.AddComponent<FirstPersonView>();
            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                cam.nearClipPlane = 0.02f;
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
