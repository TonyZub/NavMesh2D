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
using PlatformNavigation2D.Samples.Visuals;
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
        private const float GroundCastWidth = 0.42f;
        private const float GroundCastHeight = 0.06f;
        private const float GroundCastOriginOffsetY = 0.08f;
        private const float GroundCastDistance = 0.18f;
        private const float GroundedGraceSeconds = 0.08f;
        private const float JumpUngroundedSeconds = 0.08f;
        private const float MaxLandingNormalVelocity = 1.2f;
        private const float MaxSlopeCrestNormalVelocity = 4.5f;
        private const float MinGroundNormalY = 0.38f;
        private const float LadderCenterAlignSpeed = 10.0f;
        private const float InputDeadzone = 0.05f;

        [Header("Locomotion")]
        [Tooltip("Horizontal run speed in world units per second.")]
        [Min(0.5f)]
        [SerializeField] private float _moveSpeed = 6.5f;

        [Tooltip("Upward jump impulse velocity in world units per second.")]
        [Min(1f)]
        [SerializeField] private float _jumpVelocity = 11.5f;

        [Tooltip("Vertical climbing speed on SampleLadder2D in world units per second.")]
        [Min(0.5f)]
        [SerializeField] private float _ladderClimbSpeed = 4.0f;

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

        [Tooltip("Optional showcase camera toggled between Overview and FollowPlayer with the C key.")]
        [SerializeField] private SampleShowcaseCamera2D _showcaseCamera;

        [Tooltip("Optional Click-to-Move target beacon activated when cycling to MoveToBeacon mode.")]
        [SerializeField] private SampleTargetBeacon2D _targetBeacon;

        [Tooltip("Optional NPC brains cycled across Patrol, ChasePlayer, and MoveToBeacon with Tab.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = System.Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Optional runtime path visualizer toggled with the V key.")]
        [SerializeField] private SampleRuntimePathVisualizer2D _pathVisualizer;

        private readonly RaycastHit2D[] _groundHitBuffer = new RaycastHit2D[8];

        private Rigidbody2D _body;
        private Collider2D _playerCollider;
        private Collider2D _ignoredHatchCollider;
        private Collider2D _cachedGroundCollider;
        private SampleMovingPlatform2D _groundMovingPlatform;
        private ContactFilter2D _groundFilter;
        private float _defaultGravityScale = 2.6f;
        private float _horizontalInput;
        private float _verticalInput;
        private float _groundedGraceRemaining;
        private float _jumpUngroundedRemaining;
        private Vector2 _groundNormal = Vector2.up;
        private bool _jumpQueued;
        private bool _holdingDown;
        private bool _isGrounded;
        private bool _isClimbingLadder;
        private SampleLadder2D _overlappingLadder;

        /// <summary>
        /// Returns <c>true</c> while the player is standing on a ground collider.
        /// </summary>
        public bool IsGrounded => _isGrounded;

        /// <summary>
        /// Returns <c>true</c> while grounded or within a brief downhill slope grace window so
        /// animations never flicker into Fall while traversing convex slope seams.
        /// </summary>
        public bool IsVisuallyGrounded => _isGrounded || _groundedGraceRemaining > 0f;

        /// <summary>
        /// Returns <c>true</c> while the player is actively climbing a <see cref="SampleLadder2D"/>.
        /// </summary>
        public bool IsClimbingLadder => _isClimbingLadder;

        /// <summary>
        /// Current horizontal movement input axis in <c>[-1, 1]</c>.
        /// </summary>
        public float HorizontalInput => _horizontalInput;

        /// <summary>
        /// Current linear velocity of the player physics body.
        /// </summary>
        public Vector2 CurrentVelocity => _body != null ? _body.linearVelocity : Vector2.zero;

        /// <summary>
        /// World-space linear velocity of the moving platform currently supporting the player, or zero.
        /// </summary>
        public Vector2 GroundPlatformVelocity =>
            (_isGrounded && _groundMovingPlatform != null) ? _groundMovingPlatform.CurrentVelocity : Vector2.zero;

        /// <summary>
        /// Player linear velocity relative to any supporting moving platform.
        /// </summary>
        public Vector2 RelativeVelocity => CurrentVelocity - GroundPlatformVelocity;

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
            _playerCollider = GetComponent<Collider2D>();
            if (_body != null)
            {
                _defaultGravityScale = _body.gravityScale > 0f ? _body.gravityScale : 2.6f;
                _body.interpolation = RigidbodyInterpolation2D.Interpolate;
                _body.freezeRotation = true;
            }

            _groundFilter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = _groundLayers
            };
        }

        private void OnDisable()
        {
            ExitLadderMode();
        }

        private void Update()
        {
            ReadMovementInput();
            ProcessShowcaseHotkeys();
        }

        private void FixedUpdate()
        {
            float fixedDeltaTime = Time.fixedDeltaTime;
            UpdateGroundState(fixedDeltaTime);
            UpdateLadderState();
            if (_isClimbingLadder)
            {
                ApplyLadderMotion();
                return;
            }

            ApplyGroundAndAirMotion(fixedDeltaTime);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other != null && other.TryGetComponent(out SampleLadder2D ladder))
            {
                _overlappingLadder = ladder;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (other != null
                && other.TryGetComponent(out SampleLadder2D ladder)
                && ReferenceEquals(_overlappingLadder, ladder))
            {
                _overlappingLadder = null;
                ExitLadderMode();
            }
        }

        /// <summary>
        /// Assigns showcase scene references for hotkey interactions.
        /// </summary>
        /// <param name="toggleableLink">Off-mesh link toggled via the E key.</param>
        /// <param name="npcBrains">NPC brains cycled via Tab.</param>
        /// <param name="pathVisualizer">Runtime path overlay toggled via V.</param>
        /// <param name="doorController">Optional dynamic door toggled via F.</param>
        /// <param name="showcaseCamera">Optional camera toggled via C.</param>
        /// <param name="targetBeacon">Optional Click-to-Move target beacon.</param>
        public void ConfigureShowcaseBindings(
            NavigationLink2D toggleableLink,
            SampleNpcBrain2D[] npcBrains,
            SampleRuntimePathVisualizer2D pathVisualizer,
            SampleDoorController2D doorController = null,
            SampleShowcaseCamera2D showcaseCamera = null,
            SampleTargetBeacon2D targetBeacon = null)
        {
            _toggleableLink = toggleableLink;
            _npcBrains = npcBrains ?? System.Array.Empty<SampleNpcBrain2D>();
            _pathVisualizer = pathVisualizer;
            _doorController = doorController;
            _showcaseCamera = showcaseCamera;
            _targetBeacon = targetBeacon;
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
        /// Toggles the showcase camera between FullArena overview and FollowPlayer modes.
        /// </summary>
        public void ToggleCameraMode()
        {
            if (_showcaseCamera != null)
            {
                _showcaseCamera.ToggleMode();
            }
        }

        /// <summary>
        /// Cycles all bound showcase NPCs across Patrol, ChasePlayer, and MoveToBeacon modes.
        /// </summary>
        public void ToggleNpcBehaviorMode()
        {
            if (_npcBrains == null || _npcBrains.Length == 0)
            {
                return;
            }

            SampleNpcMode current = _npcBrains[0] != null ? _npcBrains[0].Mode : SampleNpcMode.Patrol;
            SampleNpcMode nextMode = current == SampleNpcMode.Patrol
                ? SampleNpcMode.ChasePlayer
                : (current == SampleNpcMode.ChasePlayer ? SampleNpcMode.MoveToBeacon : SampleNpcMode.Patrol);

            if (nextMode == SampleNpcMode.MoveToBeacon)
            {
                _targetBeacon?.EnsureVisibleForBeaconMode();
            }
            else
            {
                _targetBeacon?.HideBeacon();
            }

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
            _verticalInput = ReadVerticalAxis();
            _holdingDown = _verticalInput < -0.5f;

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

            if (ReadToggleCameraPressed())
            {
                ToggleCameraMode();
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

        private void UpdateLadderState()
        {
            if (_overlappingLadder == null)
            {
                ExitLadderMode();
                return;
            }

            float playerY = transform.position.y;
            float topSurfaceY = ResolveLadderTopSurfaceY(_overlappingLadder);
            if (!_isClimbingLadder)
            {
                bool climbingUpFromShaft = _verticalInput > 0.25f && playerY < topSurfaceY - 0.12f;
                bool climbingDownFromTopOrShaft = _verticalInput < -0.25f
                    && (playerY > _overlappingLadder.BottomY + 0.18f || !_isGrounded);

                if (climbingUpFromShaft || climbingDownFromTopOrShaft)
                {
                    bool ignoreTopHatch = _verticalInput < -0.25f && playerY >= topSurfaceY - 0.45f;
                    EnterLadderMode(ignoreTopHatch, topSurfaceY);
                }
            }

            if (!_isClimbingLadder)
            {
                return;
            }

            if (_jumpQueued)
            {
                ExitLadderMode();
                Vector2 jumpVel = _body.linearVelocity;
                jumpVel.y = _jumpVelocity * 0.85f;
                _body.linearVelocity = jumpVel;
                _groundedGraceRemaining = 0f;
                _jumpUngroundedRemaining = JumpUngroundedSeconds;
                _jumpQueued = false;
                return;
            }

            // Reached the very top of the ladder while climbing up: step cleanly onto the top hatch.
            if (playerY >= topSurfaceY + 0.02f && _verticalInput > 0f)
            {
                Vector3 pos = transform.position;
                transform.position = new Vector3(pos.x, topSurfaceY + 0.03f, pos.z);
                ExitLadderMode();
                return;
            }

            // Reached the lower floor while climbing down: exit ladder onto solid ground.
            if (playerY <= _overlappingLadder.BottomY + 0.06f && _verticalInput < 0f && _isGrounded)
            {
                ExitLadderMode();
            }
        }

        private static float ResolveLadderTopSurfaceY(SampleLadder2D ladder)
        {
            if (ladder == null)
            {
                return 0f;
            }

            if (ladder.TopHatchCollider != null)
            {
                return Mathf.Max(ladder.TopY, ladder.TopHatchCollider.bounds.max.y);
            }

            return ladder.TopY;
        }

        private void EnterLadderMode(bool ignoreTopHatch, float topSurfaceY)
        {
            _isClimbingLadder = true;
            _groundedGraceRemaining = 0f;
            if (_body != null)
            {
                _body.gravityScale = 0f;
                _body.linearVelocity = Vector2.zero;
            }

            if (ignoreTopHatch && _overlappingLadder != null && _overlappingLadder.TopHatchCollider != null)
            {
                SetIgnoredHatchCollider(_overlappingLadder.TopHatchCollider);
                Vector3 pos = transform.position;
                if (pos.y >= topSurfaceY - 0.05f)
                {
                    transform.position = new Vector3(
                        _overlappingLadder.CenterX,
                        topSurfaceY - 0.08f,
                        pos.z);
                }
            }
        }

        private void ExitLadderMode()
        {
            RestoreIgnoredHatchCollider();
            if (!_isClimbingLadder)
            {
                return;
            }

            _isClimbingLadder = false;
            if (_body != null)
            {
                _body.gravityScale = _defaultGravityScale;
            }
        }

        private void SetIgnoredHatchCollider(Collider2D hatchCollider)
        {
            if (ReferenceEquals(_ignoredHatchCollider, hatchCollider))
            {
                return;
            }

            RestoreIgnoredHatchCollider();
            if (_playerCollider != null && hatchCollider != null)
            {
                Physics2D.IgnoreCollision(_playerCollider, hatchCollider, true);
                _ignoredHatchCollider = hatchCollider;
            }
        }

        private void RestoreIgnoredHatchCollider()
        {
            if (_playerCollider != null && _ignoredHatchCollider != null)
            {
                Physics2D.IgnoreCollision(_playerCollider, _ignoredHatchCollider, false);
            }

            _ignoredHatchCollider = null;
        }

        private void ApplyLadderMotion()
        {
            if (_body == null || _overlappingLadder == null)
            {
                return;
            }

            float alignX = (_overlappingLadder.CenterX - transform.position.x) * LadderCenterAlignSpeed;
            float horizontalVel = Mathf.Abs(_horizontalInput) > 0.1f
                ? _horizontalInput * (_moveSpeed * 0.45f)
                : alignX;

            _body.linearVelocity = new Vector2(horizontalVel, _verticalInput * _ladderClimbSpeed);
            _jumpQueued = false;
        }

        private void UpdateGroundState(float fixedDeltaTime)
        {
            _groundFilter.SetLayerMask(_groundLayers);
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, GroundCastOriginOffsetY);
            int hitCount = Physics2D.BoxCast(
                origin,
                new Vector2(GroundCastWidth, GroundCastHeight),
                0f,
                Vector2.down,
                _groundFilter,
                _groundHitBuffer,
                GroundCastDistance);

            _jumpUngroundedRemaining = Mathf.Max(0f, _jumpUngroundedRemaining - fixedDeltaTime);
            bool foundGround = false;
            Collider2D bestCollider = null;
            Vector2 bestNormal = Vector2.up;
            float bestDistance = float.MaxValue;
            Vector2 velocity = _body != null ? _body.linearVelocity : Vector2.zero;
            float verticalVel = velocity.y;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = _groundHitBuffer[i];
                Collider2D col = hit.collider;
                if (col == null || col.gameObject == gameObject || ReferenceEquals(col, _ignoredHatchCollider))
                {
                    continue;
                }

                if (hit.normal.y < MinGroundNormalY)
                {
                    continue;
                }

                // Do not treat passing upward through a one-way platform as grounded.
                if (col.usedByEffector && verticalVel > 0.35f)
                {
                    continue;
                }

                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    bestCollider = col;
                    bestNormal = hit.normal;
                    foundGround = true;
                }
            }

            if (!ReferenceEquals(bestCollider, _cachedGroundCollider))
            {
                _cachedGroundCollider = bestCollider;
                _groundMovingPlatform = bestCollider != null
                    ? bestCollider.GetComponentInParent<SampleMovingPlatform2D>()
                    : null;
            }

            Vector2 platformVelocity = _groundMovingPlatform != null
                ? _groundMovingPlatform.CurrentVelocity
                : Vector2.zero;

            // Evaluate velocity along the surface normal relative to any moving platform so uphill
            // slope-tangent motion stays grounded while jumping detaches cleanly.
            float normalVel = Vector2.Dot(velocity - platformVelocity, bestNormal);
            float maxAllowedNormalVel = _isGrounded
                ? MaxSlopeCrestNormalVelocity
                : MaxLandingNormalVelocity;

            if (foundGround && _jumpUngroundedRemaining <= 0f && normalVel <= maxAllowedNormalVel)
            {
                _isGrounded = true;
                _groundNormal = bestNormal;
                _groundedGraceRemaining = GroundedGraceSeconds;
            }
            else
            {
                _isGrounded = false;
                _groundNormal = Vector2.up;
                _groundedGraceRemaining = Mathf.Max(0f, _groundedGraceRemaining - fixedDeltaTime);
            }
        }

        private void ApplyGroundAndAirMotion(float fixedDeltaTime)
        {
            if (_body == null)
            {
                return;
            }

            bool hasHorizontalInput = Mathf.Abs(_horizontalInput) >= InputDeadzone;
            bool canJump = _jumpQueued && (_isGrounded || _groundedGraceRemaining > 0f);
            Vector2 platformVelocity = GroundPlatformVelocity;

            if (canJump)
            {
                _body.gravityScale = _defaultGravityScale;
                _body.linearVelocity = new Vector2(
                    (_horizontalInput * _moveSpeed) + platformVelocity.x,
                    _jumpVelocity + Mathf.Max(0f, platformVelocity.y));
                _isGrounded = false;
                _groundedGraceRemaining = 0f;
                _jumpUngroundedRemaining = JumpUngroundedSeconds;
                _jumpQueued = false;
                return;
            }

            _jumpQueued = false;

            // Cancel gravity micro-slide while resting stationary on flat, sloped, or moving ground.
            if (_isGrounded && !hasHorizontalInput)
            {
                _body.gravityScale = 0f;
                _body.linearVelocity = platformVelocity;
                return;
            }

            _body.gravityScale = _defaultGravityScale;

            if (_isGrounded && hasHorizontalInput)
            {
                // Follow ground tangent smoothly so running up or down slopes never bounces at vertices.
                Vector2 tangent = new Vector2(_groundNormal.y, -_groundNormal.x);
                if (tangent.x < 0f)
                {
                    tangent = -tangent;
                }

                Vector2 slopeVelocity = tangent * (_horizontalInput * _moveSpeed);
                slopeVelocity -= _groundNormal * 0.65f;
                _body.linearVelocity = slopeVelocity + platformVelocity;
                return;
            }

            Vector2 airVelocity = _body.linearVelocity;
            airVelocity.x = _horizontalInput * _moveSpeed;
            if (_holdingDown)
            {
                airVelocity.y -= _fastFallAcceleration * fixedDeltaTime;
            }

            _body.linearVelocity = airVelocity;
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

        private static float ReadVerticalAxis()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return 0f;
            }

            float up = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) ? 1f : 0f;
            float down = (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) ? -1f : 0f;
            return up + down;
#else
            return Input.GetAxisRaw("Vertical");
#endif
        }

        private static bool ReadJumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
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

        private static bool ReadToggleCameraPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.cKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.C);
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
