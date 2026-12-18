using System.Collections.Generic;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.AI
{
    /// <summary>
    /// A flying waypoint graph through the ship for the drones. The layout is five 12 m rooms
    /// along +Z, 40 m apart, joined by straight corridors through doorways at x = 0 (see
    /// ShipLayoutScaffolder), so the nodes are laid out from those numbers: a 3x3 grid in each
    /// room, a node either side of each doorway and a line down each corridor, all at hover
    /// height. Nodes that land in clutter are nudged clear or dropped, and every link is checked
    /// with a sphere cast, re-checked every second while in use, so a locked airlock door simply
    /// cuts the graph until a puzzle opens it.
    ///
    /// One graph per physics scene: with several peers in one process each runner has its own
    /// copy of the ship.
    /// </summary>
    public sealed class ThreatNav
    {
        public const float Height = 1.55f;
        public const float SectionStep = 40f;
        public const int Sections = 5;
        private const float Radius = 0.42f;
        private const float LinkRange = 5.3f;
        private const float Recheck = 1f;

        private static readonly Dictionary<int, ThreatNav> Graphs = new();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly Collider[] Overlaps = new Collider[16];

        private readonly PhysicsScene _physics;
        private readonly List<Vector3> _nodes = new();
        private readonly List<List<int>> _links = new();
        private readonly Dictionary<long, (bool clear, float at)> _linkState = new();

        public int Count => _nodes.Count;
        public Vector3 this[int i] => _nodes[i];

        public static ThreatNav For(PhysicsScene physics)
        {
            int key = physics.GetHashCode();
            if (!Graphs.TryGetValue(key, out ThreatNav g) || !g._physics.IsValid())
            {
                Graphs[key] = g = new ThreatNav(physics);
            }

            return g;
        }

        private ThreatNav(PhysicsScene physics)
        {
            _physics = physics;
            for (int s = 0; s < Sections; s++)
            {
                float z = s * SectionStep;
                for (int gx = -1; gx <= 1; gx++)
                {
                    for (int gz = -1; gz <= 1; gz++)
                    {
                        Add(new Vector3(gx * 3.6f, Height, z + gz * 3.6f));
                    }
                }

                if (s > 0) Add(new Vector3(0f, Height, z - 5.3f));
                if (s < Sections - 1)
                {
                    Add(new Vector3(0f, Height, z + 5.3f));
                    for (float c = 6.8f; c < SectionStep - 6.5f; c += 4.4f)
                    {
                        Add(new Vector3(0f, Height, z + c));
                    }
                }
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                _links.Add(new List<int>());
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                for (int j = i + 1; j < _nodes.Count; j++)
                {
                    if (Vector3.Distance(_nodes[i], _nodes[j]) <= LinkRange)
                    {
                        _links[i].Add(j);
                        _links[j].Add(i);
                    }
                }
            }

            Debug.Log($"[ThreatNav] {_nodes.Count} nodes");
        }

        private void Add(Vector3 p)
        {
            foreach (Vector3 nudge in new[] { Vector3.zero, Vector3.right * 0.8f, Vector3.left * 0.8f, Vector3.forward * 0.8f, Vector3.back * 0.8f, Vector3.up * 0.35f, Vector3.down * 0.35f })
            {
                if (!Occupied(_physics, p + nudge, Radius + 0.06f))
                {
                    _nodes.Add(p + nudge);
                    return;
                }
            }
        }

        // ------------------------------------------------------------ queries

        /// <summary>True for the things that move about: players and drones. Sight and movement checks look through them.</summary>
        public static bool IsMobile(Collider c) =>
            c.GetComponentInParent<RepoDrone>() != null || c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<ItemPickup>() != null;

        public static bool Occupied(PhysicsScene physics, Vector3 p, float r)
        {
            int n = physics.OverlapSphere(p, r, Overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (!IsMobile(Overlaps[i])) return true;
            }

            return false;
        }

        /// <summary>First static thing a sphere of radius r would touch going from a to b. Players and drones don't count.</summary>
        public static bool Cast(PhysicsScene physics, Vector3 a, Vector3 b, float r, out RaycastHit hit)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            hit = default;
            if (len < 1e-4f) return false;
            int n = r > 0f
                ? physics.SphereCast(a, r, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore)
                : physics.Raycast(a, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && r > 0f) continue; // starting overlap: ignore, or a drone grazing a wall could never leave it
                if (h.distance < best && !IsMobile(h.collider))
                {
                    best = h.distance;
                    hit = h;
                    any = true;
                }
            }

            return any;
        }

        public static bool Clear(PhysicsScene physics, Vector3 a, Vector3 b, float r = 0f) => !Cast(physics, a, b, r, out _);

        private bool LinkClear(int i, int j)
        {
            long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
            float now = Time.time;
            if (_linkState.TryGetValue(key, out var s) && now - s.at < Recheck) return s.clear;
            bool clear = Clear(_physics, _nodes[i], _nodes[j], Radius);
            _linkState[key] = (clear, now);
            return clear;
        }

        /// <summary>Nearest node this point can fly straight to.</summary>
        public int Nearest(Vector3 p, float maxDistance = 9f)
        {
            int best = -1;
            float bestD = maxDistance * maxDistance;
            for (int i = 0; i < _nodes.Count; i++)
            {
                float d = (_nodes[i] - p).sqrMagnitude;
                if (d < bestD && Clear(_physics, p, _nodes[i], 0.2f))
                {
                    bestD = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>A random node within range of a point that is reachable from it, for patrols and searches.</summary>
        public int RandomNear(Vector3 p, float range, int avoid = -1)
        {
            int pick = -1;
            int seen = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (i == avoid || (_nodes[i] - p).sqrMagnitude > range * range) continue;
                if (Random.Range(0, ++seen) == 0) pick = i;
            }

            return pick;
        }

        private readonly Dictionary<int, int> _from = new();
        private readonly Dictionary<int, float> _cost = new();
        private readonly List<int> _open = new();

        /// <summary>A* from one point to another through the graph. Fills path with the waypoints after the start, ending at the goal.</summary>
        public bool Path(Vector3 start, Vector3 goal, List<Vector3> path)
        {
            path.Clear();
            if (Clear(_physics, start, goal, Radius))
            {
                path.Add(goal);
                return true;
            }

            int a = Nearest(start), b = Nearest(goal);
            if (a < 0 || b < 0) return false;

            _from.Clear();
            _cost.Clear();
            _open.Clear();
            _cost[a] = 0f;
            _open.Add(a);
            while (_open.Count > 0)
            {
                int bestIdx = 0;
                float bestF = float.MaxValue;
                for (int k = 0; k < _open.Count; k++)
                {
                    float f = _cost[_open[k]] + Vector3.Distance(_nodes[_open[k]], _nodes[b]);
                    if (f < bestF)
                    {
                        bestF = f;
                        bestIdx = k;
                    }
                }

                int cur = _open[bestIdx];
                _open.RemoveAt(bestIdx);
                if (cur == b) break;
                foreach (int next in _links[cur])
                {
                    float c = _cost[cur] + Vector3.Distance(_nodes[cur], _nodes[next]);
                    if ((!_cost.TryGetValue(next, out float old) || c < old) && LinkClear(cur, next))
                    {
                        _cost[next] = c;
                        _from[next] = cur;
                        if (!_open.Contains(next)) _open.Add(next);
                    }
                }
            }

            if (a != b && !_from.ContainsKey(b)) return false;
            for (int n = b; n != a; n = _from[n])
            {
                path.Add(_nodes[n]);
            }

            path.Add(_nodes[a]);
            path.Reverse();
            path.Add(goal);
            // skip any leading waypoints we can already fly past
            while (path.Count > 1 && Clear(_physics, start, path[1], Radius)) path.RemoveAt(0);
            return true;
        }
    }
}
