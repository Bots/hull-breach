using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Core
{
    /// <summary>
    /// Lives on a GameObject in Bootstrap.unity (the scene every build
    /// actually launches into first, per Build Settings order). Its only
    /// job is to get the player into a real scene. MainMenu.unity is an
    /// unused stub; the menu lives in Lobby (HullBreach.UI.MainMenuView),
    /// so this goes straight there behind the boot logo.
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
            HullBreach.UI.LoadingScreen.ShowBoot(_nextSceneName);
            SceneManager.LoadSceneAsync(_nextSceneName);
        }
    }
}
