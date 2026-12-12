using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 8.4 art pass, ported to HDRP (docs/HDRP_ART_UPGRADE_PLAN.md
    /// Phase 2). Sets global fog + sky/ambient + a basic post-processing
    /// stack for the "derelict ship" look on scene load: dark, slightly
    /// blue-grey, hazy air with volumetric fog around light sources,
    /// mild bloom on emissive panels/lights, and a slight desaturated/
    /// cool color grade -- instead of Unity's default bright/clear scene.
    ///
    /// Originally this used Built-in RP's plain RenderSettings fog/
    /// ambient ("this project has no URP/HDRP Volume system"). That's
    /// no longer true post-migration, and legacy RenderSettings.fog is
    /// simply IGNORED by HDRP's renderer -- it has to be a Fog Volume
    /// Component instead. Ported to build an HDRP Volume profile
    /// entirely in code at Awake (VolumeProfile.Add&lt;T&gt;() is a
    /// plain runtime ScriptableObject operation, not an Editor-only
    /// AssetDatabase call) rather than switching to a baked
    /// VolumeProfile asset, specifically to preserve the original
    /// design intent: applies identically in Editor Play mode,
    /// batchmode smoke tests, and real builds without the scaffolder
    /// needing to hand-wire a Volume + profile asset into the scene.
    ///
    /// NOT verified visually -- this machine's headless batchmode can't
    /// render/screenshot (see unity-headless-rendering in the project
    /// wiki). Exposure/fog/bloom numbers below are reasoned defaults,
    /// not eyeballed; tune them in the Editor's Scene view once someone
    /// can actually look at it.
    /// </summary>
    public class DerelictAtmosphere : MonoBehaviour
    {
        [SerializeField] private Color _fogColor = new(0.04f, 0.05f, 0.07f);
        [SerializeField] private float _fogMeanFreePath = 22f;
        // Auto-exposure (histogram) clamped to a dark-interior range. The
        // original Fixed EV100 = 9 was an outdoor-overcast value: with ~300 lm
        // point lights the lit walls sit around 0.5 nits, and at EV 9 white
        // clips at ~600 nits, so everything rendered at ~0.1% -> black (only
        // the emissive door panel and particles showed). Auto keeps the scene
        // readable even if these light/sky estimates are off by an order of
        // magnitude; the clamp stops it from flattening the darkness to grey.
        [SerializeField] private float _exposureLimitMin = 0f;   // EV100 floor: darkest scene still gets at most this much gain.
        [SerializeField] private float _exposureLimitMax = 7f;   // EV100 ceiling: close-up on bright emissives.
        [SerializeField] private float _exposureCompensation = 0f; // + brighter, - darker (HDRP subtracts it from EV100).
        [SerializeField] private float _ambientSkyMultiplier = 1f;

        private void Awake()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "DerelictAtmosphere (runtime)";

            var sky = profile.Add<VisualEnvironment>(overrides: true);
            sky.skyType.value = (int)SkyType.Gradient;
            sky.skyType.overrideState = true;

            sky.skyAmbientMode.value = SkyAmbientMode.Dynamic; // ambient probe from THIS sky, not the (unset) baked one.
            sky.skyAmbientMode.overrideState = true;

            // Never seen directly (sealed interior) -- it only feeds the
            // ambient probe, i.e. the light floor for surfaces no point light
            // reaches. Was ~0.03 nits (effectively zero); now ~5-10x dimmer
            // than a lit wall, so unlit corridor stretches read as dim, not void.
            var gradient = profile.Add<GradientSky>(overrides: true);
            gradient.top.value = new Color(0.16f, 0.2f, 0.28f);
            gradient.top.overrideState = true;
            gradient.middle.value = new Color(0.13f, 0.15f, 0.2f);
            gradient.middle.overrideState = true;
            gradient.bottom.value = new Color(0.05f, 0.05f, 0.06f);
            gradient.bottom.overrideState = true;
            gradient.multiplier.value = _ambientSkyMultiplier;
            gradient.multiplier.overrideState = true;

            var fog = profile.Add<Fog>(overrides: true);
            fog.enabled.value = true;
            fog.enabled.overrideState = true;
            fog.colorMode.value = FogColorMode.ConstantColor;
            fog.colorMode.overrideState = true;
            fog.color.value = _fogColor;
            fog.color.overrideState = true;
            fog.albedo.value = _fogColor;
            fog.albedo.overrideState = true;
            fog.meanFreePath.value = _fogMeanFreePath;
            fog.meanFreePath.overrideState = true;
            fog.baseHeight.value = 0f;
            fog.baseHeight.overrideState = true;
            fog.maximumHeight.value = 10f; // low corridor ceilings -- fog shouldn't thin out above head height.
            fog.maximumHeight.overrideState = true;
            fog.enableVolumetricFog.value = true; // light shafts through the haze around emergency lights.
            fog.enableVolumetricFog.overrideState = true;

            var exposure = profile.Add<Exposure>(overrides: true);
            exposure.mode.value = ExposureMode.AutomaticHistogram;
            exposure.mode.overrideState = true;
            exposure.limitMin.value = _exposureLimitMin;
            exposure.limitMin.overrideState = true;
            exposure.limitMax.value = _exposureLimitMax;
            exposure.limitMax.overrideState = true;
            exposure.compensation.value = _exposureCompensation;
            exposure.compensation.overrideState = true;
            // ignore the darkest 40% and brightest 10% so a glowing door panel
            // in frame doesn't crush the rest of the corridor back to black.
            exposure.histogramPercentages.value = new Vector2(40f, 90f);
            exposure.histogramPercentages.overrideState = true;

            var bloom = profile.Add<Bloom>(overrides: true);
            bloom.threshold.value = 0.9f; // only genuinely bright/emissive sources (panels, lights) bloom.
            bloom.threshold.overrideState = true;
            bloom.intensity.value = 0.3f;
            bloom.intensity.overrideState = true;

            var colorAdjustments = profile.Add<ColorAdjustments>(overrides: true);
            colorAdjustments.contrast.value = 10f;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.colorFilter.value = new Color(0.9f, 0.95f, 1f); // slight cool tint.
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.saturation.value = -15f;
            colorAdjustments.saturation.overrideState = true;

            var vignette = profile.Add<Vignette>(overrides: true);
            vignette.intensity.value = 0.25f;
            vignette.intensity.overrideState = true;
            vignette.smoothness.value = 0.4f;
            vignette.smoothness.overrideState = true;

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
            volume.profile = profile;
        }
    }
}
