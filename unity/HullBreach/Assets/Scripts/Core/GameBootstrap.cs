using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Core
{
    /// <summary>
    /// Lives on a GameObject in Bootstrap.unity (the scene every build
    /// actually launches into first, per Build Settings order). Its only
    /// job is to get the player into a real scene -- MainMenu is still an
    /// empty stub (no UI built yet, out of MVP scope per MVP_PLAN.md),
    /// so for now this goes straight to Lobby, which already has a
    /// working Create/Join/Ready/Start panel (LobbyDebugUI).
    ///
    /// Replaces Photon Fusion's own FusionBootstrap demo component,
    /// which was left on this scene from early Phase 0.7 connectivity
    /// testing and never removed -- it auto-connected two local test
    /// peers to a hardcoded room and shut them down a few seconds later,
    /// with nothing ever loading after that. That is why a built Player
    /// launched into a blank blue screen and did nothing: Bootstrap had
    /// no real job wired into it yet.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private string _nextSceneName = "Lobby";

        private void Start()
        {
            SceneManager.LoadScene(_nextSceneName);
        }
    }
}
