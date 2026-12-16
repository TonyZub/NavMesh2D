// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Zero-GC runtime LineRenderer visualizer displaying active NPC navigation paths in Game View.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;
using PlatformNavigation2D.Samples.AI;

namespace PlatformNavigation2D.Samples.UI
{
    /// <summary>
    /// Lightweight runtime visualizer rendering each showcase NPC's current <see cref="NavigationPathBuffer2D"/>
    /// waypoints via pooled <see cref="LineRenderer"/> objects without per-frame GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleRuntimePathVisualizer2D : MonoBehaviour
    {
        private const float LineWidth = 0.08f;
        private const float PathDepthZ = -0.2f;

        [Tooltip("Showcase NPC brains whose active paths are visualized in Game View.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Toggle runtime path line visibility.")]
        [SerializeField] private bool _isVisible = true;

        private LineRenderer[] _renderers = Array.Empty<LineRenderer>();
        private Vector3[] _positionScratch = new Vector3[64];
        private Material _lineMaterial;

        /// <summary>
        /// Controls whether runtime NPC paths are drawn in Game View.
        /// </summary>
        public bool IsVisible
        {
            get => _isVisible;
            set
            {
                _isVisible = value;
                SyncRendererVisibility();
            }
        }

        private void Awake()
        {
            InitializeRenderers();
        }

        private void LateUpdate()
        {
            if (!_isVisible || _renderers.Length == 0)
            {
                return;
            }

            RefreshAllPathLines();
        }

        private void OnDestroy()
        {
            if (_lineMaterial != null)
            {
                Destroy(_lineMaterial);
                _lineMaterial = null;
            }
        }

        /// <summary>
        /// Assigns the list of showcase NPCs to visualize and initializes their line renderers.
        /// </summary>
        /// <param name="npcBrains">Array of NPC brains to track.</param>
        public void Configure(SampleNpcBrain2D[] npcBrains)
        {
            _npcBrains = npcBrains ?? Array.Empty<SampleNpcBrain2D>();
            InitializeRenderers();
        }

        private void InitializeRenderers()
        {
            if (_npcBrains == null || _npcBrains.Length == 0)
            {
                _renderers = Array.Empty<LineRenderer>();
                return;
            }

            if (_renderers.Length == _npcBrains.Length)
            {
                SyncRendererVisibility();
                return;
            }

            if (_lineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _lineMaterial = new Material(shader);
                }
            }

            _renderers = new LineRenderer[_npcBrains.Length];
            for (int i = 0; i < _npcBrains.Length; i++)
            {
                var child = new GameObject("PathLine_" + i);
                child.transform.SetParent(transform, false);
                LineRenderer line = child.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.startWidth = LineWidth;
                line.endWidth = LineWidth;
                line.numCapVertices = 2;
                line.sortingOrder = 10;
                line.positionCount = 0;

                if (_lineMaterial != null)
                {
                    line.sharedMaterial = _lineMaterial;
                }

                Color color = _npcBrains[i] != null ? _npcBrains[i].AccentColor : Color.white;
                line.startColor = color;
                line.endColor = color;
                line.enabled = _isVisible;
                _renderers[i] = line;
            }
        }

        private void SyncRendererVisibility()
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].enabled = _isVisible;
                }
            }
        }

        private void RefreshAllPathLines()
        {
            for (int i = 0; i < _npcBrains.Length; i++)
            {
                LineRenderer line = _renderers[i];
                SampleNpcBrain2D brain = _npcBrains[i];
                if (line == null || brain == null)
                {
                    continue;
                }

                NavigationAgent2D agent = brain.Agent;
                if (agent == null || !agent.TryGetPath(out NavigationPathBuffer2D path) || path.WaypointCount < 2)
                {
                    line.positionCount = 0;
                    continue;
                }

                int count = path.WaypointCount;
                EnsureScratchCapacity(count);
                IIslandTransformProvider transformProvider = agent.ActiveDynamicWorld;

                for (int w = 0; w < count; w++)
                {
                    PathWaypoint waypoint = path.GetWaypoint(w);
                    Vector2 point = waypoint.Position;
                    if (transformProvider != null
                        && waypoint.IslandId != NavigationIsland.StaticIslandId
                        && transformProvider.TryGetIslandTransform(
                            waypoint.IslandId,
                            out IslandTransform2D islandTransform))
                    {
                        point = islandTransform.LocalToWorldPoint(waypoint.LocalPosition);
                    }

                    _positionScratch[w] = new Vector3(point.x, point.y, PathDepthZ);
                }

                line.positionCount = count;
                line.SetPositions(_positionScratch);
            }
        }

        private void EnsureScratchCapacity(int required)
        {
            if (_positionScratch.Length >= required)
            {
                return;
            }

            int nextCapacity = Math.Max(_positionScratch.Length * 2, required);
            Array.Resize(ref _positionScratch, nextCapacity);
        }
    }
}
