// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Controlled capture camera rig with synchronized cavern parallax and safe-zone framing.

using UnityEngine;
using PlatformNavigation2D.Samples.Visuals;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Temporarily takes control of the scene camera during media capture (disabling
    /// <see cref="SampleShowcaseCamera2D"/> mouse/scroll interference), updates cavern parallax layers
    /// deterministically, and restores original transforms on teardown.
    /// </summary>
    public sealed class ShowcaseCameraRig
    {
        private const float MidParallaxX = 0.20f;
        private const float MidParallaxY = 0.10f;
        private const float NearParallaxX = 0.35f;
        private const float NearParallaxY = 0.15f;

        private Camera _camera;
        private SampleShowcaseCamera2D _sampleCamera;
        private Transform _parallaxMid;
        private Transform _parallaxNear;

        private bool _isActive;
        private bool _wasSampleCameraEnabled;
        private Vector3 _originalCamPosition;
        private float _originalOrthoSize;
        private Vector3 _originalMidPosition;
        private Vector3 _originalNearPosition;
        private Vector2 _overviewOrigin;

        private bool _isSmoothing;
        private Vector3 _targetPosition;
        private float _targetOrthoSize;
        private Vector3 _posVelocity;
        private float _sizeVelocity;

        /// <summary>
        /// Attaches the rig to <paramref name="bindings"/> and applies the initial <paramref name="cameraConfig"/>.
        /// </summary>
        public void Initialize(ShowcaseBindings bindings, CaptureCameraDto cameraConfig)
        {
            if (bindings == null || bindings.MainCamera == null)
            {
                return;
            }

            _camera = bindings.MainCamera;
            _sampleCamera = bindings.SampleCamera;
            _parallaxMid = bindings.ParallaxMidLayer;
            _parallaxNear = bindings.ParallaxNearLayer;

            _originalCamPosition = _camera.transform.position;
            _originalOrthoSize = _camera.orthographicSize;
            _overviewOrigin = new Vector2(_originalCamPosition.x, _originalCamPosition.y);

            if (_parallaxMid != null)
            {
                _originalMidPosition = _parallaxMid.position;
            }

            if (_parallaxNear != null)
            {
                _originalNearPosition = _parallaxNear.position;
            }

            if (_sampleCamera != null)
            {
                _wasSampleCameraEnabled = _sampleCamera.enabled;
                if (cameraConfig == null || cameraConfig.disableSampleCamera || cameraConfig.mode == "fixed")
                {
                    _sampleCamera.enabled = false;
                }
            }

            _isActive = true;
            _isSmoothing = false;

            if (cameraConfig != null && cameraConfig.mode == "fixed")
            {
                ApplyPoseImmediate(cameraConfig.posX, cameraConfig.posY, cameraConfig.orthographicSize);
            }
            else if (cameraConfig != null && _sampleCamera != null)
            {
                _sampleCamera.enabled = true;
                _sampleCamera.SetMode(cameraConfig.mode == "follow"
                    ? ShowcaseCameraMode.FollowPlayer
                    : ShowcaseCameraMode.FullArena);
            }
        }

        /// <summary>
        /// Sets an immediate or smoothly damped camera pose during capture.
        /// </summary>
        public void SetPose(string cameraMode, float posX, float posY, float orthographicSize, bool smooth)
        {
            if (!_isActive || _camera == null)
            {
                return;
            }

            if (cameraMode == "follow" || cameraMode == "fullArena")
            {
                _isSmoothing = false;
                if (_sampleCamera != null)
                {
                    _sampleCamera.enabled = true;
                    _sampleCamera.SetMode(cameraMode == "follow"
                        ? ShowcaseCameraMode.FollowPlayer
                        : ShowcaseCameraMode.FullArena);
                }

                return;
            }

            if (_sampleCamera != null)
            {
                _sampleCamera.enabled = false;
            }

            float clampedSize = Mathf.Max(1.0f, orthographicSize);
            if (!smooth)
            {
                ApplyPoseImmediate(posX, posY, clampedSize);
                return;
            }

            _targetPosition = new Vector3(posX, posY, _originalCamPosition.z);
            _targetOrthoSize = clampedSize;
            _isSmoothing = true;
        }

        /// <summary>
        /// Advances smooth camera transitions and synchronizes parallax layers.
        /// </summary>
        public void Step(float deltaTime)
        {
            if (!_isActive || _camera == null || !_isSmoothing || deltaTime <= 0f)
            {
                return;
            }

            _camera.transform.position = Vector3.SmoothDamp(
                _camera.transform.position,
                _targetPosition,
                ref _posVelocity,
                0.35f,
                Mathf.Infinity,
                deltaTime);

            _camera.orthographicSize = Mathf.SmoothDamp(
                _camera.orthographicSize,
                _targetOrthoSize,
                ref _sizeVelocity,
                0.35f,
                Mathf.Infinity,
                deltaTime);

            SyncParallax();
        }

        /// <summary>
        /// Restores the camera and parallax transforms to their pre-capture state.
        /// </summary>
        public void RestoreState()
        {
            if (!_isActive)
            {
                return;
            }

            if (_camera != null)
            {
                _camera.transform.position = _originalCamPosition;
                _camera.orthographicSize = _originalOrthoSize;
            }

            if (_parallaxMid != null)
            {
                _parallaxMid.position = _originalMidPosition;
            }

            if (_parallaxNear != null)
            {
                _parallaxNear.position = _originalNearPosition;
            }

            if (_sampleCamera != null)
            {
                _sampleCamera.enabled = _wasSampleCameraEnabled;
            }

            _isActive = false;
            _isSmoothing = false;
        }

        private void ApplyPoseImmediate(float posX, float posY, float orthographicSize)
        {
            _isSmoothing = false;
            _camera.orthographic = true;
            _camera.transform.position = new Vector3(posX, posY, _originalCamPosition.z);
            _camera.orthographicSize = Mathf.Max(1.0f, orthographicSize);
            SyncParallax();
        }

        private void SyncParallax()
        {
            float offsetX = _camera.transform.position.x - _overviewOrigin.x;
            float offsetY = _camera.transform.position.y - _overviewOrigin.y;

            if (_parallaxMid != null)
            {
                _parallaxMid.position = new Vector3(
                    _originalMidPosition.x + (offsetX * MidParallaxX),
                    _originalMidPosition.y + (offsetY * MidParallaxY),
                    _originalMidPosition.z);
            }

            if (_parallaxNear != null)
            {
                _parallaxNear.position = new Vector3(
                    _originalNearPosition.x + (offsetX * NearParallaxX),
                    _originalNearPosition.y + (offsetY * NearParallaxY),
                    _originalNearPosition.z);
            }
        }
    }
}
