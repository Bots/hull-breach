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
        [SerializeField] private Color _fogColor = new(0.055f, 0.055f, 0.06f); // dust and vapour, not a blue filter.
        [SerializeField] private float _fogMeanFreePath = 17f;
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
            VolumeProfile profile = BuildProfile();
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
            volume.profile = profile;
        }
    
        /// <summary>This component's settings as a profile (also used by the editor screenshot tool).</summary>
        public VolumeProfile BuildProfile() =>
            BuildProfile(_fogColor, _fogMeanFreePath, _exposureLimitMin, _exposureLimitMax, _exposureCompensation, _ambientSkyMultiplier);

        /// <summary>
        /// The whole look as one profile. Static so editor tools (the screenshot
        /// capture) can render with exactly what the game uses at runtime.
        /// </summary>
        public static VolumeProfile BuildProfile(Color fogColor, float fogMeanFreePath, float exposureLimitMin, float exposureLimitMax,
            float exposureCompensation, float ambientSkyMultiplier)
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
            gradient.multiplier.value = ambientSkyMultiplier;
            gradient.multiplier.overrideState = true;

            var fog = profile.Add<Fog>(overrides: true);
            fog.enabled.value = true;
            fog.enabled.overrideState = true;
            fog.colorMode.value = FogColorMode.ConstantColor;
            fog.colorMode.overrideState = true;
            fog.color.value = fogColor;
            fog.color.overrideState = true;
            fog.albedo.value = fogColor;
            fog.albedo.overrideState = true;
            fog.meanFreePath.value = fogMeanFreePath;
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
            exposure.limitMin.value = exposureLimitMin;
            exposure.limitMin.overrideState = true;
            exposure.limitMax.value = exposureLimitMax;
            exposure.limitMax.overrideState = true;
            exposure.compensation.value = exposureCompensation;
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
            colorAdjustments.colorFilter.value = new Color(1f, 0.97f, 0.93f); // a touch warm: lamplight on old paint, not a clean-room blue.
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.saturation.value = -6f;
            colorAdjustments.saturation.overrideState = true;

            var vignette = profile.Add<Vignette>(overrides: true);
            vignette.intensity.value = 0.25f;
            vignette.intensity.overrideState = true;
            vignette.smoothness.value = 0.4f;
            vignette.smoothness.overrideState = true;

            // --- Realism pass: grounding shadows, reflections, filmic response. ---
            var tonemap = profile.Add<Tonemapping>(overrides: true);
            tonemap.mode.value = TonemappingMode.ACES; // filmic highlight roll-off: emissive panels and lamps glow instead of clipping flat.
            tonemap.mode.overrideState = true;

            var ssao = profile.Add<ScreenSpaceAmbientOcclusion>(overrides: true);
            ssao.intensity.value = 1.6f; // seams, corners and under-props darken -- the single biggest "real space" cue.
            ssao.intensity.overrideState = true;
            ssao.radius.value = 1.2f;
            ssao.radius.overrideState = true;
            ssao.directLightingStrength.value = 0.35f;
            ssao.directLightingStrength.overrideState = true;

            var ssr = profile.Add<ScreenSpaceReflection>(overrides: true);
            ssr.enabled.value = true; // wet-looking deck sheen and metal reflections of the light strips.
            ssr.enabled.overrideState = true;
            ssr.minSmoothness = 0.4f;
            ssr.smoothnessFadeStart = 0.5f;

            var contact = profile.Add<ContactShadows>(overrides: true);
            contact.enable.value = true; // small-scale shadows where props meet the floor and walls.
            contact.enable.overrideState = true;
            contact.length.value = 0.25f;
            contact.length.overrideState = true;

            var micro = profile.Add<MicroShadowing>(overrides: true);
            micro.enable.value = true; // normal-map detail (panel seams, tread) self-shadows.
            micro.enable.overrideState = true;

            var ssgi = profile.Add<GlobalIllumination>(overrides: true);
            ssgi.enable.value = true; // light bouncing off the deck and walls fills the ceilings instead of leaving them void-black.
            ssgi.enable.overrideState = true;

            var grain = profile.Add<FilmGrain>(overrides: true);
            grain.type.value = FilmGrainLookup.Thin1;
            grain.type.overrideState = true;
            grain.intensity.value = 0.18f;
            grain.intensity.overrideState = true;

            var ca = profile.Add<ChromaticAberration>(overrides: true);
            ca.intensity.value = 0.06f;
            ca.intensity.overrideState = true;

            return profile;
        }
    }
}
