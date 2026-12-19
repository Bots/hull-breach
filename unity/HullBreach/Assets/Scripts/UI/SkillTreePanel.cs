using System;
using System.Linq;
using HullBreach.SkillTree;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// SKILL TREE on the main menu (and from the crew room): spend the salvage your dives paid on
    /// Signal (comms) and Scan (information) nodes. Two columns of cards in their branch order;
    /// each card shows what the node does and either its unlock button or why it's locked. The
    /// save is per machine (SkillTree.SaveData), so this works the same online or not.
    /// </summary>
    public class SkillTreePanel
    {
        public VisualElement Root { get; }

        private readonly Label _bank, _flash;
        private readonly VisualElement _columns;
        private float _flashUntil;

        public SkillTreePanel(Action onBack)
        {
            Root = UiAssets.Box("settings", "skills");
            var head = UiAssets.Box("skills-head");
            var titles = UiAssets.Box();
            titles.Add(UiAssets.Text("HULL BREACH", "kicker"));
            titles.Add(UiAssets.Text("SKILL TREE", "settings-title", "display"));
            head.Add(titles);
            _bank = UiAssets.Text("", "skills-bank", "mono");
            head.Add(_bank);
            Root.Add(head);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("settings-scroll");
            Root.Add(scroll);
            _columns = UiAssets.Box("skills-columns");
            scroll.Add(_columns);

            var footer = UiAssets.Box("settings-footer");
            var back = new Button(onBack) { text = "BACK" };
            back.RemoveFromClassList(Button.ussClassName);
            back.AddToClassList("btn");
            footer.Add(back);
            _flash = UiAssets.Text("", "caption", "skills-flash");
            footer.Add(_flash);
            Root.Add(footer);

            // the save is static, the menu isn't: only listen while we're on screen
            Root.RegisterCallback<AttachToPanelEvent>(_ => SaveData.Changed += Rebuild);
            Root.RegisterCallback<DetachFromPanelEvent>(_ => SaveData.Changed -= Rebuild);
            Rebuild();
        }

        /// <summary>Redraws from the save. Called on open and after every unlock.</summary>
        public void Rebuild()
        {
            SaveData save = SaveData.Current;
            _bank.text = $"{save.Salvage} SALVAGE   //   {save.DivesCompleted} DIVES";
            _columns.Clear();
            SkillNode[] nodes = SkillTreeCatalog.Instance.Nodes.Where(n => n != null).ToArray();
            foreach (SkillBranch branch in new[] { SkillBranch.Signal, SkillBranch.Scan })
            {
                var col = UiAssets.Box("skills-column");
                col.Add(UiAssets.Text(branch == SkillBranch.Signal ? "SIGNAL" : "SCAN", "kicker", "set-header"));
                col.Add(UiAssets.Text(branch == SkillBranch.Signal ? "Your headset: range, interference, getting a call through." : "Your visor: puzzles, drones, the crew through walls.", "caption", "skills-blurb"));
                foreach (SkillNode node in nodes.Where(n => n.Branch == branch).OrderBy(n => n.Row))
                {
                    col.Add(Card(node, save));
                }

                _columns.Add(col);
            }
        }

        private VisualElement Card(SkillNode node, SaveData save)
        {
            SkillNodeStatus status = SkillUnlocks.StatusOf(node, save);
            var card = UiAssets.Box("skill-card", status switch
            {
                SkillNodeStatus.Unlocked => "owned",
                SkillNodeStatus.Available => "available",
                _ => "locked",
            });

            var top = UiAssets.Box("skill-card-head");
            top.Add(UiAssets.Text(node.DisplayName.ToUpperInvariant(), "set-name"));
            top.Add(UiAssets.Text(status == SkillNodeStatus.Unlocked ? "OWNED" : node.Cost + " SALVAGE", "skill-cost", "mono"));
            card.Add(top);
            Label desc = UiAssets.Text(node.Description, "caption", "skill-desc");
            desc.style.whiteSpace = WhiteSpace.Normal;
            card.Add(desc);

            switch (status)
            {
                case SkillNodeStatus.Available:
                    var buy = new Button(() => Unlock(node)) { text = "UNLOCK" };
                    buy.RemoveFromClassList(Button.ussClassName);
                    buy.AddToClassList("btn");
                    buy.AddToClassList("primary");
                    buy.AddToClassList("skill-buy");
                    card.Add(buy);
                    break;
                case SkillNodeStatus.TooExpensive:
                    card.Add(UiAssets.Text($"NEED {node.Cost - save.Salvage} MORE SALVAGE", "caption", "skill-why"));
                    break;
                case SkillNodeStatus.NeedsPrerequisite:
                    string needs = string.Join(", ", node.Prerequisites.Where(p => p != null && !save.IsUnlocked(p.Id)).Select(p => p.DisplayName.ToUpperInvariant()));
                    card.Add(UiAssets.Text("NEEDS " + needs, "caption", "skill-why"));
                    break;
            }

            return card;
        }

        private void Unlock(SkillNode node)
        {
            if (!SkillUnlocks.TryUnlock(node))
            {
                return;
            }

            AudioListener ear = UnityEngine.Object.FindAnyObjectByType<AudioListener>();
            HullBreach.Audio.SfxPlayer.PlayOneShot(Resources.Load<AudioClip>("SkillTree/skill_unlock"),
                ear != null ? ear.transform.position : Vector3.zero, category: HullBreach.Audio.AudioCategory.Sfx);
            _flash.text = node.DisplayName.ToUpperInvariant() + " UNLOCKED";
            _flashUntil = Time.unscaledTime + 3f; // the save's Changed event redraws the cards
        }

        /// <summary>Clears the unlock message once it's had its moment. Called from the menu's Update.</summary>
        public void Tick()
        {
            if (_flash.text.Length > 0 && Time.unscaledTime > _flashUntil)
            {
                _flash.text = "";
            }
        }
    }
}
