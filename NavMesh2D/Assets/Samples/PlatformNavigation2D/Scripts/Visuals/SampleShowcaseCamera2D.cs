// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Dual-mode showcase camera (FullArena / FollowPlayer) with smooth scroll zoom and parallax.

using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PlatformNavigation2D.Samples.Visuals
{
    /// <summary>
    /// Framing mode for <see cref="SampleShowcaseCamera2D"/> in the Interactive Showcase.
    /// </summary>
    public enum ShowcaseCameraMode : byte
    {
        /// <summary>
        /// Shows the entire showcase arena so all four NPC archetypes and dynamic elements are visible at once.
        /// </summary>
        FullArena = 0,

        /// <summary>
        /// Smoothly tracks the player with closer framing and cavern boundary clamping.
        /// </summary>
        FollowPlayer = 1
    }

    /// <summary>
    /// Smooth 2D showcase camera supporting <see cref="ShowcaseCameraMode.FullArena"/> and
    /// <see cref="ShowcaseCameraMode.FollowPlayer"/> (toggled with C or HUD), mouse wheel zoom,
    /// and zero-GC horizontal parallax layers (see ShowcaseArtAndUxSpec section 4.6).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class SampleShowcaseCamera2D : MonoBehaviour
    {
        private const float DefaultOverviewSize = 9.2f;
        private const float DefaultFollowSize = 5.8f;
        private const float MinOrthographicSize = 4.5f;
        private const float MaxOrthographicSize = 13.0f;

        [Header("Camera Modes")]
        [Tooltip("Active camera framing mode (default FullArena).")]
        [SerializeField] private ShowcaseCameraMode _mode = ShowcaseCameraMode.FullArena;

        [Tooltip("Center position used in FullArena overview mode.")]
        [SerializeField] private Vector2 _overviewCenter = new Vector2(0f, 0.8f);

        [Tooltip("Default orthographic size in FullArena mode.")]
        [SerializeField] private float _overviewSize = DefaultOverviewSize;

        [Tooltip("Target Transform tracked in FollowPlayer mode.")]
        [SerializeField] private Transform _followTarget;

        [Tooltip("Default orthographic size in FollowPlayer mode.")]
        [SerializeField] private float _followSize = DefaultFollowSize;

        [Tooltip("World-space clamping rectangle applied in FollowPlayer mode.")]
        [SerializeField] private Rect _followBounds = Rect.MinMaxRect(-12f, -4f, 12f, 6f);

        [Header("Smoothing & Zoom")]
        [Tooltip("Position damping time in seconds.")]
        [Min(0.01f)]
        [SerializeField] private float _smoothTime = 0.22f;

        [Tooltip("Zoom sensitivity multiplier applied to mouse scroll wheel input.")]
        [Min(0.1f)]
        [SerializeField] private float _zoomSpeed = 1.2f;

        [Header("Parallax Backgrounds")]
        [Tooltip("Midground cavern silhouette layer shifted with 0.20 parallax factor.")]
        [SerializeField] private Transform _parallaxMidLayer;

        [Tooltip("Near cavern mist layer shifted with 0.35 parallax factor.")]
        [SerializeField] private Transform _parallaxNearLayer;

        private Camera _camera;
        private Vector3 _positionVelocity;
        private float _zoomVelocity;
        private float _targetOrthoSize;
        private float _cameraZ;
        private Vector3 _midBasePosition;
        private Vector3 _nearBasePosition;
        private bool _hasParallaxOrigin;

        /// <summary>
        /// Current camera framing mode.
        /// </summary>
        public ShowcaseCameraMode Mode
        {
            get => _mode;
            set => SetMode(value);
        }

        /// <summary>
        /// Human-readable short label for the current camera mode (zero allocation).
        /// </summary>
        public string ModeLabel => _mode == ShowcaseCameraMode.FullArena ? "Overview" : "Follow";

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _cameraZ = transform.position.z;
            _targetOrthoSize = _mode == ShowcaseCameraMode.FullArena ? _overviewSize : _followSize;
            CaptureParallaxOrigin();
        }

        private void LateUpdate()
        {
            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            HandleScrollZoom();
            StepCameraTransform(deltaTime);
            UpdateParallaxLayers();
        }

        /// <summary>
        /// Configures camera framing, follow target, overview center, and optional parallax background layers.
        /// </summary>
        /// <param name="followTarget">Player Transform for FollowPlayer mode.</param>
        /// <param name="overviewCenter">World center for FullArena overview mode.</param>
        /// <param name="overviewSize">Orthographic size for FullArena mode.</param>
        /// <param name="followSize">Orthographic size for FollowPlayer mode.</param>
        /// <param name="parallaxMidLayer">Optional midground parallax Transform.</param>
        /// <param name="parallaxNearLayer">Optional near-mist parallax Transform.</param>
        public void Configure(
            Transform followTarget,
            Vector2 overviewCenter,
            float overviewSize = DefaultOverviewSize,
            float followSize = DefaultFollowSize,
            Transform parallaxMidLayer = null,
            Transform parallaxNearLayer = null)
        {
            _followTarget = followTarget;
            _overviewCenter = overviewCenter;
            _overviewSize = Mathf.Clamp(overviewSize, MinOrthographicSize, MaxOrthographicSize);
            _followSize = Mathf.Clamp(followSize, MinOrthographicSize, MaxOrthographicSize);
            _parallaxMidLayer = parallaxMidLayer;
            _parallaxNearLayer = parallaxNearLayer;
            _targetOrthoSize = _mode == ShowcaseCameraMode.FullArena ? _overviewSize : _followSize;

            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }

            _cameraZ = transform.position.z;
            transform.position = new Vector3(_overviewCenter.x, _overviewCenter.y, _cameraZ);
            if (_camera != null)
            {
                _camera.orthographic = true;
                _camera.orthographicSize = _targetOrthoSize;
            }

            CaptureParallaxOrigin();
        }

        /// <summary>
        /// Toggles between <see cref="ShowcaseCameraMode.FullArena"/> and
        /// <see cref="ShowcaseCameraMode.FollowPlayer"/>.
        /// </summary>
        public void ToggleMode()
        {
            SetMode(_mode == ShowcaseCameraMode.FullArena
                ? ShowcaseCameraMode.FollowPlayer
                : ShowcaseCameraMode.FullArena);
        }

        /// <summary>
        /// Switches to <paramref name="mode"/> and smoothly transitions orthographic framing.
        /// </summary>
        /// <param name="mode">Desired framing mode.</param>
        public void SetMode(ShowcaseCameraMode mode)
        {
            _mode = mode;
            _targetOrthoSize = mode == ShowcaseCameraMode.FullArena ? _overviewSize : _followSize;
        }

        private void HandleScrollZoom()
        {
            float scrollDelta = ReadScrollDelta();
            if (Mathf.Abs(scrollDelta) <= 1e-4f)
            {
                return;
            }

            _targetOrthoSize = Mathf.Clamp(
                _targetOrthoSize - (scrollDelta * _zoomSpeed),
                MinOrthographicSize,
                MaxOrthographicSize);
        }

        private void StepCameraTransform(float deltaTime)
        {
            if (deltaTime <= 0f || _camera == null)
            {
                return;
            }

            Vector2 desired2D = _overviewCenter;
            if (_mode == ShowcaseCameraMode.FollowPlayer && _followTarget != null)
            {
                Vector3 targetPos = _followTarget.position;
                desired2D = new Vector2(
                    Mathf.Clamp(targetPos.x, _followBounds.xMin, _followBounds.xMax),
                    Mathf.Clamp(targetPos.y + 0.8f, _followBounds.yMin, _followBounds.yMax));
            }

            Vector3 desiredPosition = new Vector3(desired2D.x, desired2D.y, _cameraZ);
            transform.position = Vector3.SmoothDamp(
                transform.position,
                desiredPosition,
                ref _positionVelocity,
                _smoothTime,
                Mathf.Infinity,
                deltaTime);

            _camera.orthographicSize = Mathf.SmoothDamp(
                _camera.orthographicSize,
                _targetOrthoSize,
                ref _zoomVelocity,
                _smoothTime,
                Mathf.Infinity,
                deltaTime);
        }

        private void UpdateParallaxLayers()
        {
            if (!_hasParallaxOrigin)
            {
                return;
            }

            float offsetX = transform.position.x - _overviewCenter.x;
            float offsetY = transform.position.y - _overviewCenter.y;

            if (_parallaxMidLayer != null)
            {
                _parallaxMidLayer.position = new Vector3(
                    _midBasePosition.x + (offsetX * 0.20f),
                    _midBasePosition.y + (offsetY * 0.10f),
                    _midBasePosition.z);
            }

            if (_parallaxNearLayer != null)
            {
                _parallaxNearLayer.position = new Vector3(
                    _nearBasePosition.x + (offsetX * 0.35f),
                    _nearBasePosition.y + (offsetY * 0.15f),
                    _nearBasePosition.z);
            }
        }

        private void CaptureParallaxOrigin()
        {
            if (_parallaxMidLayer != null)
            {
                _midBasePosition = _parallaxMidLayer.position;
            }

            if (_parallaxNearLayer != null)
            {
                _nearBasePosition = _parallaxNearLayer.position;
            }

            _hasParallaxOrigin = _parallaxMidLayer != null || _parallaxNearLayer != null;
        }

        private static float ReadScrollDelta()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            return mouse != null ? mouse.scroll.ReadValue().y * 0.01f : 0f;
#else
            return Input.mouseScrollDelta.y;
#endif
        }
    }
}
