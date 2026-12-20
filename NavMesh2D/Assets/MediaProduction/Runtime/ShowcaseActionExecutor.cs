// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Executes whitelisted Schema v1 director actions strictly through public navigation and sample APIs.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Samples.AI;
using PlatformNavigation2D.Samples.World;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Executes typed <see cref="CaptureActionDto"/> commands via public APIs and tracks mutated
    /// scene state so everything is restored cleanly on teardown.
    /// </summary>
    public sealed class ShowcaseActionExecutor
    {
        private readonly List<(SampleNpcBrain2D brain, bool wasEnabled, SampleNpcMode prevMode)> _brainStates =
            new List<(SampleNpcBrain2D, bool, SampleNpcMode)>(8);
        private readonly HashSet<SampleNpcBrain2D> _recordedBrains = new HashSet<SampleNpcBrain2D>();

        private ShowcaseBindings _bindings;
        private ShowcaseCameraRig _cameraRig;
        private ShowcaseEventProbe _eventProbe;
        private bool _hasSavedVisualizer;
        private bool _wasVisualizerVisible;

        /// <summary>
        /// Initializes the executor with active scene bindings, camera rig, and event probe.
        /// </summary>
        public void Initialize(
            ShowcaseBindings bindings,
            ShowcaseCameraRig cameraRig,
            ShowcaseEventProbe eventProbe)
        {
            _bindings = bindings;
            _cameraRig = cameraRig;
            _eventProbe = eventProbe;
            _brainStates.Clear();
            _recordedBrains.Clear();
            _hasSavedVisualizer = false;
        }

        /// <summary>
        /// Executes a single whitelisted <see cref="CaptureActionDto"/>.
        /// </summary>
        public bool Execute(CaptureActionDto action)
        {
            if (action == null || _bindings == null || string.IsNullOrEmpty(action.type))
            {
                return false;
            }

            switch (action.type)
            {
                case "setDestination":
                    return ExecuteSetDestination(action);
                case "setLinkEnabled":
                    return ExecuteSetLinkEnabled(action);
                case "setObstacleBlocking":
                    return ExecuteSetObstacleBlocking(action);
                case "setCameraPose":
                    return ExecuteSetCameraPose(action);
                case "setNpcMode":
                    return ExecuteSetNpcMode(action);
                case "setPathVisualizerVisible":
                    return ExecuteSetPathVisualizerVisible(action);
                case "snapMovingPlatform":
                    return ExecuteSnapMovingPlatform(action);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Restores any modified NPC brain states and path visualizer visibility.
        /// </summary>
        public void RestoreState()
        {
            for (int i = 0; i < _brainStates.Count; i++)
            {
                var entry = _brainStates[i];
                if (entry.brain != null)
                {
                    entry.brain.Mode = entry.prevMode;
                    entry.brain.enabled = entry.wasEnabled;
                }
            }

            _brainStates.Clear();
            _recordedBrains.Clear();

            if (_hasSavedVisualizer && _bindings != null && _bindings.PathVisualizer != null)
            {
                _bindings.PathVisualizer.IsVisible = _wasVisualizerVisible;
                _hasSavedVisualizer = false;
            }
        }

        private bool ExecuteSetDestination(CaptureActionDto action)
        {
            if (!_bindings.TryGetAgent(action.actor, out ShowcaseBindings.AgentBinding agentBinding))
            {
                return false;
            }

            Vector2 destination;
            if (action.hasPosition)
            {
                destination = new Vector2(action.posX, action.posY);
            }
            else if (!_bindings.TryGetWaypoint(action.target, out destination))
            {
                return false;
            }

            if (action.disableNpcBrain && agentBinding.brain != null)
            {
                SaveBrainState(agentBinding.brain);
                agentBinding.brain.enabled = false;
            }

            agentBinding.agent.Resume();
            agentBinding.agent.SetDestination(destination);
            agentBinding.agent.ForceRepath();
            return true;
        }

        private bool ExecuteSetLinkEnabled(CaptureActionDto action)
        {
            if (!_bindings.TryGetLink(action.target, out NavigationLink2D link))
            {
                return false;
            }

            link.LinkEnabled = action.enabled;
            _bindings.World?.FlushDynamicUpdates();
            Vector3 pos = link.transform.position;
            _eventProbe?.RecordEvent(
                "link-toggled",
                action.target,
                new Vector2(pos.x, pos.y),
                Vector2.up,
                action.enabled ? "Enabled" : "Disabled",
                link.TraversalKind.ToString());
            return true;
        }

        private bool ExecuteSetObstacleBlocking(CaptureActionDto action)
        {
            if (!_bindings.TryGetObstacle(action.target, out ShowcaseBindings.ObstacleBinding obsBinding))
            {
                return false;
            }

            Vector3 pos;
            if (obsBinding.doorController != null)
            {
                obsBinding.doorController.SetClosed(action.blocking);
                pos = obsBinding.doorController.transform.position;
            }
            else if (obsBinding.obstacle != null)
            {
                obsBinding.obstacle.IsBlocking = action.blocking;
                pos = obsBinding.obstacle.transform.position;
            }
            else
            {
                return false;
            }

            _bindings.World?.FlushDynamicUpdates();
            _eventProbe?.RecordEvent(
                "obstacle-toggled",
                action.target,
                new Vector2(pos.x, pos.y),
                Vector2.up,
                action.blocking ? "Blocked" : "Open",
                string.Empty);
            return true;
        }

        private bool ExecuteSetCameraPose(CaptureActionDto action)
        {
            if (_cameraRig == null)
            {
                return false;
            }

            _cameraRig.SetPose(
                action.cameraMode,
                action.posX,
                action.posY,
                action.orthographicSize,
                action.smooth);
            return true;
        }

        private bool ExecuteSetNpcMode(CaptureActionDto action)
        {
            SampleNpcMode mode = ParseNpcMode(action.npcMode);
            if (action.actor == "*")
            {
                IReadOnlyList<ShowcaseBindings.AgentBinding> agents = _bindings.Agents;
                for (int i = 0; i < agents.Count; i++)
                {
                    if (agents[i].brain != null)
                    {
                        SaveBrainState(agents[i].brain);
                        agents[i].brain.enabled = true;
                        agents[i].brain.Mode = mode;
                    }
                }

                return true;
            }

            if (_bindings.TryGetAgent(action.actor, out ShowcaseBindings.AgentBinding binding)
                && binding.brain != null)
            {
                SaveBrainState(binding.brain);
                binding.brain.enabled = true;
                binding.brain.Mode = mode;
                return true;
            }

            return false;
        }

        private bool ExecuteSetPathVisualizerVisible(CaptureActionDto action)
        {
            if (_bindings.PathVisualizer == null)
            {
                return false;
            }

            if (!_hasSavedVisualizer)
            {
                _wasVisualizerVisible = _bindings.PathVisualizer.IsVisible;
                _hasSavedVisualizer = true;
            }

            _bindings.PathVisualizer.IsVisible = action.visible;
            return true;
        }

        private bool ExecuteSnapMovingPlatform(CaptureActionDto action)
        {
            if (!_bindings.TryGetMovingPlatform(action.target, out SampleMovingPlatform2D platform))
            {
                return false;
            }

            if (action.moveSpeed > 0f || action.dockDwellSeconds >= 0f)
            {
                float speed = action.moveSpeed > 0f ? action.moveSpeed : 2.4f;
                float dwell = action.dockDwellSeconds >= 0f ? action.dockDwellSeconds : 2.0f;
                platform.Configure(platform.DockPositionA, platform.DockPositionB, speed, dwell);
            }

            bool snapA = !string.Equals(action.dock, "dockB", StringComparison.OrdinalIgnoreCase);
            platform.SnapToDock(snapA);
            _bindings.World?.FlushDynamicUpdates();
            return true;
        }

        private void SaveBrainState(SampleNpcBrain2D brain)
        {
            if (brain != null && _recordedBrains.Add(brain))
            {
                _brainStates.Add((brain, brain.enabled, brain.Mode));
            }
        }

        private static SampleNpcMode ParseNpcMode(string modeName)
        {
            if (string.Equals(modeName, "ChasePlayer", StringComparison.OrdinalIgnoreCase))
            {
                return SampleNpcMode.ChasePlayer;
            }

            if (string.Equals(modeName, "MoveToBeacon", StringComparison.OrdinalIgnoreCase))
            {
                return SampleNpcMode.MoveToBeacon;
            }

            return SampleNpcMode.Patrol;
        }
    }
}
