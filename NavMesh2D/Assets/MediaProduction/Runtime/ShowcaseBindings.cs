// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Typed scene binding registry resolving agents, links, obstacles, platforms, and UI once at setup.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Samples.Adapters;
using PlatformNavigation2D.Samples.AI;
using PlatformNavigation2D.Samples.UI;
using PlatformNavigation2D.Samples.Visuals;
using PlatformNavigation2D.Samples.World;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Serializable key-to-component binding container for deterministic showcase capture without
    /// per-frame <c>GameObject.Find</c> calls.
    /// </summary>
    public sealed class ShowcaseBindings : MonoBehaviour
    {
        /// <summary>Named agent binding entry.</summary>
        [Serializable]
        public struct AgentBinding
        {
            /// <summary>Logical actor id (e.g. <c>crawler</c>, <c>ground-walker</c>).</summary>
            public string id;

            /// <summary>Bound <see cref="NavigationAgent2D"/> component.</summary>
            public NavigationAgent2D agent;

            /// <summary>Optional <see cref="SampleNpcBrain2D"/> driving patrol/chase.</summary>
            public SampleNpcBrain2D brain;

            /// <summary>Optional crawler adapter exposing live surface normal.</summary>
            public SampleCrawlerMovementAdapter2D crawlerAdapter;
        }

        /// <summary>Named off-mesh link binding entry.</summary>
        [Serializable]
        public struct LinkBinding
        {
            /// <summary>Logical link id (e.g. <c>jump-left-center</c>).</summary>
            public string id;

            /// <summary>Bound <see cref="NavigationLink2D"/> component.</summary>
            public NavigationLink2D link;
        }

        /// <summary>Named door or dynamic obstacle binding entry.</summary>
        [Serializable]
        public struct ObstacleBinding
        {
            /// <summary>Logical obstacle id (e.g. <c>door-lower-gate</c>).</summary>
            public string id;

            /// <summary>Optional showcase door controller (updates sprite + collider + obstacle).</summary>
            public SampleDoorController2D doorController;

            /// <summary>Underlying <see cref="NavigationObstacle2D"/> component.</summary>
            public NavigationObstacle2D obstacle;
        }

        /// <summary>Named moving platform binding entry.</summary>
        [Serializable]
        public struct MovingPlatformBinding
        {
            /// <summary>Logical platform id (e.g. <c>moving-platform</c>).</summary>
            public string id;

            /// <summary>Bound <see cref="SampleMovingPlatform2D"/> component.</summary>
            public SampleMovingPlatform2D platform;
        }

        /// <summary>Named world-space waypoint binding entry.</summary>
        [Serializable]
        public struct WaypointBinding
        {
            /// <summary>Logical waypoint id.</summary>
            public string id;

            /// <summary>World-space target coordinates.</summary>
            public Vector2 position;
        }

        [SerializeField] private NavigationWorld2D _world;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private SampleShowcaseCamera2D _sampleCamera;
        [SerializeField] private Transform _parallaxMidLayer;
        [SerializeField] private Transform _parallaxNearLayer;
        [SerializeField] private GameObject _hudCanvas;
        [SerializeField] private SampleTargetBeacon2D _targetBeacon;
        [SerializeField] private SampleRuntimePathVisualizer2D _pathVisualizer;
        [SerializeField] private List<AgentBinding> _agents = new List<AgentBinding>();
        [SerializeField] private List<LinkBinding> _links = new List<LinkBinding>();
        [SerializeField] private List<ObstacleBinding> _obstacles = new List<ObstacleBinding>();
        [SerializeField] private List<MovingPlatformBinding> _movingPlatforms = new List<MovingPlatformBinding>();
        [SerializeField] private List<WaypointBinding> _waypoints = new List<WaypointBinding>();

        /// <summary>Active <see cref="NavigationWorld2D"/> in the capture scene.</summary>
        public NavigationWorld2D World => _world;

        /// <summary>Primary orthographic capture camera.</summary>
        public Camera MainCamera => _mainCamera;

        /// <summary>Optional interactive sample camera disabled during controlled framing.</summary>
        public SampleShowcaseCamera2D SampleCamera => _sampleCamera;

        /// <summary>Optional midground parallax layer transform.</summary>
        public Transform ParallaxMidLayer => _parallaxMidLayer;

        /// <summary>Optional near-mist parallax layer transform.</summary>
        public Transform ParallaxNearLayer => _parallaxNearLayer;

        /// <summary>Optional uGUI HUD canvas hidden during video capture.</summary>
        public GameObject HudCanvas => _hudCanvas;

        /// <summary>Optional interactive click beacon disabled during video capture.</summary>
        public SampleTargetBeacon2D TargetBeacon => _targetBeacon;

        /// <summary>Optional runtime path line visualizer.</summary>
        public SampleRuntimePathVisualizer2D PathVisualizer => _pathVisualizer;

        /// <summary>Registered agent bindings.</summary>
        public IReadOnlyList<AgentBinding> Agents => _agents;

        /// <summary>Registered off-mesh link bindings.</summary>
        public IReadOnlyList<LinkBinding> Links => _links;

        /// <summary>Registered door/obstacle bindings.</summary>
        public IReadOnlyList<ObstacleBinding> Obstacles => _obstacles;

        /// <summary>Registered moving platform bindings.</summary>
        public IReadOnlyList<MovingPlatformBinding> MovingPlatforms => _movingPlatforms;

        /// <summary>Registered named waypoints.</summary>
        public IReadOnlyList<WaypointBinding> Waypoints => _waypoints;

        /// <summary>
        /// Populates all typed bindings once from the currently loaded showcase or capture scene.
        /// </summary>
        public void ResolveFromActiveScene()
        {
            _world = FindFirstObjectByType<NavigationWorld2D>();
            _mainCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            _sampleCamera = _mainCamera != null ? _mainCamera.GetComponent<SampleShowcaseCamera2D>() : null;

            GameObject midGo = GameObject.Find("BG_Cavern_Mid");
            GameObject nearGo = GameObject.Find("BG_Cavern_NearMist");
            _parallaxMidLayer = midGo != null ? midGo.transform : null;
            _parallaxNearLayer = nearGo != null ? nearGo.transform : null;

            _hudCanvas = GameObject.Find("ShowcaseHudCanvas");
            _targetBeacon = FindFirstObjectByType<SampleTargetBeacon2D>();
            _pathVisualizer = FindFirstObjectByType<SampleRuntimePathVisualizer2D>();

            _agents.Clear();
            TryBindNamedAgent("ground-walker", "NPC_GroundWalker");
            TryBindNamedAgent("agile-jumper", "NPC_AgileJumper");
            TryBindNamedAgent("heavy-brute", "NPC_HeavyBrute");
            TryBindNamedAgent("crawler", "NPC_WallCeilingCrawler");

            if (_agents.Count == 0)
            {
                NavigationAgent2D[] fallbackAgents = FindObjectsByType<NavigationAgent2D>(FindObjectsSortMode.None);
                int limit = Mathf.Min(4, fallbackAgents.Length);
                for (int i = 0; i < limit; i++)
                {
                    _agents.Add(new AgentBinding
                    {
                        id = "swarm-" + i,
                        agent = fallbackAgents[i]
                    });
                }
            }

            _links.Clear();
            TryBindNamedLink("jump-left-center", "Link_Jump_LeftToCenter_Toggleable");
            TryBindNamedLink("jump-lower-left", "Link_Jump_LowerToLeftIsland");
            TryBindNamedLink("jump-center-right", "Link_Jump_CenterToRight");
            TryBindNamedLink("drop-right", "Link_Drop_RightToLowerFloor");
            TryBindNamedLink("ladder-main", "Ladder_MainVertical");

            _obstacles.Clear();
            TryBindNamedObstacle("door-lower-gate", "Door_LowerGate");

            _movingPlatforms.Clear();
            TryBindNamedMovingPlatform("moving-platform", "MovingPlatform_DynamicIsland");

            _waypoints.Clear();
            RegisterDefaultShowcaseWaypoints();
        }

        /// <summary>
        /// Explicitly registers an agent binding (used by tests and custom fixtures).
        /// </summary>
        public void RegisterAgent(
            string id,
            NavigationAgent2D agent,
            SampleNpcBrain2D brain = null,
            SampleCrawlerMovementAdapter2D crawlerAdapter = null)
        {
            _agents.Add(new AgentBinding
            {
                id = id,
                agent = agent,
                brain = brain,
                crawlerAdapter = crawlerAdapter
            });
        }

        /// <summary>
        /// Explicitly assigns camera and world references (used by unit tests).
        /// </summary>
        public void ConfigureCoreReferences(NavigationWorld2D world, Camera mainCamera)
        {
            _world = world;
            _mainCamera = mainCamera;
        }

        /// <summary>
        /// Attempts to find a registered agent binding by logical <paramref name="actorId"/>.
        /// </summary>
        public bool TryGetAgent(string actorId, out AgentBinding binding)
        {
            for (int i = 0; i < _agents.Count; i++)
            {
                if (string.Equals(_agents[i].id, actorId, StringComparison.OrdinalIgnoreCase))
                {
                    binding = _agents[i];
                    return binding.agent != null;
                }
            }

            binding = default;
            return false;
        }

        /// <summary>
        /// Attempts to find a registered off-mesh link binding by logical <paramref name="linkId"/>.
        /// </summary>
        public bool TryGetLink(string linkId, out NavigationLink2D link)
        {
            for (int i = 0; i < _links.Count; i++)
            {
                if (string.Equals(_links[i].id, linkId, StringComparison.OrdinalIgnoreCase))
                {
                    link = _links[i].link;
                    return link != null;
                }
            }

            link = null;
            return false;
        }

        /// <summary>
        /// Attempts to find a registered obstacle/door binding by logical <paramref name="obstacleId"/>.
        /// </summary>
        public bool TryGetObstacle(string obstacleId, out ObstacleBinding binding)
        {
            for (int i = 0; i < _obstacles.Count; i++)
            {
                if (string.Equals(_obstacles[i].id, obstacleId, StringComparison.OrdinalIgnoreCase))
                {
                    binding = _obstacles[i];
                    return binding.doorController != null || binding.obstacle != null;
                }
            }

            binding = default;
            return false;
        }

        /// <summary>
        /// Attempts to find a registered moving platform binding by logical <paramref name="platformId"/>.
        /// </summary>
        public bool TryGetMovingPlatform(string platformId, out SampleMovingPlatform2D platform)
        {
            for (int i = 0; i < _movingPlatforms.Count; i++)
            {
                if (string.Equals(_movingPlatforms[i].id, platformId, StringComparison.OrdinalIgnoreCase))
                {
                    platform = _movingPlatforms[i].platform;
                    return platform != null;
                }
            }

            platform = null;
            return false;
        }

        /// <summary>
        /// Attempts to resolve a named waypoint coordinate.
        /// </summary>
        public bool TryGetWaypoint(string waypointId, out Vector2 position)
        {
            for (int i = 0; i < _waypoints.Count; i++)
            {
                if (string.Equals(_waypoints[i].id, waypointId, StringComparison.OrdinalIgnoreCase))
                {
                    position = _waypoints[i].position;
                    return true;
                }
            }

            position = Vector2.zero;
            return false;
        }

        /// <summary>
        /// Validates that required bindings for a <see cref="CaptureDemoConfigDto"/> are present and non-null.
        /// </summary>
        /// <param name="config">Capture demo configuration to validate against.</param>
        /// <param name="errors">Output list populated with missing binding diagnostics.</param>
        /// <returns><c>true</c> if all required bindings resolve cleanly; otherwise <c>false</c>.</returns>
        public bool ValidateForConfig(CaptureDemoConfigDto config, List<string> errors)
        {
            if (errors == null)
            {
                throw new ArgumentNullException(nameof(errors));
            }

            int initialCount = errors.Count;
            if (_mainCamera == null)
            {
                errors.Add("Missing MainCamera binding.");
            }

            if (_world == null)
            {
                errors.Add("Missing NavigationWorld2D binding.");
            }

            if (config == null || config.actions == null)
            {
                return errors.Count == initialCount;
            }

            for (int i = 0; i < config.actions.Length; i++)
            {
                CaptureActionDto action = config.actions[i];
                if (action == null)
                {
                    continue;
                }

                ValidateActionBinding(action, errors);
            }

            return errors.Count == initialCount;
        }

        private void ValidateActionBinding(CaptureActionDto action, List<string> errors)
        {
            switch (action.type)
            {
                case "setDestination":
                    if (!TryGetAgent(action.actor, out _))
                    {
                        errors.Add("Missing agent binding: " + action.actor);
                    }

                    if (!action.hasPosition && !TryGetWaypoint(action.target, out _))
                    {
                        errors.Add("Missing waypoint binding: " + action.target);
                    }

                    break;

                case "setLinkEnabled":
                    if (!TryGetLink(action.target, out _))
                    {
                        errors.Add("Missing link binding: " + action.target);
                    }

                    break;

                case "setObstacleBlocking":
                    if (!TryGetObstacle(action.target, out _))
                    {
                        errors.Add("Missing obstacle binding: " + action.target);
                    }

                    break;

                case "snapMovingPlatform":
                    if (!TryGetMovingPlatform(action.target, out _))
                    {
                        errors.Add("Missing moving platform binding: " + action.target);
                    }

                    break;
            }
        }

        private void TryBindNamedAgent(string id, string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                return;
            }

            NavigationAgent2D agent = go.GetComponent<NavigationAgent2D>();
            if (agent == null)
            {
                return;
            }

            _agents.Add(new AgentBinding
            {
                id = id,
                agent = agent,
                brain = go.GetComponent<SampleNpcBrain2D>(),
                crawlerAdapter = go.GetComponent<SampleCrawlerMovementAdapter2D>()
            });
        }

        private void TryBindNamedLink(string id, string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                return;
            }

            NavigationLink2D link = go.GetComponentInChildren<NavigationLink2D>();
            if (link != null)
            {
                _links.Add(new LinkBinding { id = id, link = link });
            }
        }

        private void TryBindNamedObstacle(string id, string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                return;
            }

            SampleDoorController2D door = go.GetComponent<SampleDoorController2D>();
            NavigationObstacle2D obstacle = go.GetComponent<NavigationObstacle2D>();
            if (door != null || obstacle != null)
            {
                _obstacles.Add(new ObstacleBinding
                {
                    id = id,
                    doorController = door,
                    obstacle = obstacle
                });
            }
        }

        private void TryBindNamedMovingPlatform(string id, string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                return;
            }

            SampleMovingPlatform2D platform = go.GetComponent<SampleMovingPlatform2D>();
            if (platform != null)
            {
                _movingPlatforms.Add(new MovingPlatformBinding { id = id, platform = platform });
            }
        }

        private void RegisterDefaultShowcaseWaypoints()
        {
            _waypoints.Add(new WaypointBinding { id = "tunnel-west", position = new Vector2(-5.2f, -4.0f) });
            _waypoints.Add(new WaypointBinding { id = "tunnel-east", position = new Vector2(3.6f, -4.0f) });
            _waypoints.Add(new WaypointBinding { id = "door-west", position = new Vector2(2.6f, -4.0f) });
            _waypoints.Add(new WaypointBinding { id = "door-east", position = new Vector2(9.2f, -4.0f) });
            _waypoints.Add(new WaypointBinding { id = "island-left-west", position = new Vector2(-7.6f, 1.0f) });
            _waypoints.Add(new WaypointBinding { id = "island-center", position = new Vector2(1.0f, 2.2f) });
            _waypoints.Add(new WaypointBinding { id = "island-right", position = new Vector2(9.2f, 3.2f) });
            _waypoints.Add(new WaypointBinding { id = "ladder-bottom", position = new Vector2(-5.8f, -3.98f) });
            _waypoints.Add(new WaypointBinding { id = "ladder-top", position = new Vector2(-5.8f, 1.02f) });
            _waypoints.Add(new WaypointBinding { id = "dock-left", position = new Vector2(3.00f, 0.35f) });
            _waypoints.Add(new WaypointBinding { id = "platform-dock-a", position = new Vector2(6.05f, 0.35f) });
            _waypoints.Add(new WaypointBinding { id = "platform-dock-b", position = new Vector2(7.95f, 0.35f) });
            _waypoints.Add(new WaypointBinding { id = "dock-right", position = new Vector2(11.30f, 0.35f) });
            _waypoints.Add(new WaypointBinding { id = "hill-west", position = new Vector2(-13.2f, -4.0f) });
        }
    }
}
