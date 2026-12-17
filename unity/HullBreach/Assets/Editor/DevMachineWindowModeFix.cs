using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Workaround for a real-machine bug found while verifying the HDRP
    /// migration: on this dev machine's 3-monitor Hyprland/XWayland
    /// setup, launching the Standalone Linux64 player in fullscreen
    /// made Unity query the WRONG monitor's resolution (HDMI-A-1,
    /// 1920x1080) while Hyprland actually placed the window on a
    /// DIFFERENT monitor (DP-2, 2560x1440, no scaling applied at the
    /// compositor level -- confirmed via `hyprctl clients`/`monitors`).
    /// The result, confirmed in Player.log:
    ///   requesting fullscreen 1261 x 684
    ///   Desktop is 1920 x 1080 @ 144 Hz        (wrong monitor's specs)
    ///   InitializeOrResetSwapChain 1261x684
    ///   Changing real window size to 2560 x 1440
    ///   InitializeOrResetSwapChain 1261x684    (backbuffer never resynced)
    /// Screen.width/height (and therefore all of OnGUI's coordinate
    /// space, including the old OnGUI lobby panel's Create Room / Join Room
    /// buttons) stayed locked to the stale 1261x684 figure while the
    /// real OS window -- and therefore incoming mouse coordinates --
    /// was 2560x1440. Net effect: every click lands roughly 2x off
    /// from where the button actually draws, so it "doesn't register"
    /// even though the button itself is sized and positioned
    /// correctly (this is NOT a repeat of PR #13's dead-click-zone
    /// bug -- that one is still fixed; this is a separate window/
    /// backbuffer-sizing bug in exclusive/borderless fullscreen mode
    /// on this specific multi-monitor Linux setup).
    ///
    /// Fix: don't negotiate fullscreen resolution against a monitor at
    /// all on Standalone Linux64 -- launch Windowed at a fixed, modest
    /// default size instead. Windowed mode sizes the backbuffer to the
    /// window's own actual pixel size directly, no separate "what's
    /// the desktop/monitor resolution" query involved, so there's
    /// nothing for a multi-monitor mismatch to corrupt.
    ///
    /// Revisit before any real release/build-for-distribution -- this
    /// is a dev-playtest-on-this-machine workaround, not a shipping
    /// decision about how the game should present itself on a user's
    /// machine.
    /// </summary>
    public static class DevMachineWindowModeFix
    {
        public static void Run()
        {
            if (PlayerSettings.fullScreenMode != FullScreenMode.Windowed)
            {
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                Debug.Log("[WINDOW MODE FIX] Set fullScreenMode -> Windowed (was fullscreen, which " +
                          "triggers the monitor-resolution-mismatch bug on this machine's 3-monitor setup).");
            }

            if (PlayerSettings.defaultIsNativeResolution)
            {
                PlayerSettings.defaultIsNativeResolution = false;
                Debug.Log("[WINDOW MODE FIX] Disabled defaultIsNativeResolution.");
            }

            if (PlayerSettings.defaultScreenWidth != 1280 || PlayerSettings.defaultScreenHeight != 720)
            {
                PlayerSettings.defaultScreenWidth = 1280;
                PlayerSettings.defaultScreenHeight = 720;
                Debug.Log("[WINDOW MODE FIX] Set default window size to 1280x720.");
            }

            if (!PlayerSettings.resizableWindow)
            {
                PlayerSettings.resizableWindow = true;
                Debug.Log("[WINDOW MODE FIX] Enabled resizableWindow (so a stuck-small window can still be dragged bigger).");
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[WINDOW MODE FIX] Done.");
        }
    }
}
