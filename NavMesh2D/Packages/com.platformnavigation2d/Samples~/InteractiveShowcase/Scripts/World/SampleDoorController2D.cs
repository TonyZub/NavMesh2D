// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Interactive door controller toggling NavigationObstacle2D blocking and visual/collider state.

using UnityEngine;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Samples.World
{
    /// <summary>
    /// Interactive showcase door wrapping a <see cref="NavigationObstacle2D"/>, optional physical
    /// <see cref="Collider2D"/>, and visual <see cref="SpriteRenderer"/> with strictly 0 B GC toggles.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavigationObstacle2D))]
    public sealed class SampleDoorController2D : MonoBehaviour
    {
        private static readonly Color ClosedColor = new Color(0.86f, 0.24f, 0.22f, 0.95f);
        private static readonly Color OpenColor = new Color(0.24f, 0.78f, 0.42f, 0.28f);

        [Tooltip("Obstacle component toggled when the door opens or closes.")]
        [SerializeField] private NavigationObstacle2D _obstacle;

        [Tooltip("Optional physical collider disabled while the door is open so the player can walk through.")]
        [SerializeField] private Collider2D _doorCollider;

        [Tooltip("Optional sprite renderer updated to reflect closed vs open door state.")]
        [SerializeField] private SpriteRenderer _doorRenderer;

        [Tooltip("Optional sprite shown while the runic gate is closed (Env_Gate_Closed).")]
        [SerializeField] private Sprite _closedSprite;

        [Tooltip("Optional sprite shown while the runic gate is open (Env_Gate_Open).")]
        [SerializeField] private Sprite _openSprite;

        [Tooltip("Initial closed state of the door when the scene starts.")]
        [SerializeField] private bool _startClosed = true;

        /// <summary>
        /// Underlying <see cref="NavigationObstacle2D"/> component controlled by this door.
        /// </summary>
        public NavigationObstacle2D Obstacle => _obstacle;

        /// <summary>
        /// Returns <c>true</c> while the door is closed and blocking navigation.
        /// </summary>
        public bool IsClosed => _obstacle != null && _obstacle.IsBlocking;

        private void Awake()
        {
            ResolveComponents();
            ApplyDoorState(_startClosed);
        }

        /// <summary>
        /// Binds door components, optional closed/open sprites, and initial state for showcase setup.
        /// </summary>
        /// <param name="obstacle">Navigation obstacle component.</param>
        /// <param name="doorCollider">Optional physical collider.</param>
        /// <param name="doorRenderer">Optional door sprite renderer.</param>
        /// <param name="startClosed">Initial closed state.</param>
        /// <param name="closedSprite">Optional runic closed-gate sprite.</param>
        /// <param name="openSprite">Optional runic open-gate sprite.</param>
        public void Configure(
            NavigationObstacle2D obstacle,
            Collider2D doorCollider,
            SpriteRenderer doorRenderer,
            bool startClosed = true,
            Sprite closedSprite = null,
            Sprite openSprite = null)
        {
            _obstacle = obstacle;
            _doorCollider = doorCollider;
            _doorRenderer = doorRenderer;
            _closedSprite = closedSprite;
            _openSprite = openSprite;
            _startClosed = startClosed;
            ApplyDoorState(startClosed);
        }

        /// <summary>
        /// Toggles the door between closed (blocking) and open (passable) in <c>O(1)</c> with 0 B GC.
        /// </summary>
        public void ToggleDoor()
        {
            SetClosed(!IsClosed);
        }

        /// <summary>
        /// Sets the door closed or open state, updating <see cref="NavigationObstacle2D.IsBlocking"/>,
        /// optional physical collider, and visual tint without GC allocations.
        /// </summary>
        /// <param name="closed"><c>true</c> to close and block navigation; <c>false</c> to open.</param>
        public void SetClosed(bool closed)
        {
            ResolveComponents();
            ApplyDoorState(closed);
        }

        private void ResolveComponents()
        {
            if (_obstacle == null)
            {
                TryGetComponent(out _obstacle);
            }

            if (_doorCollider == null)
            {
                TryGetComponent(out _doorCollider);
            }

            if (_doorRenderer == null)
            {
                TryGetComponent(out _doorRenderer);
            }
        }

        private void ApplyDoorState(bool closed)
        {
            if (_obstacle != null)
            {
                _obstacle.IsBlocking = closed;
            }

            if (_doorCollider != null)
            {
                _doorCollider.enabled = closed;
            }

            if (_doorRenderer != null)
            {
                Sprite targetSprite = closed ? _closedSprite : _openSprite;
                if (targetSprite != null)
                {
                    _doorRenderer.sprite = targetSprite;
                    _doorRenderer.color = Color.white;
                }
                else
                {
                    _doorRenderer.color = closed ? ClosedColor : OpenColor;
                }
            }
        }
    }
}
