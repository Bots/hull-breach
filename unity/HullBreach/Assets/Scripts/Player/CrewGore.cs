using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Player
{
    /// <summary>
    /// The blood on one crew body. Hits paint splats into a copy of the suit texture where they
    /// landed (nearest vertex's UV), so you wear the whole dive's worth. Lying down leaves a pool
    /// that spreads, and a smear when the body gets knocked about. Downed bodies lose limbs to
    /// charges and close rifle shots: the skin's bones for the limb point at a speck at the joint
    /// (so it shrinks into the stump), a cut-out copy of it goes flying, and the stump spurts. It
    /// all grows back on revive. The suit stays bloody.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class CrewGore : MonoBehaviour
    {
        public static readonly List<CrewGore> All = new();

        private static readonly HumanBodyBones[] Limbs =
        {
            HumanBodyBones.Head, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
        };

        private static readonly Color Neutral = new(0.5f, 0.5f, 0.5f, 0.5f);

        public Ragdoll Ragdoll;

        /// <summary>Goes up whenever the bloody materials change (so the first person arms can follow).</summary>
        public int Version { get; private set; }

        private Animator _anim;
        private SkinnedMeshRenderer[] _skins;
        private Material[][] _original;
        private Transform[][] _bones;
        private int[][] _subOf;
        private Vector2[][] _uv;
        private BoneWeight[][] _weights;
        private Mesh _baked;
        private readonly Dictionary<Material, Material> _bloody = new();
        private readonly Dictionary<Material, RenderTexture> _canvas = new();
        private readonly List<Transform> _cut = new();
        private readonly List<GameObject> _stumps = new();
        private readonly List<DecalProjector> _pools = new();
        private readonly List<int> _near = new();
        private DecalProjector _pool;
        private float _poolSize, _limpFor;
        private Vector3 _poolAt, _trailFrom, _lastCentre;
        private bool _trailing;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Awake() => Init();

        /// <summary>Reads the body's skins (Awake does it; editor tools building bodies by hand call it themselves).</summary>
        public void Init()
        {
            if (_skins != null) return;
            _anim = GetComponent<Animator>();
            _skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            _original = new Material[_skins.Length][];
            _bones = new Transform[_skins.Length][];
            _subOf = new int[_skins.Length][];
            _uv = new Vector2[_skins.Length][];
            _weights = new BoneWeight[_skins.Length][];
            for (int i = 0; i < _skins.Length; i++)
            {
                _original[i] = _skins[i].sharedMaterials;
                _bones[i] = _skins[i].bones;
            }
        }

        private void OnDestroy()
        {
            if (_skins == null) return;
            foreach (GameObject s in _stumps) if (s != null) Destroy(s);
            foreach (DecalProjector p in _pools) if (p != null) Destroy(p.gameObject);
            foreach (RenderTexture rt in _canvas.Values) if (rt != null) rt.Release();
            foreach (Material m in _bloody.Values) if (m != null) Destroy(m);
            if (_baked != null) Destroy(_baked);
        }

        private PhysicsScene Physics => gameObject.scene.GetPhysicsScene();
        private bool Limp => Ragdoll != null && Ragdoll.Limp;

        private Vector3 Chest
        {
            get
            {
                Transform c = _anim != null ? _anim.GetBoneTransform(HumanBodyBones.Chest) ?? _anim.GetBoneTransform(HumanBodyBones.Spine) : null;
                return c != null ? c.position : transform.position + Vector3.up * 1.2f;
            }
        }

        // ---------------------------------------------------------------- what happens to them

        /// <summary>Is this point on (or right next to) this body?</summary>
        public bool Near(Vector3 point)
        {
            Init();
            if (Limp) return Ragdoll.NearestPart(point, 0.4f, out _) != null;
            Vector3 feet = transform.position;
            float h = Mathf.Clamp(point.y - feet.y, 0f, 1.85f);
            return Vector3.Distance(point, feet + Vector3.up * h) < 0.45f;
        }

        /// <summary>Shot (by a crewmate, usually): a wound where it landed, out the back and a bit out the front.</summary>
        public void Shot(Vector3 point, Vector3 dir)
        {
            Init();
            Paint(point, 0.7f);
            Gore.Spray(point, dir, 0.9f, Physics);
            Gore.Spray(point, -dir + Vector3.up * 0.3f, 0.25f, Physics, false);
        }

        /// <summary>Hurt by something (a drone zap, a blast) from a direction: spray away from it, paint the side facing it.</summary>
        public void Hit(Vector3 from)
        {
            Init();
            Vector3 chest = Chest;
            Vector3 dir = chest - from;
            dir.y = Mathf.Max(dir.y, 0f) + 0.15f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
            Paint(chest - dir * 0.15f, 1f);
            Gore.Spray(chest + dir * 0.1f, dir, 1.1f, Physics);
        }

        /// <summary>Gone down: one big burst.</summary>
        public void Downed()
        {
            Init();
            Vector3 chest = Chest;
            Paint(chest, 2.5f);
            Gore.Spray(chest, Vector3.up + Random.insideUnitSphere * 0.4f, 2.2f, Physics);
        }

        /// <summary>Back up: everything grows back. The blood stays.</summary>
        public void Revived()
        {
            Init();
            if (_cut.Count == 0) return;
            for (int i = 0; i < _skins.Length; i++)
            {
                if (_skins[i] != null && _bones[i] != null) _skins[i].bones = _bones[i];
            }

            foreach (GameObject s in _stumps) if (s != null) Destroy(s);
            _stumps.Clear();
            _cut.Clear();
            Ragdoll?.Heal();
        }

        /// <summary>A close rifle bolt landed here: take off the limb it hit, or open up the middle.</summary>
        public void BoltAt(Vector3 point, Vector3 dir)
        {
            Init();
            if (!Limp) return;
            Transform bone = Ragdoll.NearestPart(point, 0.4f, out _);
            if (bone == null) return;
            foreach (HumanBodyBones b in Limbs)
            {
                if (_anim.GetBoneTransform(b) == bone)
                {
                    Pop(b, dir * 5f);
                    return;
                }
            }

            Gore.Spray(point, Vector3.up + dir * 0.5f, 2f, Physics); // gut shot
            Paint(point, 2f);
        }

        /// <summary>A charge went off somewhere: close enough and you're covered, downed and close and you come apart.</summary>
        public void Blasted(Vector3 at)
        {
            Init();
            Vector3 centre = Limp ? Ragdoll.Centre : Chest;
            float dist = Vector3.Distance(centre, at);
            if (dist > 6f) return;
            float k = 1f - dist / 6f;
            Vector3 away = (centre - at).normalized;
            Paint(centre - away * 0.2f, 1f + 3f * k);
            Gore.Spray(centre, away + Vector3.up * 0.5f, 0.6f + 2f * k, Physics);
            if (!Limp) return;

            int popped = 0;
            HumanBodyBones nearest = HumanBodyBones.Head;
            float best = float.MaxValue;
            foreach (HumanBodyBones b in Limbs)
            {
                Transform t = _anim.GetBoneTransform(b);
                if (t == null) continue;
                float d = Vector3.Distance(t.position, at);
                if (d < best)
                {
                    best = d;
                    nearest = b;
                }

                if (d < 2.6f && Random.value < (b == HumanBodyBones.Head ? 0.5f : 0.75f) && Pop(b, (t.position - at).normalized * 9f * k + Vector3.up * 3f)) popped++;
            }

            if (popped == 0 && dist < 3.5f)
            {
                Transform t = _anim.GetBoneTransform(nearest);
                Pop(nearest, (t.position - at).normalized * 8f + Vector3.up * 3f);
            }
        }

        // ---------------------------------------------------------------- limbs

        /// <summary>Take a limb off a downed body. False if it's already gone (or can't be).</summary>
        public bool Pop(HumanBodyBones which, Vector3 push)
        {
            Init();
            if (!Limp || _anim == null) return false;
            Transform bone = _anim.GetBoneTransform(which);
            if (bone == null || bone.parent == null) return false;
            foreach (Transform c in _cut)
            {
                if (bone == c || bone.IsChildOf(c)) return false;
            }

            Vector3 joint = bone.position;
            Vector3 outward = (bone.position - bone.parent.position).normalized;
            Vector3 vel = Ragdoll.VelocityOf(bone);

            // the copy that goes flying
            GameObject piece = Sever(bone);
            if (piece != null && piece.TryGetComponent(out Rigidbody rb))
            {
                rb.linearVelocity = vel + push + Random.insideUnitSphere * 1.5f;
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                Spurt(piece.transform, piece.transform.InverseTransformPoint(joint), piece.transform.InverseTransformDirection(-outward), 2.5f, 0.6f);
            }

            // the one on the body shrinks into the stump: its bones in the skin point at a speck at the joint
            var speck = new GameObject($"Stump ({bone.name})").transform;
            speck.SetParent(bone.parent, false);
            speck.position = joint;
            speck.localScale = Vector3.one * 1e-4f;
            _stumps.Add(speck.gameObject);
            for (int i = 0; i < _skins.Length; i++)
            {
                Transform[] bones = _skins[i].bones;
                bool changed = false;
                for (int k = 0; k < bones.Length; k++)
                {
                    if (bones[k] != null && (bones[k] == bone || bones[k].IsChildOf(bone)))
                    {
                        bones[k] = speck;
                        changed = true;
                    }
                }

                if (changed) _skins[i].bones = bones;
            }

            Ragdoll.Cut(bone);
            _cut.Add(bone);
            Spurt(bone.parent, bone.parent.InverseTransformPoint(joint), bone.parent.InverseTransformDirection(outward), 7f, which == HumanBodyBones.Head ? 1.6f : 1f);
            Gore.Spray(joint, outward + Vector3.up * 0.3f, 1.6f, Physics);
            Paint(joint, 1.5f);
            return true;
        }

        private void Spurt(Transform follow, Vector3 localPos, Vector3 localDir, float life, float strength)
        {
            var go = new GameObject("Squirt");
            go.transform.SetParent(follow, false);
            var s = go.AddComponent<Squirt>();
            s.Follow = follow;
            s.LocalPos = localPos;
            s.LocalDir = localDir;
            s.Life = life;
            s.Strength = strength;
            _stumps.Add(go);
        }

        /// <summary>A loose copy of everything on the skin that hangs off this bone, as it looks right now.</summary>
        private GameObject Sever(Transform bone)
        {
            for (int i = 0; i < _skins.Length; i++)
            {
                SkinnedMeshRenderer skin = _skins[i];
                if (!Prepare(i)) continue;
                var limb = new HashSet<int>();
                for (int k = 0; k < _bones[i].Length; k++)
                {
                    Transform b = _bones[i][k];
                    if (b != null && (b == bone || b.IsChildOf(bone)) && !_cut.Exists(c => b == c || b.IsChildOf(c))) limb.Add(k);
                }

                if (limb.Count == 0) continue;
                skin.BakeMesh(_baked, true);
                Vector3[] verts = _baked.vertices;
                Vector3[] normals = _baked.normals;
                BoneWeight[] w = _weights[i];
                var map = new int[verts.Length];
                for (int v = 0; v < map.Length; v++) map[v] = -1;
                var outV = new List<Vector3>();
                var outN = new List<Vector3>();
                var outUv = new List<Vector2>();
                Mesh src = skin.sharedMesh;
                var tris = new List<int>[src.subMeshCount];
                int total = 0;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    tris[s] = new List<int>();
                    int[] t = src.GetTriangles(s);
                    for (int j = 0; j < t.Length; j += 3)
                    {
                        if (!limb.Contains(w[t[j]].boneIndex0) || !limb.Contains(w[t[j + 1]].boneIndex0) || !limb.Contains(w[t[j + 2]].boneIndex0)) continue;
                        for (int q = 0; q < 3; q++)
                        {
                            int v = t[j + q];
                            if (map[v] < 0)
                            {
                                map[v] = outV.Count;
                                outV.Add(verts[v]);
                                outN.Add(normals.Length > v ? normals[v] : Vector3.up);
                                outUv.Add(_uv[i].Length > v ? _uv[i][v] : Vector2.zero);
                            }

                            tris[s].Add(map[v]);
                        }

                        total++;
                    }
                }

                if (total == 0) continue;
                Vector3 centre = Vector3.zero;
                foreach (Vector3 v in outV) centre += v;
                centre /= outV.Count;
                for (int v = 0; v < outV.Count; v++) outV[v] -= centre;
                var mesh = new Mesh { name = $"Severed {bone.name}" };
                if (outV.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(outV);
                mesh.SetNormals(outN);
                mesh.SetUVs(0, outUv);
                mesh.subMeshCount = tris.Length;
                for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();

                var go = new GameObject(mesh.name);
                go.transform.SetPositionAndRotation(skin.transform.position + skin.transform.rotation * centre, skin.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                go.AddComponent<SeveredLimb>().Mesh = mesh;
                var box = go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = bone == _anim.GetBoneTransform(HumanBodyBones.Head) ? 5f : 4f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.angularDamping = 0.3f;
                foreach (CharacterController m in FindObjectsByType<CharacterController>(FindObjectsSortMode.None)) UnityEngine.Physics.IgnoreCollision(box, m, true);
                Gore.Track(go);
                return go;
            }

            return null;
        }

        // ---------------------------------------------------------------- the pool

        private void LateUpdate()
        {
            if (!Limp)
            {
                _limpFor = 0f;
                _pool = null;
                _trailing = false;
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            _limpFor += dt;
            Vector3 c = Ragdoll.Centre;
            float speed = Flat(c - _lastCentre) / dt;
            _lastCentre = c;

            // knocked away from the pool: stop it spreading, start dragging a smear
            if (_pool != null && Flat(c - _poolAt) > 0.45f)
            {
                _pool = null;
                _trailing = true;
                _trailFrom = _poolAt;
            }

            if (_trailing && Flat(c - _trailFrom) > 0.35f)
            {
                Smear(_trailFrom, c);
                _trailFrom = c;
            }

            if (_pool == null && _limpFor > 0.6f && speed < 0.4f && Gore.PoolMaterial != null)
            {
                if (Gore.Cast(Physics, c + Vector3.up * 0.3f, Vector3.down, 2.5f, out RaycastHit floor))
                {
                    _pool = Gore.Decal("Pool");
                    _pool.material = Gore.PoolMaterial;
                    _pool.transform.SetPositionAndRotation(floor.point, Quaternion.LookRotation(-floor.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
                    _poolAt = c;
                    _poolSize = 0.2f;
                    _trailing = false;
                    _pools.Add(_pool);
                    if (_pools.Count > 5)
                    {
                        if (_pools[0] != null) Destroy(_pools[0].gameObject);
                        _pools.RemoveAt(0);
                    }
                }
            }

            if (_pool != null)
            {
                // spreads fast, then slower and slower: about two metres across after half a minute
                _poolSize += dt * 0.35f * Mathf.Max(0.04f, 1f - _poolSize / 2.1f);
                _pool.size = new Vector3(_poolSize, _poolSize, 0.6f);
            }
        }

        private void Smear(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            float len = d.magnitude;
            if (len < 0.05f || Gore.SmearMaterial == null) return;
            d /= len;
            Vector3 mid = (from + to) * 0.5f;
            if (!Gore.Cast(Physics, mid + Vector3.up * 0.4f, Vector3.down, 2.5f, out RaycastHit floor)) return;
            DecalProjector s = Gore.Decal("Smear");
            s.material = Gore.SmearMaterial;
            s.size = new Vector3(len + 0.3f, 0.5f, 0.5f);
            s.transform.SetPositionAndRotation(floor.point, Quaternion.LookRotation(Vector3.down, new Vector3(-d.z, 0f, d.x)));
            _pools.Add(s);
            if (_pools.Count > 30)
            {
                if (_pools[0] != null) Destroy(_pools[0].gameObject);
                _pools.RemoveAt(0);
            }
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // ---------------------------------------------------------------- the suit

        /// <summary>Paint blood onto the suit around a point on the body. Amount 1 is a solid hit.</summary>
        public void Paint(Vector3 world, float amount)
        {
            Init();
            Texture2D splat = Gore.SplatTexture();
            if (splat == null) return;
            for (int i = 0; i < _skins.Length; i++)
            {
                SkinnedMeshRenderer skin = _skins[i];
                if (skin == null || !Prepare(i)) continue;
                skin.BakeMesh(_baked, true);
                Vector3[] verts = _baked.vertices;
                Vector3 local = Quaternion.Inverse(skin.transform.rotation) * (world - skin.transform.position);
                float radius = 0.12f + 0.08f * amount;
                int nearest = -1;
                float best = float.MaxValue;
                _near.Clear();
                for (int v = 0; v < verts.Length; v++)
                {
                    float d = (verts[v] - local).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        nearest = v;
                    }

                    if (d < radius * radius) _near.Add(v);
                }

                if (nearest < 0 || best > 0.5f * 0.5f) continue;
                var strokes = new List<(int sub, Vector2 uv, float size)> { (_subOf[i][nearest], _uv[i][nearest], 0.08f + 0.03f * amount) }; // sizes are the splat's square: the blood in it is about a third of that
                int extra = Mathf.Clamp(Mathf.RoundToInt(4f + amount * 8f), 0, 28);
                for (int e = 0; e < extra && _near.Count > 0; e++)
                {
                    int v = _near[Random.Range(0, _near.Count)];
                    strokes.Add((_subOf[i][v], _uv[i][v], Random.Range(0.025f, 0.06f) * (0.7f + 0.3f * amount)));
                }

                foreach ((int sub, Vector2 uv, float size) in strokes)
                {
                    if (sub < 0 || sub >= _original[i].Length) continue;
                    RenderTexture rt = Canvas(_original[i][sub]);
                    if (rt != null) Draw(rt, uv, size, Gore.SplatTexture() ?? splat);
                }
            }

            foreach (RenderTexture rt in _canvas.Values) rt.GenerateMips();
        }

        /// <summary>Hand the bloody versions of our suit materials to other renderers wearing the same ones (first person arms).</summary>
        public void Mirror(Renderer[] renderers)
        {
            foreach (Renderer r in renderers)
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int j = 0; j < mats.Length; j++)
                {
                    if (mats[j] != null && _bloody.TryGetValue(mats[j], out Material m))
                    {
                        mats[j] = m;
                        changed = true;
                    }
                }

                if (changed) r.sharedMaterials = mats;
            }
        }

        private static void Draw(RenderTexture rt, Vector2 uv, float size, Texture2D splat)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.PushMatrix();
            GL.Viewport(new Rect(0f, 0f, rt.width, rt.height)); // or it draws through whatever the screen's viewport was
            GL.LoadPixelMatrix(0f, rt.width, rt.height, 0f);
            float px = size * rt.width;
            float x = (uv.x - Mathf.Floor(uv.x)) * rt.width;
            float y = (1f - (uv.y - Mathf.Floor(uv.y))) * rt.height; // pixel rows count down from the top, v counts up
            Graphics.DrawTexture(new Rect(x - px * 0.5f, y - px * 0.5f, px, px), splat, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, Neutral);
            GL.PopMatrix();
            RenderTexture.active = prev;
        }

        /// <summary>The paintable copy of a suit texture, made (and swapped onto the body) the first time it's needed.</summary>
        private RenderTexture Canvas(Material original)
        {
            if (original == null) return null;
            if (_canvas.TryGetValue(original, out RenderTexture rt)) return rt;
            Texture src = original.HasProperty("_BaseColorMap") ? original.GetTexture("_BaseColorMap") : null;
            if (src == null)
            {
                _canvas[original] = null;
                return null;
            }

            rt = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = $"{original.name} (bloody)",
                useMipMap = true,
                autoGenerateMips = false,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            rt.Create();
            Graphics.Blit(src, rt);
            var m = new Material(original) { name = rt.name };
            m.SetTexture("_BaseColorMap", rt);
            _canvas[original] = rt;
            _bloody[original] = m;
            foreach (SkinnedMeshRenderer skin in _skins)
            {
                if (skin != null) Mirror(new Renderer[] { skin });
            }

            Version++;
            return rt;
        }

        /// <summary>What painting and cutting need off a skin's mesh, read once. False if the mesh can't be read.</summary>
        private bool Prepare(int i)
        {
            if (_subOf[i] != null) return _subOf[i].Length > 0;
            SkinnedMeshRenderer skin = _skins[i];
            Mesh m = skin != null ? skin.sharedMesh : null;
            if (m == null || !m.isReadable)
            {
                _subOf[i] = System.Array.Empty<int>();
                if (m != null) Debug.LogWarning($"[CrewGore] {m.name} isn't readable, no blood on it");
                return false;
            }

            var sub = new int[m.vertexCount];
            for (int s = 0; s < m.subMeshCount; s++)
            {
                foreach (int v in m.GetTriangles(s)) sub[v] = s;
            }

            _subOf[i] = sub;
            _uv[i] = m.uv;
            _weights[i] = m.boneWeights;
            if (_baked == null) _baked = new Mesh { name = "CrewGore bake" };
            return true;
        }
    }

    /// <summary>A limb lying around. Owns its mesh, so it goes when the limb does.</summary>
    public sealed class SeveredLimb : MonoBehaviour
    {
        public Mesh Mesh;

        private void OnDestroy()
        {
            if (Mesh != null) Destroy(Mesh);
        }
    }
}
