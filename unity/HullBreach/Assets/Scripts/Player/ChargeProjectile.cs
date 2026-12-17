using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Player
{
    /// <summary>
    /// A thrown breaching charge. Simulated locally on every peer from the same start and velocity
    /// (Rpc_Throw), so everyone sees it bounce and go off. Only the thrower's copy applies damage
    /// and pushes things, so a hit counts once.
    ///
    /// It flies on its own small ballistic step against the thrower's scene physics rather than a
    /// Rigidbody: with several peers in one process each runner has a local physics scene that
    /// nothing steps for loose rigidbodies.
    /// </summary>
    public class ChargeProjectile : MonoBehaviour
    {
        private const float Fuse = 2.6f;
        private const float Radius = 0.05f;

        private static readonly Collider[] Near = new Collider[32];

        private bool _authoritative;
        private float _age, _lastClank;
        private Vector3 _vel, _spin;
        private bool _resting;
        private PhysicsScene _physics;
        private Transform _ignore;

        public static void Launch(Vector3 origin, Vector3 velocity, bool authoritative, GameObject thrower)
        {
            var prefab = Resources.Load<GameObject>("Items/Charge");
            GameObject go = prefab != null ? Instantiate(prefab) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "ThrownCharge";
            if (thrower != null && thrower.scene.IsValid())
            {
                SceneManager.MoveGameObjectToScene(go, thrower.scene);
            }

            go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity));
            foreach (Collider c in go.GetComponentsInChildren<Collider>())
            {
                Destroy(c);
            }

            var p = go.AddComponent<ChargeProjectile>();
            p._authoritative = authoritative;
            p._vel = velocity;
            p._spin = Random.insideUnitSphere * 720f;
            p._physics = go.scene.GetPhysicsScene();
            p._ignore = thrower != null ? thrower.transform : null;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (!_resting)
            {
                Step(dt);
            }

            if (_age >= Fuse)
            {
                Detonate();
            }
        }

        private void Step(float dt)
        {
            _vel += Physics.gravity * dt;
            Vector3 move = _vel * dt;
            float dist = move.magnitude;
            if (dist > 1e-5f && _physics.SphereCast(transform.position, Radius, move / dist, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore)
                && (_ignore == null || !hit.collider.transform.IsChildOf(_ignore)))
            {
                transform.position += move / dist * Mathf.Max(0f, hit.distance - 0.002f);
                float speed = _vel.magnitude;
                if (_age - _lastClank > 0.12f && speed > 1.5f)
                {
                    _lastClank = _age;
                    ItemEffects.Sound("clang", transform.position, Mathf.Clamp01(speed / 10f) * 0.6f, 25f);
                }

                // bounce: lose most of the push into the surface and some of the slide
                Vector3 n = hit.normal;
                Vector3 into = Vector3.Project(_vel, n);
                _vel = (_vel - into) * 0.7f - into * 0.3f;
                _spin *= 0.6f;
                if (_vel.magnitude < 0.6f && n.y > 0.6f)
                {
                    _resting = true;
                    _vel = Vector3.zero;
                }

                return;
            }

            transform.position += move;
            transform.rotation = Quaternion.Euler(_spin * dt) * transform.rotation;
        }

        private void Detonate()
        {
            Vector3 at = transform.position;
            ItemEffects.Explosion(at, _physics);
            if (_authoritative)
            {
                ItemDef def = ItemCatalog.Get(ItemId.Charge);
                int n = _physics.OverlapSphere(at, def.Range, Near, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Collider c = Near[i];
                    Vector3 closest = c.ClosestPoint(at);
                    float falloff = 1f - Mathf.Clamp01(Vector3.Distance(at, closest) / def.Range);
                    // walls take the blast: only what the fireball can reach gets hurt
                    bool exposed = HullBreach.AI.ThreatNav.Clear(_physics, at + Vector3.up * 0.25f, Vector3.MoveTowards(closest, at, 0.05f));
                    if (exposed && c.GetComponentInParent<IDamageable>() is IDamageable d)
                    {
                        d.TakeDamage(def.Damage * falloff, closest, (c.transform.position - at).normalized);
                    }

                    // and it doesn't care whose crew you're on
                    if (exposed && c is CharacterController && c.GetComponentInParent<PlayerHealth>() is PlayerHealth crew)
                    {
                        crew.Rpc_Hit(def.Damage * falloff * 0.6f, at);
                    }

                    if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic)
                    {
                        c.attachedRigidbody.AddExplosionForce(def.Impulse * 20f, at, def.Range, 0.4f);
                    }
                }
            }

            Destroy(gameObject);
        }
    }
}
