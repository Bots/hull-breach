using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 8.4 art pass. Sets global fog + ambient lighting
    /// for the "derelict ship" look on scene load: dark, slightly blue-
    /// grey, hazy air that swallows anything past a short distance,
    /// instead of Unity's default bright/clear scene. This is the
    /// single biggest lever for "looks abandoned" short of a full
    /// post-processing stack (this project has no URP/HDRP Volume
    /// system -- see Phase 8.4 notes -- so this uses the Built-in RP's
    /// plain RenderSettings fog/ambient, which needs no extra package).
    ///
    /// Runs at runtime (Awake), not baked into the .unity scene file's
    /// serialized RenderSettings block, so it applies identically in
    /// the Editor Play mode, batchmode smoke tests, and real builds
    /// without needing the scaffolder to hand-edit the scene asset's
    /// lighting section.
    /// </summary>
    public class DerelictAtmosphere : MonoBehaviour
    {
        [SerializeField] private Color _fogColor = new(0.04f, 0.05f, 0.07f);
        [SerializeField] private float _fogDensity = 0.045f;
        [SerializeField] private Color _ambientColor = new(0.03f, 0.035f, 0.05f);

        private void Awake()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = _ambientColor;
        }
    }
}
