using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>Fades a light from its starting intensity to nothing, then turns it off. For flashes.</summary>
    [RequireComponent(typeof(Light))]
    public class FadeLight : MonoBehaviour
    {
        public float Seconds = 0.4f;

        private Light _light;
        private float _start, _age;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _start = _light.intensity;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(_age / Seconds);
            _light.intensity = _start * k * k;
            if (k <= 0f)
            {
                _light.enabled = false;
                enabled = false;
            }
        }
    }
}
