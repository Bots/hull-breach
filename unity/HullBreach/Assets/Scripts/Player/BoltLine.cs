using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Player
{
    /// <summary>One pooled laser bolt for <see cref="ItemEffects.Bolt"/>: a line that thins and fades, with a glow at the hit end.</summary>
    public sealed class BoltLine : MonoBehaviour
    {
        private static readonly int UnlitColor = Shader.PropertyToID("_UnlitColor");

        private LineRenderer _line;
        private Light _glow;
        private MaterialPropertyBlock _mpb;
        private Color _color;
        private float _width, _life, _t;

        public void Init(Material m)
        {
            _line = gameObject.AddComponent<LineRenderer>();
            _line.sharedMaterial = m;
            _line.positionCount = 2;
            _line.useWorldSpace = true;
            _line.textureMode = LineTextureMode.Stretch;
            _line.alignment = LineAlignment.View;
            _line.numCapVertices = 2;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _mpb = new MaterialPropertyBlock();

            var lg = new GameObject("Glow");
            lg.transform.SetParent(transform, false);
            lg.AddHDLight(LightType.Point);
            _glow = lg.GetComponent<Light>();
            _glow.lightUnit = LightUnit.Lumen;
            _glow.range = 3f;
            _glow.shadows = LightShadows.None;
            gameObject.SetActive(false);
        }

        public void Fire(Vector3 from, Vector3 to, Color color, float width, float life)
        {
            _line.SetPosition(0, from);
            _line.SetPosition(1, to);
            _color = color;
            _width = width;
            _life = Mathf.Max(life, 0.02f);
            _t = 0f;
            _glow.color = color;
            _glow.transform.position = to - (to - from).normalized * 0.05f;
            gameObject.SetActive(true);
            Apply(1f);
        }

        private void Update()
        {
            _t += Time.deltaTime;
            float k = 1f - _t / _life;
            if (k <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }

            Apply(k);
        }

        private void Apply(float k)
        {
            float w = _width * (0.35f + 0.65f * k);
            _line.startWidth = w;
            _line.endWidth = w;
            _mpb.SetColor(UnlitColor, _color * (30f * k * Mathf.Sqrt(k)));
            _line.SetPropertyBlock(_mpb);
            _glow.intensity = 600f * k; // lumens-ish: a short splash on whatever got hit
        }
    }
}
