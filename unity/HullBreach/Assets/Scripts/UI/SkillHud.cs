using System.Collections.Generic;
using HullBreach.AI;
using HullBreach.Player;
using HullBreach.SkillTree;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The skill tree's share of the visor, built into <see cref="Hud"/>'s overlay: an ability strip
    /// above the suit bar (G ghost call, F ping, X wall sight, with their cooldowns), the Pattern
    /// Read readout, and corner-bracket marks on drones and crew while a scan is up. Off-screen
    /// targets get an arrow pinned to the edge of the screen in their direction. Only shows what
    /// the local save has unlocked.
    /// </summary>
    public class SkillHud
    {
        private const int MaxMarks = 16;

        private readonly PlayerSkills _skills;
        private readonly VisualElement _overlay, _strip, _pattern;
        private readonly Label _patternText;
        private readonly Chip _ghost, _ping, _sight;
        private readonly List<Mark> _marks = new();
        private readonly List<Vector2> _tagSpots = new(); // where this frame's tags went, so close ones stack instead of overprinting

        private class Chip
        {
            public VisualElement Root;
            public Label Name, State;
        }

        private class Mark
        {
            public VisualElement Box, Edge;
            public Label Tag, EdgeTag;
        }

        public SkillHud(VisualElement overlay, PlayerSkills skills)
        {
            _overlay = overlay;
            _skills = skills;

            _strip = UiAssets.Box("skill-strip");
            _ghost = AddChip("G", "GHOST CALL");
            _ping = AddChip("F", "PING");
            _sight = AddChip("X", "WALL SIGHT");
            overlay.Add(_strip);

            _pattern = UiAssets.Box("skill-pattern");
            _pattern.Add(UiAssets.Text("PATTERN READ", "kicker"));
            _patternText = UiAssets.Text("", "mono", "skill-pattern-text");
            _pattern.Add(_patternText);
            overlay.Add(_pattern);
        }

        private Chip AddChip(string key, string name)
        {
            var c = new Chip { Root = UiAssets.Box("skill-chip") };
            c.Root.Add(UiAssets.Text(key, "skill-key", "mono"));
            c.Name = UiAssets.Text(name, "skill-name", "bold");
            c.State = UiAssets.Text("", "skill-state", "mono");
            c.Root.Add(c.Name);
            c.Root.Add(c.State);
            _strip.Add(c.Root);
            return c;
        }

        public void Tick(Camera cam, bool hidden)
        {
            if (_skills == null || _skills.Object == null || !_skills.Object.IsValid || hidden)
            {
                _strip.style.display = DisplayStyle.None;
                _pattern.style.display = DisplayStyle.None;
                HideMarks(0);
                return;
            }

            bool ghost = SkillEffects.Has(SkillEffect.GhostCall);
            bool ping = SkillEffects.Has(SkillEffect.ThreatPing);
            bool sight = SkillEffects.Has(SkillEffect.WallSight);
            _strip.style.display = ghost || ping || sight ? DisplayStyle.Flex : DisplayStyle.None;

            SetChip(_ghost, ghost, _skills.GhostCallActive ? "OPEN" : _skills.GhostCallUsed ? "SPENT" : "READY",
                _skills.GhostCallActive, _skills.GhostCallUsed && !_skills.GhostCallActive);
            SetChip(_ping, ping, _skills.PingShowing ? "SCANNING" : Cooldown(_skills.PingReadyIn),
                _skills.PingShowing, _skills.PingReadyIn > 0f && !_skills.PingShowing);
            SetChip(_sight, sight, _skills.WallSightShowing ? "SCANNING" : Cooldown(_skills.WallSightReadyIn),
                _skills.WallSightShowing, _skills.WallSightReadyIn > 0f && !_skills.WallSightShowing);

            string pattern = _skills.PatternText();
            _pattern.style.display = pattern.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _patternText.text = pattern;

            int used = 0;
            _tagSpots.Clear();
            if (cam != null && _overlay.panel != null)
            {
                if (_skills.WallSightShowing)
                {
                    foreach (PlayerHealth crew in PlayerHealth.All)
                    {
                        if (crew != null && crew.Object != null && crew.Object.IsValid && crew.Runner == _skills.Runner && crew != PlayerHealth.Local)
                        {
                            Place(ref used, cam, crew.transform.position, 1.8f, crew.Downed ? "DOWN" : "CREW", "crew");
                        }
                    }
                }

                foreach (RepoDrone drone in RepoDrone.All)
                {
                    if (_skills.Marks(drone))
                    {
                        // drones hover, so the box goes round the body rather than up from the floor
                        Place(ref used, cam, drone.transform.position + Vector3.down * 0.45f, 0.9f, "DRONE", "drone");
                    }
                }
            }

            HideMarks(used);
        }

        /// <summary>How far down to push a tag that would land on one already placed this frame.</summary>
        private float Stack(Vector2 at)
        {
            float push = 0f;
            foreach (Vector2 other in _tagSpots)
            {
                if (Mathf.Abs(other.x - at.x) < 150f && Mathf.Abs(other.y - (at.y + push)) < 16f)
                {
                    push = other.y - at.y + 16f;
                }
            }

            _tagSpots.Add(new Vector2(at.x, at.y + push));
            return push;
        }

        private static string Cooldown(float left) => left > 0f ? Mathf.CeilToInt(left) + "s" : "READY";

        private static void SetChip(Chip c, bool owned, string state, bool live, bool cooling)
        {
            c.Root.style.display = owned ? DisplayStyle.Flex : DisplayStyle.None;
            c.State.text = state;
            c.Root.EnableInClassList("live", live);
            c.Root.EnableInClassList("cooling", cooling);
        }

        private Mark GetMark(int i)
        {
            while (_marks.Count <= i)
            {
                var m = new Mark { Box = UiAssets.Box("scan-box"), Edge = UiAssets.Box("scan-edge") };
                foreach (string corner in new[] { "tl", "tr", "bl", "br" })
                {
                    m.Box.Add(UiAssets.Box("scan-corner", "scan-" + corner));
                }

                m.Tag = UiAssets.Text("", "scan-tag", "mono");
                m.Box.Add(m.Tag);
                m.EdgeTag = UiAssets.Text("", "scan-tag", "mono");
                m.Edge.Add(m.EdgeTag);
                m.Box.pickingMode = PickingMode.Ignore;
                m.Edge.pickingMode = PickingMode.Ignore;
                _overlay.Add(m.Box);
                _overlay.Add(m.Edge);
                _marks.Add(m);
            }

            return _marks[i];
        }

        private void HideMarks(int from)
        {
            for (int i = from; i < _marks.Count; i++)
            {
                _marks[i].Box.style.display = DisplayStyle.None;
                _marks[i].Edge.style.display = DisplayStyle.None;
            }
        }

        /// <summary>A bracket box round something standing at feet, or an edge tag when it's off screen or behind.</summary>
        private void Place(ref int used, Camera cam, Vector3 feet, float height, string label, string kind)
        {
            if (used >= MaxMarks)
            {
                return;
            }

            Mark m = GetMark(used++);
            IPanel panel = _overlay.panel;
            Rect area = _overlay.worldBound;
            float dist = Vector3.Distance(cam.transform.position, feet);
            string text = $"{label}  {dist:0}M";

            Vector3 vFeet = cam.WorldToViewportPoint(feet);
            Vector3 vHead = cam.WorldToViewportPoint(feet + Vector3.up * height);
            bool onScreen = vFeet.z > 0f && vHead.z > 0f && vFeet.x > 0f && vFeet.x < 1f && vFeet.y < 1f && vHead.y > 0f;

            foreach (string k in new[] { "crew", "drone" })
            {
                m.Box.EnableInClassList(k, k == kind);
                m.Edge.EnableInClassList(k, k == kind);
            }

            if (onScreen)
            {
                Vector2 pFeet = RuntimePanelUtils.CameraTransformWorldToPanel(panel, feet, cam);
                Vector2 pHead = RuntimePanelUtils.CameraTransformWorldToPanel(panel, feet + Vector3.up * height, cam);
                float h = Mathf.Max(18f, pFeet.y - pHead.y);
                float w = Mathf.Max(14f, h * (kind == "drone" ? 1.7f : 0.45f));
                float cx = (pFeet.x + pHead.x) * 0.5f;
                m.Box.style.left = cx - w * 0.5f - area.x;
                m.Box.style.top = pHead.y - area.y;
                m.Box.style.width = w;
                m.Box.style.height = h;
                m.Tag.text = text;
                m.Tag.style.translate = new Translate(0, Stack(new Vector2(cx, pFeet.y)));
                m.Box.style.display = DisplayStyle.Flex;
                m.Edge.style.display = DisplayStyle.None;
            }
            else
            {
                Vector3 local = cam.transform.InverseTransformPoint(feet);
                Vector2 dir = new(local.x, local.y);
                if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
                dir.Normalize();
                float hw = area.width * 0.5f - 110f, hh = area.height * 0.5f - 60f;
                float scale = Mathf.Min(hw / Mathf.Max(0.001f, Mathf.Abs(dir.x)), hh / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
                Vector2 p = new Vector2(area.width * 0.5f, area.height * 0.5f) + new Vector2(dir.x, -dir.y) * scale;
                string arrow = Mathf.Abs(dir.x) > Mathf.Abs(dir.y) ? (dir.x > 0 ? ">" : "<") : (dir.y > 0 ? "^" : "v");
                m.EdgeTag.text = Mathf.Abs(dir.x) > Mathf.Abs(dir.y) && dir.x < 0 ? $"{arrow}  {text}" : $"{text}  {arrow}";
                m.Edge.style.left = p.x - 100f;
                m.Edge.style.top = p.y - 12f + Stack(p + area.position);
                m.Edge.style.display = DisplayStyle.Flex;
                m.Box.style.display = DisplayStyle.None;
            }
        }
    }
}
