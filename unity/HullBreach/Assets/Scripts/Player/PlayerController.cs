using Fusion;
using HullBreach.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 1.1. Networked first-person walk/sprint/crouch.
    /// Jump deliberately omitted per the plan ("ship corridors don't
    /// need it, keep scope tight") -- the Jump bit already exists on
    /// <see cref="NetworkInputData"/> for when/if that changes, it's
    /// just unread here.
    ///
    /// Movement runs in FixedUpdateNetwork (so it only executes on
    /// ticks that have authoritative input -- the state authority
    /// simulates every player; proxies just interpolate via the
    /// NetworkTransform component on this prefab). Look rotation is
    /// split: yaw rotates the whole body (networked, so it's visible to
    /// everyone), pitch only rotates the local camera child and is never
    /// networked -- other players don't need to see how far up/down you
    /// personally are looking.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : NetworkBehaviour
    {
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private float _walkSpeed = 3.5f;
        [SerializeField] private float _sprintSpeed = 6f;
        [SerializeField] private float _crouchSpeed = 1.75f;
        [SerializeField] private float _standHeight = 1.8f;
        [SerializeField] private float _crouchHeight = 1.0f;
        [SerializeField] private float _lookSensitivity = 0.1f;
        [SerializeField] private float _minPitch = -80f;
        [SerializeField] private float _maxPitch = 80f;

        private const float Gravity = 20f;
        private const float EyeBelowTop = 0.2f;

        private CharacterController _controller;
        private PlayerHealth _health;
        private const float DownedHeight = 0.82f; // on the deck (the capsule can't go below twice its radius)
        private float _pitch;

        /// <summary>Fall speed. Networked so resimulated ticks fall identically.</summary>
        [Networked] private float VerticalVelocity { get; set; }

        /// <summary>True while crouched. Networked so other players' bodies crouch too; Phase 4/5 noise checks read it.</summary>
        [Networked] public NetworkBool IsCrouching { get; private set; }

        /// <summary>True while sprinting -- Phase 5's AI noise detection will want to read this.</summary>
        [Networked] public NetworkBool IsSprinting { get; private set; }

        /// <summary>Where this player is looking, up/down, in degrees (positive is down). Networked for remote bodies.</summary>
        [Networked] public float AimPitch { get; private set; }

        public Transform CameraPivot => _cameraPivot;

        /// <summary>Degrees of turn per unit of look input.</summary>
        public float LookSensitivity => _lookSensitivity;

        /// <summary>
        /// The locally-owned player's PlayerController, or null before
        /// spawn/after despawn. Phase 3.4's VoiceClarityDriver needs this
        /// to know "how far is the listener" for every remote Speaker --
        /// there's exactly one local player per client, so a static
        /// reference is simpler and safer than a scene-wide FindObject
        /// search every frame per remote voice.
        /// </summary>
        public static PlayerController Local { get; private set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<PlayerHealth>();
        }

        public override void Spawned()
        {
            if (_cameraPivot != null)
            {
                // Only the locally-owned player needs a live camera --
                // remote copies on this client should not be rendering
                // from another player's eyes.
                _cameraPivot.gameObject.SetActive(HasInputAuthority);
            }

            if (HasInputAuthority)
            {
                Local = this;
                LocalInput.Ensure();
                LockCursor();

                LogFooting();
            }
        }

        /// <summary>One line on where we spawned and whether there's deck under us, for multiplayer bug reports.</summary>
        private void LogFooting()
        {
            var boot = FindAnyObjectByType<HullBreach.Gameplay.DiveSceneBootstrap>();
            bool deck = gameObject.scene.GetPhysicsScene().Raycast(transform.position + Vector3.up, Vector3.down, out RaycastHit hit, 5f);
            Debug.Log($"[PlayerController] local player at {transform.position} in scene '{gameObject.scene.name}', runner scene '{Runner.SimulationUnityScene.name}', " +
                      $"ship scene '{(boot != null ? boot.gameObject.scene.name : "none")}', deck below: {(deck ? hit.collider.name : "NONE")}");
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Local == this)
            {
                Local = null;
                UnlockCursor();
            }
        }

        /// <summary>Screenshot runs steer themselves: they leave the mouse alone so whoever's at the desk keeps their cursor.</summary>
        private static readonly bool NoGrab = System.Array.Exists(System.Environment.GetCommandLineArgs(),
            a => a == "-hbdiveshot" || a == "-hbmenushot" || a == "-hbnograb");

        public static void LockCursor()
        {
            if (NoGrab) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public override void FixedUpdateNetwork()
        {
            if (!GetInput(out NetworkInputData input))
            {
                return;
            }

            AimPitch = input.AimPitch;

            // Yaw (left/right look) rotates the whole networked body --
            // everyone needs to see which way you're facing.
            transform.Rotate(Vector3.up, input.LookDelta.x * _lookSensitivity);

            bool down = _health != null && _health.Downed;
            bool wantsCrouch = input.Buttons.IsSet(InputButton.Crouch) || down;
            bool wantsSprint = input.Buttons.IsSet(InputButton.Sprint) && !wantsCrouch;

            IsCrouching = wantsCrouch;
            IsSprinting = wantsSprint;

            _controller.height = Mathf.MoveTowards(_controller.height, down ? DownedHeight : wantsCrouch ? _crouchHeight : _standHeight, Runner.DeltaTime * 4f);
            // Keep the capsule's feet on the root so crouching shrinks it from the top, and the
            // eyes ride just under the top of the capsule.
            _controller.center = new Vector3(0f, _controller.height * 0.5f, 0f);
            if (_cameraPivot != null)
            {
                Vector3 eye = _cameraPivot.localPosition;
                eye.y = _controller.height - EyeBelowTop;
                _cameraPivot.localPosition = eye;
            }

            float speed = wantsCrouch ? _crouchSpeed : (wantsSprint ? _sprintSpeed : _walkSpeed);

            Vector3 moveDir = down ? Vector3.zero : transform.right * input.MoveDirection.x + transform.forward * input.MoveDirection.y;
            // Gravity: without it the player floated at the 1m spawn height, eyes up at the ceiling.
            VerticalVelocity = _controller.isGrounded ? -2f : VerticalVelocity - Gravity * Runner.DeltaTime;
            _controller.Move((moveDir * speed + Vector3.up * VerticalVelocity) * Runner.DeltaTime);
        }

        private void Update()
        {
            // Pitch (up/down look) is purely a local camera concern --
            // intentionally NOT networked, read directly off the mouse
            // every regular Unity frame (not gated on the fixed
            // simulation tick) for smooth, non-stepped mouse feel.
            if (!HasInputAuthority || _cameraPivot == null)
            {
                return;
            }

            if (LocalInput.Scripted)
            {
                LocalInput.ScriptPitch = Mathf.Clamp(LocalInput.ScriptPitch + FirstPersonView.TakeRecoil(), _minPitch, _maxPitch);
                _pitch = LocalInput.ScriptPitch;
                _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
                LocalInput.AimPitch = _pitch;
                return;
            }

            if (Mouse.current == null)
            {
                return;
            }

            // Escape opens the pause menu (HullBreach.UI.PauseMenu), which frees the cursor. If the
            // cursor got freed some other way (alt-tab), clicking back into the game re-locks it.
            if (Cursor.lockState != CursorLockMode.Locked && !HullBreach.UI.PauseMenu.IsOpen && Mouse.current.leftButton.wasPressedThisFrame)
            {
                LockCursor();
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                return; // don't read look input while the cursor is free -- same convention as Escape pausing look.
            }

            Vector2 delta = Mouse.current.delta.ReadValue() * HullBreach.UI.GameSettings.MouseSensitivity;
            float invert = HullBreach.UI.GameSettings.InvertY ? -1f : 1f;
            _pitch = Mathf.Clamp(_pitch - delta.y * _lookSensitivity * invert + FirstPersonView.TakeRecoil(), _minPitch, _maxPitch);
            _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            LocalInput.AimPitch = _pitch;
        }
    }
}
