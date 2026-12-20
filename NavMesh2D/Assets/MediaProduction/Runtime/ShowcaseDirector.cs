// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Deterministic frame-clock director orchestrating warmup, actions, HUD hiding, and event recording.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Samples.World;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Pure deterministic frame-clock state machine separating <c>warmupFrames</c> from 0-based
    /// <c>captureFrame</c> indices (<c>0 .. targetFrames - 1</c>) so timing logic is unit-testable in EditMode.
    /// </summary>
    public sealed class CaptureFrameClock
    {
        private readonly int _warmupFrames;
        private readonly int _targetFrames;
        private readonly float _fps;
        private int _totalTicks;

        /// <summary>Warmup frames simulated before <c>captureFrame == 0</c>.</summary>
        public int WarmupFrames => _warmupFrames;

        /// <summary>Total frames to record after warmup.</summary>
        public int TargetFrames => _targetFrames;

        /// <summary>Constant capture frame rate.</summary>
        public float Fps => _fps;

        /// <summary>Total frames ticked since reset (warmup + capture).</summary>
        public int TotalTicks => _totalTicks;

        /// <summary>True once warmup has completed and capture frames are running.</summary>
        public bool IsCapturing => _totalTicks > _warmupFrames && CaptureFrame < _targetFrames;

        /// <summary>True once all <see cref="TargetFrames"/> have been ticked.</summary>
        public bool IsCompleted => _totalTicks >= (_warmupFrames + _targetFrames);

        /// <summary>
        /// Current 0-based <c>captureFrame</c> index, or <c>-1</c> while still in warmup.
        /// </summary>
        public int CaptureFrame => _totalTicks > _warmupFrames ? (_totalTicks - _warmupFrames - 1) : -1;

        /// <summary>
        /// Deterministic simulation time in seconds since <c>captureFrame == 0</c>.
        /// </summary>
        public float CaptureSimulationTime => CaptureFrame >= 0 ? (CaptureFrame / _fps) : 0f;

        /// <summary>
        /// Initializes a new <see cref="CaptureFrameClock"/>.
        /// </summary>
        public CaptureFrameClock(int warmupFrames, int targetFrames, float fps)
        {
            _warmupFrames = Math.Max(0, warmupFrames);
            _targetFrames = Math.Max(1, targetFrames);
            _fps = fps > 0f ? fps : CaptureSchemaConstants.DefaultCaptureFps;
            _totalTicks = 0;
        }

        /// <summary>
        /// Advances the clock by one frame and reports whether this tick is inside the active capture window.
        /// </summary>
        public bool AdvanceFrame(out int captureFrame, out float simulationTime)
        {
            _totalTicks++;
            captureFrame = CaptureFrame;
            simulationTime = CaptureSimulationTime;
            return captureFrame >= 0 && captureFrame < _targetFrames;
        }
    }

    /// <summary>
    /// Runtime orchestrator attached temporarily during Play Mode captures. Hides distracting uGUI HUD
    /// overlays, applies deterministic camera framing, dispatches frame-timed actions, records real
    /// navigation events, and restores all modified scene state cleanly in <see cref="Teardown"/>.
    /// </summary>
    public sealed class ShowcaseDirector : MonoBehaviour
    {
        private readonly ShowcaseCameraRig _cameraRig = new ShowcaseCameraRig();
        private readonly ShowcaseEventProbe _eventProbe = new ShowcaseEventProbe();
        private readonly ShowcaseActionExecutor _actionExecutor = new ShowcaseActionExecutor();
        private readonly List<int> _executedActionIndices = new List<int>(32);

        private ShowcaseBindings _bindings;
        private CaptureDemoConfigDto _config;
        private CaptureFrameClock _clock;
        private Action _onWarmupCompleted;
        private Action _onCaptureCompleted;

        private bool _isRunning;
        private bool _hasNotifiedWarmup;
        private bool _hasNotifiedComplete;
        private bool _savedHudState;
        private bool _wasHudActive;
        private bool _savedBeaconState;
        private bool _wasBeaconEnabled;

        /// <summary>Active event probe storing recorded Schema v1 events.</summary>
        public ShowcaseEventProbe EventProbe => _eventProbe;

        /// <summary>Active deterministic frame clock.</summary>
        public CaptureFrameClock Clock => _clock;

        /// <summary>Active demo configuration.</summary>
        public CaptureDemoConfigDto Config => _config;

        /// <summary>True while the director is actively stepping a capture session.</summary>
        public bool IsRunning => _isRunning;

        /// <summary>
        /// Begins a deterministic capture run for <paramref name="config"/> on the currently loaded scene.
        /// </summary>
        /// <param name="config">Schema v1 demo configuration.</param>
        /// <param name="hideShowcaseHud">When <c>true</c>, hides <c>ShowcaseHudCanvas</c> for clean framing.</param>
        /// <param name="onWarmupCompleted">Callback invoked right before <c>captureFrame == 0</c>.</param>
        /// <param name="onCaptureCompleted">Callback invoked after all capture frames finish.</param>
        public void BeginCapture(
            CaptureDemoConfigDto config,
            bool hideShowcaseHud,
            Action onWarmupCompleted,
            Action onCaptureCompleted)
        {
            Teardown();

            _config = config ?? throw new ArgumentNullException(nameof(config));
            _onWarmupCompleted = onWarmupCompleted;
            _onCaptureCompleted = onCaptureCompleted;

            _bindings = GetComponent<ShowcaseBindings>();
            if (_bindings == null)
            {
                _bindings = gameObject.AddComponent<ShowcaseBindings>();
            }

            _bindings.ResolveFromActiveScene();
            UnityEngine.Random.InitState(_config.seed);

            ConfigureCleanCaptureUi(hideShowcaseHud);
            ApplyDemoSpecificStaging(_config.id);

            _cameraRig.Initialize(_bindings, _config.camera);
            _eventProbe.Attach(_bindings);
            _actionExecutor.Initialize(_bindings, _cameraRig, _eventProbe);

            int warmup = _config.capture != null ? _config.capture.warmupFrames : 0;
            int frames = _config.capture != null ? _config.capture.frames : 540;
            float fps = _config.capture != null ? _config.capture.fps : CaptureSchemaConstants.DefaultCaptureFps;

            _clock = new CaptureFrameClock(warmup, frames, fps);
            _executedActionIndices.Clear();
            _hasNotifiedWarmup = false;
            _hasNotifiedComplete = false;
            _isRunning = true;

            if (warmup == 0)
            {
                _hasNotifiedWarmup = true;
                _onWarmupCompleted?.Invoke();
            }
        }

        /// <summary>
        /// Restores HUD, beacon, camera, NPC brains, and event listeners to pre-capture state.
        /// </summary>
        public void Teardown()
        {
            _isRunning = false;
            _eventProbe.Detach();
            _actionExecutor.RestoreState();
            _cameraRig.RestoreState();

            if (_savedHudState && _bindings != null && _bindings.HudCanvas != null)
            {
                _bindings.HudCanvas.SetActive(_wasHudActive);
                _savedHudState = false;
            }

            if (_savedBeaconState && _bindings != null && _bindings.TargetBeacon != null)
            {
                _bindings.TargetBeacon.enabled = _wasBeaconEnabled;
                _savedBeaconState = false;
            }
        }

        private void Update()
        {
            if (!_isRunning || _clock == null)
            {
                return;
            }

            if (!_hasNotifiedWarmup && _clock.TotalTicks >= _clock.WarmupFrames)
            {
                _hasNotifiedWarmup = true;
                _onWarmupCompleted?.Invoke();
            }

            bool inCaptureWindow = _clock.AdvanceFrame(out int captureFrame, out float simTime);
            _eventProbe.SetFrame(captureFrame, simTime, inCaptureWindow);

            if (inCaptureWindow)
            {
                DispatchActionsForFrame(captureFrame);
            }

            _cameraRig.Step(Mathf.Min(Time.deltaTime, 0.05f));

            if (!_hasNotifiedComplete && _clock.IsCompleted)
            {
                _hasNotifiedComplete = true;
                _isRunning = false;
                _onCaptureCompleted?.Invoke();
            }
        }

        private void OnDisable()
        {
            Teardown();
        }

        private void ConfigureCleanCaptureUi(bool hideShowcaseHud)
        {
            if (hideShowcaseHud && _bindings.HudCanvas != null)
            {
                _wasHudActive = _bindings.HudCanvas.activeSelf;
                _savedHudState = true;
                _bindings.HudCanvas.SetActive(false);
            }

            if (_bindings.TargetBeacon != null)
            {
                _wasBeaconEnabled = _bindings.TargetBeacon.enabled;
                _savedBeaconState = true;
                _bindings.TargetBeacon.HideBeacon();
                _bindings.TargetBeacon.enabled = false;
            }
        }

        private void DispatchActionsForFrame(int captureFrame)
        {
            if (_config == null || _config.actions == null)
            {
                return;
            }

            for (int i = 0; i < _config.actions.Length; i++)
            {
                CaptureActionDto action = _config.actions[i];
                if (action == null || action.atFrame > captureFrame || _executedActionIndices.Contains(i))
                {
                    continue;
                }

                _executedActionIndices.Add(i);
                _actionExecutor.Execute(action);
            }
        }

        private void ApplyDemoSpecificStaging(string demoId)
        {
            if (string.IsNullOrEmpty(demoId) || _bindings == null)
            {
                return;
            }

            // Runtime-only staging so InteractiveShowcase.unity stays untouched on disk.
            if (string.Equals(demoId, "profiles", StringComparison.OrdinalIgnoreCase))
            {
                StageAgentPosition("ground-walker", new Vector2(-5.0f, -4.0f));
                StageAgentPosition("heavy-brute", new Vector2(-6.5f, -4.0f));
            }
            else if (string.Equals(demoId, "crawler", StringComparison.OrdinalIgnoreCase))
            {
                // Keep GroundWalker and AgileJumper well outside the tight crawler close-up frame.
                ParkAgentAway("ground-walker", new Vector2(9.2f, -4.0f));
                ParkAgentAway("agile-jumper", new Vector2(8.5f, 3.2f));
            }
            else if (string.Equals(demoId, "moving-platform", StringComparison.OrdinalIgnoreCase))
            {
                StageAgentPosition("ground-walker", new Vector2(2.6f, 0.35f));
            }
            else if (string.Equals(demoId, "dynamic-door", StringComparison.OrdinalIgnoreCase))
            {
                StageAgentPosition("ground-walker", new Vector2(0.5f, -4.0f));
            }
        }

        private void ParkAgentAway(string actorId, Vector2 farPosition)
        {
            if (!_bindings.TryGetAgent(actorId, out ShowcaseBindings.AgentBinding binding))
            {
                return;
            }

            if (binding.brain != null)
            {
                binding.brain.enabled = false;
            }

            binding.agent.Stop();
            StageAgentPosition(actorId, farPosition);
        }

        private void StageAgentPosition(string actorId, Vector2 worldPosition)
        {
            if (!_bindings.TryGetAgent(actorId, out ShowcaseBindings.AgentBinding binding))
            {
                return;
            }

            Transform t = binding.agent.transform;
            t.position = new Vector3(worldPosition.x, worldPosition.y, t.position.z);
            Rigidbody2D body = binding.agent.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.position = worldPosition;
                body.linearVelocity = Vector2.zero;
            }
        }
    }
}
