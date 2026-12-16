using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Core
{
    /// <summary>
    /// Dev benchmark, inert unless the player is launched with -hbbenchmark.
    /// Flies an eye-height camera down the whole ship (spawn to extraction)
    /// looking ahead, then prints frame-time stats per stretch and quits.
    /// Built and run by HullBreach.Editor.PerfBenchmarkBuild.
    /// </summary>
    public class PerfFlythrough : MonoBehaviour
    {
        private const float StartZ = -4f;
        private const float EndZ = 164f;
        private const float Speed = 4f; // m/s, a brisk walk
        private const float Warmup = 6f; // spent turning a full circle, so first-sight shader/texture loads in A don't land in the numbers

        private readonly List<(float z, float ms)> _samples = new();
        private Camera _cam;
        private float _t;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-hbbenchmark"))
            {
                return;
            }

            var go = new GameObject("PerfFlythrough");
            DontDestroyOnLoad(go);
            go.AddComponent<PerfFlythrough>();
        }

        /// <summary>Linear HDR render target to an sRGB PNG (the camera output is already tonemapped).</summary>
        private static void SaveTarget(RenderTexture rt, string path)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var hdr = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            hdr.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = prev;
            Color[] px = hdr.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i].gamma;
                px[i] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            }

            var ldr = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            ldr.SetPixels(px);
            System.IO.File.WriteAllBytes(path, ldr.EncodeToPNG());
            Destroy(hdr);
            Destroy(ldr);
        }

        private void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                c.enabled = false;
            }

            _cam = gameObject.AddComponent<Camera>();
            _cam.fieldOfView = 75f;
            _cam.nearClipPlane = 0.05f;
            gameObject.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            transform.SetPositionAndRotation(new Vector3(0.4f, 1.65f, StartZ), Quaternion.identity);

            // -hbres WxH renders into a fixed-size target, so a tiling WM can't change the resolution measured.
            string[] args = System.Environment.GetCommandLineArgs();

            // Offline there's no ShipCondition to roll the variant: -hbcrash measures the crashed ship.
            if (System.Array.IndexOf(args, "-hbcrash") >= 0)
            {
                HullBreach.Gameplay.ShipVariantRoot.ApplyAll(true);
                Debug.Log("[PERF] variant: crashed");
            }

            int i = System.Array.IndexOf(args, "-hbres");
            if (i >= 0 && i + 1 < args.Length)
            {
                string[] wh = args[i + 1].Split('x');
                _cam.targetTexture = new RenderTexture(int.Parse(wh[0]), int.Parse(wh[1]), 24, RenderTextureFormat.DefaultHDR);
            }
        }

        private static readonly float[] ShotZ = { -3f, 2f, 20f, 38f, 42f, 78f, 118f, 158f };
        private int _shot;

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t < Warmup)
            {
                transform.SetPositionAndRotation(new Vector3(0.4f, 1.65f, StartZ), Quaternion.Euler(0f, _t / Warmup * 360f, 0f));
                return;
            }

            float z = StartZ + (_t - Warmup) * Speed;
            // gentle look-around so side walls and props are in frame too
            float yaw = Mathf.Sin(_t * 0.6f) * 35f;
            transform.SetPositionAndRotation(new Vector3(0.4f, 1.65f, z), Quaternion.Euler(0f, yaw, 0f));
            _samples.Add((z, Time.unscaledDeltaTime * 1000f));

            // -hbshot <dir>: also save a frame in each room, to check effects that only render in the player.
            int si = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hbshot");
            if (si >= 0 && _shot < ShotZ.Length && z >= ShotZ[_shot])
            {
                string path = System.IO.Path.Combine(System.Environment.GetCommandLineArgs()[si + 1], $"run_{_shot}.png");
                if (_cam.targetTexture == null)
                {
                    ScreenCapture.CaptureScreenshot(path);
                }
                else
                {
                    SaveTarget(_cam.targetTexture, path); // -hbres renders offscreen: the screen itself is black
                }

                _shot++;
            }

            if (z >= EndZ)
            {
                Report();
                Application.Quit();
            }
        }

        private void Report()
        {
            var sb = new StringBuilder();
            int rw = _cam.targetTexture != null ? _cam.targetTexture.width : Screen.width;
            int rh = _cam.targetTexture != null ? _cam.targetTexture.height : Screen.height;
            sb.AppendLine($"[PERF] {rw}x{rh} {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})");
            string[] names = { "A", "A-B", "B", "B-C", "C", "C-D", "D", "D-E", "E" };
            for (int i = 0; i < names.Length; i++)
            {
                // Rooms are 12m, corridors 28m; boundaries at 6, 34, 46, 74, 86, 114, 126, 154.
                float lo = i == 0 ? -100f : (i % 2 == 1 ? 6f + (i - 1) / 2 * 40f : 34f + (i - 2) / 2 * 40f);
                float hi = i % 2 == 0 ? (i == 8 ? 999f : 6f + i / 2 * 40f) : 34f + (i - 1) / 2 * 40f;
                var ms = new List<float>();
                foreach (var s in _samples)
                {
                    if (s.z >= lo && s.z < hi) ms.Add(s.ms);
                }

                if (ms.Count == 0) continue;
                ms.Sort();
                float avg = 0f;
                foreach (float m in ms) avg += m;
                avg /= ms.Count;
                sb.AppendLine($"[PERF] {names[i],-4} avg {avg,6:0.0} ms ({1000f / avg,5:0} fps)  p95 {ms[(int)(ms.Count * 0.95f)],6:0.0} ms  n={ms.Count}");
            }

            Debug.Log(sb.ToString());
        }
    }

    internal static class ArgsExtensions
    {
        public static bool Contains(this string[] args, string value) => System.Array.IndexOf(args, value) >= 0;
    }
}
