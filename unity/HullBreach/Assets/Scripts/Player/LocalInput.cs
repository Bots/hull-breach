using HullBreach.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Player
{
    /// <summary>
    /// Input that belongs to this machine's player between network ticks: mouse look summed over
    /// every frame (Fusion polls once per tick, so reading the delta only then drops movement at
    /// high frame rates), the hotbar keys and wheel, and the camera pitch. Also the single answer
    /// to "should gameplay be reading input right now" (not with a menu open or the cursor free).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class LocalInput : MonoBehaviour
    {
        private static LocalInput _instance;
        private static Vector2 _look;
        private static byte _slot;

        /// <summary>Degrees, positive looks down. Written by PlayerController from the local camera.</summary>
        public static float AimPitch { get; set; }

        public static bool GameplayActive => Scripted || (Cursor.lockState == CursorLockMode.Locked && !PauseMenu.IsOpen && !EndScreen.IsOpen);

        // Dev tools (DiveShots) drive the player through these instead of the mouse and keyboard.
        public static bool Scripted;
        public static bool ScriptFire, ScriptAim, ScriptReload, ScriptInteract;
        public static float ScriptPitch;

        /// <summary>Scripted: turn the body by this many degrees on the next tick.</summary>
        public static void ScriptTurn(float degrees)
        {
            float perUnit = PlayerController.Local != null ? PlayerController.Local.LookSensitivity : 0.1f;
            _look.x += degrees / Mathf.Max(1e-4f, perUnit * GameSettings.MouseSensitivity);
        }

        public static void ScriptSelect(int slot) => _slot = (byte)(slot + 1);

        public static void Ensure()
        {
            if (_instance == null)
            {
                var go = new GameObject("LocalInput");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<LocalInput>();
            }
        }

        public static Vector2 TakeLook()
        {
            Vector2 v = _look;
            _look = Vector2.zero;
            return v;
        }

        public static byte TakeSlotRequest()
        {
            byte s = _slot;
            _slot = 0;
            return s;
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;
            if (!GameplayActive)
            {
                _look = Vector2.zero;
                return;
            }

            if (Scripted)
            {
                return;
            }

            if (mouse != null)
            {
                _look += mouse.delta.ReadValue();
            }

            if (kb != null)
            {
                for (int i = 0; i < Inventory.SlotCount; i++)
                {
                    if (kb[Key.Digit1 + i].wasPressedThisFrame)
                    {
                        _slot = (byte)(i + 1);
                    }
                }
            }

            float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            Inventory inv = PlayerController.Local != null ? PlayerController.Local.GetComponent<Inventory>() : null;
            if (Mathf.Abs(wheel) > 0.01f && inv != null)
            {
                // next or previous slot that has something in it
                int dir = wheel > 0f ? -1 : 1;
                int from = _slot > 0 ? _slot - 1 : inv.Selected;
                for (int step = 1; step <= Inventory.SlotCount; step++)
                {
                    int i = ((from + dir * step) % Inventory.SlotCount + Inventory.SlotCount) % Inventory.SlotCount;
                    if (inv.Slots[i] != ItemId.None)
                    {
                        _slot = (byte)(i + 1);
                        break;
                    }
                }
            }
        }
    }
}
