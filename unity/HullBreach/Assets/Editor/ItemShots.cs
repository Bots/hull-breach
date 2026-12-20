using System.Collections.Generic;
using System.IO;
using HullBreach.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Renders the item models and crew bodies to Screenshots/items so their orientation, grips and
    /// hand poses can be checked without playing. Batch: -executeMethod HullBreach.Editor.ItemShots.Run
    /// (no -nographics). HB_ITEMS=raw renders only the untouched models with axis rods
    /// (red +X, green +Y, blue +Z).
    /// </summary>
    public static class ItemShots
    {
        private static readonly string[] RawModels =
        {
            "crowbar_01", "laser_pistol", "laser_rifle", "sledgehammer_01",
            "propane_torch", "pastic_torch_6v", "stick_grenade", "ammo_box",
        };

        private static readonly ItemId[] Held =
        {
            ItemId.Crowbar, ItemId.Pistol, ItemId.Rifle, ItemId.Sledgehammer, ItemId.Cutter, ItemId.Flashlight, ItemId.Charge, ItemId.RelayBeacon,
        };

        private static string _out;
        private static Camera _cam;
        private static RenderTexture _rt;
        private static Texture2D _tex;

        [MenuItem("Tools/Hull Breach/Render Item Shots")]
        public static void Run()
        {
            _out = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "items"));
            Directory.CreateDirectory(_out);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Stage();

            string only = System.Environment.GetEnvironmentVariable("HB_ITEMS") ?? "";
            ThirdPartyProps.Prepare();
            foreach (string m in RawModels)
            {
                RenderRaw(m);
            }

            if (only != "raw")
            {
                for (int suit = 0; suit < 4; suit++)
                {
                    RenderCrew(suit, suit == 0 ? Held : new[] { ItemId.Pistol });
                }
            }

            _cam.targetTexture = null;
            _rt.Release();
            Debug.Log($"[ItemShots] wrote to {_out}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        /// <summary>A fresh empty scene with the item lighting and camera, writing shots to Screenshots/&lt;folder&gt;.</summary>
        internal static void Begin(string folder)
        {
            _out = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", folder));
            Directory.CreateDirectory(_out);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Stage();
        }

        internal static void End()
        {
            _cam.targetTexture = null;
            _rt.Release();
        }

        internal static void Shot(string name, Vector3 pos, Vector3 lookAt, float fov = 30f) => Shoot(name, pos, lookAt, 0f, fov);

        private static void Stage()
        {
            var sun = new GameObject("Key");
            HDAdditionalLightData key = sun.AddHDLight(LightType.Directional);
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            sun.GetComponent<Light>().intensity = 6f;
            key.affectsVolumetric = false;

            var fill = new GameObject("Fill");
            fill.AddHDLight(LightType.Directional);
            fill.transform.rotation = Quaternion.Euler(20f, 150f, 0f);
            fill.GetComponent<Light>().intensity = 2.5f;

            var vol = new GameObject("Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            VolumeProfile p = ScriptableObject.CreateInstance<VolumeProfile>();
            Exposure e = p.Add<Exposure>(true);
            e.mode.value = ExposureMode.Fixed;
            e.fixedExposure.value = 2.6f;
            Fog fog = p.Add<Fog>(true);
            fog.enabled.value = false;
            VisualEnvironment env = p.Add<VisualEnvironment>(true);
            env.skyType.value = 0;
            vol.sharedProfile = p;

            var go = new GameObject("ShotCam");
            _cam = go.AddComponent<Camera>();
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hd.backgroundColorHDR = new Color(0.32f, 0.33f, 0.35f);
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            _cam.nearClipPlane = 0.01f;
            _cam.farClipPlane = 50f;
            _rt = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _cam.targetTexture = _rt;
            _tex = new Texture2D(900, 900, TextureFormat.RGB24, false);
        }

        private static void Shoot(string name, Vector3 pos, Vector3 lookAt, float orthoSize = 0f, float fov = 30f)
        {
            _cam.orthographic = orthoSize > 0f;
            _cam.orthographicSize = orthoSize;
            _cam.fieldOfView = fov;
            _cam.transform.position = pos;
            _cam.transform.LookAt(lookAt, Mathf.Abs(Vector3.Dot((lookAt - pos).normalized, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up);
            for (int i = 0; i < 8; i++) _cam.Render();
            RenderTexture.active = _rt;
            _tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(_out, name + ".png"), _tex.EncodeToPNG());
        }

        private static GameObject Rods(float len)
        {
            var root = new GameObject("Rods");
            Rod(root.transform, Vector3.right, Color.red, len);
            Rod(root.transform, Vector3.up, Color.green, len);
            Rod(root.transform, Vector3.forward, Color.blue, len);
            return root;
        }

        private static void Rod(Transform parent, Vector3 dir, Color c, float len)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = dir * len * 0.5f;
            g.transform.localScale = Vector3.one * len * 0.02f + dir * len;
            var m = new Material(Shader.Find("HDRP/Unlit"));
            m.SetColor("_UnlitColor", c);
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        /// <summary>The raw model, its pivot at the origin, seen from the side (+X), the top and the front (+Z).</summary>
        private static void RenderRaw(string model)
        {
            GameObject src = model.StartsWith("laser_") ? SketchfabModels.Prefab(model)
                : AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/ThirdParty/PolyHaven/Models/{model}/{model}_1k.fbx") != null ? ThirdPartyProps.Prefab(model) : null;
            if (src == null)
            {
                Debug.LogWarning($"[ItemShots] no {model}");
                return;
            }

            GameObject inst = Object.Instantiate(src);
            Bounds b = ThirdPartyProps.Bounds(inst);
            float r = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.25f;
            GameObject rods = Rods(r * 1.1f);
            rods.transform.position = b.center;
            Debug.Log($"[ItemShots] {model} size {b.size.x:0.000} {b.size.y:0.000} {b.size.z:0.000} center {b.center:F3}");
            Shoot($"raw_{model}_side", b.center + Vector3.right * 5f, b.center, r);
            Shoot($"raw_{model}_top", b.center + Vector3.up * 5f, b.center, r);
            Shoot($"raw_{model}_front", b.center + Vector3.forward * 5f, b.center, r);
            Object.DestroyImmediate(rods);
            Object.DestroyImmediate(inst);
        }

        /// <summary>A crew member in the idle pose holding each item the way PlayerAvatar holds it.</summary>
        private static void RenderCrew(int suit, IEnumerable<ItemId> items)
        {
            var prefab = Resources.Load<GameObject>($"Crew/Crew_{suit}");
            if (prefab == null)
            {
                Debug.LogWarning($"[ItemShots] no Crew_{suit}");
                return;
            }

            foreach (ItemId id in items)
            {
                GameObject body = Object.Instantiate(prefab);
                var crew = body.GetComponent<CrewBody>();
                crew.Init();
                Animator a = crew.Animator;
                a.Rebind();
                a.Update(0f);
                a.Update(0.5f);

                HeldItem held = HeldItem.Create(id, null, HeldItem.View.World);
                if (held != null)
                {
                    Transform head = crew.Head;
                    Vector3 shoulder = head.position - Vector3.up * 0.24f + Vector3.right * 0.17f;
                    held.transform.SetPositionAndRotation(shoulder + held.Def.HoldPos, Quaternion.Euler(held.Def.HoldEuler));
                    crew.Held = held;
                    crew.HandWeight = 1f;
                }

                crew.Solve();
                string tag = $"crew{suit}_{id}";
                Shoot(tag + "_34", new Vector3(2.2f, 1.7f, 3.2f), new Vector3(0f, 1.25f, 0f), 0f, 26f);
                Shoot(tag + "_side", new Vector3(4f, 1.45f, 0.3f), new Vector3(0f, 1.35f, 0.3f), 0.55f);
                if (held != null) Object.DestroyImmediate(held.gameObject);
                Object.DestroyImmediate(body);
            }
        }
    }
}
