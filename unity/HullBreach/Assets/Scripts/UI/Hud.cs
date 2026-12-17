using HullBreach.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The in-dive overlay: crosshair, the six-slot hotbar, ammo for the held gun (with a reload
    /// bar), and an optional FPS counter. Made for the local player by FirstPersonView.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        private Inventory _inv;
        private PlayerWeapons _weapons;
        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private Label _prompt;
        private UIDocument _doc;
        private VisualElement _root, _cross, _ammoBox, _reloadFill;
        private readonly VisualElement[] _slots = new VisualElement[Inventory.SlotCount];
        private readonly Label[] _slotNames = new Label[Inventory.SlotCount];
        private readonly Label[] _slotCounts = new Label[Inventory.SlotCount];
        private readonly VisualElement[] _ticks = new VisualElement[4];
        private Label _mag, _reserve, _itemName, _fps;
        private float _spread, _fpsTimer;
        private int _fpsFrames, _lastShots;

        public static Hud Create(GameObject player)
        {
            var go = new GameObject("Hud");
            DontDestroyOnLoad(go);
            var hud = go.AddComponent<Hud>();
            hud._inv = player.GetComponent<Inventory>();
            hud._weapons = player.GetComponent<PlayerWeapons>();
            hud._controller = player.GetComponent<PlayerController>();
            hud._interactor = player.GetComponent<PlayerInteractor>();
            return hud;
        }

        private void Start()
        {
            _doc = UiAssets.Document("Hud", 100, out _root, transform);
            _root.AddToClassList("overlay");
            _root.pickingMode = PickingMode.Ignore;

            _cross = UiAssets.Box("crosshair");
            _cross.Add(UiAssets.Box("cross-dot"));
            string[] sides = { "up", "down", "left", "right" };
            for (int i = 0; i < 4; i++)
            {
                _ticks[i] = UiAssets.Box("cross-tick", "cross-" + sides[i]);
                _cross.Add(_ticks[i]);
            }

            _root.Add(_cross);
            _prompt = UiAssets.Text("", "prompt", "bold");
            _root.Add(_prompt);

            var bar = UiAssets.Box("hotbar");
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                var slot = UiAssets.Box("hot-slot");
                slot.Add(UiAssets.Text((i + 1).ToString(), "hot-num"));
                _slotNames[i] = UiAssets.Text("", "hot-name");
                _slotCounts[i] = UiAssets.Text("", "hot-count");
                slot.Add(_slotNames[i]);
                slot.Add(_slotCounts[i]);
                bar.Add(slot);
                _slots[i] = slot;
            }

            _root.Add(bar);

            _ammoBox = UiAssets.Box("ammo");
            _itemName = UiAssets.Text("", "kicker", "ammo-name");
            var nums = UiAssets.Box("ammo-row");
            _mag = UiAssets.Text("", "ammo-mag", "display");
            _reserve = UiAssets.Text("", "ammo-reserve", "mono");
            nums.Add(_mag);
            nums.Add(_reserve);
            var reload = UiAssets.Box("reload-bar");
            _reloadFill = UiAssets.Box("reload-fill");
            reload.Add(_reloadFill);
            _ammoBox.Add(_itemName);
            _ammoBox.Add(nums);
            _ammoBox.Add(reload);
            _root.Add(_ammoBox);

            _fps = UiAssets.Text("", "caption", "fps");
            _root.Add(_fps);

            if (_inv != null)
            {
                _inv.SlotsChanged += Refresh;
            }

            if (_interactor != null)
            {
                _interactor.PromptChanged += OnPrompt;
                OnPrompt(_interactor.CurrentTarget?.GetInteractPrompt());
            }

            Refresh();
        }

        private void OnDestroy()
        {
            if (_inv != null)
            {
                _inv.SlotsChanged -= Refresh;
            }

            if (_interactor != null)
            {
                _interactor.PromptChanged -= OnPrompt;
            }
        }

        private void OnPrompt(string text)
        {
            if (_prompt == null) return;
            _prompt.text = string.IsNullOrEmpty(text) ? "" : "E    " + text.ToUpperInvariant();
            _prompt.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void Refresh()
        {
            if (_root == null || _inv == null || _inv.Object == null || !_inv.Object.IsValid)
            {
                return;
            }

            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                ItemDef d = ItemCatalog.Get(_inv.Slots[i]);
                _slotNames[i].text = d != null ? d.Name.ToUpperInvariant() : "";
                int c = _inv.Counts[i];
                _slotCounts[i].text = d == null ? "" : d.Kind == ItemKind.Gun ? c.ToString() : d.Kind == ItemKind.Throwable ? "x" + c : "";
                _slots[i].EnableInClassList("empty", d == null);
                _slots[i].EnableInClassList("on", i == _inv.Selected && d != null);
            }

            ItemDef held = ItemCatalog.Get(_inv.Held);
            bool gun = held != null && held.Kind == ItemKind.Gun;
            _ammoBox.style.display = held != null ? DisplayStyle.Flex : DisplayStyle.None;
            _itemName.text = held != null ? held.Name.ToUpperInvariant() : "";
            _mag.text = gun ? _inv.HeldCount.ToString() : held != null && held.Kind == ItemKind.Throwable ? "x" + _inv.HeldCount : "";
            _reserve.text = gun ? "/ " + _inv.Reserve(held.Ammo) : "";
            _mag.EnableInClassList("low", gun && _inv.HeldCount <= Mathf.Max(1, held.MagSize / 4));
        }

        private void Update()
        {
            if (_root == null)
            {
                return;
            }

            bool alive = _inv != null && _inv.Object != null && _inv.Object.IsValid;
            _root.style.display = alive && !PauseMenu.IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!alive)
            {
                return;
            }

            // crosshair opens up when you move and when you shoot, closes when you aim
            float dt = Time.deltaTime;
            float move = _controller != null ? (_controller.IsSprinting ? 1f : 0.35f) : 0f;
            Vector3 v = _controller != null && _controller.TryGetComponent(out CharacterController cc) ? cc.velocity : Vector3.zero;
            float target = Mathf.Clamp01(new Vector2(v.x, v.z).magnitude / 6f) * move * 18f;
            if (_weapons != null && _weapons.ShotCount != _lastShots)
            {
                _lastShots = _weapons.ShotCount;
                _spread += 14f;
            }

            _spread = Mathf.Lerp(_spread, target, 1f - Mathf.Exp(-dt * 9f));
            float gap = 7f + _spread;
            _ticks[0].style.translate = new Translate(0, -gap);
            _ticks[1].style.translate = new Translate(0, gap);
            _ticks[2].style.translate = new Translate(-gap, 0);
            _ticks[3].style.translate = new Translate(gap, 0);
            bool aiming = _weapons != null && _weapons.Aiming;
            _cross.style.display = GameSettings.Crosshair ? DisplayStyle.Flex : DisplayStyle.None;
            _cross.style.opacity = aiming ? 0f : 1f;

            float reload = _weapons != null ? _weapons.ReloadProgress : 0f;
            _reloadFill.parent.style.opacity = _weapons != null && _weapons.Reloading ? 1f : 0f;
            _reloadFill.style.width = Length.Percent(reload * 100f);

            _fps.style.display = GameSettings.ShowFps ? DisplayStyle.Flex : DisplayStyle.None;
            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.5f)
            {
                _fps.text = Mathf.RoundToInt(_fpsFrames / _fpsTimer) + " FPS";
                _fpsFrames = 0;
                _fpsTimer = 0f;
            }
        }
    }
}
