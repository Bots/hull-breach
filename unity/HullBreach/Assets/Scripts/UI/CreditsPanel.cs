using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// CREDITS on the main menu: the third-party art, sound and fonts the game ships with. The
    /// Gynoid 2000 crew body is CC-BY 4.0, so its title, author, source, licence and what we
    /// changed have to be shown in the game; the rest is credited because it's right to.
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
                new Entry("\"Gynoid 2000 Series\"", "Loves_Art  //  sketchfab.com/Loves_Art", "CC BY 4.0  //  creativecommons.org/licenses/by/4.0",
                    "sketchfab.com/3d-models/gynoid-2000-series-56993f528d7041f9b734c0221f5dffe0\n" +
                    "Changed for Hull Breach: textures resized and repacked, the visor recoloured per crew slot, " +
                    "a slimmer-forearm copy of the mesh for the first-person arms, and the rig rescaled."),
                new Entry("Microsoft Rocketbox animations", "Microsoft  //  github.com/microsoft/Microsoft-Rocketbox", "MIT  //  Copyright (c) Microsoft Corporation",
                    "Idle, walk, run and crouch clips."),
            }),
            ("SHIP AND PROPS", new[]
            {
                new Entry("Poly Haven", "polyhaven.com", "CC0", "Metal textures, lights, pipes, ducts, cables, crew belongings, tools and the items you carry."),
                new Entry("ambientCG", "ambientcg.com", "CC0", "Metal walkway."),
                new Entry("Space Kit", "Kenney  //  kenney.nl", "CC0", null),
                new Entry("Modular Sci-Fi MegaKit", "Quaternius  //  quaternius.com", "CC0", null),
            }),
            ("SOUND", new[]
            {
                new Entry("Interface Sounds, Sci-Fi Sounds", "Kenney  //  kenney.nl", "CC0", null),
                new Entry("OpenGameArt.org", "qubodup, BMacZero, yd, Spring Spring", "CC0", "Doors, lever, metal steps, alarm and the puzzle solve chime."),
            }),
            ("FONTS", new[]
            {
                new Entry("Oswald", "The Oswald Project Authors", "SIL Open Font License 1.1", null),
                new Entry("Roboto Condensed", "Google", "Apache License 2.0", null),
                new Entry("JetBrains Mono", "JetBrains", "SIL Open Font License 1.1", null),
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
