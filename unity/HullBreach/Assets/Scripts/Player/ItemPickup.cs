using Fusion;
using HullBreach.Audio;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// Something lying on the ship you can take with E: a weapon, a tool, a charge or a box of
    /// power cells. Spawned by <see cref="PickupSpawner"/> on the master client, which owns it. Taking it
    /// asks the owner, the first request wins, and the winner's own inventory adds it.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class ItemPickup : NetworkBehaviour, IInteractable
    {
        [Networked] public ItemId Item { get; set; }
        [Networked] public AmmoType Ammo { get; set; }
        [Networked] public int Amount { get; set; }
        [Networked] public NetworkBool Taken { get; set; }

        private GameObject _model;
        private ItemId _shown = (ItemId)255;
        private AmmoType _shownAmmo;
        private bool _asked;

        public override void Render()
        {
            if (Item != _shown || Ammo != _shownAmmo)
            {
                _shown = Item;
                _shownAmmo = Ammo;
                Show();
            }

            if (_model != null && _model.activeSelf == Taken)
            {
                _model.SetActive(!Taken);
                var col = GetComponent<Collider>();
                if (col != null) col.enabled = !Taken;
            }
        }

        private void Show()
        {
            if (_model != null)
            {
                Destroy(_model);
            }

            string name = Item != ItemId.None ? ItemCatalog.Get(Item)?.Model : "AmmoBox";
            GameObject prefab = name != null ? Resources.Load<GameObject>("Items/" + name) : null;
            if (prefab == null)
            {
                return;
            }

            _model = Instantiate(prefab, transform);
            foreach (Transform t in _model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name is "GripL" or "Muzzle" or "Flash" or "Beam" or "Flame")
                {
                    t.gameObject.SetActive(false);
                }
            }

            // lying on its side on the deck, resting on the spot
            _model.transform.localRotation = Item == ItemId.None ? Quaternion.identity : Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 30f, 0f);
            _model.transform.localPosition = Vector3.zero;
            _model.transform.localScale *= Item != ItemId.None ? ItemCatalog.Get(Item).Scale : 1f;
            var b = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in _model.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) b = r.bounds; else b.Encapsulate(r.bounds);
                any = true;
            }

            if (any)
            {
                _model.transform.position += Vector3.up * (transform.position.y - b.min.y + 0.005f);
            }

            // interaction ray needs something to hit
            if (!TryGetComponent(out BoxCollider col)) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = transform.InverseTransformPoint(any ? b.center + Vector3.up * (transform.position.y - b.min.y) : transform.position + Vector3.up * 0.1f);
            col.size = any ? Vector3.Max(b.size, Vector3.one * 0.2f) : Vector3.one * 0.3f;
        }

        public string GetInteractPrompt()
        {
            if (Item == ItemId.None)
            {
                return $"Take {(Ammo == AmmoType.Rifle ? "rifle" : "pistol")} cells ({Amount})";
            }

            return "Take " + ItemCatalog.Get(Item)?.Name;
        }

        public bool CanInteract()
        {
            if (Taken || _asked)
            {
                return false;
            }

            Inventory inv = PlayerController.Local != null ? PlayerController.Local.GetComponent<Inventory>() : null;
            if (inv == null)
            {
                return false;
            }

            return Item == ItemId.None ? inv.Reserve(Ammo) < ItemCatalog.ReserveCap(Ammo) : inv.CanTake(Item);
        }

        public void Interact(PlayerInteractor interactor)
        {
            _asked = true;
            Invoke(nameof(Unask), 1f);
            Rpc_RequestTake(Runner.LocalPlayer);
        }

        private void Unask() => _asked = false;

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void Rpc_RequestTake(PlayerRef who)
        {
            if (Taken)
            {
                return;
            }

            Taken = true;
            Rpc_Granted(who, Item, Ammo, Amount);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void Rpc_Granted(PlayerRef who, ItemId item, AmmoType ammo, int amount)
        {
            SfxPlayer.PlayOneShot(ItemEffects.Clip("pickup"), transform.position, 0.8f, AudioCategory.Sfx, 0.05f, 1.5f, 12f);
            if (who != Runner.LocalPlayer || PlayerController.Local == null)
            {
                return;
            }

            // the taker owns their inventory, so they add it themselves
            Inventory inv = PlayerController.Local.GetComponent<Inventory>();
            if (item == ItemId.None)
            {
                inv.SetReserve(ammo, inv.Reserve(ammo) + amount);
            }
            else
            {
                inv.Add(item, Mathf.Max(1, amount));
            }
        }
    }
}
