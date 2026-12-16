// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Kinematic shuttle driver moving a DynamicIsland platform between two dock positions.

using UnityEngine;

namespace PlatformNavigation2D.Samples.World
{
    /// <summary>
    /// Deterministic kinematic shuttle moving a <c>DynamicIsland</c> platform between two world-space
    /// docks with configurable dwell pauses so navigation bridges connect and disconnect cleanly (0 B GC).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleMovingPlatform2D : MonoBehaviour
    {
        private const float ArrivalEpsilonSquared = 1e-6f;

        [Header("Shuttle Route")]
        [Tooltip("World-space position of Dock A (starting dock).")]
        [SerializeField] private Vector2 _dockPositionA = new Vector2(-1.6f, 0f);

        [Tooltip("World-space position of Dock B (destination dock).")]
        [SerializeField] private Vector2 _dockPositionB = new Vector2(1.6f, 0f);

        [Tooltip("Linear travel speed between docks in world units per second.")]
        [Min(0.1f)]
        [SerializeField] private float _moveSpeed = 2.4f;

        [Tooltip("Pause duration in seconds at each dock so agents can cross dynamic bridges.")]
        [Min(0f)]
        [SerializeField] private float _dockDwellSeconds = 2.2f;

        [Tooltip("Start paused at Dock A before heading toward Dock B.")]
        [SerializeField] private bool _startAtDockA = true;

        private bool _headingToB = true;
        private float _dwellRemaining;
        private bool _isDocked = true;
        private bool _atDockA = true;

        /// <summary>
        /// World-space position of Dock A.
        /// </summary>
        public Vector2 DockPositionA => _dockPositionA;

        /// <summary>
        /// World-space position of Dock B.
        /// </summary>
        public Vector2 DockPositionB => _dockPositionB;

        /// <summary>
        /// Returns <c>true</c> while the platform is paused at either dock.
        /// </summary>
        public bool IsDocked => _isDocked;

        /// <summary>
        /// Human-readable dock state string displayed in the showcase HUD (zero allocation).
        /// </summary>
        public string DockStatusLabel
        {
            get
            {
                if (!_isDocked)
                {
                    return "Transit";
                }

                return _atDockA ? "Left Dock" : "Right Dock";
            }
        }

        private void Start()
        {
            SnapToDock(_startAtDockA);
        }

        private void Update()
        {
            StepShuttle(Time.deltaTime);
        }

        /// <summary>
        /// Configures shuttle dock endpoints, speed, and dwell duration for scene setup or tests.
        /// </summary>
        /// <param name="dockA">World-space position of Dock A.</param>
        /// <param name="dockB">World-space position of Dock B.</param>
        /// <param name="moveSpeed">Travel speed in world units per second.</param>
        /// <param name="dockDwellSeconds">Pause duration in seconds at each dock.</param>
        public void Configure(Vector2 dockA, Vector2 dockB, float moveSpeed = 2.4f, float dockDwellSeconds = 2.2f)
        {
            _dockPositionA = dockA;
            _dockPositionB = dockB;
            _moveSpeed = Mathf.Max(0.1f, moveSpeed);
            _dockDwellSeconds = Mathf.Max(0f, dockDwellSeconds);
            SnapToDock(_startAtDockA);
        }

        /// <summary>
        /// Immediately positions the platform at Dock A or Dock B and resets the dwell timer.
        /// </summary>
        /// <param name="dockA">When <c>true</c>, snaps to Dock A; otherwise snaps to Dock B.</param>
        public void SnapToDock(bool dockA)
        {
            Vector2 target = dockA ? _dockPositionA : _dockPositionB;
            Vector3 current = transform.position;
            transform.position = new Vector3(target.x, target.y, current.z);
            _atDockA = dockA;
            _headingToB = dockA;
            _isDocked = true;
            _dwellRemaining = _dockDwellSeconds;
        }

        private void StepShuttle(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            if (_isDocked)
            {
                _dwellRemaining -= deltaTime;
                if (_dwellRemaining > 0f)
                {
                    return;
                }

                _isDocked = false;
            }

            Vector2 target = _headingToB ? _dockPositionB : _dockPositionA;
            Vector3 current = transform.position;
            Vector2 current2D = new Vector2(current.x, current.y);
            Vector2 next = Vector2.MoveTowards(current2D, target, _moveSpeed * deltaTime);
            transform.position = new Vector3(next.x, next.y, current.z);

            if ((next - target).sqrMagnitude <= ArrivalEpsilonSquared)
            {
                _atDockA = !_headingToB;
                _headingToB = !_headingToB;
                _isDocked = true;
                _dwellRemaining = _dockDwellSeconds;
            }
        }
    }
}
