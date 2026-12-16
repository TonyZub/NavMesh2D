// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Lightweight showcase NPC AI switching between Patrol and ChasePlayer using public NavigationAgent2D API.

using System;
using UnityEngine;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.World;

namespace PlatformNavigation2D.Samples.AI
{
    /// <summary>
    /// Simple behavior mode used by <see cref="SampleNpcBrain2D"/> in the Interactive Showcase.
    /// </summary>
    public enum SampleNpcMode : byte
    {
        /// <summary>
        /// Cycles sequentially through configured world-space patrol waypoints.
        /// </summary>
        Patrol = 0,

        /// <summary>
        /// Continuously pursues the player target using <see cref="NavigationAgent2D"/> repath debouncing.
        /// </summary>
        ChasePlayer = 1,

        /// <summary>
        /// Navigates toward the user-placed Click-to-Move <see cref="SampleTargetBeacon2D"/>.
        /// </summary>
        MoveToBeacon = 2
    }

    /// <summary>
    /// Lightweight demonstration AI driving a <see cref="NavigationAgent2D"/> strictly through its
    /// public API to showcase the four platformer NPC archetypes (see ADR-006 section 3.4).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavigationAgent2D))]
    public sealed class SampleNpcBrain2D : MonoBehaviour
    {
        private const float ArrivalThreshold = 0.25f;

        [Header("Showcase Identity")]
        [Tooltip("Display label shown in the Interactive Showcase HUD.")]
        [SerializeField] private string _displayName = "NPC";

        [Tooltip("Accent color used for HUD status and runtime path visualization.")]
        [SerializeField] private Color _accentColor = Color.cyan;

        [Header("Demo Behavior")]
        [Tooltip("Current showcase AI behavior mode (Patrol or ChasePlayer).")]
        [SerializeField] private SampleNpcMode _mode = SampleNpcMode.Patrol;

        [Tooltip("Optional player Transform pursued in ChasePlayer mode.")]
        [SerializeField] private Transform _playerTarget;

        [Tooltip("Optional Click-to-Move beacon pursued in MoveToBeacon mode.")]
        [SerializeField] private SampleTargetBeacon2D _targetBeacon;

        [Tooltip("Ordered world-space waypoints cycled in Patrol mode.")]
        [SerializeField] private Vector2[] _patrolPoints = Array.Empty<Vector2>();

        [Tooltip("Pause duration in seconds at each patrol waypoint before advancing.")]
        [Min(0f)]
        [SerializeField] private float _patrolDwellSeconds = 0.6f;

        private NavigationAgent2D _agent;
        private int _patrolIndex;
        private float _dwellRemaining;
        private bool _hasAssignedPatrolDestination;

        /// <summary>
        /// Human-readable archetype label displayed in the showcase HUD.
        /// </summary>
        public string DisplayName
        {
            get => _displayName;
            set => _displayName = value ?? string.Empty;
        }

        /// <summary>
        /// Accent color used to draw this NPC's runtime navigation path.
        /// </summary>
        public Color AccentColor
        {
            get => _accentColor;
            set => _accentColor = value;
        }

        /// <summary>
        /// Active demonstration AI mode.
        /// </summary>
        public SampleNpcMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value)
                {
                    return;
                }

                _mode = value;
                _hasAssignedPatrolDestination = false;
                _dwellRemaining = 0f;
            }
        }

        /// <summary>
        /// Controlled <see cref="NavigationAgent2D"/> component on this GameObject.
        /// </summary>
        public NavigationAgent2D Agent
        {
            get
            {
                if (_agent == null)
                {
                    _agent = GetComponent<NavigationAgent2D>();
                }

                return _agent;
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavigationAgent2D>();
        }

        private void Update()
        {
            if (!CanTickBrain())
            {
                return;
            }

            UpdateDestination(Time.deltaTime);
        }

        /// <summary>
        /// Configures showcase identity, player target, patrol points, and optional beacon programmatically.
        /// </summary>
        /// <param name="displayName">HUD label for this archetype.</param>
        /// <param name="accentColor">Path visualization color.</param>
        /// <param name="mode">Initial AI mode.</param>
        /// <param name="playerTarget">Player transform for ChasePlayer mode.</param>
        /// <param name="patrolPoints">Ordered world-space patrol targets.</param>
        /// <param name="targetBeacon">Optional Click-to-Move target beacon for MoveToBeacon mode.</param>
        public void Configure(
            string displayName,
            Color accentColor,
            SampleNpcMode mode,
            Transform playerTarget,
            Vector2[] patrolPoints,
            SampleTargetBeacon2D targetBeacon = null)
        {
            _displayName = displayName ?? string.Empty;
            _accentColor = accentColor;
            _mode = mode;
            _playerTarget = playerTarget;
            _patrolPoints = patrolPoints ?? Array.Empty<Vector2>();
            _targetBeacon = targetBeacon;
            _patrolIndex = 0;
            _hasAssignedPatrolDestination = false;
            _dwellRemaining = 0f;
        }

        private bool CanTickBrain()
        {
            return _agent != null && _agent.enabled;
        }

        private void UpdateDestination(float deltaTime)
        {
            if (_mode == SampleNpcMode.ChasePlayer)
            {
                StepChasePlayer();
                return;
            }

            if (_mode == SampleNpcMode.MoveToBeacon)
            {
                StepMoveToBeacon();
                return;
            }

            StepPatrol(deltaTime);
        }

        private void StepMoveToBeacon()
        {
            if (_targetBeacon == null)
            {
                return;
            }

            _agent.SetDestination(_targetBeacon.TargetPosition);
        }

        private void StepChasePlayer()
        {
            if (_playerTarget == null)
            {
                return;
            }

            Vector3 targetPos = _playerTarget.position;
            _agent.SetDestination(new Vector2(targetPos.x, targetPos.y));
        }

        private void StepPatrol(float deltaTime)
        {
            if (_patrolPoints == null || _patrolPoints.Length == 0)
            {
                return;
            }

            if (!_hasAssignedPatrolDestination)
            {
                _agent.SetDestination(_patrolPoints[_patrolIndex]);
                _hasAssignedPatrolDestination = true;
                return;
            }

            if (_agent.CurrentTraversal.IsActive)
            {
                return;
            }

            if (_agent.HasPath && _agent.RemainingDistance > ArrivalThreshold)
            {
                return;
            }

            _dwellRemaining += deltaTime;
            if (_dwellRemaining < _patrolDwellSeconds)
            {
                return;
            }

            _dwellRemaining = 0f;
            _patrolIndex = (_patrolIndex + 1) % _patrolPoints.Length;
            _agent.SetDestination(_patrolPoints[_patrolIndex]);
        }
    }
}
