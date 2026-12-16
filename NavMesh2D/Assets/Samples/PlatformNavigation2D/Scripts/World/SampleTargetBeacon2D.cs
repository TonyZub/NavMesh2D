// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Click-to-Move target beacon placing a glowing world marker and directing showcase NPCs.

using System;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using PlatformNavigation2D.Unity.World;
using PlatformNavigation2D.Samples.AI;

namespace PlatformNavigation2D.Samples.World
{
    /// <summary>
    /// Interactive Click-to-Move target beacon for the Interactive Showcase. Clicking right mouse
    /// button (or left mouse button outside uGUI) projects onto the nearest walkable surface via
    /// <see cref="NavigationWorld2D.TrySamplePosition"/>, animates <c>FX_TargetBeacon</c>, and
    /// switches all showcase NPCs into <see cref="SampleNpcMode.MoveToBeacon"/> (0 B GC in Update).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleTargetBeacon2D : MonoBehaviour
    {
        private const int BeaconSortingOrder = 15;
        private const float SurfaceSnapRadius = 3.0f;
        private const float BobAmplitude = 0.14f;
        private const float BobFrequency = 3.2f;
        private const float PulseAmplitude = 0.08f;

        [Header("Scene References")]
        [Tooltip("Active showcase camera used to convert pointer screen coordinates to 2D world space.")]
        [SerializeField] private Camera _camera;

        [Tooltip("Optional NavigationWorld2D used to snap the visual marker onto the nearest walkable surface.")]
        [SerializeField] private NavigationWorld2D _navigationWorld;

        [Tooltip("Showcase NPC brains switched to MoveToBeacon when the beacon is placed.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Glowing beacon sprite renderer animated while active.")]
        [SerializeField] private SpriteRenderer _beaconRenderer;

        [Header("Placement")]
        [Tooltip("Default world-space beacon position used when switching to MoveToBeacon via Tab before clicking.")]
        [SerializeField] private Vector2 _defaultBeaconPosition = new Vector2(1.0f, 2.8f);

        [Tooltip("Allow left mouse clicks on the arena outside uGUI in addition to right clicks.")]
        [SerializeField] private bool _allowLeftClickOutsideUi = true;

        private Vector2 _targetPosition;
        private bool _hasBeenPlaced;
        private bool _isVisible;

        /// <summary>
        /// Current world-space target coordinates pursued by NPCs in <see cref="SampleNpcMode.MoveToBeacon"/>.
        /// </summary>
        public Vector2 TargetPosition => _hasBeenPlaced ? _targetPosition : _defaultBeaconPosition;

        /// <summary>
        /// Returns <c>true</c> while the beacon marker has been placed and is visible in the arena.
        /// </summary>
        public bool IsActive => _isVisible;

        private void Awake()
        {
            _targetPosition = _defaultBeaconPosition;
            SyncVisibility(false);
        }

        private void Update()
        {
            HandlePointerPlacement();
            AnimateBeaconVisual();
        }

        /// <summary>
        /// Binds showcase scene references and beacon sprite programmatically.
        /// </summary>
        /// <param name="camera">Showcase camera.</param>
        /// <param name="navigationWorld">Navigation world used for surface snapping.</param>
        /// <param name="npcBrains">Showcase NPC brains directed by this beacon.</param>
        /// <param name="beaconSprite">Glowing beacon sprite.</param>
        /// <param name="defaultPosition">Fallback world target position.</param>
        public void Configure(
            Camera camera,
            NavigationWorld2D navigationWorld,
            SampleNpcBrain2D[] npcBrains,
            Sprite beaconSprite,
            Vector2 defaultPosition)
        {
            _camera = camera;
            _navigationWorld = navigationWorld;
            _npcBrains = npcBrains ?? Array.Empty<SampleNpcBrain2D>();
            _defaultBeaconPosition = defaultPosition;
            _targetPosition = defaultPosition;

            if (_beaconRenderer == null && !TryGetComponent(out _beaconRenderer))
            {
                _beaconRenderer = gameObject.AddComponent<SpriteRenderer>();
            }

            _beaconRenderer.sprite = beaconSprite;
            _beaconRenderer.sortingOrder = BeaconSortingOrder;
            _beaconRenderer.color = Color.white;
            SyncVisibility(false);
        }

        /// <summary>
        /// Places the target beacon at <paramref name="worldPosition"/> (optionally snapping to the nearest
        /// walkable surface) and switches all bound showcase NPCs into <see cref="SampleNpcMode.MoveToBeacon"/>.
        /// </summary>
        /// <param name="worldPosition">Desired 2D world-space target position.</param>
        /// <param name="switchNpcsToBeacon">When <c>true</c>, transitions all bound NPCs to MoveToBeacon.</param>
        public void PlaceBeacon(Vector2 worldPosition, bool switchNpcsToBeacon = true)
        {
            Vector2 resolvedPosition = worldPosition;
            NavigationWorld2D world = _navigationWorld != null ? _navigationWorld : NavigationWorld2D.Active;
            if (world != null
                && world.TrySamplePosition(
                    worldPosition,
                    (NavigationAgentType2D)null,
                    SurfaceSnapRadius,
                    out SurfaceSample2D hit))
            {
                resolvedPosition = hit.Position;
            }

            _targetPosition = resolvedPosition;
            _hasBeenPlaced = true;
            transform.position = new Vector3(_targetPosition.x, _targetPosition.y, 0f);
            SyncVisibility(true);

            if (!switchNpcsToBeacon || _npcBrains == null)
            {
                return;
            }

            for (int i = 0; i < _npcBrains.Length; i++)
            {
                if (_npcBrains[i] != null)
                {
                    _npcBrains[i].Mode = SampleNpcMode.MoveToBeacon;
                }
            }
        }

        /// <summary>
        /// Ensures the beacon is visible at its last or default position when entering MoveToBeacon via Tab.
        /// </summary>
        public void EnsureVisibleForBeaconMode()
        {
            if (!_hasBeenPlaced)
            {
                PlaceBeacon(_defaultBeaconPosition, switchNpcsToBeacon: false);
                return;
            }

            SyncVisibility(true);
        }

        /// <summary>
        /// Hides the beacon visual when NPCs leave <see cref="SampleNpcMode.MoveToBeacon"/>.
        /// </summary>
        public void HideBeacon()
        {
            SyncVisibility(false);
        }

        private void HandlePointerPlacement()
        {
            if (!TryReadClickScreenPosition(out Vector2 screenPosition))
            {
                return;
            }

            if (IsPointerOverUi())
            {
                return;
            }

            Camera activeCamera = _camera != null ? _camera : Camera.main;
            if (activeCamera == null)
            {
                return;
            }

            float planeDistance = Mathf.Abs(activeCamera.transform.position.z);
            Vector3 worldPoint = activeCamera.ScreenToWorldPoint(
                new Vector3(screenPosition.x, screenPosition.y, planeDistance));
            PlaceBeacon(new Vector2(worldPoint.x, worldPoint.y), switchNpcsToBeacon: true);
        }

        private void AnimateBeaconVisual()
        {
            if (!_isVisible)
            {
                return;
            }

            float phase = Time.unscaledTime * BobFrequency;
            float bobY = Mathf.Sin(phase) * BobAmplitude;
            float scale = 1f + (Mathf.Sin(phase * 1.3f) * PulseAmplitude);

            transform.position = new Vector3(_targetPosition.x, _targetPosition.y + bobY, 0f);
            transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void SyncVisibility(bool visible)
        {
            _isVisible = visible;
            if (_beaconRenderer != null)
            {
                _beaconRenderer.enabled = visible;
            }
        }

        private bool TryReadClickScreenPosition(out Vector2 screenPosition)
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                bool rightClicked = mouse.rightButton.wasPressedThisFrame;
                bool leftClicked = _allowLeftClickOutsideUi && mouse.leftButton.wasPressedThisFrame;
                if (rightClicked || leftClicked)
                {
                    screenPosition = mouse.position.ReadValue();
                    return true;
                }
            }

            screenPosition = Vector2.zero;
            return false;
#else
            bool rightClicked = Input.GetMouseButtonDown(1);
            bool leftClicked = _allowLeftClickOutsideUi && Input.GetMouseButtonDown(0);
            if (rightClicked || leftClicked)
            {
                Vector3 pos = Input.mousePosition;
                screenPosition = new Vector2(pos.x, pos.y);
                return true;
            }

            screenPosition = Vector2.zero;
            return false;
#endif
        }

        private static bool IsPointerOverUi()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }
    }
}
