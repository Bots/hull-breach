using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace HullBreach.Player
{
    /// <summary>
    /// Way too much blood. One world-space particle system every drop goes through, splatter decals
    /// thrown onto whatever's behind a hit, and the limbs that come off (CrewGore does the bodies).
    /// Purely cosmetic and local: every machine sprays its own from the same networked events.
    /// Assets come from Resources/Gore (built by GoreScaffolder).
    /// </summary>
    public static class Gore
    {
        private const int MaxSplats = 180, MaxLimbs = 16;

        private static readonly Queue<DecalProjector> Splats = new();
        private static readonly Queue<GameObject> Limbs = new();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static Material[] _splatMats;
        private static Texture2D[] _splatTex;
        private static Material _poolMat, _smearMat;
        private static ParticleSystem _blood;
        private static Transform _root;
        private static bool _tried;

        public static Material PoolMaterial => Load() ? _poolMat : null;
        public static Material SmearMaterial => Load() ? _smearMat : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        /// <summary>A new dive starts clean (the old one's walls went with its scene).</summary>
        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single || scene.name == "Dive") Clear();
        }

        public static void Clear()
        {
            while (Splats.Count > 0)
            {
                DecalProjector d = Splats.Dequeue();
                if (d != null) Object.Destroy(d.gameObject);
            }

            while (Limbs.Count > 0)
            {
                GameObject g = Limbs.Dequeue();
                if (g != null) Object.Destroy(g);
            }
        }

        private static bool Load()
        {
            if (_splatMats != null) return true;
            if (_tried) return false;
            _tried = true;
            var mats = new List<Material>();
            var texs = new List<Texture2D>();
            for (int i = 0; i < 4; i++)
            {
                var m = Resources.Load<Material>($"Gore/GoreSplat_{i}");
                var t = Resources.Load<Texture2D>($"Gore/gore_splat_{i}");
                if (m != null) mats.Add(m);
                if (t != null) texs.Add(t);
            }

            _poolMat = Resources.Load<Material>("Gore/GorePool");
            _smearMat = Resources.Load<Material>("Gore/GoreSmear");
            if (mats.Count == 0 || _poolMat == null)
            {
                Debug.LogWarning("[Gore] no Resources/Gore, run Tools/Hull Breach/Build Gore");
                return false;
            }

            _splatMats = mats.ToArray();
            _splatTex = texs.ToArray();
            return true;
        }

        private static Transform Root()
        {
            if (_root == null)
            {
                _root = new GameObject("Gore").transform;
                if (Application.isPlaying) Object.DontDestroyOnLoad(_root.gameObject);
                Splats.Clear();
                Limbs.Clear();
                _blood = null;
            }

            return _root;
        }

        private static ParticleSystem Blood()
        {
            if (_blood == null)
            {
                var prefab = Resources.Load<GameObject>("Gore/Blood");
                if (prefab == null) return null;
                _blood = Object.Instantiate(prefab, Root()).GetComponent<ParticleSystem>();
                _blood.Play();
            }

            return _blood;
        }

        public static Texture2D SplatTexture() => Load() && _splatTex.Length > 0 ? _splatTex[Random.Range(0, _splatTex.Length)] : null;

        // ---------------------------------------------------------------- drops and splats

        /// <summary>Loose drops: count of them from a point, fanned around a direction.</summary>
        public static void Drops(Vector3 at, Vector3 dir, int count, float speedMin, float speedMax, float spread)
        {
            ParticleSystem ps = count > 0 ? Blood() : null;
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = at + Random.insideUnitSphere * 0.03f;
                ep.velocity = (dir + Random.insideUnitSphere * spread).normalized * Random.Range(speedMin, speedMax);
                ep.startSize = Random.Range(0.012f, 0.05f);
                ep.startLifetime = Random.Range(0.7f, 1.6f);
                ps.Emit(ep, 1);
            }
        }

        /// <summary>
        /// A spray out of a wound along a direction, amount 1 being a decent hit. Throws splats onto
        /// the walls behind and the floor below.
        /// </summary>
        public static void Spray(Vector3 at, Vector3 dir, float amount, PhysicsScene physics, bool splats = true)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            Drops(at, dir, Mathf.RoundToInt(34 * amount), 1.2f, 4.5f + amount, 0.55f);
            Drops(at, dir, Mathf.RoundToInt(10 * amount), 0.3f, 1.2f, 1f); // dribble
            if (!splats || !Load()) return;

            float big = Mathf.Lerp(1.1f, 2.3f, Mathf.Clamp01(amount / 2.5f));
            int rays = 1 + Mathf.RoundToInt(amount * 2.5f);
            for (int i = 0; i < rays; i++)
            {
                Vector3 d = (dir + Random.insideUnitSphere * 0.4f + Vector3.down * 0.3f).normalized;
                if (Cast(physics, at, d, 3.5f, out RaycastHit hit)) Splat(hit.point, hit.normal, Random.Range(0.3f, 0.75f) * big);
            }

            Vector3 below = at + new Vector3(dir.x, 0f, dir.z) * 0.4f;
            if (Cast(physics, below, Vector3.down, 3f, out RaycastHit floor)) Splat(floor.point, floor.normal, Random.Range(0.45f, 0.9f) * big);
        }

        /// <summary>A splatter decal on a surface (pooled, the oldest goes first).</summary>
        public static DecalProjector Splat(Vector3 point, Vector3 normal, float size)
        {
            if (!Load()) return null;
            DecalProjector d = Splats.Count >= MaxSplats ? Splats.Dequeue() : null;
            if (d == null) d = Decal("Splat");
            d.material = _splatMats[Random.Range(0, _splatMats.Length)];
            d.size = new Vector3(size, size, 0.35f);
            d.transform.SetPositionAndRotation(point, Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            Splats.Enqueue(d);
            return d;
        }

        /// <summary>A decal of our own (pools and smears), not part of the splat pool.</summary>
        public static DecalProjector Decal(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root(), false);
            var d = go.AddComponent<DecalProjector>();
            d.pivot = Vector3.zero;
            d.fadeFactor = 1f;
            return d;
        }

        /// <summary>A ray that only stops on the ship: not people, not bodies, not loose limbs.</summary>
        public static bool Cast(PhysicsScene physics, Vector3 from, Vector3 dir, float range, out RaycastHit best)
        {
            best = default;
            int n = physics.Raycast(from, dir, Hits, range, ~0, QueryTriggerInteraction.Ignore);
            float near = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = Hits[i].collider;
                if (c is CharacterController || c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic || c.GetComponent<RagdollTarget>() != null) continue;
                if (Hits[i].distance < near)
                {
                    near = Hits[i].distance;
                    best = Hits[i];
                }
            }

            return near < float.MaxValue;
        }

        // ---------------------------------------------------------------- what makes it happen

        /// <summary>A gun hit something soft. If it was a person (or bits of one) bleed instead of sparking.</summary>
        public static bool Flesh(Vector3 point, Vector3 normal)
        {
            foreach (CrewGore g in CrewGore.All)
            {
                if (g != null && g.Near(point))
                {
                    g.Shot(point, -normal);
                    return true;
                }
            }

            foreach (GameObject limb in Limbs)
            {
                if (limb == null || !limb.TryGetComponent(out Collider c)) continue;
                if (Vector3.Distance(c.ClosestPoint(point), point) < 0.12f)
                {
                    Spray(point, -normal, 0.7f, limb.scene.GetPhysicsScene());
                    if (limb.TryGetComponent(out Rigidbody rb)) rb.AddForceAtPosition(-normal * 3f + Vector3.up * 2f, point, ForceMode.VelocityChange);
                    return true;
                }
            }

            return false;
        }

        /// <summary>A rifle bolt from close up takes the limb it lands on clean off a downed body.</summary>
        public static void Bolt(Vector3 from, Vector3 to, bool heavy)
        {
            if (!heavy || Vector3.Distance(from, to) > 4.5f) return;
            foreach (CrewGore g in CrewGore.All)
            {
                if (g != null) g.BoltAt(to, (to - from).normalized);
            }
        }

        /// <summary>A breaching charge went off: everyone close gets painted, downed bodies come apart.</summary>
        public static void Blast(Vector3 at, PhysicsScene physics)
        {
            foreach (CrewGore g in CrewGore.All.ToArray())
            {
                if (g != null) g.Blasted(at);
            }
        }

        /// <summary>A limb that came off: kept around for a while, the oldest cleared first.</summary>
        public static void Track(GameObject limb)
        {
            limb.transform.SetParent(Root(), true);
            while (Limbs.Count >= MaxLimbs)
            {
                GameObject old = Limbs.Dequeue();
                if (old != null) Object.Destroy(old);
            }

            Limbs.Enqueue(limb);
        }
    }

    /// <summary>
    /// A pulsing spurt from a stump, following whatever it's attached to. Dies down over its life.
    /// </summary>
    public sealed class Squirt : MonoBehaviour
    {
        public Transform Follow;
        public Vector3 LocalPos, LocalDir;
        public float Life = 6f, Strength = 1f;

        private float _t, _acc, _nextSplat = 0.4f;

        private void LateUpdate()
        {
            if (Follow == null)
            {
                Destroy(gameObject);
                return;
            }

            float dt = Time.deltaTime;
            _t += dt;
            if (_t > Life)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 p = Follow.TransformPoint(LocalPos);
            Vector3 d = Follow.TransformDirection(LocalDir).normalized;
            float fade = 1f - _t / Life;
            float beat = 0.25f + Mathf.Pow(Mathf.Max(0f, Mathf.Sin(_t * 8f)), 3f); // heartbeat
            _acc += beat * 70f * Strength * fade * dt;
            int n = (int)_acc;
            _acc -= n;
            Gore.Drops(p, d, n, 1f + 2.5f * beat * fade * Strength, 2f + 4f * beat * fade * Strength, 0.18f);
            _nextSplat -= dt;
            if (_nextSplat <= 0f)
            {
                _nextSplat = Random.Range(0.35f, 0.7f);
                PhysicsScene ph = gameObject.scene.GetPhysicsScene();
                if (Gore.Cast(ph, p + new Vector3(d.x, 0f, d.z) * Random.Range(0.3f, 1.2f) * fade, Vector3.down, 3f, out RaycastHit hit))
                {
                    Gore.Splat(hit.point, hit.normal, Random.Range(0.25f, 0.55f));
                }
            }
        }
    }
}
