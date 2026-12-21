using HullBreach.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The in-dive overlay: crosshair and hit marker, the six-slot hotbar, ammo for the held gun
    /// (with a reload bar), suit integrity (health), the downed screen and revive progress, and an
    /// optional FPS counter. Taking hits flashes a red vignette and low health greys the picture
    /// and starts a heartbeat, both through a post-processing volume of its own. Made for the
    /// local player by FirstPersonView. The skill tree's abilities and scans are drawn by
    /// <see cref="SkillHud"/> into the same overlay.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        private Inventory _inv;
        private PlayerWeapons _weapons;
        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private Label _prompt;
        private UIDocument _doc;
        private VisualElement _root, _cross, _ammoBox, _reloadFill, _scope, _scopeLens;
        private readonly VisualElement[] _slots = new VisualElement[Inventory.SlotCount];
        private readonly Label[] _slotNames = new Label[Inventory.SlotCount];
        private readonly Label[] _slotCounts = new Label[Inventory.SlotCount];
        private readonly VisualElement[] _ticks = new VisualElement[4];
        private Label _mag, _reserve, _itemName, _fps;
        private PlayerHealth _health;
        private PlayerSkills _skills;
        private SkillHud _skillHud;
        private Camera _cam;
        private VisualElement _healthBox, _healthFill, _healthLag, _hitMarker, _downed, _reviveBar, _reviveFill;
        private Label _downedHint;
        private VisualElement _pa;
        private Label _paLine;
        private AudioSource _paAudio;
        private float _paNext = 40f, _paHide;
        private bool _wasDown;
        private Label _healthNum;
        private float _hitShow, _hurt, _lag = 1f;
        private bool _kill;
        private AudioSource _heart;
        private UnityEngine.Rendering.Volume _volume;
        private UnityEngine.Rendering.HighDefinition.Vignette _vignette;
        private UnityEngine.Rendering.HighDefinition.ColorAdjustments _color;
        private float _spread, _fpsTimer;
        private int _fpsFrames, _lastShots;

        /// <summary>
        /// The rifle scope picture: black bars either side of a square lens with a ring, fine
        /// cross hairs and a red dot. Shown while FirstPersonView.Scope is up.
        /// </summary>
        private void BuildScope()
        {
            _scope = new VisualElement { pickingMode = PickingMode.Ignore };
            _scope.style.position = Position.Absolute;
            _scope.style.left = 0; _scope.style.right = 0; _scope.style.top = 0; _scope.style.bottom = 0;
            _scope.style.flexDirection = FlexDirection.Row;
            _scope.style.display = DisplayStyle.None;
            VisualElement Bar()
            {
                var b = new VisualElement { pickingMode = PickingMode.Ignore };
                b.style.flexGrow = 1;
                b.style.backgroundColor = Color.black;
                return b;
            }

            _scopeLens = new VisualElement { pickingMode = PickingMode.Ignore };
            _scopeLens.style.flexShrink = 0;
            _scopeLens.style.backgroundImage = ScopeTexture();
            _scope.Add(Bar());
            _scope.Add(_scopeLens);
            _scope.Add(Bar());
            _root.Add(_scope);
        }

        private void UpdateScope()
        {
            float s = HullBreach.Player.FirstPersonView.Scope;
            bool on = s > 0.5f;
            _scope.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on)
            {
                float h = _root.resolvedStyle.height;
                if (!float.IsNaN(h) && h > 0f) _scopeLens.style.width = h;
                _scope.style.opacity = Mathf.InverseLerp(0.5f, 1f, s);
            }
        }

        private static Texture2D _scopeTex;

        private static Texture2D ScopeTexture()
        {
            if (_scopeTex != null) return _scopeTex;
            const int n = 512;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float px1 = 2f / n; // one texel in uv
                    // outside the lens: black, with a soft dark ring just inside the edge
                    float a = Mathf.Clamp01((r - 0.9f) / 0.06f);
                    Color c = new Color(0f, 0f, 0f, Mathf.Max(a, Mathf.Clamp01((r - 0.75f) / 0.15f) * 0.45f));
                    // cross hairs: thick posts toward the edge, fine lines near the middle, a gap at the centre
                    float ax = Mathf.Abs(u), ay = Mathf.Abs(v);
                    float thick = Mathf.Max(ax, ay) > 0.45f ? 4f : 1f;
                    bool line = (ax < px1 * thick && ay > 0.035f) || (ay < px1 * thick && ax > 0.035f);
                    if (line && r < 0.92f) c = new Color(0.02f, 0.02f, 0.02f, 0.95f);
                    // small marks every 0.1 along the lines
                    if (r < 0.45f && ((ax < px1 * 6f && Mathf.Repeat(ay + 0.05f, 0.1f) < px1 * 1.5f) || (ay < px1 * 6f && Mathf.Repeat(ax + 0.05f, 0.1f) < px1 * 1.5f)) && Mathf.Max(ax, ay) > 0.06f)
                        c = new Color(0.02f, 0.02f, 0.02f, 0.9f);
                    if (r < 0.012f) c = new Color(1f, 0.15f, 0.1f, 1f);
                    px[y * n + x] = c;
                }
            }

            t.SetPixels32(px);
            t.Apply(false, true);
            return _scopeTex = t;
        }

        public static Hud Create(GameObject player)
        {
            var go = new GameObject("Hud");
            DontDestroyOnLoad(go);
            var hud = go.AddComponent<Hud>();
            hud._inv = player.GetComponent<Inventory>();
            hud._weapons = player.GetComponent<PlayerWeapons>();
            hud._controller = player.GetComponent<PlayerController>();
            hud._interactor = player.GetComponent<PlayerInteractor>();
            hud._health = player.GetComponent<PlayerHealth>();
            hud._skills = player.GetComponent<PlayerSkills>();
            return hud;
        }

        private void Start()
        {
            _doc = UiAssets.Document("Hud", 100, out _root, transform);
            _root.AddToClassList("overlay");
            _root.pickingMode = PickingMode.Ignore;
            BuildScope();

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

            // suit integrity, bottom left
            _healthBox = UiAssets.Box("health");
            var hrow = UiAssets.Box("health-row");
            hrow.Add(UiAssets.Text("SUIT", "kicker", "health-label"));
            _healthNum = UiAssets.Text("100", "health-num", "display");
            hrow.Add(_healthNum);
            _healthBox.Add(hrow);
            var hbar = UiAssets.Box("health-bar");
            _healthLag = UiAssets.Box("health-lag");
            _healthFill = UiAssets.Box("health-fill");
            hbar.Add(_healthLag);
            hbar.Add(_healthFill);
            _healthBox.Add(hbar);
            _root.Add(_healthBox);

            // hit marker: four short diagonal ticks round the crosshair
            _hitMarker = UiAssets.Box("hitmarker");
            for (int i = 0; i < 4; i++)
            {
                var tick = UiAssets.Box("hit-tick");
                float a = 45f + 90f * i;
                tick.style.rotate = new Rotate(a);
                tick.style.translate = new Translate(Mathf.Cos(a * Mathf.Deg2Rad) * 13f - 6f, Mathf.Sin(a * Mathf.Deg2Rad) * 13f - 1f);
                _hitMarker.Add(tick);
            }

            _root.Add(_hitMarker);

            _downed = UiAssets.Box("downed");
            _downed.Add(UiAssets.Text("YOU'RE DOWN", "downed-title", "display"));
            _downedHint = UiAssets.Text(Quips.Downed[0], "downed-hint");
            _downed.Add(_downedHint);
            _root.Add(_downed);

            _reviveBar = UiAssets.Box("revive-bar");
            _reviveFill = UiAssets.Box("revive-fill");
            _reviveBar.Add(_reviveFill);
            _root.Add(_reviveBar);

            // the Botsone PA: a chime and a line of company nonsense every couple of minutes
            _pa = UiAssets.Box("pa");
            _pa.Add(UiAssets.Text("BOTSONE PA", "kicker", "pa-label"));
            _paLine = UiAssets.Text("", "pa-line");
            _pa.Add(_paLine);
            _root.Add(_pa);

            if (_skills != null)
            {
                _skillHud = new SkillHud(_root, _skills);
            }

            PlayerWeapons.HitConfirmed += OnHitConfirmed;
            PlayerHealth.LocalHit += OnHurt;
            BuildVolume();
            _heart = gameObject.AddComponent<AudioSource>();
            _heart.clip = ItemEffects.Clip("heartbeat");
            _heart.loop = true;
            _heart.spatialBlend = 0f;
            _heart.volume = 0f;
            _paAudio = gameObject.AddComponent<AudioSource>();
            _paAudio.clip = ItemEffects.Clip("pa_chime");
            _paAudio.spatialBlend = 0f;
            _paAudio.volume = 0.55f;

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

            PlayerWeapons.HitConfirmed -= OnHitConfirmed;
            PlayerHealth.LocalHit -= OnHurt;
            if (_volume != null)
            {
                Destroy(_volume.profile);
                Destroy(_volume.gameObject);
            }
        }

        private void OnHitConfirmed(bool kill)
        {
            _hitShow = 1f;
            _kill = kill;
            ItemEffects.Sound("flashlight_click", Camera.main != null ? Camera.main.transform.position : transform.position, kill ? 0.9f : 0.5f, 5f);
        }

        private void OnHurt(float amount, Vector3 from) => _hurt = 1f;

        private void BuildVolume()
        {
            var go = new GameObject("HudVolume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<UnityEngine.Rendering.Volume>();
            _volume.isGlobal = true;
            _volume.priority = 1001f;
            _volume.profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            _vignette = _volume.profile.Add<UnityEngine.Rendering.HighDefinition.Vignette>(true);
            _vignette.color.Override(new Color(0.55f, 0.02f, 0.01f));
            _vignette.intensity.Override(0f);
            _vignette.smoothness.Override(0.9f);
            _vignette.roundness.Override(0.7f);
            _color = _volume.profile.Add<UnityEngine.Rendering.HighDefinition.ColorAdjustments>(true);
            _color.saturation.Override(0f);
        }

        private void UpdateHealth(float dt)
        {
            if (_health == null || _health.Object == null || !_health.Object.IsValid)
            {
                _healthBox.style.display = DisplayStyle.None;
                return;
            }

            float f = Mathf.Clamp01(_health.Fraction);
            bool down = _health.Downed;
            bool low = f < 0.35f && !down;
            _healthBox.style.display = DisplayStyle.Flex;
            _healthNum.text = Mathf.CeilToInt(_health.Health).ToString();
            _healthFill.style.width = Length.Percent(f * 100f);
            _lag = f > _lag ? f : Mathf.MoveTowards(_lag, f, dt * 0.35f);
            _healthLag.style.width = Length.Percent(_lag * 100f);
            _healthBox.EnableInClassList("low", low || down);

            _downed.style.display = down ? DisplayStyle.Flex : DisplayStyle.None;
            if (down && !_wasDown) _downedHint.text = Quips.Pick(Quips.Downed); // a fresh line each time you hit the deck
            _wasDown = down;
            float revive = PlayerHealth.LocalReviveProgress;
            _reviveBar.style.display = revive > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            _reviveFill.style.width = Length.Percent(revive * 100f);

            _hitShow = Mathf.MoveTowards(_hitShow, 0f, dt * 5f);
            _hitMarker.style.opacity = _hitShow;
            _hitMarker.EnableInClassList("kill", _kill);

            // red at the edges when hit, a slow pulse when low, the colour draining when down
            _hurt = Mathf.MoveTowards(_hurt, 0f, dt * 1.6f);
            float pulse = low ? (0.3f + 0.12f * Mathf.Sin(Time.time * Mathf.PI * 2f)) * (1f - f / 0.35f) + 0.25f : 0f;
            if (_vignette != null)
            {
                _vignette.intensity.value = Mathf.Clamp01(Mathf.Max(_hurt * 0.7f, pulse, down ? 0.5f : 0f));
                _color.saturation.value = down ? -35f : // greyed out, but not so far the blood stops being red
                     low ? Mathf.Lerp(-55f, 0f, f / 0.35f) : 0f;
            }

            if (_heart != null)
            {
                float want = (low || down) && !PauseMenu.IsOpen ? 0.6f * HullBreach.Audio.AudioVolumes.Get(HullBreach.Audio.AudioCategory.Sfx) : 0f;
                _heart.volume = Mathf.MoveTowards(_heart.volume, want, dt);
                if (_heart.volume > 0f && !_heart.isPlaying) _heart.Play();
                if (_heart.volume <= 0f && _heart.isPlaying) _heart.Stop();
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

        private void UpdatePa(float dt)
        {
            _paNext -= dt;
            _paHide -= dt;
            if (_paNext <= 0f)
            {
                _paNext = Random.Range(90f, 150f);
                _paHide = 7f;
                _paLine.text = Quips.Pick(Quips.Pa);
                if (_paAudio.clip != null) _paAudio.Play();
            }

            _pa.EnableInClassList("on", _paHide > 0f);
        }

        private void Update()
        {
            if (_root == null)
            {
                return;
            }

            bool alive = _inv != null && _inv.Object != null && _inv.Object.IsValid;
            _root.style.display = alive && !PauseMenu.IsOpen && !EndScreen.IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!alive)
            {
                return;
            }

            // crosshair opens up when you move and when you shoot, closes when you aim
            float dt = Time.deltaTime;
            UpdatePa(dt);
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
            UpdateScope();

            float reload = _weapons != null ? _weapons.ReloadProgress : 0f;
            _reloadFill.parent.style.opacity = _weapons != null && _weapons.Reloading ? 1f : 0f;
            _reloadFill.style.width = Length.Percent(reload * 100f);

            UpdateHealth(dt);
            if (_skillHud != null)
            {
                if (_cam == null && _controller != null && _controller.CameraPivot != null)
                {
                    _cam = _controller.CameraPivot.GetComponentInChildren<Camera>(true);
                }

                _skillHud.Tick(_cam != null ? _cam : Camera.main, false);
            }
            if (_health != null && _health.Downed)
            {
                _cross.style.opacity = 0f;
                _ammoBox.style.display = DisplayStyle.None;
            }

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
