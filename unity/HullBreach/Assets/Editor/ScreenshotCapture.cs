using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Dev tool: renders fixed viewpoints of the Dive scene to PNGs so art
    /// changes can be reviewed without opening the Editor GUI. Run with
    /// -batchmode (WITHOUT -nographics -- the GPU is needed) and
    /// -executeMethod HullBreach.Editor.ScreenshotCapture.CaptureAll.
    /// Output: Screenshots/ next to the project folder (gitignored).
    /// </summary>
    public static class ScreenshotCapture
    {
        private const string ScenePath = "Assets/Scenes/Dive.unity";

        private static readonly (string name, Vector3 pos, Vector3 lookAt)[] Views =
        {
            ("A_spawn", new Vector3(-3.2f, 1.65f, -3.4f), new Vector3(2f, 1.2f, 4f)),
            ("A_to_corridor", new Vector3(0f, 1.65f, -3f), new Vector3(0f, 1.4f, 10f)),
            ("corridor_AB", new Vector3(0f, 1.6f, 9f), new Vector3(0f, 1.4f, 30f)),
            ("B_vents", new Vector3(4.5f, 1.65f, 35.5f), new Vector3(-2f, 1.2f, 44f)),
            ("C_cipher", new Vector3(-4.5f, 1.65f, 75.5f), new Vector3(2f, 1.2f, 84f)),
            ("D_deadman", new Vector3(4.5f, 1.65f, 115.5f), new Vector3(-2f, 1.0f, 124f)),
            ("E_extraction", new Vector3(-4.5f, 1.65f, 155.5f), new Vector3(2f, 1.0f, 164f)),
            ("A_window", new Vector3(-1.5f, 1.65f, 0.5f), new Vector3(6f, 1.7f, -2.5f)),
            ("B_puzzle", new Vector3(1.5f, 1.65f, 35.2f), new Vector3(0f, 0.8f, 42f)),
            ("C_puzzle", new Vector3(-1.2f, 1.65f, 75.3f), new Vector3(0f, 1f, 82f)),
            ("D_plates", new Vector3(3f, 1.75f, 115.5f), new Vector3(-0.5f, 0.2f, 120f)),
            ("door_AB", new Vector3(0.6f, 1.65f, 3.2f), new Vector3(0f, 1.3f, 8f)),
            ("brand_poster", new Vector3(-3.5f, 1.65f, 1.1f), new Vector3(-5.85f, 1.65f, 1.1f)),
            ("brand_logo", new Vector3(3.6f, 1.65f, -2f), new Vector3(4.2f, 1.8f, -5.85f)),
            ("brand_stencil", new Vector3(-0.6f, 1.5f, 15f), new Vector3(1.35f, 1.4f, 15f)),
        };

        [MenuItem("Tools/Hull Breach/Debug/Capture Screenshots")]
        public static void CaptureAll()
        {
            int exitCode = 0;
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
                Directory.CreateDirectory(outDir);

                // The game builds its post/fog volume in Awake, which doesn't run in edit mode.
                var atmosphere = Object.FindFirstObjectByType<HullBreach.Gameplay.DerelictAtmosphere>();
                GameObject volumeGo = null;
                if (atmosphere != null)
                {
                    volumeGo = new GameObject("ScreenshotVolume");
                    var vol = volumeGo.AddComponent<UnityEngine.Rendering.Volume>();
                    vol.isGlobal = true;
                    vol.profile = atmosphere.BuildProfile();
                }

                // HB_CRASH=1 shoots the crashed-on-a-planet variant (ShipCondition picks it at runtime).
                if (System.Environment.GetEnvironmentVariable("HB_CRASH") == "1")
                {
                    HullBreach.Gameplay.ShipVariantRoot.ApplyAll(true);
                    var crash = Object.FindFirstObjectByType<HullBreach.Gameplay.CrashAtmosphere>();
                    if (crash != null)
                    {
                        var crashVol = new GameObject("ScreenshotCrashVolume").AddComponent<UnityEngine.Rendering.Volume>();
                        crashVol.isGlobal = true;
                        crashVol.priority = 5f;
                        crashVol.profile = crash.BuildProfile();
                        crashVol.transform.SetParent(volumeGo != null ? volumeGo.transform : null);
                    }
                }

                // Doors and puzzle rooms are network-spawned at runtime by DiveSceneBootstrap;
                // place them where it would so they show up in the shots.
                var spawned = new System.Collections.Generic.List<GameObject>();
                var bootstrap = Object.FindFirstObjectByType<HullBreach.Gameplay.DiveSceneBootstrap>();
                if (bootstrap != null)
                {
                    var so = new SerializedObject(bootstrap);
                    SerializedProperty it = so.GetIterator();
                    while (it.NextVisible(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference || !it.name.EndsWith("Prefab")) continue;
                        SerializedProperty pos = so.FindProperty(it.name.Replace("Prefab", "SpawnPosition"));
                        if (pos == null || it.objectReferenceValue == null) continue;
                        var prefabGo = ((Component)it.objectReferenceValue).gameObject;
                        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabGo);
                        inst.transform.position = pos.vector3Value;
                        spawned.Add(inst);
                    }
                }

                var go = new GameObject("ScreenshotCamera");
                var cam = go.AddComponent<Camera>();
                go.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                cam.fieldOfView = 75f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;

                const int w = 1600, h = 900;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.targetTexture = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);

                string only = System.Environment.GetEnvironmentVariable("HB_SHOT");
                var views = new System.Collections.Generic.List<(string name, Vector3 pos, Vector3 lookAt)>(Views);
                if (System.Environment.GetEnvironmentVariable("HB_CRASH") == "1")
                {
                    // the hull breaches land wherever their wall had room: frame each one
                    foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    {
                        Transform mound = t.name == "Breach" ? t.Find("Mound") : null;
                        if (mound == null) continue;
                        Bounds b = mound.GetComponent<Renderer>().bounds;
                        float side = Mathf.Sign(b.center.x);
                        char room = (char)('A' + Mathf.RoundToInt(b.center.z / 40f));
                        views.Add(($"{room}_breach", new Vector3(b.center.x - side * 5.2f, 1.6f, b.center.z - 2.2f), new Vector3(side * 5.85f, 1.1f, b.center.z)));
                    }
                }

                if (System.Environment.GetEnvironmentVariable("HB_LIVED") == "1")
                {
                    // close-ups of the crew's leftovers, one per belongings item that sits on the deck
                    int n = 0;
                    foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    {
                        if (t.parent == null || t.parent.name != "Belongings" || n >= 12) continue;
                        Renderer first = t.GetComponentInChildren<Renderer>();
                        if (first == null) continue;
                        Bounds b = first.bounds;
                        foreach (Renderer rr in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(rr.bounds);
                        // stand back toward the room centre and look down at it
                        Vector3 toward = new Vector3(-b.center.x, 0f, Mathf.Round(b.center.z / 40f) * 40f - b.center.z).normalized;
                        views.Add(($"lived_{n++}_{t.name}", b.center + toward * 2.2f + Vector3.up * 1.4f, b.center));
                    }
                }

                if (System.Environment.GetEnvironmentVariable("HB_PIPES") == "1")
                {
                    // close-ups of the pipework: the valve drops and a stretch of corridor conduit
                    int n = 0;
                    foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    {
                        if (t.name != "ValveDrop" || n >= 3) continue;
                        Bounds b = t.GetComponentInChildren<Renderer>().bounds;
                        foreach (Renderer rr in t.GetComponentsInChildren<Renderer>()) if (!(rr is ParticleSystemRenderer)) b.Encapsulate(rr.bounds);
                        float side = Mathf.Sign(b.center.x);
                        views.Add(($"pipes_valve_{n++}", new Vector3(b.center.x - side * 2.4f, 1.6f, b.center.z - 1.4f), new Vector3(b.center.x, 0.7f, b.center.z + 0.2f)));
                    }

                    views.Add(("pipes_corridor", new Vector3(-0.6f, 1.1f, 12f), new Vector3(1.35f, 0.5f, 17f)));
                }

                foreach (var v in views)
                {
                    if (!string.IsNullOrEmpty(only) && !v.name.Contains(only)) continue;
                    go.transform.position = v.pos;
                    go.transform.LookAt(v.lookAt);
                    // Several frames so auto-exposure, TAA and volumetric history settle.
                    for (int i = 0; i < 60; i++) cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, v.name + ".png"), tex.EncodeToPNG());
                    Debug.Log($"[ScreenshotCapture] wrote {v.name}.png");
                }

                cam.targetTexture = null;
                Object.DestroyImmediate(go);
                if (volumeGo != null) Object.DestroyImmediate(volumeGo);
                foreach (var g in spawned) Object.DestroyImmediate(g);
                rt.Release();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }

            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }
    }
}
