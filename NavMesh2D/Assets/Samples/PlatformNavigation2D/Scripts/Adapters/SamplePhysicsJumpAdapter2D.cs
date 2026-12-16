// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Custom IMovementAdapter2D with foot-offset seating and ballistic jump/drop arcs for NPCs.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;

namespace PlatformNavigation2D.Samples.Adapters
{
    /// <summary>
    /// Example custom <see cref="IMovementAdapter2D"/> for ground and agile-jumper showcase NPCs.
    /// Separates visual body center offset from surface contact coordinates and executes parabolic
    /// <see cref="TraversalKind.Jump"/> arcs and gravity-accelerated <see cref="TraversalKind.Drop"/> descents.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SamplePhysicsJumpAdapter2D : MonoBehaviour, IMovementAdapter2D
    {
        private const float MinPositiveSpeed = 0.1f;

        [Header("Ground & Air Motion")]
        [Tooltip("Horizontal walking speed along surfaces in world units per second.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _walkSpeed = 4.5f;

        [Tooltip("Vertical offset from the actor's pivot to its foot contact point on the surface.")]
        [Min(0f)]
        [SerializeField] private float _footOffsetY = 0.42f;

        [Tooltip("Nominal travel speed along Jump links in world units per second.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _jumpSpeed = 6.2f;

        [Tooltip("Extra apex height above the higher anchor during Jump arcs in world units.")]
        [Min(0f)]
        [SerializeField] private float _jumpArcHeight = 1.4f;

        [Tooltip("Downward acceleration during Drop links in world units per second squared.")]
        [Min(1f)]
        [SerializeField] private float _dropGravity = 22f;

        [Tooltip("Vertical climbing speed along Ladder links in world units per second.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _ladderClimbSpeed = 3.6f;

        private Rigidbody2D _body;
        private bool _hasSavedGravityScale;
        private float _savedGravityScale = 1f;
        private bool _isExecutingTraversal;
        private int _activeToken;
        private TraversalSegment _activeSegment;
        private float _traversalDuration;
        private float _traversalElapsed;
        private Action<int> _onCompleted;

        /// <summary>
        /// Walk speed along surfaces in world units per second.
        /// </summary>
        public float WalkSpeed
        {
            get => _walkSpeed;
            set => _walkSpeed = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// Vertical foot offset from actor center to ground contact in world units.
        /// </summary>
        public float FootOffsetY
        {
            get => _footOffsetY;
            set => _footOffsetY = Mathf.Max(0f, value);
        }

        /// <inheritdoc />
        public Vector2 CurrentPosition
        {
            get
            {
                Vector3 pos = transform.position;
                return new Vector2(pos.x, pos.y - _footOffsetY);
            }
        }

        /// <inheritdoc />
        public bool IsExecutingTraversal => _isExecutingTraversal;

        private void Awake()
        {
            TryGetComponent(out _body);
        }

        private void OnDisable()
        {
            ClearTraversal();
        }

        /// <inheritdoc />
        public void MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            Vector2 nextFoot = Vector2.MoveTowards(CurrentPosition, command.TargetPoint, _walkSpeed * deltaTime);
            SetFootPosition(nextFoot);
        }

        /// <inheritdoc />
        public void StopMovement()
        {
            // No residual physics velocity in kinematic arc mode.
        }

        /// <inheritdoc />
        public void BeginTraversal(in ActiveTraversalInfo traversal, Action<int> onCompleted, Action<int> onFailed)
        {
            ClearTraversal();
            _activeSegment = traversal.Segment;
            _activeToken = traversal.ExecutionToken;
            _onCompleted = onCompleted;
            _traversalElapsed = 0f;

            if (_activeSegment.Kind == TraversalKind.Teleport)
            {
                SetFootPosition(_activeSegment.EndPosition);
                CompleteActiveTraversal();
                return;
            }

            if (_activeSegment.Kind == TraversalKind.Ladder)
            {
                SuspendBodyGravityForLadder();
            }

            _traversalDuration = ComputeDuration(_activeSegment);
            _isExecutingTraversal = true;
        }

        /// <inheritdoc />
        public void TickTraversal(in ActiveTraversalInfo traversal, float deltaTime)
        {
            if (!_isExecutingTraversal || traversal.ExecutionToken != _activeToken)
            {
                return;
            }

            _traversalElapsed += Mathf.Max(0f, deltaTime);
            float t = Mathf.Clamp01(_traversalElapsed / _traversalDuration);
            Vector2 footPosition = EvaluateArc(_activeSegment, t);
            SetFootPosition(footPosition);

            if (t >= 1f)
            {
                SetFootPosition(_activeSegment.EndPosition);
                CompleteActiveTraversal();
            }
        }

        /// <inheritdoc />
        public void CancelTraversal(int executionToken)
        {
            if (_isExecutingTraversal && _activeToken == executionToken)
            {
                ClearTraversal();
            }
        }

        private float ComputeDuration(in TraversalSegment segment)
        {
            if (segment.Kind == TraversalKind.Ladder || segment.Kind == TraversalKind.Climb)
            {
                return Mathf.Max(0.10f, segment.Length / Mathf.Max(MinPositiveSpeed, _ladderClimbSpeed));
            }

            if (segment.Kind == TraversalKind.Drop)
            {
                float dropHeight = Mathf.Max(0.2f, segment.StartPosition.y - segment.EndPosition.y);
                float fallTime = Mathf.Sqrt((2f * dropHeight) / _dropGravity);
                float horizontalTime = Mathf.Abs(segment.EndPosition.x - segment.StartPosition.x) / _walkSpeed;
                return Mathf.Max(0.08f, Mathf.Max(fallTime, horizontalTime));
            }

            float arcDist = Mathf.Max(0.25f, segment.Length + (_jumpArcHeight * 1.4f));
            return Mathf.Max(0.12f, arcDist / _jumpSpeed);
        }

        private Vector2 EvaluateArc(in TraversalSegment segment, float t)
        {
            Vector2 start = segment.StartPosition;
            Vector2 end = segment.EndPosition;

            if (segment.Kind == TraversalKind.Ladder || segment.Kind == TraversalKind.Climb)
            {
                return Vector2.Lerp(start, end, t);
            }

            if (segment.Kind == TraversalKind.Drop)
            {
                return new Vector2(Mathf.Lerp(start.x, end.x, t), Mathf.Lerp(start.y, end.y, t * t));
            }

            Vector2 linear = Vector2.Lerp(start, end, t);
            float peakOffset = Mathf.Max(start.y, end.y) + _jumpArcHeight - Mathf.Lerp(start.y, end.y, 0.5f);
            float arc = 4f * t * (1f - t) * Mathf.Max(_jumpArcHeight, peakOffset);
            return new Vector2(linear.x, linear.y + arc);
        }

        private void CompleteActiveTraversal()
        {
            int token = _activeToken;
            Action<int> callback = _onCompleted;
            ClearTraversal();
            callback?.Invoke(token);
        }

        private void ClearTraversal()
        {
            RestoreBodyGravityAfterLadder();
            _isExecutingTraversal = false;
            _activeToken = 0;
            _traversalDuration = 0f;
            _traversalElapsed = 0f;
            _onCompleted = null;
        }

        private void SuspendBodyGravityForLadder()
        {
            if (_body == null || _hasSavedGravityScale)
            {
                return;
            }

            _savedGravityScale = _body.gravityScale;
            _hasSavedGravityScale = true;
            _body.gravityScale = 0f;
            _body.linearVelocity = Vector2.zero;
        }

        private void RestoreBodyGravityAfterLadder()
        {
            if (_body == null || !_hasSavedGravityScale)
            {
                return;
            }

            _body.gravityScale = _savedGravityScale;
            _hasSavedGravityScale = false;
        }

        private void SetFootPosition(Vector2 footPosition)
        {
            Vector3 current = transform.position;
            transform.position = new Vector3(footPosition.x, footPosition.y + _footOffsetY, current.z);
        }
    }
}
