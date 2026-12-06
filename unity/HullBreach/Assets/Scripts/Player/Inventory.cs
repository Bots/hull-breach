using Fusion;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 1.4. Fixed 4-slot inventory. The only item the
    /// MVP actually needs is the relay beacon (Phase 3's RelayBeacon),
    /// but slots hold a generic <see cref="ItemId"/> rather than a
    /// hardcoded beacon flag so later items slot in without reshaping
    /// this component.
    ///
    /// State lives on the state authority (server/host, or the local
    /// peer itself in Shared mode); clients request changes via Rpc
    /// rather than writing slots directly, since [Networked] properties
    /// are only writable from the authority side.
    /// </summary>
    public enum ItemId : byte
    {
        None = 0,
        RelayBeacon = 1,
    }

    [RequireComponent(typeof(NetworkObject))]
    public class Inventory : NetworkBehaviour
    {
        public const int SlotCount = 4;

        [Networked, Capacity(SlotCount)]
        public NetworkArray<ItemId> Slots => default;

        /// <summary>Raised locally (on every peer, including proxies) whenever any slot changes, so UI can refresh. Fired from Render, not FixedUpdateNetwork.</summary>
        public System.Action SlotsChanged;

        private NetworkArray<ItemId> _lastRendered;

        public override void Render()
        {
            bool changed = false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_lastRendered.Length == 0 || _lastRendered[i] != Slots[i])
                {
                    changed = true;
                    break;
                }
            }

            if (changed)
            {
                _lastRendered = Slots;
                SlotsChanged?.Invoke();
            }
        }

        public override void Spawned()
        {
            // MVP has no pickup/crafting flow for the relay beacon yet
            // (that's later scope) -- give every player one at spawn so
            // Phase 3.6/3.7 is actually testable now. Written directly
            // rather than via Rpc_RequestAdd since this is the
            // authority initializing its own networked state at spawn
            // time, not a client asking permission.
            if (HasStateAuthority && Slots[0] == ItemId.None)
            {
                Slots.Set(0, ItemId.RelayBeacon);
            }
        }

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

        public bool Contains(ItemId item)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == item)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Client-callable: ask the authority to add an item (e.g. after picking up a world object). No-ops server-side if full.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void Rpc_RequestAdd(ItemId item)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == ItemId.None)
                {
                    Slots.Set(i, item);
                    return;
                }
            }

            Debug.Log($"[Inventory] {Object.InputAuthority}: no free slot for {item}, request dropped.");
        }

        /// <summary>Client-callable: ask the authority to remove one instance of an item (drop/use/consume).</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void Rpc_RequestRemove(ItemId item)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i] == item)
                {
                    Slots.Set(i, ItemId.None);
                    return;
                }
            }
        }
    }
}
