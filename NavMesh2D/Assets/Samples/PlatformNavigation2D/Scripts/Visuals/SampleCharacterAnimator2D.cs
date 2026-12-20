// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Zero-GC frame-by-frame sprite animator supporting dual-layer Body tint + EyesGlow overlay.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.Player;

namespace PlatformNavigation2D.Samples.Visuals
{
    /// <summary>
    /// Semantic animation state driven by <see cref="SampleCharacterAnimator2D"/>.
    /// </summary>
    public enum SampleAnimationState : byte
    {
        /// <summary>Standing or hovering in place.</summary>
        Idle = 0,

        /// <summary>Walking, running, or crawling along a surface.</summary>
        Run = 1,

        /// <summary>Ascending during a jump.</summary>
        Jump = 2,

        /// <summary>Descending during a drop or fall.</summary>
        Fall = 3,

        /// <summary>Climbing vertically along a ladder.</summary>
        ClimbLadder = 4
    }

    /// <summary>
    /// Lightweight code-driven sprite animator with strictly 0 B GC/frame. Synchronizes a tintable
    /// <c>Body</c> <see cref="SpriteRenderer"/> with an optional un-tinted <c>EyesGlow</c> overlay
    /// across <c>Idle</c>, <c>Run</c>, <c>Jump</c>, <c>Fall</c>, and <c>ClimbLadder</c> clips
    /// (see ShowcaseArtAndUxSpec section 4.4).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleCharacterAnimator2D : MonoBehaviour
    {
        private const float MoveThreshold = 0.10f;
        private const float PlayerMoveThreshold = 0.18f;
        private const float FlipThreshold = 0.06f;
        private const float DefaultFramesPerSecond = 8f;
        private const float IdleFramesPerSecond = 6f;

        [Header("Renderers")]
        [Tooltip("Primary body SpriteRenderer (tinted per archetype for Spirit characters).")]
        [SerializeField] private SpriteRenderer _bodyRenderer;

        [Tooltip("Optional child SpriteRenderer displaying un-tinted glowing eyes and core accents.")]
        [SerializeField] private SpriteRenderer _eyesGlowRenderer;

        [Header("Body Clips")]
        [SerializeField] private Sprite[] _idleFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _runFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _jumpFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _fallFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _climbFrames = Array.Empty<Sprite>();

        [Header("Optional EyesGlow Clips (1:1 Frame Match)")]
        [SerializeField] private Sprite[] _idleGlowFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _runGlowFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _jumpGlowFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _fallGlowFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] _climbGlowFrames = Array.Empty<Sprite>();

        [Header("Playback")]
        [Tooltip("Animation playback rate in frames per second.")]
        [Min(1f)]
        [SerializeField] private float _framesPerSecond = DefaultFramesPerSecond;

        private NavigationAgent2D _agent;
        private SamplePlayerController2D _player;
        private Vector3 _previousWorldPosition;
        private SampleAnimationState _currentState = SampleAnimationState.Idle;
        private float _frameTimer;
        private int _frameIndex;
        private bool _facingLeft;

        /// <summary>
        /// Current resolved animation state.
        /// </summary>
        public SampleAnimationState CurrentState => _currentState;

        private void Awake()
        {
            TryGetComponent(out _agent);
            TryGetComponent(out _player);
            _previousWorldPosition = transform.position;
            ApplyFrame(_currentState, 0);
        }

        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            Vector2 velocity = ComputeObservedVelocity(deltaTime);
            SampleAnimationState nextState = ResolveAnimationState(velocity);
            UpdateFacing(velocity, nextState);
            StepAnimationClip(nextState, velocity, deltaTime);
        }

        /// <summary>
        /// Configures renderers, tint color, frame rate, and sprite clips programmatically.
        /// </summary>
        public void Configure(
            SpriteRenderer bodyRenderer,
            SpriteRenderer eyesGlowRenderer,
            Color bodyTint,
            float framesPerSecond,
            Sprite[] idleFrames,
            Sprite[] runFrames,
            Sprite[] jumpFrames = null,
            Sprite[] fallFrames = null,
            Sprite[] climbFrames = null,
            Sprite[] idleGlowFrames = null,
            Sprite[] runGlowFrames = null,
            Sprite[] jumpGlowFrames = null,
            Sprite[] fallGlowFrames = null,
            Sprite[] climbGlowFrames = null)
        {
            _bodyRenderer = bodyRenderer;
            _eyesGlowRenderer = eyesGlowRenderer;
            _framesPerSecond = Mathf.Max(1f, framesPerSecond);

            _idleFrames = idleFrames ?? Array.Empty<Sprite>();
            _runFrames = runFrames ?? Array.Empty<Sprite>();
            _jumpFrames = jumpFrames ?? Array.Empty<Sprite>();
            _fallFrames = fallFrames ?? Array.Empty<Sprite>();
            _climbFrames = climbFrames ?? Array.Empty<Sprite>();

            _idleGlowFrames = idleGlowFrames ?? Array.Empty<Sprite>();
            _runGlowFrames = runGlowFrames ?? Array.Empty<Sprite>();
            _jumpGlowFrames = jumpGlowFrames ?? Array.Empty<Sprite>();
            _fallGlowFrames = fallGlowFrames ?? Array.Empty<Sprite>();
            _climbGlowFrames = climbGlowFrames ?? Array.Empty<Sprite>();

            if (_bodyRenderer != null)
            {
                _bodyRenderer.color = bodyTint;
            }

            if (_eyesGlowRenderer != null)
            {
                _eyesGlowRenderer.color = Color.white;
            }

            _currentState = SampleAnimationState.Idle;
            _frameIndex = 0;
            _frameTimer = 0f;
            ApplyFrame(_currentState, 0);
        }

        private Vector2 ComputeObservedVelocity(float deltaTime)
        {
            Vector3 current = transform.position;
            Vector3 delta = current - _previousWorldPosition;
            _previousWorldPosition = current;

            if (_player != null)
            {
                return _player.RelativeVelocity;
            }

            if (_agent != null)
            {
                Vector2 ridingDelta = _agent.LastRidingDelta;
                return new Vector2((delta.x - ridingDelta.x) / deltaTime, (delta.y - ridingDelta.y) / deltaTime);
            }

            return new Vector2(delta.x / deltaTime, delta.y / deltaTime);
        }

        private SampleAnimationState ResolveAnimationState(Vector2 velocity)
        {
            if (_player != null)
            {
                if (_player.IsClimbingLadder)
                {
                    return SampleAnimationState.ClimbLadder;
                }

                if (!_player.IsVisuallyGrounded)
                {
                    return velocity.y >= 0.15f ? SampleAnimationState.Jump : SampleAnimationState.Fall;
                }

                bool hasPlayerHorizontalMotion = Mathf.Abs(_player.HorizontalInput) > 0.05f
                    || Mathf.Abs(velocity.x) > PlayerMoveThreshold;
                return hasPlayerHorizontalMotion ? SampleAnimationState.Run : SampleAnimationState.Idle;
            }

            if (_agent != null)
            {
                ActiveTraversalInfo traversal = _agent.CurrentTraversal;
                if (traversal.IsActive)
                {
                    TraversalKind kind = traversal.Segment.Kind;
                    if (kind == TraversalKind.Ladder)
                    {
                        return SampleAnimationState.ClimbLadder;
                    }

                    if (kind == TraversalKind.Drop)
                    {
                        return SampleAnimationState.Fall;
                    }

                    if (kind == TraversalKind.Jump)
                    {
                        return velocity.y >= -0.25f ? SampleAnimationState.Jump : SampleAnimationState.Fall;
                    }
                }
            }

            return velocity.sqrMagnitude > (MoveThreshold * MoveThreshold)
                ? SampleAnimationState.Run
                : SampleAnimationState.Idle;
        }

        private void UpdateFacing(Vector2 worldVelocity, SampleAnimationState state)
        {
            if (state == SampleAnimationState.ClimbLadder)
            {
                return;
            }

            if (_player != null)
            {
                float inputX = _player.HorizontalInput;
                if (inputX > 0.05f)
                {
                    _facingLeft = false;
                }
                else if (inputX < -0.05f)
                {
                    _facingLeft = true;
                }
            }
            else
            {
                // Project velocity onto local right axis so inverted ceiling crawlers flip accurately.
                Vector3 localRight3 = transform.right;
                float tangentSpeed = (worldVelocity.x * localRight3.x) + (worldVelocity.y * localRight3.y);

                if (tangentSpeed > FlipThreshold)
                {
                    _facingLeft = false;
                }
                else if (tangentSpeed < -FlipThreshold)
                {
                    _facingLeft = true;
                }
            }

            if (_bodyRenderer != null)
            {
                _bodyRenderer.flipX = _facingLeft;
            }

            if (_eyesGlowRenderer != null)
            {
                _eyesGlowRenderer.flipX = _facingLeft;
            }
        }

        private void StepAnimationClip(SampleAnimationState nextState, Vector2 velocity, float deltaTime)
        {
            if (nextState != _currentState)
            {
                _currentState = nextState;
                _frameIndex = 0;
                _frameTimer = 0f;
                ApplyFrame(_currentState, 0);
                return;
            }

            if (_player != null && _currentState == SampleAnimationState.ClimbLadder
                && Mathf.Abs(velocity.y) < 0.10f)
            {
                return;
            }

            Sprite[] activeClip = ResolveBodyClip(_currentState);
            if (activeClip.Length <= 1)
            {
                return;
            }

            float effectiveFps = _currentState == SampleAnimationState.Idle
                ? Mathf.Min(IdleFramesPerSecond, _framesPerSecond)
                : _framesPerSecond;
            float frameDuration = 1f / Mathf.Max(1f, effectiveFps);
            _frameTimer += deltaTime;
            if (_frameTimer < frameDuration)
            {
                return;
            }

            _frameTimer -= frameDuration;
            _frameIndex = (_frameIndex + 1) % activeClip.Length;
            ApplyFrame(_currentState, _frameIndex);
        }

        private void ApplyFrame(SampleAnimationState state, int index)
        {
            Sprite[] bodyClip = ResolveBodyClip(state);
            if (_bodyRenderer != null && bodyClip.Length > 0)
            {
                _bodyRenderer.sprite = bodyClip[index % bodyClip.Length];
            }

            Sprite[] glowClip = ResolveGlowClip(state);
            if (_eyesGlowRenderer != null && glowClip.Length > 0)
            {
                _eyesGlowRenderer.sprite = glowClip[index % glowClip.Length];
            }
        }

        private Sprite[] ResolveBodyClip(SampleAnimationState state)
        {
            switch (state)
            {
                case SampleAnimationState.Run:
                    return _runFrames.Length > 0 ? _runFrames : _idleFrames;
                case SampleAnimationState.Jump:
                    return _jumpFrames.Length > 0 ? _jumpFrames : (_runFrames.Length > 0 ? _runFrames : _idleFrames);
                case SampleAnimationState.Fall:
                    return _fallFrames.Length > 0 ? _fallFrames : (_jumpFrames.Length > 0 ? _jumpFrames : _idleFrames);
                case SampleAnimationState.ClimbLadder:
                    return _climbFrames.Length > 0 ? _climbFrames : (_runFrames.Length > 0 ? _runFrames : _idleFrames);
                default:
                    return _idleFrames;
            }
        }

        private Sprite[] ResolveGlowClip(SampleAnimationState state)
        {
            switch (state)
            {
                case SampleAnimationState.Run:
                    return _runGlowFrames.Length > 0 ? _runGlowFrames : _idleGlowFrames;
                case SampleAnimationState.Jump:
                    return _jumpGlowFrames.Length > 0
                        ? _jumpGlowFrames
                        : (_runGlowFrames.Length > 0 ? _runGlowFrames : _idleGlowFrames);
                case SampleAnimationState.Fall:
                    return _fallGlowFrames.Length > 0
                        ? _fallGlowFrames
                        : (_jumpGlowFrames.Length > 0 ? _jumpGlowFrames : _idleGlowFrames);
                case SampleAnimationState.ClimbLadder:
                    return _climbGlowFrames.Length > 0
                        ? _climbGlowFrames
                        : (_runGlowFrames.Length > 0 ? _runGlowFrames : _idleGlowFrames);
                default:
                    return _idleGlowFrames;
            }
        }
    }
}
