using Fusion;
using HullBreach.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// Esc during a dive. The game keeps running underneath (it's multiplayer, nothing stops), you
    /// just stop moving and get your cursor back. Resume, Settings, Leave Dive, Quit.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        private static PauseMenu _instance;

        public static bool IsOpen => _instance != null && _instance._open;

        private UIDocument _doc;
        private VisualElement _root, _main, _confirm;
        private SettingsPanel _settings;
        private bool _open;
        private System.Action _confirmAction;
        private Label _confirmText;

        public static void Ensure()
        {
            if (_instance == null)
            {
                var go = new GameObject("PauseMenu");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<PauseMenu>();
            }
        }

        private void Start()
        {
            // Built under this (already DontDestroyOnLoad) object: moving a UIDocument to another
            // scene after building it, as DontDestroyOnLoad would, empties it.
            _doc = UiAssets.Document("PauseMenu", 500, out _root, transform);
            _root.AddToClassList("overlay");
            _root.AddToClassList("pause");

            var column = UiAssets.Box("pause-column");
            _root.Add(column);

            _main = UiAssets.Box();
            column.Add(_main);
            _main.Add(UiAssets.Text("DIVE IN PROGRESS   //   THIS DOESN'T ACTUALLY PAUSE ANYTHING", "kicker", "pause-kicker"));
            _main.Add(UiAssets.Text("PAUSED", "pause-title", "display"));
            _main.Add(MainMenuView.Item("01", "RESUME", "Back to work. Unpaid.", Close));
            _main.Add(MainMenuView.Item("02", "SETTINGS", "Controls, video, audio.", () => Page(1)));
            _main.Add(MainMenuView.Item("03", "LEAVE DIVE", "Back to the main menu. Your crew stays on board and talks about you.",
                () => Confirm("LEAVE THE DIVE?", LeaveDive)));
            _main.Add(MainMenuView.Item("04", "QUIT TO DESKTOP", null, () => Confirm("QUIT TO DESKTOP?", Quit), small: true));

            _settings = new SettingsPanel(() => Page(0));
            column.Add(_settings.Root);

            _confirm = UiAssets.Box("pause-confirm");
            _confirmText = UiAssets.Text("", "pause-title", "display", "confirm-title");
            _confirm.Add(_confirmText);
            var row = UiAssets.Box("btn-row");
            row.Add(MainMenuView.Btn("YES", () => _confirmAction?.Invoke(), "primary"));
            row.Add(MainMenuView.Btn("NO", () => Page(0)));
            _confirm.Add(row);
            column.Add(_confirm);

            _root.Query(className: "reveal").ForEach(e => e.AddToClassList("in"));
            Page(0);
            _root.style.display = DisplayStyle.None;
        }

        private void OnDestroy()
        {
            if (_doc != null)
            {
                Destroy(_doc.gameObject);
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || _root == null)
            {
                return;
            }

            if (_open && PlayerController.Local == null)
            {
                Close(); // left the dive some other way
                return;
            }

            if (!kb[Key.Escape].wasPressedThisFrame || PlayerController.Local == null)
            {
                return;
            }

            if (!_open) Open();
            else if (_main.style.display == DisplayStyle.None) Page(0);
            else Close();
        }

        public static string Describe()
        {
            if (_instance == null) return "no instance";
            PauseMenu p = _instance;
            if (p._root == null) return "no root";
            return $"open {p._open} docActive {p._doc != null && p._doc.isActiveAndEnabled} panel {p._root.panel != null} display {p._root.resolvedStyle.display} " +
                   $"bound {p._root.worldBound} main {p._main.worldBound} children {p._doc.rootVisualElement.childCount} scene {p._doc.gameObject.scene.name}";
        }

        /// <summary>Dev tools: show a page (0 main, 1 settings, 2 confirm) and settings tab, or close with page -1.</summary>
        public static void DevShow(int page, int tab = 0)
        {
            if (_instance == null || _instance._root == null) return;
            if (page < 0) { _instance.Close(); return; }
            _instance.Open();
            if (page == 2) _instance.Confirm("LEAVE THE DIVE?", null);
            else _instance.Page(page);
            _instance._settings.ShowTab(tab);
        }

        private void Open()
        {
            _open = true;
            Page(0);
            _root.style.display = DisplayStyle.Flex;
            PlayerController.UnlockCursor();
        }

        private void Close()
        {
            _open = false;
            if (_root != null)
            {
                _root.style.display = DisplayStyle.None;
            }

            if (PlayerController.Local != null)
            {
                PlayerController.LockCursor();
            }
        }

        private void Page(int page)
        {
            _main.style.display = page == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _settings.Root.style.display = page == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _confirm.style.display = page == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            _root.EnableInClassList("wide", page == 1);
        }

        private void Confirm(string text, System.Action action)
        {
            _confirmText.text = text;
            _confirmAction = action;
            Page(2);
        }

        /// <summary>Shut down the session and go back to the main menu (the end screen uses this too).</summary>
        public static void LeaveToMenu()
        {
            Ensure();
            _instance.LeaveDive();
        }

        private async void LeaveDive()
        {
            Close();
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            foreach (NetworkRunner runner in new System.Collections.Generic.List<NetworkRunner>(NetworkRunner.Instances))
            {
                if (runner != null)
                {
                    await runner.Shutdown();
                }
            }

            SceneManager.LoadScene(0); // Bootstrap, which brings the main menu back up
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
