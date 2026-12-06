using Fusion;
using HullBreach.Gameplay;
using HullBreach.Networking;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 3.6 (the input half). Reads the UseItem button --
    /// if the local player's Inventory has a relay beacon, consumes it
    /// and spawns a RelayBeacon in front of them. Lives on the player
    /// prefab alongside PlayerController/Inventory.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(Inventory))]
    public class PlayerItemUser : NetworkBehaviour
    {
        [SerializeField] private NetworkObject _relayBeaconPrefab;
        [SerializeField] private float _placeDistance = 1.5f;

        private Inventory _inventory;
        private NetworkButtons _previousButtons;

        private void Awake()
        {
            _inventory = GetComponent<Inventory>();
        }

        public override void FixedUpdateNetwork()
        {
            if (!GetInput(out NetworkInputData input))
            {
                return;
            }

            bool pressedThisTick = input.Buttons.IsSet(InputButton.UseItem) && !_previousButtons.IsSet(InputButton.UseItem);
            _previousButtons = input.Buttons;

            if (!pressedThisTick || !HasStateAuthority)
            {
                return;
            }

            if (!_inventory.Contains(ItemId.RelayBeacon) || _relayBeaconPrefab == null)
            {
                return;
            }

            _inventory.Rpc_RequestRemove(ItemId.RelayBeacon);

            Vector3 placePos = transform.position + transform.forward * _placeDistance;
            Runner.Spawn(_relayBeaconPrefab, placePos, Quaternion.identity);
        }
    }
}
