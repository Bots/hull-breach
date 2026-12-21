using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HullBreach.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The real front end, replacing LobbyDebugUI: title screen (create / join / quit), the
    /// join-code entry, a connecting state, and the crew room (room code, crew manifest with
    /// ready lights, ready / start dive). Drives LobbyConnector and LobbyManager exactly the way
    /// the debug UI did, so networking is untouched. Built in code with UI Toolkit; looks come
    /// from Assets/UI/HullBreach.uss.
    /// </summary>
    public class MainMenuView : MonoBehaviour
    {
        public enum State { Main, Join, Connecting, Room, Settings, Credits, Skills }

        public static MainMenuView Instance { get; private set; }

        [SerializeField] private LobbyConnector _connector;

        public State Current { get; private set; } = State.Main;

        public string RoomCode => _connector != null ? _connector.CurrentRoomCode : null;

        private UIDocument _doc;
        private VisualElement _root;
        private UiBackdrop _backdrop;
        private VisualElement _column, _main, _join, _connecting, _room, _card;
        private SettingsPanel _settings;
        private CreditsPanel _credits;
        private SkillTreePanel _skills;
        private Label _skillsSub;
        private Label _splash;
        private State _skillsReturn = State.Main;
        private TextField _codeField;
        private Label _joinError, _connectingText, _statusText, _roomCode, _roomHint, _copyHint;
        private Button _readyBtn, _startBtn;
        private VisualElement _pulseFill, _statusLed;
        private readonly List<(VisualElement row, Label name, Label tag, VisualElement led, Label state)> _slots = new();
        private float _pulseT;
        private string _lastError;

        private void Awake()
        {
            Instance = this;
            if (_connector == null)
            {
                _connector = GetComponent<LobbyConnector>();
            }

            if (_connector == null)
            {
                _connector = FindFirstObjectByType<LobbyConnector>();
            }
        }

        private void OnDestroy()
        {
            if (_doc != null)
            {
                Destroy(_doc.gameObject);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Dev readout of the menu's UI document, for the screenshot tools' logs.</summary>
        public string DebugUi()
        {
            if (_doc == null) return "no doc";
            VisualElement r = _doc.rootVisualElement;
            string docs = string.Join(", ", FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Select(d => $"{d.name}[{d.isActiveAndEnabled} {d.panelSettings?.name} {d.panelSettings?.sortingOrder} {d.gameObject.scene.name}]"));
            return $"doc active {_doc.gameObject.activeInHierarchy} enabled {_doc.enabled} scene {_doc.gameObject.scene.name} " +
                $"panel {r?.panel != null} settings {_doc.panelSettings?.name}/{_doc.panelSettings?.sortingOrder} children {r?.childCount} " +
                $"bound {r?.worldBound} column {_column?.worldBound} colDisplay {_column?.resolvedStyle.display} colOpacity {_column?.resolvedStyle.opacity}; docs: {docs}";
        }

        private void Start()
        {
            // Not parented under this object: in multi-peer mode Fusion takes the Lobby scene over and
            // re-parents its roots, and a re-parented UIDocument rebuilds its tree, wiping the menu.
            _doc = UiAssets.Document("MainMenu", 0, out VisualElement root);
            _root = root;
            DontDestroyOnLoad(_doc.gameObject);
            _backdrop = new UiBackdrop(root, UiAssets.Load().Background);
            Build(root);
            // back from a dive: the connector has already picked the session up, so open on the room
            bool inRoom = _connector != null && !string.IsNullOrEmpty(_connector.CurrentRoomCode);
            Show(inRoom ? State.Room : State.Main);
            Reveal(root);
        }

        // ---------------------------------------------------------------- build

        private void Build(VisualElement root)
        {
            var column = _column = UiAssets.Box("column");
            root.Add(column);

            var logo = new Image { image = UiAssets.Load().Logo, uv = UiAssets.LogoUv, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            logo.AddToClassList("logo");
            logo.AddToClassList("reveal");
            column.Add(logo);
            // a yellow splash line hanging off the logo, a new one every time the menu opens
            _splash = UiAssets.Text(Quips.Pick(Quips.Splash), "splash");
            logo.Add(_splash);
            _splash.schedule.Execute(() =>
            {
                float s = 1f + 0.045f * Mathf.Sin(Time.realtimeSinceStartup * 7f);
                _splash.style.scale = new Scale(new Vector3(s, s, 1f));
            }).Every(16);
            column.Add(UiAssets.Text("SALVAGE CONTRACT BN-0471   //   BOTSONE INDUSTRIES", "kicker", "tagline", "reveal"));

            // title list
            _main = UiAssets.Box();
            column.Add(_main);
            _main.Add(Item("01", "CREATE CREW", "Host a salvage run. Up to four idiots, you included.", CreateRoom));
            _main.Add(Item("02", "JOIN CREW", "Got a five letter crew code? Make them read it out twice.", () => Show(State.Join)));
            VisualElement skillsItem = Item("03", "SKILL TREE", "", () => OpenSkills(State.Main));
            _skillsSub = skillsItem.Q<Label>(className: "menu-sub");
            _main.Add(skillsItem);
            _main.Add(Item("04", "SETTINGS", null, () => Show(State.Settings), small: true));
            _main.Add(Item("05", "CREDITS", null, () => Show(State.Credits), small: true));
            _main.Add(Item("06", "QUIT", "Leave the hull to rot. It's used to it.", Quit, small: true));

            _settings = new SettingsPanel(() => Show(State.Main));
            column.Add(_settings.Root);
            _credits = new CreditsPanel(() => Show(State.Main));
            column.Add(_credits.Root);
            _skills = new SkillTreePanel(() => Show(_skillsReturn));
            column.Add(_skills.Root);

            // join
            _join = UiAssets.Box();
            column.Add(_join);
            _join.Add(UiAssets.Text("JOIN CREW", "join-title", "reveal"));
            _join.Add(UiAssets.Text("ENTER THE CREW CODE YOUR HOST IS YELLING AT YOU", "caption", "reveal"));
            _codeField = new TextField { maxLength = 5, isDelayed = false, selectAllOnFocus = false, selectAllOnMouseUp = false };
            _codeField.AddToClassList("code-field");
            _codeField.AddToClassList("reveal");
            _codeField.RegisterValueChangedCallback(e =>
            {
                string clean = new string(e.newValue.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
                if (clean != e.newValue)
                {
                    _codeField.SetValueWithoutNotify(clean);
                }

                _joinError.text = "";
            });
            _codeField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
                {
                    JoinRoom();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    Show(State.Main);
                }
            }, TrickleDown.TrickleDown);
            _join.Add(_codeField);
            _joinError = UiAssets.Text("", "caption", "hint", "error");
            _join.Add(_joinError);
            var joinRow = UiAssets.Box("btn-row", "reveal");
            joinRow.Add(Btn("CONNECT", JoinRoom, "primary"));
            joinRow.Add(Btn("BACK", () => Show(State.Main)));
            _join.Add(joinRow);

            // connecting
            _connecting = UiAssets.Box();
            column.Add(_connecting);
            _connecting.Add(UiAssets.Text("ESTABLISHING LINK", "join-title"));
            _connectingText = UiAssets.Text("", "caption");
            _connecting.Add(_connectingText);
            var bar = UiAssets.Box("pulse-bar");
            _pulseFill = UiAssets.Box("pulse-fill");
            bar.Add(_pulseFill);
            _connecting.Add(bar);

            // crew room
            _room = UiAssets.Box();
            column.Add(_room);
            _room.Add(UiAssets.Text("CREW CODE", "kicker", "code-label", "reveal"));
            _roomCode = UiAssets.Text("-----", "room-code", "reveal");
            _roomCode.RegisterCallback<ClickEvent>(_ =>
            {
                GUIUtility.systemCopyBuffer = _connector != null ? _connector.CurrentRoomCode : "";
                _copyHint.text = "COPIED. GO PASTE IT IN THE GROUP CHAT.";
            });
            _room.Add(_roomCode);
            _copyHint = UiAssets.Text("CLICK THE CODE TO COPY IT. READ IT OUT TO YOUR CREW.", "caption", "reveal");
            _room.Add(_copyHint);
            var manifest = UiAssets.Box("manifest", "reveal");
            _room.Add(manifest);
            for (int i = 0; i < LobbyManager.MaxPlayers; i++)
            {
                var row = UiAssets.Box("slot");
                row.Add(UiAssets.Text($"0{i + 1}", "caption", "slot-num"));
                Label name = UiAssets.Text("OPEN SLOT", "slot-name");
                row.Add(name);
                Label tag = UiAssets.Text("", "caption", "slot-tag");
                row.Add(tag);
                var state = UiAssets.Box("slot-state");
                VisualElement led = UiAssets.Box("led", "off");
                state.Add(led);
                Label st = UiAssets.Text("", "caption");
                state.Add(st);
                row.Add(state);
                manifest.Add(row);
                _slots.Add((row, name, tag, led, st));
            }

            var roomRow = UiAssets.Box("btn-row", "reveal");
            _readyBtn = Btn("READY UP", ToggleReady);
            _startBtn = Btn("START DIVE", StartDive, "primary");
            roomRow.Add(_readyBtn);
            roomRow.Add(_startBtn);
            roomRow.Add(Btn("SKILL TREE", () => OpenSkills(State.Room)));
            _room.Add(roomRow);
            _roomHint = UiAssets.Text("", "caption", "hint", "reveal");
            _room.Add(_roomHint);

            // the contract, bottom right
            _card = UiAssets.Box("card", "reveal");
            root.Add(_card);
            _card.Add(UiAssets.Text("WORK ORDER", "kicker"));
            _card.Add(UiAssets.Text("CONTRACT BN-0471", "card-title"));
            CardRow("VESSEL", "BOTSONE HULL BN-0471", false);
            CardRow("CONDITION", "HONESTLY NOT GREAT", true);
            CardRow("SECTIONS", "A TO E, FOUR AIRLOCKS", false);
            CardRow("CREW", "2 TO 4", false);
            CardRow("EXTRACTION", "SECTION E", false);
            CardRow("HAZARD PAY", "LOL", true);
            _card.Add(UiAssets.Text("\"Built to hold.\" It did not. Strip it and get out before it finishes not holding.", "card-quote"));

            // status bar
            var status = UiAssets.Box("status-bar", "fade");
            root.Add(status);
            var left = UiAssets.Box("status-left");
            _statusLed = UiAssets.Box("led", "off");
            left.Add(_statusLed);
            _statusText = UiAssets.Text("LINK IDLE", "caption");
            left.Add(_statusText);
            status.Add(left);
            status.Add(UiAssets.Text($"HULL BREACH  //  BUILD {Application.version}  //  DECK TERMINAL 03", "caption"));
        }

        private void CardRow(string key, string val, bool warn)
        {
            var row = UiAssets.Box("card-row");
            row.Add(UiAssets.Text(key, "caption", "card-key"));
            Label v = UiAssets.Text(val, "caption", "card-val");
            if (warn)
            {
                v.AddToClassList("warn");
            }

            row.Add(v);
            _card.Add(row);
        }

        internal static VisualElement Item(string index, string title, string sub, System.Action onClick, bool small = false)
        {
            var item = new Button(onClick) { focusable = true };
            item.RemoveFromClassList(Button.ussClassName); // no default theme look underneath
            item.AddToClassList("menu-item");
            item.AddToClassList("reveal");
            if (small)
            {
                item.AddToClassList("small");
            }

            item.Add(UiAssets.Box("menu-bar"));
            item.Add(UiAssets.Text(index, "menu-index"));
            var texts = UiAssets.Box("menu-texts");
            texts.Add(UiAssets.Text(title, "menu-title"));
            if (!small && sub != null)
            {
                texts.Add(UiAssets.Text(sub, "menu-sub"));
            }

            item.Add(texts);
            return item;
        }

        internal static Button Btn(string text, System.Action onClick, string extra = null)
        {
            var b = new Button(onClick) { text = text };
            b.RemoveFromClassList(Button.ussClassName);
            b.AddToClassList("btn");
            if (extra != null)
            {
                b.AddToClassList(extra);
            }

            return b;
        }

        // ---------------------------------------------------------------- state

        private void OpenSkills(State from)
        {
            _skillsReturn = from;
            Show(State.Skills);
        }

        public void Show(State s)
        {
            Current = s;
            Set(_main, s == State.Main);
            Set(_join, s == State.Join);
            Set(_connecting, s == State.Connecting);
            Set(_room, s == State.Room);
            Set(_settings.Root, s == State.Settings);
            Set(_credits.Root, s == State.Credits);
            Set(_skills.Root, s == State.Skills);
            Set(_card, s is not (State.Connecting or State.Settings or State.Credits or State.Skills));
            _column.EnableInClassList("compact", s == State.Room);
            _column.EnableInClassList("wide", s is State.Settings or State.Credits or State.Skills);
            if (s == State.Join)
            {
                _joinError.text = _lastError ?? "";
                _lastError = null;
                _codeField.schedule.Execute(() => _codeField.Focus()).StartingIn(50);
            }

            if (s == State.Skills)
            {
                _skills.Rebuild();
            }

            if (s == State.Main && _skillsSub != null)
            {
                var save = HullBreach.SkillTree.SaveData.Current;
                _skillsSub.text = save.DivesCompleted == 0
                    ? "Dives pay salvage. Blow it on headset and visor upgrades."
                    : $"{save.Salvage} salvage banked. Spend it on your headset and visor.";
            }

            if (s == State.Main && _lastError != null)
            {
                _statusText.text = _lastError;
                _lastError = null;
            }

            Reveal(s switch { State.Main => _main, State.Join => _join, State.Room => _room, State.Settings => _settings.Root, State.Credits => _credits.Root, State.Skills => _skills.Root, _ => _connecting });
        }

        private static void Set(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Stagger the .reveal children of `scope` in.</summary>
        private void Reveal(VisualElement scope)
        {
            int i = 0;
            foreach (VisualElement e in scope.Query(className: "reveal").ToList().Concat(scope.Query(className: "fade").ToList()))
            {
                e.RemoveFromClassList("in");
                int n = i++;
                e.schedule.Execute(() => e.AddToClassList("in")).StartingIn(60 + n * 70);
            }
        }

        // ---------------------------------------------------------------- actions

        public void CreateRoom()
        {
            if (_connector == null)
            {
                return;
            }

            _connectingText.text = "SPINNING UP A CREW CHANNEL. HOLD TIGHT...";
            Show(State.Connecting);
            Observe(_connector.CreateRoom(), "COULDN'T CREATE A CREW");
        }

        public void SetJoinCode(string code) => _codeField.value = code;

        public void JoinRoom()
        {
            string code = _codeField.value.Trim();
            if (code.Length == 0)
            {
                _joinError.text = "TYPE A CODE FIRST, CHIEF";
                return;
            }

            _connectingText.text = $"HAILING CREW {code}...";
            Show(State.Connecting);
            Observe(_connector.JoinRoom(code), $"NO CREW ANSWERED ON {code}. TYPO?");
        }

        public void ToggleReady()
        {
            LobbyManager lobby = LobbyManager.Instance;
            if (lobby != null && lobby.Runner != null)
            {
                lobby.SetLocalReady(!lobby.IsReady(lobby.Runner.LocalPlayer));
            }
        }

        public void StartDive()
        {
            LobbyManager lobby = LobbyManager.Instance;
            if (lobby != null && lobby.CanStartDive)
            {
                LoadingScreen.ShowDive();
                lobby.StartDive();
            }
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Observe(Task task, string failure)
        {
            task.ContinueWith(t =>
            {
                if (t.IsFaulted || (string.IsNullOrEmpty(_connector.CurrentRoomCode) && Current == State.Connecting))
                {
                    _lastError = failure;
                    Show(_codeField.value.Length > 0 && failure.StartsWith("NO CREW") ? State.Join : State.Main);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // ---------------------------------------------------------------- per frame

        private void Update()
        {
            KeepAttached();
            _backdrop?.Tick(Time.unscaledDeltaTime);
            _skills?.Tick();
            if (_room == null)
            {
                return;
            }

            bool inRoom = _connector != null && !string.IsNullOrEmpty(_connector.CurrentRoomCode);
            // in a crew you can step into the skill tree; anywhere else snaps back to the room
            if (inRoom && Current is not (State.Room or State.Skills))
            {
                Show(State.Room);
            }

            if (Current == State.Connecting)
            {
                _pulseT += Time.unscaledDeltaTime;
                float u = Mathf.Repeat(_pulseT * 0.7f, 1f);
                _pulseFill.style.left = Mathf.Lerp(-140f, 440f, u * u * (3f - 2f * u));
            }

            // status line
            Status(inRoom ? "led" : Current == State.Connecting ? "warn" : "off",
                inRoom ? $"LINKED  //  CREW {_connector.CurrentRoomCode}" : Current == State.Connecting ? "NEGOTIATING LINK" : _statusText.text.StartsWith("NO CREW") || _statusText.text.StartsWith("COULDN") ? _statusText.text : "LINK IDLE");

            if (Current == State.Room)
            {
                UpdateRoom();
            }
        }

        private void Status(string led, string text)
        {
            _statusLed.EnableInClassList("off", led == "off");
            _statusLed.EnableInClassList("warn", led == "warn");
            _statusText.text = text;
        }

        /// <summary>
        /// Coming back from a dive, Fusion loads the Lobby into its runner scene and shuffles the
        /// new scene's objects around while the menu is starting up. Somewhere in that the document
        /// gets disabled and re-enabled, which throws away everything added to its root and leaves
        /// a blank screen. Our tree is still intact, so just hang it back on.
        /// </summary>
        private void KeepAttached()
        {
            if (_doc == null || _root == null || _root.parent == _doc.rootVisualElement || _doc.rootVisualElement == null)
            {
                return;
            }

            _doc.rootVisualElement.Add(_root);
            _doc.rootVisualElement.pickingMode = PickingMode.Ignore;
            Debug.Log("[MainMenuView] Menu tree got knocked off its document, put it back.");
        }

        private void UpdateRoom()
        {
            _roomCode.text = _connector.CurrentRoomCode;
            LobbyManager lobby = LobbyManager.Instance;
            if (lobby == null || lobby.Runner == null)
            {
                _roomHint.text = "SYNCING CREW MANIFEST...";
                _readyBtn.SetEnabled(false);
                _startBtn.SetEnabled(false);
                return;
            }

            List<Fusion.PlayerRef> players = lobby.Runner.ActivePlayers.OrderBy(p => p.PlayerId).ToList();
            for (int i = 0; i < _slots.Count; i++)
            {
                (VisualElement row, Label name, Label tag, VisualElement led, Label state) = _slots[i];
                bool filled = i < players.Count;
                row.EnableInClassList("empty", !filled);
                if (!filled)
                {
                    name.text = "OPEN SLOT";
                    tag.text = "";
                    state.text = "";
                    led.style.visibility = Visibility.Hidden;
                    continue;
                }

                Fusion.PlayerRef p = players[i];
                bool ready = lobby.IsReady(p);
                name.text = $"DIVER {p.PlayerId:00}";
                int key = Quips.Key(_connector.CurrentRoomCode) + p.PlayerId;
                string nick = Quips.Pick(Quips.Nicknames, key);
                tag.text = p == lobby.Runner.LocalPlayer ? "YOU  //  " + nick : nick;
                led.style.visibility = Visibility.Visible;
                led.EnableInClassList("off", false);
                led.EnableInClassList("warn", !ready);
                state.text = ready ? "READY" : Quips.Pick(Quips.NotReady, key);
            }

            bool localReady = lobby.IsReady(lobby.Runner.LocalPlayer);
            _readyBtn.SetEnabled(true);
            _readyBtn.text = localReady ? "STAND DOWN" : "READY UP";
            _readyBtn.EnableInClassList("active-toggle", localReady);
            bool host = lobby.Runner.IsSceneAuthority;
            _startBtn.style.display = host ? DisplayStyle.Flex : DisplayStyle.None;
            _startBtn.SetEnabled(lobby.CanStartDive);
            _roomHint.text = !host ? "THE HOST HITS START ONCE EVERYONE'S READY. NAG THEM."
                : lobby.CanStartDive ? "EVERYONE'S READY. NO TAKEBACKS. HIT START."
                : "WAITING ON THE SLOW ONE TO READY UP.";
        }
    }
}
