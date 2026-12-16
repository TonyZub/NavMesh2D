// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Playable 2D platformer controller and interactive hotkey driver for the showcase demo.

using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.AI;
using PlatformNavigation2D.Samples.UI;
using PlatformNavigation2D.Samples.World;

namespace PlatformNavigation2D.Samples.Player
{
    /// <summary>
    /// Responsive 2D platformer player controller for the Interactive Showcase scene.
    /// Demonstrates a moving target for NPC agents plus live toggling of a <see cref="NavigationLink2D"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class SamplePlayerController2D : MonoBehaviour
    {
        private const float GroundCheckRadius = 0.16f;
        private const float GroundProbeOffsetY = -0.45f;

        [Header("Locomotion")]
        [Tooltip("Horizontal run speed in world units per second.")]
        [Min(0.5f)]
        [SerializeField] private float _moveSpeed = 6.5f;

        [Tooltip("Upward jump impulse velocity in world units per second.")]
        [Min(1f)]
        [SerializeField] private float _jumpVelocity = 11.5f;

        [Tooltip("Extra downward speed applied while holding Down in mid-air.")]
        [Min(0f)]
        [SerializeField] private float _fastFallAcceleration = 18f;

        [Tooltip("Physics2D layers treated as solid ground for jump resets.")]
        [SerializeField] private LayerMask _groundLayers = ~0;

        [Header("Showcase Interactions")]
        [Tooltip("Optional off-mesh link toggled with the E key to demonstrate runtime PathInvalidated.")]
        [SerializeField] private NavigationLink2D _toggleableLink;

        [Tooltip("Optional dynamic door toggled with the F key to demonstrate 0 B GC NavigationObstacle2D.")]
        [SerializeField] private SampleDoorController2D _doorController;

        [Tooltip("Optional NPC brains switched between Patrol and Chase with the Tab key.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = System.Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Optional runtime path visualizer toggled with the V key.")]
        [SerializeField] private SampleRuntimePathVisualizer2D _pathVisualizer;

        private Rigidbody2D _body;
        private float _horizontalInput;
        private bool _jumpQueued;
        private bool _holdingDown;
        private bool _isGrounded;

        /// <summary>
        /// Returns <c>true</c> while the player is standing on a ground collider.
        /// </summary>
        public bool IsGrounded => _isGrounded;

        /// <summary>
        /// Optional <see cref="NavigationLink2D"/> toggled by the player during the showcase.
        /// </summary>
        public NavigationLink2D ToggleableLink
        {
            get => _toggleableLink;
            set => _toggleableLink = value;
        }

        /// <summary>
        /// Optional <see cref="SampleDoorController2D"/> toggled with the F key during the showcase.
        /// </summary>
        public SampleDoorController2D DoorController
        {
            get => _doorController;
            set => _doorController = value;
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
        }

        private void Update()
        {
            ReadMovementInput();
            ProcessShowcaseHotkeys();
        }

        private void FixedUpdate()
        {
            UpdateGroundState();
            ApplyHorizontalMotion();
            ApplyVerticalMotion(Time.fixedDeltaTime);
        }

        /// <summary>
        /// Assigns showcase scene references for hotkey interactions.
        /// </summary>
        /// <param name="toggleableLink">Off-mesh link toggled via the E key.</param>
        /// <param name="npcBrains">NPC brains toggled between Patrol and Chase via Tab.</param>
        /// <param name="pathVisualizer">Runtime path overlay toggled via V.</param>
        /// <param name="doorController">Optional dynamic door toggled via F.</param>
        public void ConfigureShowcaseBindings(
            NavigationLink2D toggleableLink,
            SampleNpcBrain2D[] npcBrains,
            SampleRuntimePathVisualizer2D pathVisualizer,
            SampleDoorController2D doorController = null)
        {
            _toggleableLink = toggleableLink;
            _npcBrains = npcBrains ?? System.Array.Empty<SampleNpcBrain2D>();
            _pathVisualizer = pathVisualizer;
            _doorController = doorController;
        }

        /// <summary>
        /// Toggles the linked showcase <see cref="NavigationLink2D"/> in <c>O(1)</c> without rebaking.
        /// </summary>
        public void ToggleBridgeLink()
        {
            if (_toggleableLink != null)
            {
                _toggleableLink.LinkEnabled = !_toggleableLink.LinkEnabled;
            }
        }

        /// <summary>
        /// Toggles the linked showcase <see cref="SampleDoorController2D"/> in <c>O(1)</c> with 0 B GC.
        /// </summary>
        public void ToggleDoor()
        {
            if (_doorController != null)
            {
                _doorController.ToggleDoor();
            }
        }

        /// <summary>
        /// Cycles all bound showcase NPCs between Patrol and ChasePlayer modes.
        /// </summary>
        public void ToggleNpcBehaviorMode()
        {
            if (_npcBrains == null || _npcBrains.Length == 0)
            {
                return;
            }

            SampleNpcMode nextMode = _npcBrains[0] != null && _npcBrains[0].Mode == SampleNpcMode.ChasePlayer
                ? SampleNpcMode.Patrol
                : SampleNpcMode.ChasePlayer;

            for (int i = 0; i < _npcBrains.Length; i++)
            {
                if (_npcBrains[i] != null)
                {
                    _npcBrains[i].Mode = nextMode;
                }
            }
        }

        private void ReadMovementInput()
        {
            _horizontalInput = ReadHorizontalAxis();
            _holdingDown = ReadDownHeld();

            if (ReadJumpPressed())
            {
                _jumpQueued = true;
            }
        }

        private void ProcessShowcaseHotkeys()
        {
            if (ReadToggleLinkPressed())
            {
                ToggleBridgeLink();
            }

            if (ReadToggleDoorPressed())
            {
                ToggleDoor();
            }

            if (ReadToggleModePressed())
            {
                ToggleNpcBehaviorMode();
            }

            if (ReadTogglePathsPressed() && _pathVisualizer != null)
            {
                _pathVisualizer.IsVisible = !_pathVisualizer.IsVisible;
            }
        }

        private void UpdateGroundState()
        {
            Vector2 probe = (Vector2)transform.position + new Vector2(0f, GroundProbeOffsetY);
            Collider2D hit = Physics2D.OverlapCircle(probe, GroundCheckRadius, _groundLayers);
            _isGrounded = hit != null && hit.gameObject != gameObject;
        }

        private void ApplyHorizontalMotion()
        {
            Vector2 velocity = _body.linearVelocity;
            velocity.x = _horizontalInput * _moveSpeed;
            _body.linearVelocity = velocity;
        }

        private void ApplyVerticalMotion(float fixedDeltaTime)
        {
            Vector2 velocity = _body.linearVelocity;
            if (_jumpQueued && _isGrounded)
            {
                velocity.y = _jumpVelocity;
                _isGrounded = false;
            }

            _jumpQueued = false;

            if (_holdingDown && !_isGrounded)
            {
                velocity.y -= _fastFallAcceleration * fixedDeltaTime;
            }

            _body.linearVelocity = velocity;
        }

        private static float ReadHorizontalAxis()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return 0f;
            }

            float left = (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) ? -1f : 0f;
            float right = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f;
            return left + right;
#else
            return Input.GetAxisRaw("Horizontal");
#endif
        }

        private static bool ReadJumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null
                && (keyboard.spaceKey.wasPressedThisFrame
                    || keyboard.wKey.wasPressedThisFrame
                    || keyboard.upArrowKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
#endif
        }

        private static bool ReadDownHeld()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed);
#else
            return Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
#endif
        }

        private static bool ReadToggleLinkPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        private static bool ReadToggleDoorPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.fKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }

        private static bool ReadToggleModePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.tabKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Tab);
#endif
        }

        private static bool ReadTogglePathsPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.vKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.V);
#endif
        }
    }
}
