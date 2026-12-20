using UnityEngine;
using UnityEngine.Rendering;

namespace HullBreach.Player
{
    /// <summary>
    /// An item in someone's hands (Resources/Items/&lt;Model&gt;, built by ItemScaffolder). The
    /// prefab's origin is the right hand's grip with +Z pointing where the item points; optional
    /// children: GripL (support hand), Muzzle, Flash (muzzle light), Beam (flashlight spot), Flame
    /// (cutting torch particles and light).
    /// </summary>
    public class HeldItem : MonoBehaviour
    {
        public enum View { World, Shadow, FirstPerson }

        public ItemId Id;

        public ItemDef Def { get; private set; }
        public Transform GripL { get; private set; }
        public Transform Muzzle { get; private set; }
        public Vector3 MuzzlePosition => Muzzle != null ? Muzzle.position : transform.position + transform.forward * 0.3f;

        private Light _flash, _beam, _flameLight;
        private ParticleSystem _flame, _flashFx;
        private AudioSource _loop;
        private float _flashUntil;
        private View _view;

        public static HeldItem Create(ItemId id, Transform parent, View view)
        {
            ItemDef def = ItemCatalog.Get(id);
            GameObject prefab = def == null ? null : Resources.Load<GameObject>("Items/" + def.Model);
            if (prefab == null)
            {
                return null;
            }

            GameObject go = Instantiate(prefab, parent);
            go.transform.localScale *= def.Scale;
            if (!go.TryGetComponent(out HeldItem h)) h = go.AddComponent<HeldItem>();
            h.Setup(def, view);
            return h;
        }

        private void Setup(ItemDef def, View view)
        {
            Def = def;
            _view = view;
            GripL = transform.Find("GripL");
            Muzzle = transform.Find("Muzzle");
            _flash = Find<Light>("Flash");
            _beam = Find<Light>("Beam");
            _flameLight = Find<Light>("Flame");
            _flame = Find<ParticleSystem>("FlameFx");
            _flashFx = Find<ParticleSystem>("FlashFx");

            foreach (Collider c in GetComponentsInChildren<Collider>())
            {
                Destroy(c);
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer)
                {
                    if (view == View.Shadow) r.enabled = false;
                    continue;
                }

                r.shadowCastingMode = view switch
                {
                    View.Shadow => ShadowCastingMode.ShadowsOnly,
                    View.FirstPerson => ShadowCastingMode.Off,
                    _ => ShadowCastingMode.On,
                };
            }

            if (_flash != null) _flash.enabled = false;
            if (_beam != null) _beam.enabled = false;
            if (_flameLight != null) _flameLight.enabled = false;
            if (_flame != null) _flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (def.Kind == ItemKind.Cutter && view != View.Shadow)
            {
                _loop = gameObject.AddComponent<AudioSource>();
                _loop.clip = ItemEffects.Clip("torch_loop");
                _loop.loop = true;
                _loop.spatialBlend = view == View.FirstPerson ? 0f : 1f;
                _loop.maxDistance = 20f;
                _loop.rolloffMode = AudioRolloffMode.Linear;
            }
        }

        private T Find<T>(string child) where T : Component
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == child && t.TryGetComponent(out T c))
                {
                    return c;
                }
            }

            return null;
        }

        public void Flash()
        {
            if (_view == View.Shadow)
            {
                return;
            }

            _flashUntil = Time.time + 0.05f;
            if (_flash != null) _flash.enabled = true;
            if (_flashFx != null) _flashFx.Emit(1);
        }

        /// <summary>Draws this gun's laser bolt from the muzzle to where the shot landed.</summary>
        public void Bolt(Vector3 end)
        {
            if (_view == View.Shadow || Def == null || Def.Kind != ItemKind.Gun)
            {
                return;
            }

            bool heavy = Def.Ammo == AmmoType.Rifle;
            ItemEffects.Bolt(MuzzlePosition, end, Def.Bolt, heavy ? 0.05f : 0.03f, heavy ? 0.28f : 0.15f);
        }

        private bool _hidden;

        /// <summary>Hides the model (not its lights or particles), e.g. while looking down the rifle scope.</summary>
        public void SetHidden(bool hidden)
        {
            if (hidden == _hidden) return;
            _hidden = hidden;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is not ParticleSystemRenderer) r.enabled = !hidden;
            }
        }

        public void SetLight(bool on)
        {
            if (_beam != null && _beam.enabled != on && _view != View.Shadow)
            {
                _beam.enabled = on;
            }
        }

        public void SetFlame(bool on)
        {
            if (_view == View.Shadow)
            {
                return;
            }

            if (_flame != null && on != _flame.isEmitting)
            {
                if (on) _flame.Play(true);
                else _flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_flameLight != null)
            {
                _flameLight.enabled = on;
                if (on) _flameLight.intensity = Mathf.Lerp(0.7f, 1f, Mathf.PerlinNoise(Time.time * 18f, 0.2f)) * _flameBase;
            }

            if (_loop != null)
            {
                _loop.volume = HullBreach.Audio.AudioVolumes.Get(HullBreach.Audio.AudioCategory.Sfx) * 0.7f;
                if (on && !_loop.isPlaying) _loop.Play();
                if (!on && _loop.isPlaying) _loop.Stop();
            }

            if (on && Muzzle != null && Time.frameCount % 4 == 0 && gameObject.scene.GetPhysicsScene().Raycast(Muzzle.position, transform.forward, out RaycastHit hit, Def.Range, ~0, QueryTriggerInteraction.Ignore))
            {
                ItemEffects.Spark(hit.point, hit.normal, 0.35f);
            }
        }

        private float _flameBase = -1f;

        private void Update()
        {
            if (_flameBase < 0f && _flameLight != null)
            {
                _flameBase = _flameLight.intensity;
            }

            if (_flash != null && _flash.enabled && Time.time > _flashUntil)
            {
                _flash.enabled = false;
            }
        }
    }
}
