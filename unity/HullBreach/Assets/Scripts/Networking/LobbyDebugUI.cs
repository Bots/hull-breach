using UnityEngine;

namespace HullBreach.Networking
{
    /// <summary>
    /// Temporary IMGUI (OnGUI) lobby UI so a human can actually click
    /// through create/join/ready-up without waiting on Phase 8's real
    /// UI/UX pass. Deliberately not Canvas/TextMeshPro -- zero setup,
    /// works the instant this component exists in the scene. Replace
    /// with real UI in Phase 8; until then this is how Phase 1.6's
    /// human playtest checkpoint actually gets exercised.
    /// </summary>
    public class LobbyDebugUI : MonoBehaviour
    {
        [SerializeField] private LobbyConnector _connector;

        private string _joinCodeInput = "";
        private string _status = "";

        private void OnGUI()
        {
            // The pre-join state (Create Room / Join Room) only has
            // ~170px of actual content, but this box used to be a fixed
            // Rect(20, 20, 360, 400) regardless of state -- leaving a
            // large empty-looking translucent area below the real
            // buttons that LOOKS clickable but isn't. Confirmed via
            // native-build mouse-event logging: reported clicks were
            // landing well below "Create Room" at y~390-394 inside a
            // box whose real content ends around y~150. Sizing the box
            // to the actual state's content removes that dead zone.
            bool inRoom = _connector != null && !string.IsNullOrEmpty(_connector.CurrentRoomCode);
            float height = inRoom ? 322f : 192f; // +22 for the contract line
            GUILayout.BeginArea(new Rect(20, 20, 360, height), GUI.skin.box);
            GUILayout.Label("Hull Breach -- Lobby (debug UI)", EditorBoldLabel());
            GUILayout.Label("Contract: strip Botsone Industries hull BN-0471");

            if (_connector == null)
            {
                GUILayout.Label("No LobbyConnector assigned to this component.");
                GUILayout.EndArea();
                return;
            }

            if (string.IsNullOrEmpty(_connector.CurrentRoomCode))
            {
                DrawPreJoinControls();
            }
            else
            {
                DrawInRoomControls();
            }

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(8);
                GUILayout.Label(_status);
            }

            GUILayout.EndArea();
        }

        private void DrawPreJoinControls()
        {
            if (GUILayout.Button("Create Room", GUILayout.Height(32)))
            {
                _status = "Creating room...";
                Observe(_connector.CreateRoom(), "Create room");
            }

            GUILayout.Space(12);
            GUILayout.Label("-- or --");
            GUILayout.BeginHorizontal();
            _joinCodeInput = GUILayout.TextField(_joinCodeInput.ToUpperInvariant(), 5, GUILayout.Width(120));
            bool canJoin = _joinCodeInput.Trim().Length > 0;
            GUI.enabled = canJoin;
            if (GUILayout.Button("Join Room", GUILayout.Height(28)))
            {
                _status = $"Joining room '{_joinCodeInput}'...";
                Observe(_connector.JoinRoom(_joinCodeInput), "Join room");
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void DrawInRoomControls()
        {
            GUILayout.Label($"Room code: {_connector.CurrentRoomCode}", EditorBoldLabel());
            GUILayout.Label("Tell other players to type this code into \"Join Room\".");
            GUILayout.Space(12);

            LobbyManager lobby = LobbyManager.Instance;
            if (lobby == null)
            {
                GUILayout.Label("Waiting for LobbyManager to replicate...");
                return;
            }

            bool localReady = lobby.Runner != null && lobby.IsReady(lobby.Runner.LocalPlayer);
            string readyLabel = localReady ? "Ready [x] (click to un-ready)" : "Not ready (click to ready up)";
            if (GUILayout.Button(readyLabel, GUILayout.Height(32)))
            {
                lobby.SetLocalReady(!localReady);
            }

            GUILayout.Space(8);
            GUILayout.Label("Players:");
            if (lobby.Runner != null)
            {
                foreach (Fusion.PlayerRef player in lobby.Runner.ActivePlayers)
                {
                    string tag = player == lobby.Runner.LocalPlayer ? " (you)" : "";
                    GUILayout.Label($"  Player {player.PlayerId}{tag}: {(lobby.IsReady(player) ? "ready" : "not ready")}");
                }
            }

            GUILayout.Space(12);
            GUI.enabled = lobby.CanStartDive;
            if (GUILayout.Button("Start Dive", GUILayout.Height(32)))
            {
                lobby.StartDive();
            }
            GUI.enabled = true;
            if (!lobby.CanStartDive)
            {
                GUILayout.Label("(enabled once every connected player is readied up, and only the room host can actually trigger it)");
            }
        }

        private void Observe(System.Threading.Tasks.Task task, string label)
        {
            task.ContinueWith(t =>
            {
                _status = t.IsFaulted ? $"{label} failed: {t.Exception?.GetBaseException().Message}" : "";
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static GUIStyle _boldLabel;

        private static GUIStyle EditorBoldLabel()
        {
            if (_boldLabel == null)
            {
                _boldLabel = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            }

            return _boldLabel;
        }
    }
}
