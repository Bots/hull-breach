using System.Collections.Generic;
using System.IO;
using Fusion;
using HullBreach.AI;
using HullBreach.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Builds the repo drone: Resources/Threat/RepoDrone, a networked prefab, from generated
    /// meshes (rounded hull panels, ducted fans) in Botsone colours: gunmetal hull, the company
    /// amber on the top panel and nose, the B1 logo, a hazard-striped bumper. Underneath it carries
    /// a sensor eye (searchlight, glow) and a pair of stun prongs with lightning arcs between them.
    /// The names of the children are what RepoDrone looks for (Visual, EyePivot, Eye, Lens, Spot,
    /// Glow, Rotor*, ProngL/R, ProngTipL/R, ZapLight, Led, Smoke).
    ///
    /// Also adds PlayerHealth to the player prefab.
    /// </summary>
    public static class ThreatScaffolder
    {
        private const string Dir = "Assets/Resources/Threat";
        private const string MeshDir = Dir + "/Meshes";
        private const string PlayerPrefabPath = "Assets/Prefabs/NetworkPlayer.prefab";

        [MenuItem("Tools/Hull Breach/Build Threat")]
        public static void Build()
        {
            Directory.CreateDirectory(MeshDir);
            BuildDrone();
            PatchPlayer();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("ThreatScaffolder: drone built.");
        }

        public static void BuildFromCommandLine()
        {
            Build();
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hbshots") >= 0) RenderShots();
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------ the drone

        private static void BuildDrone()
        {
            // the ship's own worn panel materials, tiled tight so a drone-sized patch of scuffs and grime shows
            Material hull = Worn("DroneHull", "Hull_Dark", new Color(0.55f, 0.57f, 0.6f), 0.35f) ?? Lit("DroneHull", new Color(0.12f, 0.13f, 0.14f), 0.75f, 0.42f);
            Material paint = Worn("DronePaint", "Paint_FF801A", new Color(0.95f, 0.75f, 0.7f), 0.3f) ?? Lit("DronePaint", new Color(0.78f, 0.36f, 0.06f), 0.15f, 0.48f);
            Material dark = Lit("DroneDark", new Color(0.045f, 0.047f, 0.05f), 0.6f, 0.35f);
            Material steel = Lit("DroneSteel", new Color(0.5f, 0.51f, 0.52f), 1f, 0.62f);
            Material blade = Lit("DroneBlade", new Color(0.07f, 0.07f, 0.075f), 0.2f, 0.3f);
            Material lens = Lit("DroneLens", new Color(0.02f, 0.01f, 0.01f), 0.1f, 0.95f, new Color(1f, 0.5f, 0.1f) * 40f);
            Material prong = Lit("DroneProng", new Color(0.3f, 0.32f, 0.36f), 1f, 0.7f, new Color(0.55f, 0.75f, 1f) * 2f);
            Material led = Lit("DroneLed", new Color(0.05f, 0.02f, 0.01f), 0f, 0.8f, new Color(1f, 0.5f, 0.1f) * 20f);
            var hazard = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Generated/ShipKit/Materials/Decal_decal_hazard_band.mat");
            var logo = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Generated/ShipKit/Materials/Decal_decal_botsone_logo.mat");

            Mesh shell = RoundedBox("DroneShell", new Vector3(0.46f, 0.2f, 0.58f), 0.06f, 6);
            Mesh panel = RoundedBox("DroneTopPanel", new Vector3(0.36f, 0.04f, 0.42f), 0.018f, 4);
            Mesh belly = RoundedBox("DroneBelly", new Vector3(0.3f, 0.1f, 0.4f), 0.03f, 4);
            Mesh nose = RoundedBox("DroneNose", new Vector3(0.44f, 0.06f, 0.05f), 0.02f, 4);
            Mesh arm = RoundedBox("DroneArm", new Vector3(0.05f, 0.045f, 1f), 0.015f, 3);
            Mesh duct = Torus("DroneDuct", 0.17f, 0.03f, 32, 10);
            Mesh ring = Torus("DroneEyeRing", 0.062f, 0.012f, 24, 8);
            Mesh housing = RoundedBox("DroneEyeHousing", new Vector3(0.15f, 0.13f, 0.14f), 0.05f, 5);

            var root = new GameObject("RepoDrone");
            var no = root.AddComponent<NetworkObject>();
            no.Flags |= NetworkObjectFlags.MasterClientObject;
            root.AddComponent<NetworkTransform>();
            root.AddComponent<RepoDrone>();
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, -0.04f, 0.02f);
            col.size = new Vector3(1.02f, 0.4f, 0.94f);

            Transform v = Node(root.transform, "Visual", Vector3.zero);

            // hull
            Part(v, "Shell", shell, hull, Vector3.zero);
            Part(v, "TopPanel", panel, paint, new Vector3(0f, 0.1f, -0.01f));
            Part(v, "Belly", belly, dark, new Vector3(0f, -0.1f, 0f));
            Part(v, "Nose", nose, paint, new Vector3(0f, -0.01f, 0.29f));
            if (hazard != null) Decal(v, "Hazard", hazard, new Vector3(0f, -0.01f, 0.38f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.42f, 0.05f, 0.14f));
            Part(v, "Tail", nose, paint, new Vector3(0f, -0.01f, -0.29f));
            for (int s = -1; s <= 1; s += 2)
            {
                // side vents
                for (int k = 0; k < 4; k++)
                {
                    Part(v, "Vent", RoundedBoxCached(new Vector3(0.012f, 0.025f, 0.09f), 0.005f), dark, new Vector3(s * 0.232f, 0.03f - k * 0.035f, -0.05f));
                }
            }

            if (logo != null) Decal(v, "Logo", logo, new Vector3(0f, 0.17f, 0.02f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.2f, 0.2f, 0.12f));

            // arms, ducts and rotors at the four corners
            int r = 0;
            foreach (Vector3 c in new[] { new Vector3(0.36f, 0.02f, 0.3f), new Vector3(-0.36f, 0.02f, 0.3f), new Vector3(0.36f, 0.02f, -0.3f), new Vector3(-0.36f, 0.02f, -0.3f) })
            {
                Vector3 from = new(Mathf.Sign(c.x) * 0.18f, 0.02f, Mathf.Sign(c.z) * 0.18f);
                Transform a = Part(v, "Arm", arm, hull, (from + c) * 0.5f).transform;
                a.localRotation = Quaternion.LookRotation(c - from);
                a.localScale = new Vector3(1f, 1f, Vector3.Distance(from, c));
                Part(v, "Duct", duct, hull, c);
                Part(v, "DuctLip", Torus("DroneDuctLip", 0.175f, 0.012f, 32, 6), paint, c + Vector3.up * 0.026f);
                Part(v, "Hub", Cylinder("DroneHub", 0.032f, 0.06f, 16), dark, c);
                for (int k = 0; k < 2; k++)
                {
                    Transform strut = Part(v, "Strut", RoundedBoxCached(new Vector3(0.33f, 0.008f, 0.012f), 0.003f), dark, c + Vector3.down * 0.02f).transform;
                    strut.localRotation = Quaternion.Euler(0f, 45f + 90f * k, 0f);
                }

                Transform rotor = Node(v, "Rotor" + r++, c + Vector3.up * 0.012f);
                for (int b = 0; b < 3; b++)
                {
                    Transform bl = Part(rotor, "Blade", RoundedBoxCached(new Vector3(0.15f, 0.004f, 0.034f), 0.002f), blade, Vector3.zero).transform;
                    bl.localRotation = Quaternion.Euler(0f, b * 120f, 12f);
                    bl.localPosition = bl.localRotation * new Vector3(0.075f, 0f, 0f);
                }
            }

            // sensor eye under the nose
            Transform pivot = Node(v, "EyePivot", new Vector3(0f, -0.13f, 0.2f));
            Part(pivot, "Housing", housing, dark, Vector3.zero);
            Part(pivot, "Bezel", ring, steel, new Vector3(0f, 0f, 0.07f)).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform eye = Node(pivot, "Eye", new Vector3(0f, 0f, 0.07f));
            Transform lensT = Part(eye, "Lens", Sphere("DroneLensMesh", 16), lens, Vector3.zero).transform;
            lensT.localScale = new Vector3(0.1f, 0.1f, 0.035f);
            Light spot = AddLight(eye, "Spot", LightType.Spot, new Color(1f, 0.52f, 0.12f), 1600f, 16f);
            spot.spotAngle = 42f;
            spot.innerSpotAngle = 14f;
            spot.shadows = LightShadows.Hard;
            var hd = spot.GetComponent<HDAdditionalLightData>();
            hd.volumetricDimmer = 1.6f;
            hd.shadowResolution.level = 0;
            hd.shadowResolution.useOverride = true;
            hd.shadowResolution.@override = 256;
            Light glow = AddLight(eye, "Glow", LightType.Point, new Color(1f, 0.52f, 0.12f), 120f, 1.6f);
            glow.transform.localPosition = new Vector3(0f, 0f, 0.06f);

            // stun prongs
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 baseP = new(s * 0.075f, -0.15f, 0.1f);
                Vector3 tip = new(s * 0.075f, -0.27f, 0.33f);
                Transform rod = Part(v, "ProngRod", Cylinder("DroneProngRod", 0.011f, 1f, 10), steel, (baseP + tip) * 0.5f).transform;
                rod.localRotation = Quaternion.FromToRotation(Vector3.up, tip - baseP);
                rod.localScale = new Vector3(1f, Vector3.Distance(baseP, tip), 1f);
                Part(v, "ProngCollar", Cylinder("DroneProngCollar", 0.022f, 0.035f, 12), dark, baseP).transform.localRotation = rod.localRotation;
                Transform tipT = Node(v, s < 0 ? "ProngL" : "ProngR", tip);
                Part(tipT, s < 0 ? "ProngTipL" : "ProngTipR", Sphere("DroneLensMesh", 16), prong, Vector3.zero).transform.localScale = Vector3.one * 0.03f;
            }

            Light zap = AddLight(v, "ZapLight", LightType.Point, new Color(0.55f, 0.75f, 1f), 900f, 5f);
            zap.transform.localPosition = new Vector3(0f, -0.27f, 0.36f);
            Material arcMat = ArcMaterial();
            for (int i = 0; i < 3; i++)
            {
                var lr = new GameObject("Arc" + i).AddComponent<LineRenderer>();
                lr.transform.SetParent(v, false);
                lr.positionCount = 9;
                lr.useWorldSpace = true;
                lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.006f), new Keyframe(0.5f, 0.014f), new Keyframe(1f, 0.006f));
                lr.sharedMaterial = arcMat;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.enabled = false;
            }

            // status light and antenna on the back
            Part(v, "Led", Sphere("DroneLensMesh", 16), led, new Vector3(0.1f, 0.125f, -0.2f)).transform.localScale = Vector3.one * 0.022f;
            Transform ant = Part(v, "Antenna", Cylinder("DroneAntenna", 0.004f, 0.2f, 6), steel, new Vector3(-0.12f, 0.22f, -0.22f)).transform;
            ant.localRotation = Quaternion.Euler(-12f, 0f, 0f);

            Smoke(v);

            PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/RepoDrone.prefab");
            Object.DestroyImmediate(root);
        }

        private static void Smoke(Transform parent)
        {
            var go = new GameObject("Smoke");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.08f, -0.1f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.04f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.4f));
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Fx/ExplosionSmoke.mat");
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ player

        private static void PatchPlayer()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root.GetComponent<PlayerHealth>() == null) root.AddComponent<PlayerHealth>();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        // ------------------------------------------------------------ shots

        [MenuItem("Tools/Hull Breach/Render Threat Shots")]
        public static void RenderShots()
        {
            ItemShots.Begin("threat");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/RepoDrone.prefab");
            GameObject d = Object.Instantiate(prefab);
            foreach (MonoBehaviour m in d.GetComponents<MonoBehaviour>()) m.enabled = false;
            Vector3 c = Vector3.zero;
            ItemShots.Shot("drone_front34", c + new Vector3(1.3f, 0.35f, 1.6f), c + Vector3.down * 0.05f, 32f);
            ItemShots.Shot("drone_front", c + new Vector3(0f, -0.1f, 2.1f), c + Vector3.down * 0.08f, 32f);
            ItemShots.Shot("drone_side", c + new Vector3(2.1f, 0f, 0f), c, 32f);
            ItemShots.Shot("drone_top", c + new Vector3(0.01f, 2.2f, -0.3f), c, 32f);
            ItemShots.Shot("drone_below", c + new Vector3(0.9f, -1.3f, 1.2f), c, 32f);
            ItemShots.Shot("drone_back34", c + new Vector3(-1.4f, 0.6f, -1.4f), c, 32f);
            ItemShots.End();
        }

        // ------------------------------------------------------------ helpers

        private static Transform Node(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            return go.transform;
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Material m, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            return go;
        }

        private static void Decal(Transform parent, string name, Material m, Vector3 pos, Quaternion rot, Vector3 size)
        {
            var d = new GameObject(name).AddComponent<DecalProjector>();
            d.transform.SetParent(parent, false);
            d.transform.localPosition = pos;
            d.transform.localRotation = rot;
            d.material = m;
            d.size = size;
            d.pivot = Vector3.zero;
        }

        /// <summary>A copy of one of the ship kit's textured materials, tinted and re-tiled for something small.</summary>
        private static Material Worn(string name, string kit, Color tint, float tiling)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Generated/ShipKit/Materials/{kit}.mat");
            if (src == null) return null;
            var m = new Material(src) { name = name };
            m.SetColor("_BaseColor", src.GetColor("_BaseColor") * tint);
            m.SetTextureScale("_BaseColorMap", Vector2.one * tiling);
            m.SetTextureOffset("_BaseColorMap", new Vector2(0.37f, 0.21f));
            HDMaterial.ValidateMaterial(m);
            return Save(m, $"{Dir}/{name}.mat");
        }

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
            return Save(m, $"{Dir}/{name}.mat");
        }

        private static Material ArcMaterial()
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = "DroneArc" };
            m.SetColor("_UnlitColor", new Color(0.6f, 0.8f, 1f) * 40f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_ZWrite", 0f);
            HDMaterial.ValidateMaterial(m);
            return Save(m, $"{Dir}/DroneArc.mat");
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

        private static readonly Dictionary<string, Mesh> Made = new();

        private static Mesh SaveMesh(Mesh m)
        {
            if (Made.TryGetValue(m.name, out Mesh done) && done != null) return done;
            string path = $"{MeshDir}/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(m, existing);
                Made[m.name] = existing;
                return existing;
            }

            AssetDatabase.CreateAsset(m, path);
            Made[m.name] = m;
            return m;
        }

        private static Mesh RoundedBoxCached(Vector3 size, float radius) =>
            RoundedBox($"DroneBox_{size.x * 1000:0}_{size.y * 1000:0}_{size.z * 1000:0}", size, radius, 3);

        /// <summary>A box with rounded edges and corners: a subdivided cube with every vertex pulled onto the rounded shape, so the edges catch light.</summary>
        private static Mesh RoundedBox(string name, Vector3 size, float radius, int seg)
        {
            Vector3 h = size * 0.5f;
            Vector3 inner = new(Mathf.Max(0f, h.x - radius), Mathf.Max(0f, h.y - radius), Mathf.Max(0f, h.z - radius));
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            int n = seg * 2 + 2;
            foreach (Vector3 nrm in dirs)
            {
                Vector3 u = Mathf.Abs(nrm.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(nrm, u);
                int start = verts.Count;
                for (int j = 0; j <= n; j++)
                {
                    for (int i = 0; i <= n; i++)
                    {
                        // more rows near the edges, where the rounding is
                        float fu = Edge(i / (float)n), fw = Edge(j / (float)n);
                        Vector3 p = nrm + u * (fu * 2f - 1f) + w * (fw * 2f - 1f);
                        p = Vector3.Scale(p, h);
                        Vector3 q = new(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        Vector3 dn = (p - q).sqrMagnitude > 1e-12f ? (p - q).normalized : nrm;
                        verts.Add(q + dn * radius);
                        norms.Add(dn);
                        uvs.Add(new Vector2(fu, fw));
                    }
                }

                for (int j = 0; j < n; j++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int a = start + j * (n + 1) + i;
                        tris.AddRange(new[] { a, a + n + 1, a + 1, a + 1, a + n + 1, a + n + 2 });
                    }
                }
            }

            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            FixWinding(m);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return SaveMesh(m);

            float Edge(float t)
            {
                // squeeze the middle so seg rows sit inside each rounded band
                float k = Mathf.Clamp01(radius / Mathf.Max(1e-4f, Mathf.Min(h.x, Mathf.Min(h.y, h.z))));
                return t < 0.5f ? Mathf.Lerp(0f, 0.5f, Mathf.Pow(t * 2f, 1f + 2f * k)) : 1f - Mathf.Lerp(0f, 0.5f, Mathf.Pow((1f - t) * 2f, 1f + 2f * k));
            }
        }

        /// <summary>Flip any triangle that faces into the mesh (its winding disagrees with the vertex normals).</summary>
        private static void FixWinding(Mesh m)
        {
            Vector3[] v = m.vertices;
            Vector3[] nrm = m.normals;
            int[] t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (Vector3.Dot(face, nrm[t[i]] + nrm[t[i + 1]] + nrm[t[i + 2]]) < 0f)
                {
                    (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                }
            }

            m.triangles = t;
        }

        private static Mesh Torus(string name, float major, float minor, int segs, int sides)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                Vector3 c = new(Mathf.Cos(a) * major, 0f, Mathf.Sin(a) * major);
                Vector3 outDir = c.normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j / (float)sides * Mathf.PI * 2f;
                    Vector3 nrm = outDir * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    verts.Add(c + nrm * minor);
                    norms.Add(nrm);
                    uvs.Add(new Vector2(i / (float)segs, j / (float)sides));
                }
            }

            for (int i = 0; i < segs; i++)
            {
                for (int j = 0; j < sides; j++)
                {
                    int a = i * (sides + 1) + j;
                    int b = a + sides + 1;
                    tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            }

            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            FixWinding(m);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return SaveMesh(m);
        }

        private static Mesh Cylinder(string name, float radius, float height, int segs)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                Vector3 d = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(d * radius + Vector3.down * height * 0.5f);
                verts.Add(d * radius + Vector3.up * height * 0.5f);
                norms.Add(d);
                norms.Add(d);
            }

            for (int i = 0; i < segs; i++)
            {
                int a = i * 2;
                tris.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
            }

            foreach (float y in new[] { -1f, 1f })
            {
                int c = verts.Count;
                verts.Add(Vector3.up * y * height * 0.5f);
                norms.Add(Vector3.up * y);
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, y * height * 0.5f, Mathf.Sin(a) * radius));
                    norms.Add(Vector3.up * y);
                }

                for (int i = 0; i < segs; i++)
                {
                    tris.AddRange(new[] { c, c + 1 + i, c + 2 + i });
                }
            }

            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, verts.ConvertAll(p => new Vector2(p.x + 0.5f, p.y + 0.5f)));
            m.SetTriangles(tris, 0);
            FixWinding(m);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return SaveMesh(m);
        }

        private static Mesh Sphere(string name, int segs)
        {
            var src = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            if (src != null)
            {
                Mesh copy = Object.Instantiate(src);
                copy.name = name;
                return SaveMesh(copy);
            }

            return RoundedBox(name, Vector3.one, 0.5f, segs / 2);
        }
    }
}
