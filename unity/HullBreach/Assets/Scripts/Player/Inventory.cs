using Fusion;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// Six-slot hotbar (keys 1-6). Each slot holds an <see cref="ItemId"/> plus a count: rounds in
    /// the magazine for guns, how many for stackable throwables, 1 otherwise. Loose ammo lives in
    /// per-calibre reserves. One slot is selected (the thing in your hands).
    ///
    /// State lives on the state authority (the owning peer itself in Shared mode). Clients that are
    /// not the authority ask through the Rpc_ methods, since [Networked] state is only writable there.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class Inventory : NetworkBehaviour
    {
        public const int SlotCount = 6;

        [Networked, Capacity(SlotCount)]
        public NetworkArray<ItemId> Slots => default;

        [Networked, Capacity(SlotCount)]
        public NetworkArray<byte> Counts => default;

        [Networked] public int Selected { get; set; }
        [Networked] public int PistolReserve { get; set; }
        [Networked] public int RifleReserve { get; set; }

        /// <summary>Raised locally (on every peer) whenever slots, counts, selection or ammo change, so UI can refresh. Fired from Render.</summary>
        public System.Action SlotsChanged;

        private int _lastHash;

        public ItemId Held => Slots[Mathf.Clamp(Selected, 0, SlotCount - 1)];
        public int HeldCount => Counts[Mathf.Clamp(Selected, 0, SlotCount - 1)];

        public override void Spawned()
        {
            // Everyone boards with a crowbar, the service pistol, a flashlight and one relay beacon.
            // Everything else is found on the ship.
            if (HasStateAuthority && Slots[0] == ItemId.None)
            {
                Put(0, ItemId.Crowbar, 1);
                Put(1, ItemId.Pistol, (byte)ItemCatalog.Get(ItemId.Pistol).MagSize);
                Put(2, ItemId.Flashlight, 1);
                Put(3, ItemId.RelayBeacon, 1);
                // Beacon Rack (skill tree) boards you with extra beacons. Beacons don't stack, so
                // they take the next free slots. Read from the owner's own save, which works
                // because in Shared mode the owner is the state authority of its own avatar.
                int extra = Mathf.Clamp(HullBreach.SkillTree.SkillEffects.ExtraBeacons, 0, SlotCount - 4);
                for (int i = 0; i < extra; i++)
                {
                    Put(4 + i, ItemId.RelayBeacon, 1);
                }
                PistolReserve = ItemCatalog.StartingPistolAmmo;
                RifleReserve = ItemCatalog.StartingRifleAmmo;
                Selected = 0;
            }
        }

        public override void Render()
        {
            int h = Selected * 31 + PistolReserve * 131 + RifleReserve * 1031;
            for (int i = 0; i < SlotCount; i++)
            {
                h = h * 17 + (int)Slots[i] * 7 + Counts[i];
            }

            if (h != _lastHash)
            {
                _lastHash = h;
                SlotsChanged?.Invoke();
            }
        }

        private void Put(int slot, ItemId item, byte count)
        {
            Slots.Set(slot, item);
            Counts.Set(slot, count);
        }

        public int Reserve(AmmoType a) => a == AmmoType.Pistol ? PistolReserve : a == AmmoType.Rifle ? RifleReserve : 0;

        public void SetReserve(AmmoType a, int value)
        {
            value = Mathf.Clamp(value, 0, ItemCatalog.ReserveCap(a));
            if (a == AmmoType.Pistol) PistolReserve = value;
            else if (a == AmmoType.Rifle) RifleReserve = value;
        }

        public void SetCount(int slot, int count) => Counts.Set(slot, (byte)Mathf.Clamp(count, 0, 255));

        /// <summary>True if there is room for at least one more item.</summary>
        public bool HasFreeSlot()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == ItemId.None)
                {
                    return true;
                }
            }
            return false;
        }

        public bool Contains(ItemId item) => IndexOf(item) >= 0;

        public int IndexOf(ItemId item)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == item)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>Whether picking this up would do anything (a free slot, or a stack or ammo with room).</summary>
        public bool CanTake(ItemId item)
        {
            ItemDef def = ItemCatalog.Get(item);
            int at = IndexOf(item);
            if (def != null && at >= 0)
            {
                if (def.Kind == ItemKind.Throwable) return Counts[at] < def.MagSize;
                if (def.Kind == ItemKind.Gun) return Reserve(def.Ammo) < ItemCatalog.ReserveCap(def.Ammo);
            }

            return HasFreeSlot();
        }

        /// <summary>Authority side. A second gun of a kind you carry becomes ammo; throwables stack.</summary>
        public bool Add(ItemId item, int amount = 1)
        {
            ItemDef def = ItemCatalog.Get(item);
            int at = IndexOf(item);
            if (def != null && at >= 0 && def.Kind == ItemKind.Throwable)
            {
                if (Counts[at] >= def.MagSize) return false;
                SetCount(at, Mathf.Min(def.MagSize, Counts[at] + amount));
                return true;
            }

            if (def != null && at >= 0 && def.Kind == ItemKind.Gun)
            {
                if (Reserve(def.Ammo) >= ItemCatalog.ReserveCap(def.Ammo)) return false;
                SetReserve(def.Ammo, Reserve(def.Ammo) + def.MagSize);
                return true;
            }

            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == ItemId.None)
                {
                    int count = def == null ? 1 : def.Kind == ItemKind.Gun ? def.MagSize : def.Kind == ItemKind.Throwable ? Mathf.Min(amount, def.MagSize) : 1;
                    Put(i, item, (byte)count);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Authority side: empty a slot.</summary>
        public void RemoveAt(int slot)
        {
            Put(slot, ItemId.None, 0);
        }

        /// <summary>Client-callable: ask the authority to add an item (e.g. after picking up a world object). No-ops server-side if full.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void Rpc_RequestAdd(ItemId item)
        {
            if (!Add(item))
            {
                Debug.Log($"[Inventory] {Object.InputAuthority}: no room for {item}, request dropped.");
            }
        }

        /// <summary>Client-callable: ask the authority to remove one instance of an item (drop/use/consume).</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void Rpc_RequestRemove(ItemId item)
        {
            int at = IndexOf(item);
            if (at < 0)
            {
                return;
            }

            ItemDef def = ItemCatalog.Get(item);
            if (def != null && def.Kind == ItemKind.Throwable && Counts[at] > 1)
            {
                SetCount(at, Counts[at] - 1);
            }
            else
            {
                RemoveAt(at);
            }
        }
    }
}
