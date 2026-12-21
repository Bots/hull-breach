using System.Linq;
using System.IO;
using System.Text;
using HullBreach.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Renders how the hands hold each item, to Screenshots/hands, without playing:
    /// geom_* are orthographic views of each held model in its own space (a grid gets drawn over
    /// them from geom.txt, which gives each shot's centre and half-size), fp_* rebuild the
    /// first-person rig (camera, arms, item at its view pose) and shoot it from the eye and from
    /// outside, tp_* a crew member holding it the way PlayerAvatar does.
    /// Batch: -executeMethod HullBreach.Editor.HandShots.Run (no -nographics).
    /// HB_HANDS=geom only renders the models, HB_HANDS=Pistol,Rifle limits the items.
    /// </summary>
    public static class HandShots
    {
        private static readonly ItemId[] Items =
        {
            ItemId.Pistol, ItemId.Rifle, ItemId.Crowbar, ItemId.Sledgehammer, ItemId.Cutter, ItemId.Flashlight, ItemId.Charge, ItemId.RelayBeacon,
        };

        private const float EyeFov = 59f; // 90 horizontal at 16:9, the default

        private static string _out;
        private static Camera _cam;
        private static RenderTexture _rt;
        private static Texture2D _tex;
        private static readonly StringBuilder Geom = new();

        [MenuItem("Tools/Hull Breach/Render Hand Shots")]
        public static void Run()
        {
            _out = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "hands"));
            Directory.CreateDirectory(_out);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Stage();
            Geom.Clear();

            string only = System.Environment.GetEnvironmentVariable("HB_HANDS") ?? "";
            // a tweak file may hold several variants split by "---" lines: each renders with a _v<n> suffix
            string tweakPath = System.Environment.GetEnvironmentVariable("HB_TWEAK");
            string[] variants = !string.IsNullOrEmpty(tweakPath) && File.Exists(tweakPath)
                ? File.ReadAllText(tweakPath).Split("\n---")
                : new[] { "" };
            if (only == "crew")
            {
                RenderCrew();
                variants = System.Array.Empty<string>();
            }

            if (only == "poses")
            {
                RenderPoses();
                variants = System.Array.Empty<string>();
            }

            if (only == "gore")
            {
                RenderGore();
                variants = System.Array.Empty<string>();
            }

            if (only == "ragdoll")
            {
                RenderRagdoll();
                variants = System.Array.Empty<string>();
            }

            if (only == "fingers")
            {
                RenderFingers();
                variants = System.Array.Empty<string>();
            }

            for (int v = 0; v < variants.Length; v++)
            {
                Tweak(variants[v]);
                _suffix = variants.Length > 1 ? $"_v{v}" : "";
                foreach (ItemId id in Items)
                {
                    if (only.Length > 0 && only != "geom" && !only.Contains(id.ToString())) continue;
                    if (v == 0) RenderGeom(id);
                    if (only == "geom") continue;
                    RenderFirstPerson(id);
                    RenderThirdPerson(id);
                }
            }

            Tweak("");

            File.WriteAllText(Path.Combine(_out, "geom.txt"), Geom.ToString());
            _cam.targetTexture = null;
            _rt.Release();
            Debug.Log($"[HandShots] wrote to {_out}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        // scratch overrides for trying poses without a recompile, from a file of lines like
        //   Pistol.ViewPos=0.1,-0.2,0.4   Arms=0,-0.05,0 (added to ArmsOffset)   HandScale=0.85
        private static Vector3 _armsShift;
        private static float _handScale = 1f;
        private static float _fov = EyeFov;

        private static string _suffix = "";
        private static readonly System.Collections.Generic.Dictionary<(ItemId, string), object> Originals = new();
        private static readonly System.Collections.Generic.Dictionary<ItemId, (HandGrip, HandGrip)> GripOriginals = new();

        private static void Tweak(string text)
        {
            _armsShift = Vector3.zero;
            _handScale = 1f;
            _fov = EyeFov;
            CrewBody.StraightWrist = 0.75f;
            CrewBody.MaxShoulderSlide = 0.2f;
            CrewBody.WristGive = 35f;
            foreach ((ItemId id, (HandGrip r, HandGrip l)) in GripOriginals)
            {
                GripPoses.For(id).Right = r;
                GripPoses.For(id).Left = l;
            }

            foreach (((ItemId id, string name), object value) in Originals)
            {
                typeof(ItemDef).GetField(name).SetValue(ItemCatalog.Get(id), value);
            }

            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.Length == 0 || line.StartsWith("#") || eq < 0) continue;
                string key = line[..eq].Trim();
                float[] v = System.Array.ConvertAll(line[(eq + 1)..].Split(','), x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture));
                Vector3 vec = v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : Vector3.zero;
                if (key == "Arms") { _armsShift = vec; continue; }
                if (key == "HandScale") { _handScale = v[0]; continue; }
                if (key == "Fov") { _fov = v[0]; continue; }
                if (key == "StraightWrist") { CrewBody.StraightWrist = v[0]; continue; }
                if (key == "ShoulderSlide") { CrewBody.MaxShoulderSlide = v[0]; continue; }
                if (key == "WristGive") { CrewBody.WristGive = v[0]; continue; }
                string[] parts = key.Split('.');
                if (parts.Length != 2 || !System.Enum.TryParse(parts[0], out ItemId id)) continue;
                if (parts[1] is "CurlR" or "CurlL")
                {
                    // finger curl, index to little (4 values), then optionally thumb and thumb-in
                    GripPose gp = GripPoses.For(id);
                    GripOriginals.TryAdd(id, (gp.Right, gp.Left));
                    var curl = new Vector4(v[0], v[1], v[2], v[3]);
                    if (parts[1] == "CurlR") { gp.Right.Curl = curl; if (v.Length > 4) gp.Right.Thumb = v[4]; if (v.Length > 5) gp.Right.ThumbIn = v[5]; }
                    else { gp.Left.Curl = curl; if (v.Length > 4) gp.Left.Thumb = v[4]; if (v.Length > 5) gp.Left.ThumbIn = v[5]; }
                    continue;
                }

                if (parts[1] is "GripR" or "GripL")
                {
                    // nudge a hand's palm, item space
                    GripPose gp = GripPoses.For(id);
                    GripOriginals.TryAdd(id, (gp.Right, gp.Left));
                    if (parts[1] == "GripR") gp.Right.Palm += vec; else gp.Left.Palm += vec;
                    continue;
                }

                if (parts[1] is "OffR" or "OffL")
                {
                    // let go with one hand, to see the other on its own
                    GripPose gp = GripPoses.For(id);
                    GripOriginals.TryAdd(id, (gp.Right, gp.Left));
                    if (parts[1] == "OffR") gp.Right.On = false; else gp.Left.On = false;
                    continue;
                }

                if (parts[1] is "PalmR" or "PalmL" or "NormalR" or "NormalL" or "FingersR" or "FingersL" or "ElbowR" or "ElbowL")
                {
                    // replace a hand's palm point or one of its directions outright, item space
                    GripPose gp = GripPoses.For(id);
                    GripOriginals.TryAdd(id, (gp.Right, gp.Left));
                    bool right = parts[1].EndsWith("R");
                    HandGrip hg = right ? gp.Right : gp.Left;
                    hg.On = true;
                    switch (parts[1][..^1])
                    {
                        case "Palm": hg.Palm = vec; break;
                        case "Normal": hg.Normal = vec.normalized; break;
                        case "Fingers": hg.Fingers = vec.normalized; break;
                        default: hg.Elbow = vec; break;
                    }

                    if (right) gp.Right = hg; else gp.Left = hg;
                    continue;
                }

                ItemDef def = ItemCatalog.Get(id);
                System.Reflection.FieldInfo field = typeof(ItemDef).GetField(parts[1]);
                if (def == null || field == null) { Debug.LogWarning($"[HandShots] bad tweak {key}"); continue; }
                Originals.TryAdd((id, parts[1]), field.GetValue(def));
                field.SetValue(def, field.FieldType == typeof(float) ? v[0] : vec);
                Debug.Log($"[HandShots] tweak {key} = {vec:F3}");
            }
        }

        private static void ScaleHands(CrewBody b)
        {
            if (Mathf.Approximately(_handScale, 1f)) return;
            b.Animator.GetBoneTransform(HumanBodyBones.RightHand).localScale = Vector3.one * _handScale;
            b.Animator.GetBoneTransform(HumanBodyBones.LeftHand).localScale = Vector3.one * _handScale;
            b.Init();
        }

        private static void Stage()
        {
            var sun = new GameObject("Key");
            sun.AddHDLight(LightType.Directional).affectsVolumetric = false;
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            sun.GetComponent<Light>().intensity = 6f;

            var fill = new GameObject("Fill");
            fill.AddHDLight(LightType.Directional);
            fill.transform.rotation = Quaternion.Euler(20f, 150f, 0f);
            fill.GetComponent<Light>().intensity = 3.5f;

            var under = new GameObject("Under");
            under.AddHDLight(LightType.Directional);
            under.transform.rotation = Quaternion.Euler(-35f, 200f, 0f);
            under.GetComponent<Light>().intensity = 2f;

            var front = new GameObject("Front");
            front.AddHDLight(LightType.Directional);
            front.transform.rotation = Quaternion.Euler(15f, 170f, 0f);
            front.GetComponent<Light>().intensity = 2.5f;

            var vol = new GameObject("Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            VolumeProfile p = ScriptableObject.CreateInstance<VolumeProfile>();
            Exposure e = p.Add<Exposure>(true);
            e.mode.value = ExposureMode.Fixed;
            e.fixedExposure.value = 1.4f;
            p.Add<Fog>(true).enabled.value = false;
            p.Add<VisualEnvironment>(true).skyType.value = 0;
            vol.sharedProfile = p;

            var go = new GameObject("ShotCam");
            _cam = go.AddComponent<Camera>();
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hd.backgroundColorHDR = new Color(0.32f, 0.33f, 0.35f);
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            _cam.nearClipPlane = 0.01f;
            _cam.farClipPlane = 50f;
            Size(900, 900);
        }

        private static void Size(int w, int h)
        {
            if (_rt != null && _rt.width == w && _rt.height == h) return;
            if (_rt != null)
            {
                _cam.targetTexture = null;
                _rt.Release();
            }

            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _cam.targetTexture = _rt;
            _tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        }

        private static void Shoot(string name)
        {
            if (!name.StartsWith("geom")) name += _suffix;
            for (int i = 0; i < 8; i++) _cam.Render();
            RenderTexture.active = _rt;
            _tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(_out, name + ".png"), _tex.EncodeToPNG());
        }

        private static void Look(Vector3 pos, Vector3 at, Vector3 up, float ortho, float fov = 30f)
        {
            _cam.orthographic = ortho > 0f;
            _cam.orthographicSize = ortho;
            _cam.fieldOfView = fov;
            _cam.transform.position = pos;
            _cam.transform.rotation = Quaternion.LookRotation(at - pos, up);
        }

        /// <summary>
        /// The held model in item space: side (from +X: right is +Z, up is +Y), top (from +Y: right
        /// is +X, up is +Z) and back (from -Z: right is +X, up is +Y), each centred on the bounds.
        /// </summary>
        private static void RenderGeom(ItemId id)
        {
            Size(900, 900);
            HeldItem held = HeldItem.Create(id, null, HeldItem.View.World);
            if (held == null) return;
            held.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Bounds b = Bounds(held.gameObject);
            float s = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.1f;
            Vector3 c = b.center;
            Ortho(id, "side", c, s);
            Ortho(id, "top", c, s);
            Ortho(id, "back", c, s);

            // and close in on where the hands go
            GripPose g = GripPoses.For(id);
            if (g != null)
            {
                Vector3 z = g.Left.On ? (g.Right.Palm + g.Left.Palm) * 0.5f : g.Right.Palm;
                float zs = g.Left.On ? Mathf.Max(0.09f, (g.Right.Palm - g.Left.Palm).magnitude * 0.75f) : 0.08f;
                Ortho(id, "zside", z, zs);
                Ortho(id, "ztop", z, zs);
                Ortho(id, "zback", z, zs);
            }

            Object.DestroyImmediate(held.gameObject);
        }

        private static void Ortho(ItemId id, string view, Vector3 c, float s)
        {
            string v = view.TrimStart('z');
            Vector3 dir = v == "side" ? Vector3.right : v == "top" ? Vector3.up : Vector3.back;
            Look(c + dir * 5f, c, v == "top" ? Vector3.forward : Vector3.up, s);
            Shoot($"geom_{id}_{view}");
            Geom.AppendLine(System.FormattableString.Invariant($"{id} {view} {c.x:0.0000} {c.y:0.0000} {c.z:0.0000} {s:0.0000}"));
        }

        private static Bounds Bounds(GameObject go)
        {
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                b.Encapsulate(r.bounds);
            }

            return b;
        }

        private static void LogBodyWrists(string tag, CrewBody b)
        {
            var dummy = new GameObject("dummy").AddComponent<HeldItem>();
            LogBody(tag, b, dummy);
            Object.DestroyImmediate(dummy.gameObject);
        }

        private static void LogBody(string tag, CrewBody b, HeldItem held)
        {
            Animator a = b.Animator;
            string P(HumanBodyBones hb) { Transform t = a.GetBoneTransform(hb); return t == null ? "none" : t.position.ToString("F2"); }
            Bounds bb = default; bool first = true;
            foreach (Renderer r in b.GetComponentsInChildren<Renderer>()) { if (first) { bb = r.bounds; first = false; } else bb.Encapsulate(r.bounds); }
            Transform hand = a.GetBoneTransform(HumanBodyBones.RightHand), tip = hand.Find("mixamorig:RightHandMiddle1/mixamorig:RightHandMiddle2/mixamorig:RightHandMiddle3/mixamorig:RightHandMiddle4");
            Transform fore = a.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (tip != null) Debug.Log($"[HandShots] {tag} hand {(tip.position - hand.position).magnitude * 100f:F1}cm forearm {(hand.position - fore.position).magnitude * 100f:F1}cm");
            string Wrist(bool right)
            {
                Transform h = a.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                Transform l = a.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                Transform m = a.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                Transform ix = a.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                Transform li = a.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                Vector3 fore = (h.position - l.position).normalized, knuckles = (m.position - h.position).normalized;
                Vector3 across = (ix.position - li.position).normalized;
                Vector3 palm = Vector3.Cross(knuckles, across).normalized * (right ? 1f : -1f);
                // bend split: up/down toward the palm (flexion) and side to side (deviation)
                float flex = Vector3.SignedAngle(Vector3.ProjectOnPlane(fore, across), knuckles - Vector3.Project(knuckles, across), across);
                float dev = 90f - Vector3.Angle(fore, across);
                (Vector3 framePalm, Vector3 frameKnuckles) = b.HandFrame(right);
                GripPose gp = held != null && held.Def != null ? GripPoses.For(held.Def.Id) : null;
                string want = gp == null ? "" : $" want {held.transform.TransformDirection(right ? gp.Right.Normal : gp.Left.Normal):F2}";
                return $"{(right ? "R" : "L")} wrist {Vector3.Angle(fore, knuckles):F0}deg (flex {flex:F0}, side {dev:F0}) palm {palm:F2} frame {framePalm:F2} kn {knuckles:F2} framekn {frameKnuckles:F2}{want}";
            }

            Debug.Log($"[HandShots] {tag} slide {b.SlideWanted * 100f:F0}cm {Wrist(true)} | {Wrist(false)}");
            Debug.Log($"[HandShots] {tag} root {b.transform.position:F2} hips {P(HumanBodyBones.Hips)} head {P(HumanBodyBones.Head)} rShoulder {P(HumanBodyBones.RightUpperArm)} rHand {P(HumanBodyBones.RightHand)} lHand {P(HumanBodyBones.LeftHand)} held {held.transform.position:F2} short {b.ReachShort * 100f:F1}cm bounds {bb.center:F2} {bb.size:F2}");
        }

        /// <summary>All four crew slots side by side, lit as on the stage and then dim, to check the visors.</summary>
        private static void RenderCrew()
        {
            var bodies = new System.Collections.Generic.List<GameObject>();
            for (int i = 0; i < 4; i++)
            {
                GameObject go = Object.Instantiate(Resources.Load<GameObject>($"Crew/Crew_{i}"));
                go.transform.SetPositionAndRotation(new Vector3((i - 1.5f) * 0.8f, 0f, 0f), Quaternion.Euler(0f, 180f, 0f));
                var b = go.GetComponent<CrewBody>();
                b.Init();
                b.Animator.Rebind();
                b.Animator.Update(0f);
                b.Animator.Update(0.5f);
                bodies.Add(go);
            }

            Size(1600, 900);
            Look(new Vector3(0f, 1.3f, -4.2f), new Vector3(0f, 1.0f, 0f), Vector3.up, 0f, 34f);
            Shoot("crew_lit");
            Look(new Vector3(0f, 1.55f, -1.9f), new Vector3(0f, 1.5f, 0f), Vector3.up, 0f, 30f);
            Shoot("crew_heads");
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights) l.intensity *= 0.08f;
            Shoot("crew_heads_dim");
            Look(new Vector3(0f, 1.3f, -4.2f), new Vector3(0f, 1.0f, 0f), Vector3.up, 0f, 34f);
            Shoot("crew_dim");
            foreach (Light l in lights) l.intensity /= 0.08f;
            foreach (GameObject go in bodies) Object.DestroyImmediate(go);
        }

        /// <summary>
        /// The bare right hand of each crew body with every finger muscle set straight from a curl
        /// value (no item, no IK), seen from the back and from the thumb side: fingers_<crew>_<curl>_*.
        /// Also logs the arm's bones below the elbow and the avatar's finger limits, to tell a bad
        /// rig from a bad grip.
        /// </summary>
        private static void RenderFingers()
        {
            string[] names = HumanTrait.MuscleName;
            int M(string n) => System.Array.IndexOf(names, n);
            string[] fingers = { "Index", "Middle", "Ring", "Little" };
            foreach (int crew in new[] { 0, 1 })
            {
                foreach (float v in new[] { 1f, 0f, -1f })
                {
                    // a fresh body per shot: outside the player loop a skinned mesh only skins once
                    GameObject go = Object.Instantiate(Resources.Load<GameObject>($"Crew/Crew_{crew}"));
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var b = go.GetComponent<CrewBody>();
                    b.Init();
                    Animator a = b.Animator;
                    a.Rebind();
                    a.Update(0f);
                    a.Update(0.5f);
                    Transform hand = a.GetBoneTransform(HumanBodyBones.RightHand);
                    Transform hips = a.GetBoneTransform(HumanBodyBones.Hips);
                    Vector3 hipPos = hips.localPosition;
                    Quaternion hipRot = hips.localRotation;
                    var poser = new HumanPoseHandler(a.avatar, go.transform);
                    var pose = new HumanPose();
                    poser.GetHumanPose(ref pose);
                    if (v > 0.5f)
                    {
                        LogBodyWrists($"idle crew {crew}", b);
                        Debug.Log($"[HandShots] crew {crew} idle right index {pose.muscles[M("Right Index 1 Stretched")]:F2} {pose.muscles[M("Right Index 2 Stretched")]:F2} {pose.muscles[M("Right Index 3 Stretched")]:F2} spread {pose.muscles[M("Right Index Spread")]:F2}, thumb {pose.muscles[M("Right Thumb 1 Stretched")]:F2} {pose.muscles[M("Right Thumb 2 Stretched")]:F2} {pose.muscles[M("Right Thumb 3 Stretched")]:F2} spread {pose.muscles[M("Right Thumb Spread")]:F2}");
                    }

                    foreach (string f in fingers)
                    {
                        for (int j = 1; j <= 3; j++) pose.muscles[M($"Right {f} {j} Stretched")] = v;
                        pose.muscles[M($"Right {f} Spread")] = 0f;
                    }

                    for (int j = 1; j <= 3; j++) pose.muscles[M($"Right Thumb {j} Stretched")] = v;
                    pose.muscles[M("Right Thumb Spread")] = 0f;
                    poser.SetHumanPose(ref pose);
                    hips.localPosition = hipPos;
                    hips.localRotation = hipRot;
                    poser.Dispose();

                    Vector3 c = hand.position + (a.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position - hand.position) * 1.2f;
                    Size(700, 700);
                    string tag = v > 0.5f ? "p1" : v < -0.5f ? "m1" : "0";
                    Look(c + Vector3.right * 0.25f, c, Vector3.up, 0f, 30f);
                    Shoot($"fingers_{crew}_{tag}_top");
                    Object.DestroyImmediate(go);
                    go = null;
                }
            }
        }

        /// <summary>HB_HANDS=poses: the animator states other than plain locomotion, from the side and 3/4.</summary>
        /// <summary>
        /// Ragdolls, stepped by hand: a crew member in their idle gets shoved over (back, to the side),
        /// then shot and blown up where they lie. Frames go to ragdoll_*.
        /// </summary>
        private static void RenderRagdoll()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(1.6f, 1f, 0f);
            wall.transform.localScale = new Vector3(0.2f, 2f, 4f);
            SimulationMode mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            (string name, Vector3 shove)[] cases =
            {
                ("back", new Vector3(0f, 1.6f, -2.8f)),
                ("side", new Vector3(2.8f, 1.6f, 0.3f)),
            };
            foreach ((string name, Vector3 shove) in cases)
            {
                GameObject go = Object.Instantiate(Resources.Load<GameObject>("Crew/Crew_1"));
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var b = go.GetComponent<CrewBody>();
                b.Init();
                Animator a = b.Animator;
                a.Rebind();
                a.Update(0f);
                for (float t = 0f; t < 0.6f; t += 1f / 30f) a.Update(1f / 30f);
                var r = go.AddComponent<Ragdoll>();
                Ragdoll.All.Add(r);
                r.SetLimp(true, shove);
                Debug.Log($"[HandShots] ragdoll {name}: built {r.Built} limp {r.Limp} bodies {go.GetComponentsInChildren<Rigidbody>().Length}");
                float clock = 0f;
                void Run(float until)
                {
                    for (; clock < until; clock += 1f / 60f) Physics.Simulate(1f / 60f);
                }

                foreach (float at in new[] { 0.15f, 0.45f, 1.0f, 2.5f })
                {
                    Run(at);
                    FrameRagdoll(r, $"ragdoll_{name}_{at:0.00}");
                }

                Ragdoll.Impact(r.Centre + Vector3.up * 0.1f, new Vector3(-1f, 0f, 0.3f), 7f);
                Run(clock + 0.25f);
                FrameRagdoll(r, $"ragdoll_{name}_shot");
                Run(clock + 1.5f);
                Ragdoll.Blast(r.Centre + new Vector3(-0.6f, -0.1f, 0.8f), 7f, 9f);
                Run(clock + 0.3f);
                FrameRagdoll(r, $"ragdoll_{name}_blast");
                Run(clock + 2.5f);
                FrameRagdoll(r, $"ragdoll_{name}_blast_land");
                Debug.Log($"[HandShots] ragdoll {name}: came to rest at {r.Centre:F2}");
                r.SetLimp(false);
                Ragdoll.All.Remove(r);
                Object.DestroyImmediate(go);
            }

            Physics.simulationMode = mode;
            Object.DestroyImmediate(floor);
            Object.DestroyImmediate(wall);
        }

        /// <summary>
        /// Gore, stepped by hand: a crew member gets zapped a few times standing (suit paint and
        /// splatter), goes down, loses limbs to a charge and a point blank rifle shot, then gets
        /// revived and grows them back. Frames go to gore_*.
        /// </summary>
        private static void RenderGore()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(1.6f, 1f, 0f);
            wall.transform.localScale = new Vector3(0.2f, 2f, 4f);
            SimulationMode mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            PhysicsScene ph = Physics.defaultPhysicsScene;

            GameObject go = Object.Instantiate(Resources.Load<GameObject>("Crew/Crew_1"));
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 90f, 0f)); // facing the wall
            var b = go.GetComponent<CrewBody>();
            b.Init();
            Animator a = b.Animator;
            a.Rebind();
            a.Update(0f);
            for (float t = 0f; t < 0.6f; t += 1f / 30f) a.Update(1f / 30f);
            var r = go.AddComponent<Ragdoll>();
            var g = go.AddComponent<CrewGore>();
            g.Ragdoll = r;
            g.Init();
            Ragdoll.All.Add(r);
            CrewGore.All.Add(g);
            void Run(float secs)
            {
                for (float t = 0f; t < secs; t += 1f / 60f) Physics.Simulate(1f / 60f);
            }

            // zapped from the front three times, then shot through the side
            for (int i = 0; i < 3; i++) g.Hit(new Vector3(-1.5f, 1.3f + i * 0.2f, Random.Range(-0.4f, 0.4f)));
            g.Shot(new Vector3(0f, 1.25f, -0.18f), Vector3.forward);
            FrameGore(go, new Vector3(-2.2f, 1.5f, -0.6f), new Vector3(0f, 1.1f, 0f), "gore_hit_front");
            FrameGore(go, new Vector3(0.9f, 1.6f, 2.2f), new Vector3(1f, 0.9f, 0f), "gore_wall");

            r.SetLimp(true, new Vector3(-2f, 1.4f, 0.4f));
            g.Downed();
            Run(1.5f);
            FrameGore(go, r.Centre + new Vector3(-1.8f, 1.6f, 1.6f), r.Centre, "gore_down");

            Gore.Blast(r.Centre + new Vector3(0.6f, 0f, -0.9f), ph);
            Ragdoll.Blast(r.Centre + new Vector3(0.6f, 0f, -0.9f), 7f, 9f);
            Run(0.3f);
            FrameGore(go, r.Centre + new Vector3(-2.6f, 2.4f, 2.4f), r.Centre, "gore_blast");
            Run(1.6f);
            Transform leg = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Vector3 aim = leg.position + Vector3.up * 0.05f;
            Gore.Bolt(aim + new Vector3(-1.5f, 1.2f, 0f), aim, true);
            Run(1.5f);
            FrameGore(go, r.Centre + new Vector3(-2.6f, 2.6f, 2.6f), r.Centre, "gore_popped");
            int limbs = 0;
            foreach (SeveredLimb l in Object.FindObjectsByType<SeveredLimb>(FindObjectsSortMode.None)) limbs++;
            Debug.Log($"[HandShots] gore: limbs off {limbs}, splats {Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>(FindObjectsSortMode.None).Length}");

            g.Revived();
            r.SetLimp(false);
            a.enabled = true;
            go.transform.SetPositionAndRotation(new Vector3(-1.5f, 0f, -2f), Quaternion.Euler(0f, 90f, 0f));
            for (float t = 0f; t < 0.8f; t += 1f / 30f) a.Update(1f / 30f);
            b.Solve();
            FrameGore(go, new Vector3(-3.8f, 1.5f, -2.6f), new Vector3(-1.5f, 1f, -2f), "gore_regrown");

            Ragdoll.All.Remove(r);
            CrewGore.All.Remove(g);
            Object.DestroyImmediate(go);
            Gore.Clear();
            Physics.simulationMode = mode;
            Object.DestroyImmediate(floor);
            Object.DestroyImmediate(wall);
        }

        private static void FrameGore(GameObject body, Vector3 eye, Vector3 at, string shot)
        {
            var baked = new System.Collections.Generic.List<GameObject>();
            var smrs = body.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer smr in smrs)
            {
                var m = new Mesh();
                smr.BakeMesh(m, true);
                var go = new GameObject("baked");
                go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                smr.enabled = false;
                baked.Add(go);
            }

            Size(800, 700);
            Look(eye, at, Vector3.up, 0f, 50f);
            Shoot(shot);
            foreach (GameObject go in baked) Object.DestroyImmediate(go);
            foreach (SkinnedMeshRenderer smr in smrs) smr.enabled = true;
        }

        private static void FrameRagdoll(Ragdoll r, string shot)
        {
            // outside the player loop the skinned meshes don't re-skin after physics moves the
            // bones: bake them into plain meshes for the shot
            var baked = new System.Collections.Generic.List<GameObject>();
            var smrs = r.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer smr in smrs)
            {
                var m = new Mesh();
                smr.BakeMesh(m, true);
                var go = new GameObject("baked");
                go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                smr.enabled = false;
                baked.Add(go);
            }

            Size(700, 700);
            Vector3 c = r.Centre;
            c.y = Mathf.Max(c.y, 0.4f);
            Look(c + new Vector3(-2.2f, 1.6f, 2.4f), c, Vector3.up, 0f, 45f);
            Shoot(shot);
            foreach (GameObject go in baked) Object.DestroyImmediate(go);
            foreach (SkinnedMeshRenderer smr in smrs) smr.enabled = true;
        }

        private static void RenderPoses()
        {
            (string name, System.Action<Animator> set, float secs)[] poses =
            {
                ("walk", a => a.SetFloat("Speed", 1f), 1.2f),
                ("crouch_idle", a => a.SetBool("Crouch", true), 1.2f),
                ("crouch_walk", a => { a.SetBool("Crouch", true); a.SetFloat("Speed", 1.75f); }, 1.3f),
                ("crouch_back", a => { a.SetBool("Crouch", true); a.SetFloat("Speed", -1.75f); }, 1.3f),
                ("down_mid", a => a.SetBool("Downed", true), 0.7f),
                ("down", a => a.SetBool("Downed", true), 3.5f),
                ("fixing", a => a.SetBool("Fixing", true), 2.0f),
                ("hit_chest", a => { a.SetLayerWeight(1, 1f); a.SetTrigger("Hit"); }, 0.25f),
                ("hit_head", a => { a.SetLayerWeight(1, 1f); a.SetBool("HitHead", true); a.SetTrigger("Hit"); }, 0.25f),
            };
            foreach (int crew in new[] { 0, 1 })
            {
                foreach ((string name, System.Action<Animator> set, float secs) in poses)
                {
                    GameObject go = Object.Instantiate(Resources.Load<GameObject>($"Crew/Crew_{crew}"));
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var b = go.GetComponent<CrewBody>();
                    b.Init();
                    Animator a = b.Animator;
                    a.Rebind();
                    a.Update(0f);
                    set(a);
                    for (float t = 0f; t < secs; t += 1f / 30f) a.Update(1f / 30f);
                    b.Solve();

                    Transform hips = a.GetBoneTransform(HumanBodyBones.Hips), head = a.GetBoneTransform(HumanBodyBones.Head);
                    Transform chest = a.GetBoneTransform(HumanBodyBones.Chest) ?? a.GetBoneTransform(HumanBodyBones.Spine);
                    Bounds bb = Bounds(go);
                    Debug.Log($"[HandShots] pose {crew} {name}: state {a.GetCurrentAnimatorStateInfo(0).shortNameHash} hips {hips.position:F2} head {head.position:F2} chest fwd {chest.forward:F2} up {chest.up:F2} bounds {bb.center:F2} size {bb.size:F2}");
                    Size(700, 700);
                    Vector3 c = new Vector3(bb.center.x, Mathf.Max(0.5f, bb.center.y), bb.center.z);
                    Look(c + new Vector3(3.4f, 0.4f, 0f), c, Vector3.up, 0f, 34f);
                    Shoot($"pose_{crew}_{name}_side");
                    Look(c + new Vector3(2.2f, 1.2f, 2.6f), c, Vector3.up, 0f, 34f);
                    Shoot($"pose_{crew}_{name}_34");
                    Object.DestroyImmediate(go);
                }
            }
        }

        /// <summary>The first-person rig as FirstPersonView builds it, posed with the item at its view pose.</summary>
        private static void RenderFirstPerson(ItemId id)
        {
            var prefab = Resources.Load<GameObject>("Crew/Crew_0");
            var eye = new GameObject("Eye").transform;
            eye.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);

            GameObject armsGo = Object.Instantiate(prefab, eye);
            var arms = armsGo.GetComponent<CrewBody>();
            arms.Init();
            ScaleHands(arms);
            arms.SetMode(CrewBody.Mode.Arms);
            // outside Play Mode the skin only follows the bones on the first render unless told to
            foreach (SkinnedMeshRenderer smr in armsGo.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.forceMatrixRecalculationPerRender = true;
            armsGo.transform.localRotation = Quaternion.identity;
            armsGo.transform.localPosition = Vector3.zero;
            Animator a = arms.Animator;
            a.Rebind();
            a.Update(0f);
            a.Update(0.5f);
            Vector3 head = eye.InverseTransformPoint(arms.Head.position);
            armsGo.transform.localPosition = FirstPersonView.ArmsOffset(head) + _armsShift;

            HeldItem held = HeldItem.Create(id, eye, HeldItem.View.FirstPerson);
            held.transform.localPosition = held.Def.ViewPos;
            held.transform.localRotation = Quaternion.Euler(held.Def.ViewEuler);
            arms.Held = held;
            arms.HandWeight = 1f;
            // a few frames the way the game runs them (animate, then CrewBody's pass), so anything
            // a solve leaves behind for the next frame shows up here too
            for (int f = 0; f < 4; f++)
            {
                a.Update(1f / 60f);
                arms.Solve();
            }

            LogBody($"fp {id}", arms, held);

            Size(1280, 720);
            _cam.orthographic = false;
            _cam.fieldOfView = _fov;
            _cam.nearClipPlane = 0.02f;
            _cam.transform.SetPositionAndRotation(eye.position, eye.rotation);
            Shoot($"fp_{id}_eye");

            if (held.Def.Kind == ItemKind.Gun)
            {
                // aimed down the sights, as FirstPersonView puts it
                ItemDef d = held.Def;
                held.transform.localPosition = new Vector3(d.AdsPos.x, d.AdsPos.y * d.Scale, d.AdsPos.z);
                held.transform.localRotation = Quaternion.identity;
                arms.Solve();
                LogBody($"ads {id}", arms, held);
                Shoot($"fp_{id}_ads");
                held.transform.localPosition = d.ViewPos;
                held.transform.localRotation = Quaternion.Euler(d.ViewEuler);
                arms.Solve();
            }

            Size(900, 900);
            _cam.nearClipPlane = 0.01f;
            Vector3 hold = held.transform.position;
            Look(hold + new Vector3(0.75f, 0.12f, 0.05f), hold, Vector3.up, 0f, 34f);
            Shoot($"fp_{id}_right");
            Look(hold + new Vector3(-0.6f, 0.25f, 0.5f), hold, Vector3.up, 0f, 34f);
            Shoot($"fp_{id}_front");
            Look(hold + new Vector3(0.05f, -0.7f, 0.15f), hold, Vector3.forward, 0f, 40f);
            Shoot($"fp_{id}_below");

            Object.DestroyImmediate(eye.gameObject);
        }

        /// <summary>A crew member standing idle with the item at its third-person hold.</summary>
        private static void RenderThirdPerson(ItemId id)
        {
            var prefab = Resources.Load<GameObject>("Crew/Crew_1");
            GameObject body = Object.Instantiate(prefab);
            var crew = body.GetComponent<CrewBody>();
            crew.Init();
            ScaleHands(crew);
            Animator a = crew.Animator;
            a.Rebind();
            a.Update(0f);
            a.Update(0.5f);

            HeldItem held = HeldItem.Create(id, null, HeldItem.View.World);
            Vector3 shoulder = PlayerAvatar.HoldOrigin(crew, body.transform);
            held.transform.SetPositionAndRotation(shoulder + held.Def.HoldPos, Quaternion.Euler(held.Def.HoldEuler));
            crew.Held = held;
            crew.HandWeight = 1f;
            for (int f = 0; f < 4; f++)
            {
                a.Update(1f / 60f);
                crew.Solve();
            }

            LogBody($"tp {id}", crew, held);

            Size(900, 900);
            Vector3 hold = held.transform.position;
            Look(hold + new Vector3(1.0f, 0.25f, 1.3f), hold + Vector3.down * 0.1f, Vector3.up, 0f, 32f);
            Shoot($"tp_{id}_34");
            Look(hold + new Vector3(-0.9f, 0.1f, 0.9f), hold, Vector3.up, 0f, 30f);
            Shoot($"tp_{id}_left");
            Look(new Vector3(1.6f, 1.2f, 3.2f), new Vector3(0f, 0.95f, 0f), Vector3.up, 0f, 34f);
            Shoot($"tp_{id}_full");
            Look(new Vector3(1.9f, 1.3f, -0.6f), new Vector3(0f, 1.15f, 0.15f), Vector3.up, 0f, 30f);
            Shoot($"tp_{id}_back");
            Object.DestroyImmediate(held.gameObject);
            Object.DestroyImmediate(body);
        }
    }
}
