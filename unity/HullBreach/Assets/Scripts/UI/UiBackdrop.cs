using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The living backdrop behind the menu and loading screens: the corridor painting drifting
    /// and pushing in slowly (and leaning a touch toward the mouse), its lights flickering like
    /// failing tubes, dust drifting through, film grain, scanlines, and a heavy vignette with a
    /// dark side so text stays readable. All overlay textures are generated here.
    /// </summary>
    public class UiBackdrop
    {
        private readonly VisualElement _image;
        private readonly VisualElement _flicker;
        private readonly VisualElement _grain;
        private readonly List<(VisualElement e, Vector2 pos, Vector2 vel, float phase, float size)> _motes = new();
        private readonly float _brightness;
        private float _t;
        private float _dip;
        private Vector2 _lean;
        private int _frame;

        private static Texture2D _grainTex, _scanTex, _vignetteTex, _sideTex, _bottomTex, _moteTex;

        /// <param name="brightness">1 for the menu; lower to sit the painting further back (loading).</param>
        public UiBackdrop(VisualElement parent, Texture2D painting, float brightness = 1f, bool darkLeft = true, int motes = 26)
        {
            _brightness = brightness;
            MakeTextures();

            _image = new VisualElement { pickingMode = PickingMode.Ignore };
            _image.style.position = Position.Absolute;
            _image.style.left = Length.Percent(-5);
            _image.style.top = Length.Percent(-5);
            _image.style.width = Length.Percent(110);
            _image.style.height = Length.Percent(110);
            _image.style.backgroundImage = new StyleBackground(painting);
            _image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            parent.Add(_image);

            // warm wash that breathes with the "lights"
            _flicker = Layer(parent);
            _flicker.style.backgroundColor = new Color(1f, 0.55f, 0.18f, 1f);
            _flicker.style.opacity = 0f;

            var motesBox = Layer(parent);
            var rng = new System.Random(7);
            for (int i = 0; i < motes; i++)
            {
                var m = new VisualElement { pickingMode = PickingMode.Ignore };
                float size = 2f + (float)rng.NextDouble() * 5f;
                m.style.position = Position.Absolute;
                m.style.width = size;
                m.style.height = size;
                m.style.backgroundImage = new StyleBackground(_moteTex);
                m.style.unityBackgroundImageTintColor = new Color(1f, 0.85f, 0.65f, 0.35f + (float)rng.NextDouble() * 0.4f);
                motesBox.Add(m);
                var pos = new Vector2((float)rng.NextDouble() * 1920f, (float)rng.NextDouble() * 1080f);
                var vel = new Vector2(-4f + (float)rng.NextDouble() * 12f, -6f - (float)rng.NextDouble() * 10f);
                _motes.Add((m, pos, vel, (float)rng.NextDouble() * 10f, size));
            }

            if (darkLeft)
            {
                Layer(parent).style.backgroundImage = new StyleBackground(_sideTex);
            }

            var bottom = Layer(parent);
            bottom.style.backgroundImage = new StyleBackground(_bottomTex);

            var vignette = Layer(parent);
            vignette.style.backgroundImage = new StyleBackground(_vignetteTex);

            var scan = Layer(parent);
            scan.style.backgroundImage = new StyleBackground(_scanTex);
            scan.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
            scan.style.backgroundSize = new BackgroundSize(4, 4);

            _grain = Layer(parent);
            _grain.style.backgroundImage = new StyleBackground(_grainTex);
            _grain.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
            _grain.style.backgroundSize = new BackgroundSize(256, 256);

            Tick(0f);
        }

        private static VisualElement Layer(VisualElement parent)
        {
            var v = new VisualElement { pickingMode = PickingMode.Ignore };
            v.AddToClassList("hb-fill");
            v.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            parent.Add(v);
            return v;
        }

        public void Tick(float dt)
        {
            _t += dt;
            _frame++;

            // slow push-in and drift, plus a lean toward the mouse
            float push = 1.02f + 0.035f * (0.5f - 0.5f * Mathf.Cos(_t * 2f * Mathf.PI / 46f));
            Vector2 drift = new(Mathf.Sin(_t * 0.071f) * 14f, Mathf.Sin(_t * 0.053f + 1.3f) * 8f);
            Vector2 mouse = Vector2.zero;
            if (Screen.width > 0)
            {
                Vector3 mp = Input.mousePosition;
                mouse = new Vector2(mp.x / Screen.width - 0.5f, 0.5f - mp.y / Screen.height);
            }

            _lean = Vector2.Lerp(_lean, -mouse * 26f, 1f - Mathf.Exp(-dt * 2.5f));
            _image.style.scale = new Scale(new Vector3(push, push, 1f));
            _image.style.translate = new Translate(drift.x + _lean.x, drift.y + _lean.y);

            // failing tubes: a slow breathe, and now and then a quick double dip
            if (_dip <= 0f && Random.value < dt * 0.22f)
            {
                _dip = 0.22f;
            }

            float dip = 0f;
            if (_dip > 0f)
            {
                _dip -= dt;
                dip = _dip > 0.14f || (_dip < 0.08f && _dip > 0.03f) ? 0.38f : 0.1f;
            }

            float breathe = Mathf.PerlinNoise(_t * 0.6f, 0.3f);
            float b = _brightness * (0.9f + 0.1f * breathe) * (1f - dip);
            _image.style.unityBackgroundImageTintColor = new Color(b, b * 0.98f, b * 0.95f, 1f);
            _flicker.style.opacity = 0.008f + 0.018f * breathe * (1f - dip);

            // grain jumps every other frame
            if ((_frame & 1) == 0)
            {
                _grain.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left, Random.Range(0, 256));
                _grain.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top, Random.Range(0, 256));
            }

            for (int i = 0; i < _motes.Count; i++)
            {
                (VisualElement e, Vector2 pos, Vector2 vel, float phase, float size) = _motes[i];
                pos += (vel + new Vector2(Mathf.Sin(_t * 0.4f + phase) * 6f, 0f)) * dt;
                if (pos.y < -20f) { pos.y = 1100f; pos.x = Random.Range(0f, 1920f); }
                if (pos.x < -20f) pos.x = 1940f;
                if (pos.x > 1940f) pos.x = -20f;
                _motes[i] = (e, pos, vel, phase, size);
                // a parent panel scaled to 1920x1080 reference, so positions are in reference px
                e.style.left = pos.x + _lean.x * 1.6f;
                e.style.top = pos.y + _lean.y * 1.6f;
                e.style.opacity = 0.4f + 0.6f * Mathf.PerlinNoise(_t * 0.5f, phase);
            }
        }

        // ---------------------------------------------------------------- generated textures

        private static void MakeTextures()
        {
            if (_grainTex != null)
            {
                return;
            }

            var rng = new System.Random(11);
            _grainTex = New(256, 256, (x, y) =>
            {
                // centred noise: darkens as often as it lightens, so blacks stay black
                float v = (float)rng.NextDouble() - 0.5f;
                return new Color(v > 0f ? 1f : 0f, v > 0f ? 1f : 0f, v > 0f ? 1f : 0f, Mathf.Abs(v) * 0.075f);
            }, true);

            _scanTex = New(4, 4, (x, y) => new Color(0f, 0f, 0f, y == 0 ? 0.16f : 0f), true);

            _vignetteTex = New(320, 180, (x, y) =>
            {
                float u = x / 319f - 0.5f, v = y / 179f - 0.5f;
                float d = Mathf.Sqrt(u * u * 1.1f + v * v * 1.6f) * 1.55f;
                return new Color(0f, 0f, 0f, Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(d - 0.25f), 1.6f) * 1.5f));
            });

            _sideTex = New(256, 4, (x, y) =>
            {
                float u = x / 255f;
                float a = Mathf.Clamp01(1f - u / 0.72f);
                return new Color(0.012f, 0.014f, 0.018f, 0.93f * a * a * (3f - 2f * a));
            });

            _bottomTex = New(4, 256, (x, y) =>
            {
                float v = y / 255f; // 0 = bottom row
                float a = Mathf.Clamp01(1f - v / 0.38f);
                return new Color(0.01f, 0.01f, 0.012f, 0.85f * a * a);
            });

            _moteTex = New(16, 16, (x, y) =>
            {
                float d = new Vector2(x - 7.5f, y - 7.5f).magnitude / 8f;
                float a = Mathf.Clamp01(1f - d);
                return new Color(1f, 1f, 1f, a * a);
            });
        }

        private static Texture2D New(int w, int h, System.Func<int, int, Color> f, bool point = false)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = point ? FilterMode.Point : FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = f(x, y);
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }
    }
}
