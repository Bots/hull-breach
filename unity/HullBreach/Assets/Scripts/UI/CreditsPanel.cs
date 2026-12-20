using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// CREDITS on the main menu: the third-party art, sound and fonts the game ships with. Most
    /// of it is CC0 or MIT and doesn't strictly need a credit; it's credited because it's right to.
    /// Keep in step with Assets/Art/ThirdParty/CREDITS.md and the LICENSE files under Assets/Audio.
    /// </summary>
    public class CreditsPanel
    {
        private readonly struct Entry
        {
            public readonly string Name, By, Licence, Detail;

            public Entry(string name, string by, string licence, string detail)
            {
                Name = name;
                By = by;
                Licence = licence;
                Detail = detail;
            }
        }

        private static readonly (string section, Entry[] entries)[] Sections =
        {
            ("CREW", new[]
            {
                new Entry("Microsoft Rocketbox", "Microsoft  //  github.com/microsoft/Microsoft-Rocketbox", "MIT  //  Copyright (c) Microsoft Corporation",
                    "The crew (Construction_Male_03, Construction_Female_01, Police_Male_02, Military_Female_01) and their idle, walk and run clips."),
                new Entry("Universal Animation Library", "Quaternius  //  quaternius.com", "CC0", "Crouching, falling down, kneeling to revive and hit flinches."),
            }),
            ("SHIP AND PROPS", new[]
            {
                new Entry("Poly Haven", "polyhaven.com", "CC0", "Metal textures, lights, pipes, ducts, cables, crew belongings, tools and the items you carry."),
                new Entry("ambientCG", "ambientcg.com", "CC0", "Metal walkway."),
                new Entry("Pistol", "SINNIK  //  sketchfab.com/sinnik", "CC BY 4.0", "The laser pistol."),
                new Entry("Sci-FI Sniper Rifle", "Matija Švaco  //  sketchfab.com/svacomatija", "CC BY 4.0", "The laser rifle, from a concept by Hakob Patrikya."),
                new Entry("Space Kit", "Kenney  //  kenney.nl", "CC0", null),
                new Entry("Modular Sci-Fi MegaKit", "Quaternius  //  quaternius.com", "CC0", null),
            }),
            ("SOUND", new[]
            {
                new Entry("Interface Sounds, Sci-Fi Sounds", "Kenney  //  kenney.nl", "CC0", "Menu clicks, laser shots and the cell recharge."),
                new Entry("OpenGameArt.org", "qubodup, BMacZero, yd, Spring Spring", "CC0", "Doors, lever, metal steps, alarm and the puzzle solve chime."),
            }),
            ("FONTS", new[]
            {
                new Entry("Oswald", "The Oswald Project Authors", "SIL Open Font License 1.1", null),
                new Entry("Roboto Condensed", "Google", "Apache License 2.0", null),
                new Entry("JetBrains Mono", "JetBrains", "SIL Open Font License 1.1", null),
            }),
            ("SPECIAL THANKS", new[]
            {
                new Entry("Everyone who said the hands looked fine", "You lied to us", "NO LICENSE NEEDED", "We fixed them anyway."),
                new Entry("Botsone Industries", "Built to hold", "ALL RIGHTS RESERVED, ALLEGEDLY", "For leaving all this stuff lying around."),
            }),
        };

        public VisualElement Root { get; }

        public CreditsPanel(Action onBack)
        {
            Root = UiAssets.Box("settings", "credits");
            Root.Add(UiAssets.Text("HULL BREACH", "kicker"));
            Root.Add(UiAssets.Text("CREDITS", "settings-title", "display"));

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("settings-scroll");
            Root.Add(scroll);
            foreach ((string section, Entry[] entries) in Sections)
            {
                scroll.Add(UiAssets.Text(section, "kicker", "set-header"));
                foreach (Entry e in entries)
                {
                    var row = UiAssets.Box("credit");
                    var head = UiAssets.Box("credit-head");
                    head.Add(UiAssets.Text(e.Name, "set-name"));
                    head.Add(UiAssets.Text(e.Licence, "credit-licence"));
                    row.Add(head);
                    row.Add(UiAssets.Text(e.By, "caption", "credit-by"));
                    if (e.Detail != null)
                    {
                        Label d = UiAssets.Text(e.Detail, "caption", "credit-detail");
                        d.style.whiteSpace = WhiteSpace.Normal;
                        row.Add(d);
                    }

                    scroll.Add(row);
                }
            }

            var footer = UiAssets.Box("settings-footer");
            var back = new Button(onBack) { text = "BACK" };
            back.RemoveFromClassList(Button.ussClassName);
            back.AddToClassList("btn");
            footer.Add(back);
            footer.Add(UiAssets.Text($"HULL BREACH  //  BUILD {Application.version}", "caption"));
            Root.Add(footer);
        }
    }
}
