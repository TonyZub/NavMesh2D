// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reference zero-GC kinematic IMovementAdapter2D requiring no Rigidbody2D.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Traversal;

namespace PlatformNavigation2D.Unity.Adapters
{
    /// <summary>
    /// Reference zero-GC kinematic implementation of <see cref="IMovementAdapter2D"/> that drives
    /// <see cref="Transform.position"/> directly without requiring a <see cref="Rigidbody2D"/>
    /// (see ADR-006 section 3.3.3).
    /// </summary>
    /// <remarks>
    /// Supports flat ground, slopes, vertical walls, ceilings (with optional normal alignment),
    /// <see cref="TraversalKind.Step"/>, parabolic <see cref="TraversalKind.Jump"/>, gravity-accelerated
    /// <see cref="TraversalKind.Drop"/>, linear <see cref="TraversalKind.Climb"/>/<see cref="TraversalKind.Ladder"/>,
    /// and instant <see cref="TraversalKind.Teleport"/>.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Kinematic Surface Adapter 2D")]
    public sealed class KinematicSurfaceAdapter2D : MonoBehaviour, IMovementAdapter2D
    {
        private const float MinPositiveSpeed = 0.05f;
        private const float MinTraversalDuration = 0.02f;
        private const float NormalEpsilonSquared = 1e-8f;

        [Header("Surface Motion")]
        [Tooltip("Linear speed in world units per second when walking along surfaces.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _moveSpeed = 4f;

        [Tooltip("Linear speed in world units per second when traversing Step transitions.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _stepSpeed = 3.5f;

        [Tooltip("Rotate Transform.up toward the current surface outward normal (enable for wall/ceiling crawlers).")]
        [SerializeField] private bool _alignUpToSurfaceNormal = false;

        [Tooltip("Angular alignment speed in degrees per second when Align Up To Surface Normal is enabled.")]
        [Min(0f)]
        [SerializeField] private float _normalAlignmentDegreesPerSecond = 540f;

        [Header("Off-Mesh Traversals")]
        [Tooltip("Nominal travel speed in world units per second along parabolic Jump arcs.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _jumpSpeed = 5.5f;

        [Tooltip("Extra apex height in world units above the higher anchor during Jump traversals.")]
        [Min(0f)]
        [SerializeField] private float _jumpArcHeight = 1.2f;

        [Tooltip("Downward acceleration in world units per second squared during Drop traversals.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _dropGravity = 20f;

        [Tooltip("Linear speed in world units per second during Climb, Ladder, RidePlatform, and Custom links.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _climbSpeed = 3f;

        private bool _isExecutingTraversal;
        private int _activeExecutionToken;
        private TraversalSegment _activeSegment;
        private float _traversalDuration;
        private float _traversalElapsed;
        private Action<int> _onCompleted;
        private Action<int> _onFailed;

        /// <summary>
        /// Linear surface walk speed in world units per second.
        /// </summary>
        public float MoveSpeed
        {
            get => _moveSpeed;
            set => _moveSpeed = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// Linear step-up speed in world units per second.
        /// </summary>
        public float StepSpeed
        {
            get => _stepSpeed;
            set => _stepSpeed = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// Nominal jump travel speed in world units per second.
        /// </summary>
        public float JumpSpeed
        {
            get => _jumpSpeed;
            set => _jumpSpeed = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// Extra apex height in world units above the higher anchor for parabolic jumps.
        /// </summary>
        public float JumpArcHeight
        {
            get => _jumpArcHeight;
            set => _jumpArcHeight = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Downward acceleration in world units per second squared during drop links.
        /// </summary>
        public float DropGravity
        {
            get => _dropGravity;
            set => _dropGravity = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// Linear climb/ladder speed in world units per second.
        /// </summary>
        public float ClimbSpeed
        {
            get => _climbSpeed;
            set => _climbSpeed = Mathf.Max(MinPositiveSpeed, value);
        }

        /// <summary>
        /// When <c>true</c>, rotates <see cref="Transform.up"/> toward the active surface outward normal.
        /// </summary>
        public bool AlignUpToSurfaceNormal
        {
            get => _alignUpToSurfaceNormal;
            set => _alignUpToSurfaceNormal = value;
        }

        /// <inheritdoc />
        public Vector2 CurrentPosition
        {
            get
            {
                Vector3 pos = transform.position;
                return new Vector2(pos.x, pos.y);
            }
        }

        /// <inheritdoc />
        public bool IsExecutingTraversal => _isExecutingTraversal;

        private void OnDisable()
        {
            ClearTraversalState();
        }

        private void OnValidate()
        {
            _moveSpeed = Mathf.Max(MinPositiveSpeed, _moveSpeed);
            _stepSpeed = Mathf.Max(MinPositiveSpeed, _stepSpeed);
            _jumpSpeed = Mathf.Max(MinPositiveSpeed, _jumpSpeed);
            _jumpArcHeight = Mathf.Max(0f, _jumpArcHeight);
            _dropGravity = Mathf.Max(MinPositiveSpeed, _dropGravity);
            _climbSpeed = Mathf.Max(MinPositiveSpeed, _climbSpeed);
            _normalAlignmentDegreesPerSecond = Mathf.Max(0f, _normalAlignmentDegreesPerSecond);
        }

        /// <inheritdoc />
        public void MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            float speed = command.CurrentKind == TraversalKind.Step ? _stepSpeed : _moveSpeed;
            Vector2 current = CurrentPosition;
            Vector2 next = Vector2.MoveTowards(current, command.TargetPoint, speed * deltaTime);
            SetPosition2D(next);

            if (_alignUpToSurfaceNormal)
            {
                AlignUpTowards(command.DesiredSurfaceNormal, deltaTime);
            }
        }

        /// <inheritdoc />
        public void StopMovement()
        {
            // Kinematic adapter has no residual physics velocity to clear.
        }

        /// <inheritdoc />
        public void BeginTraversal(
            in ActiveTraversalInfo traversal,
            Action<int> onCompleted,
            Action<int> onFailed)
        {
            ClearTraversalState();

            _activeSegment = traversal.Segment;
            _activeExecutionToken = traversal.ExecutionToken;
            _onCompleted = onCompleted;
            _onFailed = onFailed;
            _traversalElapsed = 0f;

            if (_activeSegment.Kind == TraversalKind.Teleport)
            {
                SetPosition2D(_activeSegment.EndPosition);
                if (_alignUpToSurfaceNormal)
                {
                    AlignUpImmediately(_activeSegment.EndNormal);
                }

                CompleteActiveTraversal();
                return;
            }

            _traversalDuration = ComputeTraversalDuration(_activeSegment);
            _isExecutingTraversal = true;
        }

        /// <inheritdoc />
        public void TickTraversal(in ActiveTraversalInfo traversal, float deltaTime)
        {
            if (!_isExecutingTraversal || traversal.ExecutionToken != _activeExecutionToken)
            {
                return;
            }

            if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
            {
                _traversalElapsed += deltaTime;
            }

            float t = _traversalDuration > 0f ? Mathf.Clamp01(_traversalElapsed / _traversalDuration) : 1f;
            Vector2 position = EvaluateTraversalPosition(_activeSegment, t);
            SetPosition2D(position);

            if (_alignUpToSurfaceNormal)
            {
                Vector2 targetNormal = Vector2.Lerp(_activeSegment.StartNormal, _activeSegment.EndNormal, t);
                AlignUpTowards(targetNormal, deltaTime);
            }

            if (t >= 1f)
            {
                SetPosition2D(_activeSegment.EndPosition);
                CompleteActiveTraversal();
            }
        }

        /// <inheritdoc />
        public void CancelTraversal(int executionToken)
        {
            if (!_isExecutingTraversal || _activeExecutionToken != executionToken)
            {
                return;
            }

            ClearTraversalState();
        }

        private float ComputeTraversalDuration(in TraversalSegment segment)
        {
            float distance = Mathf.Max(segment.Length, 0.01f);
            switch (segment.Kind)
            {
                case TraversalKind.Jump:
                {
                    float arcLength = distance + (_jumpArcHeight * 1.5f);
                    return Mathf.Max(MinTraversalDuration, arcLength / _jumpSpeed);
                }

                case TraversalKind.Drop:
                {
                    float dropHeight = Mathf.Max(0.1f, segment.StartPosition.y - segment.EndPosition.y);
                    float fallTime = Mathf.Sqrt((2f * dropHeight) / _dropGravity);
                    float horizontalTime = Mathf.Abs(segment.EndPosition.x - segment.StartPosition.x) / _moveSpeed;
                    return Mathf.Max(MinTraversalDuration, Mathf.Max(fallTime, horizontalTime));
                }

                default:
                    return Mathf.Max(MinTraversalDuration, distance / _climbSpeed);
            }
        }

        private Vector2 EvaluateTraversalPosition(in TraversalSegment segment, float t)
        {
            Vector2 start = segment.StartPosition;
            Vector2 end = segment.EndPosition;

            switch (segment.Kind)
            {
                case TraversalKind.Jump:
                {
                    Vector2 linear = Vector2.Lerp(start, end, t);
                    float peakOffset = Mathf.Max(start.y, end.y) + _jumpArcHeight - Mathf.Lerp(start.y, end.y, 0.5f);
                    float arc = 4f * t * (1f - t) * Mathf.Max(_jumpArcHeight, peakOffset);
                    return new Vector2(linear.x, linear.y + arc);
                }

                case TraversalKind.Drop:
                {
                    float x = Mathf.Lerp(start.x, end.x, t);
                    float y = Mathf.Lerp(start.y, end.y, t * t);
                    return new Vector2(x, y);
                }

                default:
                    return Vector2.Lerp(start, end, t);
            }
        }

        private void CompleteActiveTraversal()
        {
            int token = _activeExecutionToken;
            Action<int> callback = _onCompleted;
            ClearTraversalState();
            callback?.Invoke(token);
        }

        private void ClearTraversalState()
        {
            _isExecutingTraversal = false;
            _activeExecutionToken = 0;
            _traversalDuration = 0f;
            _traversalElapsed = 0f;
            _onCompleted = null;
            _onFailed = null;
        }

        private void SetPosition2D(Vector2 position)
        {
            Vector3 current = transform.position;
            transform.position = new Vector3(position.x, position.y, current.z);
        }

        private void AlignUpTowards(Vector2 desiredNormal, float deltaTime)
        {
            if (desiredNormal.sqrMagnitude <= NormalEpsilonSquared)
            {
                return;
            }

            float targetAngle = Mathf.Atan2(desiredNormal.y, desiredNormal.x) * Mathf.Rad2Deg - 90f;
            Quaternion targetRotation = Quaternion.Euler(0f, 0f, targetAngle);
            float maxStep = _normalAlignmentDegreesPerSecond > 0f
                ? _normalAlignmentDegreesPerSecond * deltaTime
                : 360f;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, maxStep);
        }

        private void AlignUpImmediately(Vector2 desiredNormal)
        {
            if (desiredNormal.sqrMagnitude <= NormalEpsilonSquared)
            {
                return;
            }

            float targetAngle = Mathf.Atan2(desiredNormal.y, desiredNormal.x) * Mathf.Rad2Deg - 90f;
            transform.rotation = Quaternion.Euler(0f, 0f, targetAngle);
        }
    }
}
