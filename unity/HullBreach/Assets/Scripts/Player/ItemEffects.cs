using System.Collections.Generic;
using HullBreach.Audio;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Player
{
    /// <summary>
    /// The visible and audible side of weapons, on every peer: laser bolts, impact sparks and burn
    /// marks, clangs, explosions. Assets come from Resources/Fx and Resources/Sfx (built by
    /// HullBreach.Editor.ItemScaffolder and tools/generate_audio.py). Everything is pooled.
    /// </summary>
    public static class ItemEffects
    {
        private const int MaxHoles = 80;

        private static readonly Dictionary<string, AudioClip> Clips = new();
        private static readonly Queue<DecalProjector> Holes = new();
        private static readonly List<ParticleSystem> Sparks = new();
        private static readonly List<BoltLine> Bolts = new();
        private static Material _boltMat;
        private static GameObject _sparkPrefab, _explosionPrefab, _root;
        private static Material _holeMat, _scorchMat;
        private static int _nextSpark;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            PlayerWeapons.Impact -= OnImpact;
            PlayerWeapons.Impact += OnImpact;
        }

        private static Transform Root()
        {
            if (_root == null)
            {
                _root = new GameObject("ItemEffects");
                Object.DontDestroyOnLoad(_root);
                Sparks.Clear();
                Holes.Clear();
                Bolts.Clear();
            }

            return _root.transform;
        }

        public static AudioClip Clip(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (name is "clang" or "impact")
            {
                name = $"{name}_{Random.Range(1, 4):00}";
            }

            if (!Clips.TryGetValue(name, out AudioClip c))
            {
                Clips[name] = c = Resources.Load<AudioClip>("Sfx/" + name);
            }

            return c;
        }

        public static void Sound(string name, Vector3 at, float volume = 1f, float maxDistance = 40f)
        {
            SfxPlayer.PlayOneShot(Clip(name), at, volume, AudioCategory.Sfx, 0.06f, 2f, maxDistance);
        }

        private static void OnImpact(Vector3 point, Vector3 normal, int kind)
        {
            switch (kind)
            {
                case 0:
                    Spark(point, normal, 1f);
                    Hole(point, normal, true, Random.Range(0.06f, 0.09f)); // laser burn
                    Sound("impact", point, 0.7f, 30f);
                    break;
                case 1:
                    Spark(point, normal, 0.6f);
                    Sound("clang", point, 0.9f, 30f);
                    break;
                case 3:
                    if (!Gore.Flesh(point, normal)) Spark(point, normal, 0.8f); // hit something that moves: whatever it was plays its own sound
                    break;
                default:
                    Explosion(point, Physics.defaultPhysicsScene);
                    break;
            }
        }

        public static void Spark(Vector3 point, Vector3 normal, float amount)
        {
            if (_sparkPrefab == null)
            {
                _sparkPrefab = Resources.Load<GameObject>("Fx/Sparks");
                if (_sparkPrefab == null) return;
            }

            if (Sparks.Count < 12)
            {
                Sparks.Add(Object.Instantiate(_sparkPrefab, Root()).GetComponent<ParticleSystem>());
            }

            ParticleSystem ps = Sparks[_nextSpark++ % Sparks.Count];
            ps.transform.SetPositionAndRotation(point + normal * 0.01f, Quaternion.LookRotation(normal));
            ps.Emit(Mathf.RoundToInt(14 * amount));
        }

        /// <summary>
        /// A laser bolt: a bright line from the muzzle to where the shot landed that thins and fades
        /// out over <paramref name="life"/> seconds. Pooled line renderers, coloured per gun.
        /// </summary>
        public static void Bolt(Vector3 from, Vector3 to, Color color, float width, float life)
        {
            Gore.Bolt(from, to, width > 0.04f); // point blank with the rifle: limbs come off
            Ragdoll.Impact(to, to - from, width > 0.04f ? 7f : 4f); // a downed crewmate flops when you shoot them
            if (_boltMat == null)
            {
                _boltMat = Resources.Load<Material>("Fx/LaserBolt");
                if (_boltMat == null) return;
            }

            BoltLine b = null;
            foreach (BoltLine x in Bolts)
            {
                if (x != null && !x.isActiveAndEnabled) { b = x; break; }
            }

            if (b == null)
            {
                if (Bolts.Count >= 16) b = Bolts[0];
                else
                {
                    var go = new GameObject("Bolt");
                    go.transform.SetParent(Root(), false);
                    b = go.AddComponent<BoltLine>();
                    b.Init(_boltMat);
                    Bolts.Add(b);
                }
            }

            b.Fire(from, to, color, width, life);
        }

        public static void Hole(Vector3 point, Vector3 normal, bool scorch, float size = 0f)
        {
            if (_holeMat == null)
            {
                _holeMat = Resources.Load<Material>("Fx/BulletHole");
                _scorchMat = Resources.Load<Material>("Fx/Scorch");
                if (_holeMat == null) return;
            }

            DecalProjector d;
            if (Holes.Count >= MaxHoles)
            {
                d = Holes.Dequeue();
            }
            else
            {
                var go = new GameObject("Hole");
                go.transform.SetParent(Root(), false);
                d = go.AddComponent<DecalProjector>();
            }

            bool small = size > 0f;
            if (!small) size = scorch ? 2.2f : Random.Range(0.05f, 0.075f);
            d.material = scorch && _scorchMat != null ? _scorchMat : _holeMat;
            d.size = new Vector3(size, size, scorch && !small ? 0.8f : 0.08f);
            d.pivot = Vector3.zero;
            d.fadeFactor = 1f;
            d.transform.SetPositionAndRotation(point, Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            Holes.Enqueue(d);
        }

        public static void Explosion(Vector3 at, PhysicsScene physics)
        {
            if (_explosionPrefab == null)
            {
                _explosionPrefab = Resources.Load<GameObject>("Fx/Explosion");
            }

            if (_explosionPrefab != null)
            {
                Object.Destroy(Object.Instantiate(_explosionPrefab, at, Quaternion.identity, Root()), 6f);
            }

            Sound("explosion", at, 1f, 80f);
            Gore.Blast(at, physics);
            Ragdoll.Blast(at, 7f, 9f);
            HullBreach.AI.ThreatNoise.Emit(at, HullBreach.AI.ThreatNoise.Blast);
            if (physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                Hole(hit.point, hit.normal, true);
            }

            FirstPersonView.Shake(at, 1.2f);
        }
    }
}
