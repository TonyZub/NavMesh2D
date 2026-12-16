// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Custom IMovementAdapter2D with gravity compensation for wall and ceiling crawler NPCs.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;

namespace PlatformNavigation2D.Samples.Adapters
{
    /// <summary>
    /// Example custom <see cref="IMovementAdapter2D"/> for the <c>Wall / Ceiling Crawler</c> showcase NPC.
    /// Demonstrates gravity compensation and smooth normal alignment (0 deg floor, 90 deg wall, 180 deg ceiling)
    /// cleanly separated from the core navigation library (see ADR-003 section 3.5 and ADR-006).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleCrawlerMovementAdapter2D : MonoBehaviour, IMovementAdapter2D
    {
        private const float MinPositiveSpeed = 0.1f;
        private const float NormalEpsilonSquared = 1e-8f;

        [Header("Crawler Adhesion")]
        [Tooltip("Surface crawling speed along floors, walls, and ceilings in world units per second.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _crawlSpeed = 3.4f;

        [Tooltip("Angular alignment speed in degrees per second when wrapping around corners.")]
        [Min(30f)]
        [SerializeField] private float _alignDegreesPerSecond = 540f;

        [Tooltip("Optional radial offset along the outward surface normal to seat sprite feet on surfaces.")]
        [Min(0f)]
        [SerializeField] private float _surfaceOffset = 0.25f;

        [Tooltip("Off-mesh climb/drop speed in world units per second.")]
        [Min(MinPositiveSpeed)]
        [SerializeField] private float _linkTravelSpeed = 4.2f;

        private Rigidbody2D _body;
        private Vector2 _currentNormal = Vector2.up;
        private bool _isExecutingTraversal;
        private int _activeToken;
        private TraversalSegment _activeSegment;
        private float _traversalDuration;
        private float _traversalElapsed;
        private Action<int> _onCompleted;

        /// <inheritdoc />
        public Vector2 CurrentPosition
        {
            get
            {
                Vector3 pos = transform.position;
                return new Vector2(pos.x, pos.y) - (_currentNormal * _surfaceOffset);
            }
        }

        /// <inheritdoc />
        public bool IsExecutingTraversal => _isExecutingTraversal;

        /// <summary>
        /// Current unit outward surface normal tracked by this crawler (0 deg floor, 90 deg wall, 180 deg ceiling).
        /// </summary>
        public Vector2 CurrentNormal => _currentNormal;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            if (_body != null)
            {
                // Compensate global gravity in the external controller so the crawler adheres to walls/ceilings.
                _body.gravityScale = 0f;
                _body.linearVelocity = Vector2.zero;
            }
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

            Vector2 surfacePos = Vector2.MoveTowards(CurrentPosition, command.TargetPoint, _crawlSpeed * deltaTime);
            UpdateNormal(command.DesiredSurfaceNormal, deltaTime);
            ApplySurfaceTransform(surfacePos);
        }

        /// <inheritdoc />
        public void StopMovement()
        {
            if (_body != null)
            {
                _body.linearVelocity = Vector2.zero;
            }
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
                _currentNormal = NormalizeOrDefault(_activeSegment.EndNormal, Vector2.up);
                ApplySurfaceTransform(_activeSegment.EndPosition);
                CompleteActiveTraversal();
                return;
            }

            _traversalDuration = Mathf.Max(0.05f, _activeSegment.Length / _linkTravelSpeed);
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
            Vector2 surfacePos = Vector2.Lerp(_activeSegment.StartPosition, _activeSegment.EndPosition, t);
            Vector2 targetNormal = Vector2.Lerp(_activeSegment.StartNormal, _activeSegment.EndNormal, t);
            UpdateNormal(targetNormal, deltaTime);
            ApplySurfaceTransform(surfacePos);

            if (t >= 1f)
            {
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

        private void UpdateNormal(Vector2 desiredNormal, float deltaTime)
        {
            Vector2 target = NormalizeOrDefault(desiredNormal, _currentNormal);
            float currentAngle = Mathf.Atan2(_currentNormal.y, _currentNormal.x) * Mathf.Rad2Deg;
            float targetAngle = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
            float nextAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, _alignDegreesPerSecond * deltaTime);
            float radians = nextAngle * Mathf.Deg2Rad;
            _currentNormal = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }

        private void ApplySurfaceTransform(Vector2 surfaceContactPosition)
        {
            Vector2 worldPos = surfaceContactPosition + (_currentNormal * _surfaceOffset);
            float upAngle = Mathf.Atan2(_currentNormal.y, _currentNormal.x) * Mathf.Rad2Deg - 90f;
            Quaternion rotation = Quaternion.Euler(0f, 0f, upAngle);

            if (_body != null && _body.bodyType != RigidbodyType2D.Static)
            {
                _body.MovePosition(worldPos);
                _body.MoveRotation(upAngle);
            }
            else
            {
                Vector3 current = transform.position;
                transform.SetPositionAndRotation(new Vector3(worldPos.x, worldPos.y, current.z), rotation);
            }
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
            _isExecutingTraversal = false;
            _activeToken = 0;
            _traversalDuration = 0f;
            _traversalElapsed = 0f;
            _onCompleted = null;
        }

        private static Vector2 NormalizeOrDefault(Vector2 value, Vector2 fallback)
        {
            return value.sqrMagnitude > NormalEpsilonSquared ? value.normalized : fallback;
        }
    }
}
