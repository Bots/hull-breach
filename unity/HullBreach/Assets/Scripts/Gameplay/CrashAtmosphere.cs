using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// The air in a crashed run (see ShipCondition): wet, close and a little green, with a
    /// warmer ambient from the dusk outside. Layered over DerelictAtmosphere at a higher
    /// priority; it lives under a ShipVariantRoot, so it only exists while that root is on.
    /// </summary>
    public class CrashAtmosphere : MonoBehaviour
    {
        [SerializeField] private Color _fogColor = new(0.06f, 0.068f, 0.058f);
        [SerializeField] private float _fogMeanFreePath = 11f;

        private Volume _volume;

        private void Awake()
        {
            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 5f;
            _volume.weight = 1f;
            _volume.profile = BuildProfile();
        }

        public VolumeProfile BuildProfile()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "CrashAtmosphere (runtime)";

            var fog = profile.Add<Fog>(overrides: false);
            fog.color.Override(_fogColor);
            fog.albedo.Override(_fogColor);
            fog.meanFreePath.Override(_fogMeanFreePath);

            var gradient = profile.Add<GradientSky>(overrides: false);
            gradient.top.Override(new Color(0.2f, 0.2f, 0.18f));
            gradient.middle.Override(new Color(0.17f, 0.16f, 0.13f));
            gradient.bottom.Override(new Color(0.06f, 0.065f, 0.05f));

            var color = profile.Add<ColorAdjustments>(overrides: false);
            color.colorFilter.Override(new Color(0.96f, 1f, 0.92f));
            color.saturation.Override(-2f);

            return profile;
        }
    }
}
