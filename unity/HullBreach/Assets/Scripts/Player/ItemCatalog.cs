using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>Everything a crew member can carry. Values are stored in the networked inventory: append only.</summary>
    public enum ItemId : byte
    {
        None = 0,
        RelayBeacon = 1,
        Crowbar = 2,
        Pistol = 3,
        Rifle = 4,
        Sledgehammer = 5,
        Cutter = 6,
        Flashlight = 7,
        Charge = 8,
    }

    public enum ItemKind
    {
        Melee,      // swing on click, hits what's in front of you
        Gun,        // hitscan, magazine, reload
        Cutter,     // hold to burn: short cone, damage over time
        Light,      // click to toggle
        Throwable,  // click to throw, stacks
        Placeable,  // click to set down (relay beacon)
    }

    public enum AmmoType : byte { None, Pistol, Rifle }

    public sealed class ItemDef
    {
        public ItemId Id;
        public string Name;
        public ItemKind Kind;
        public string Model;          // Resources/Items/<Model>
        public float Damage;
        public float Range;
        public float Interval;        // seconds between uses
        public int MagSize;           // guns: shots per power cell. throwables: max stack
        public AmmoType Ammo;
        public float ReloadTime;
        public float Spread;          // degrees, hip fire
        public float Recoil;          // degrees of view kick
        public float Impulse;         // physics push on hit
        public string FireSound;
        public string ReloadSound;
        public Color Bolt;            // guns: colour of the laser bolt and muzzle glow

        // where it sits in first person: camera space, metres and degrees
        public Vector3 ViewPos;
        public Vector3 ViewEuler;
        public Vector3 AdsPos;        // guns: where it sits when aiming, sights on the eye line

        // where it sits in third person: aim space from the right shoulder
        public Vector3 HoldPos;
        public Vector3 HoldEuler;     // tilt on top of the aim (melee weapons are carried pointing up)
        public bool TwoHanded;

        // held and dropped models are drawn this much bigger than life (1 for all of them since
        // the crew went back to human hands). Grips and ADS scale with it.
        public float Scale = 1f;
    }

    public static class ItemCatalog
    {
        public const int StartingPistolAmmo = 24;
        public const int StartingRifleAmmo = 0;

        private static readonly ItemDef[] Defs = Build();

        public static ItemDef Get(ItemId id) => (int)id < Defs.Length ? Defs[(int)id] : null;

        private static ItemDef[] Build()
        {
            var d = new ItemDef[9];
            d[(int)ItemId.RelayBeacon] = new ItemDef
            {
                Id = ItemId.RelayBeacon, Name = "Relay Beacon", Kind = ItemKind.Placeable, Model = "RelayBeacon",
                Interval = 0.5f, MagSize = 1,
                ViewPos = new Vector3(0.17f, -0.19f, 0.44f), ViewEuler = new Vector3(0f, -15f, 0f),
                HoldPos = new Vector3(-0.05f, -0.22f, 0.32f), TwoHanded = true,
            };
            d[(int)ItemId.Crowbar] = new ItemDef
            {
                Id = ItemId.Crowbar, Name = "Crowbar", Kind = ItemKind.Melee, Model = "Crowbar",
                Damage = 30f, Range = 1.9f, Interval = 0.55f, Impulse = 4f, FireSound = "swing",
                ViewPos = new Vector3(0.2f, -0.17f, 0.4f), ViewEuler = new Vector3(-45f, -14f, 10f),
                HoldPos = new Vector3(0.07f, -0.2f, 0.3f), HoldEuler = new Vector3(-55f, 0f, 0f),
            };
            d[(int)ItemId.Pistol] = new ItemDef
            {
                Id = ItemId.Pistol, Name = "Laser Pistol", Kind = ItemKind.Gun, Model = "Pistol",
                Damage = 22f, Range = 60f, Interval = 0.2f, MagSize = 8, Ammo = AmmoType.Pistol, ReloadTime = 1.25f,
                Spread = 1.2f, Recoil = 2.2f, Impulse = 3f, FireSound = "laser_pistol_shot", ReloadSound = "recharge_pistol", Bolt = new Color(1f, 0.16f, 0.1f),
                ViewPos = new Vector3(0.1f, -0.17f, 0.36f), ViewEuler = Vector3.zero, AdsPos = new Vector3(0f, -0.1f, 0.46f),
                HoldPos = new Vector3(-0.12f, -0.12f, 0.52f), TwoHanded = true,
            };
            d[(int)ItemId.Rifle] = new ItemDef
            {
                Id = ItemId.Rifle, Name = "Laser Rifle", Kind = ItemKind.Gun, Model = "Rifle",
                Damage = 80f, Range = 120f, Interval = 1.1f, MagSize = 5, Ammo = AmmoType.Rifle, ReloadTime = 2.4f,
                Spread = 0.3f, Recoil = 6f, Impulse = 9f, FireSound = "laser_rifle_shot", ReloadSound = "recharge_rifle", Bolt = new Color(0.25f, 0.75f, 1f),
                ViewPos = new Vector3(0.19f, -0.31f, 0.34f), ViewEuler = Vector3.zero, AdsPos = new Vector3(0f, -0.222f, 0.155f),
                HoldPos = new Vector3(-0.1f, -0.06f, 0.34f), TwoHanded = true,
            };
            d[(int)ItemId.Sledgehammer] = new ItemDef
            {
                Id = ItemId.Sledgehammer, Name = "Sledgehammer", Kind = ItemKind.Melee, Model = "Sledgehammer",
                Damage = 70f, Range = 2.1f, Interval = 1.25f, Impulse = 12f, FireSound = "swing",
                ViewPos = new Vector3(0.24f, -0.36f, 0.45f), ViewEuler = new Vector3(-55f, -12f, 8f),
                HoldPos = new Vector3(0f, -0.2f, 0.34f), HoldEuler = new Vector3(-45f, 0f, 40f), TwoHanded = true,
            };
            d[(int)ItemId.Cutter] = new ItemDef
            {
                Id = ItemId.Cutter, Name = "Cutting Torch", Kind = ItemKind.Cutter, Model = "Cutter",
                Damage = 45f, Range = 2.4f, Interval = 0.1f, Impulse = 0f, FireSound = "torch_loop",
                ViewPos = new Vector3(0.2f, -0.15f, 0.42f), ViewEuler = new Vector3(0f, -6f, 0f),
                HoldPos = new Vector3(-0.04f, -0.18f, 0.4f),
            };
            d[(int)ItemId.Flashlight] = new ItemDef
            {
                Id = ItemId.Flashlight, Name = "Flashlight", Kind = ItemKind.Light, Model = "Flashlight",
                Interval = 0.25f, FireSound = "flashlight_click",
                ViewPos = new Vector3(0.21f, -0.14f, 0.48f), ViewEuler = new Vector3(0f, -8f, 0f),
                HoldPos = new Vector3(0.04f, -0.3f, 0.32f),
            };
            d[(int)ItemId.Charge] = new ItemDef
            {
                Id = ItemId.Charge, Name = "Breaching Charge", Kind = ItemKind.Throwable, Model = "Charge",
                Damage = 120f, Range = 6f, Interval = 0.9f, MagSize = 3, Impulse = 20f, FireSound = "pin_pull",
                ViewPos = new Vector3(0.19f, -0.14f, 0.4f), ViewEuler = new Vector3(-60f, -10f, 15f),
                HoldPos = new Vector3(0.02f, -0.25f, 0.3f), HoldEuler = new Vector3(-60f, 0f, 0f),
            };
            return d;
        }

        public static int ReserveCap(AmmoType a) => a == AmmoType.Rifle ? 30 : 64;
    }
}
