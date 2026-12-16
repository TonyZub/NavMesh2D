// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Renders active NavigationAgent2D runtime paths, destinations, traversals, and normals with zero-GC.

using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Scene View renderer visualizing active <see cref="NavigationAgent2D"/> paths, target destinations,
    /// active <see cref="ActiveTraversalInfo"/> segments, and surface attachment normals with
    /// zero steady-state GC allocations during <c>Repaint</c> (see ADR-006 and Plan Section 12).
    /// </summary>
    public static class SurfaceRuntimeGizmoRenderer
    {
        private const float MinSegmentLength = 1e-4f;
        private const float NormalArrowHeadLength = 0.14f;
        private const float NormalArrowHeadHalfWidth = 0.08f;

        private static readonly Vector3[] SegmentBuffer = new Vector3[2];
        private static readonly Vector3[] ChevronBuffer = new Vector3[3];
        private static readonly Vector3[] DiamondBuffer = new Vector3[5];

        /// <summary>
        /// Draws runtime navigation diagnostics for all eligible <see cref="NavigationAgent2D"/> instances
        /// respecting <see cref="SurfaceDebugSettings.ShowOnlySelectedAgentRuntime"/>.
        /// </summary>
        /// <param name="sceneView">Active <see cref="SceneView"/> used for camera distance culling.</param>
        /// <param name="onlySelected">When <c>true</c>, skips agents that are not currently selected.</param>
        public static void DrawActiveAgents(SceneView sceneView, bool onlySelected)
        {
            if (sceneView == null)
            {
                return;
            }

            IReadOnlyList<NavigationAgent2D> agents = NavigationAgent2D.ActiveAgents;
            if (agents == null || agents.Count == 0)
            {
                return;
            }

            Color previousColor = Handles.color;
            for (int i = 0; i < agents.Count; i++)
            {
                NavigationAgent2D agent = agents[i];
                if (agent == null || !agent.isActiveAndEnabled)
                {
                    continue;
                }

                bool isSelected = IsAgentSelected(agent);
                if (onlySelected && !isSelected)
                {
                    continue;
                }

                DrawAgent(agent, sceneView, isSelected);
            }

            Handles.color = previousColor;
        }

        /// <summary>
        /// Draws runtime path, destination, active traversal segment, and attachment normal for a single agent.
        /// </summary>
        /// <param name="agent">Target <see cref="NavigationAgent2D"/> instance.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for distance culling.</param>
        /// <param name="isSelected"><c>true</c> if the agent is selected in the editor.</param>
        public static void DrawAgent(NavigationAgent2D agent, SceneView sceneView, bool isSelected)
        {
            if (agent == null || sceneView == null)
            {
                return;
            }

            float planeZ = agent.transform.position.z;
            Vector2 agentPosition = new Vector2(agent.transform.position.x, agent.transform.position.y);
            Vector2 gravity = ResolveAgentGravity(agent);
            Vector2 antiGravity = -gravity.normalized;
            float lineWidth = isSelected
                ? SurfaceDebugPalette.RuntimePathWidthSelected
                : SurfaceDebugPalette.RuntimePathWidthUnselected;

            if (agent.HasPath)
            {
                DrawPathWaypoints(agent.CurrentPath, antiGravity, planeZ, lineWidth, isSelected);
                DrawDestinationMarker(agent.Destination, antiGravity, planeZ, lineWidth, isSelected);
            }

            ActiveTraversalInfo traversal = agent.CurrentTraversal;
            if (traversal.IsActive)
            {
                DrawActiveTraversal(traversal, antiGravity, planeZ, lineWidth, isSelected);
            }

            Vector2 attachmentNormal = ResolveAttachmentNormal(agent, traversal);
            DrawAttachmentNormal(agentPosition, attachmentNormal, planeZ, lineWidth, isSelected);

            if (SurfaceDebugSettings.ShowSpanIds)
            {
                Vector2 labelPos = agentPosition + (antiGravity * SurfaceDebugPalette.RuntimeLabelOffsetY);
                if (SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(
                    sceneView.camera,
                    labelPos,
                    planeZ,
                    SurfaceDebugSettings.MaxLabelDistance))
                {
                    string statusLabel = GetCachedStatusLabel(agent, traversal);
                    Handles.Label(
                        ToWorld3D(labelPos, planeZ),
                        statusLabel,
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }
        }

        private static void DrawPathWaypoints(
            NavigationPathBuffer2D pathBuffer,
            Vector2 antiGravity,
            float planeZ,
            float lineWidth,
            bool isSelected)
        {
            if (pathBuffer == null || pathBuffer.WaypointCount < 2)
            {
                return;
            }

            Color pathColor = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.RuntimePathColor,
                isSelected);

            int count = pathBuffer.WaypointCount;
            for (int i = 0; i < count - 1; i++)
            {
                PathWaypoint from = pathBuffer.GetWaypoint(i);
                PathWaypoint to = pathBuffer.GetWaypoint(i + 1);

                if (to.IncomingTraversal == TraversalKind.Walk || to.IncomingTraversal == TraversalKind.Step)
                {
                    Handles.color = pathColor;
                    DrawLineSegment(
                        ToWorld3D(from.Position, planeZ),
                        ToWorld3D(to.Position, planeZ),
                        lineWidth);
                }
                else
                {
                    SurfaceLinkGizmoRenderer.DrawLinkTrajectory(
                        from.Position,
                        to.Position,
                        to.IncomingTraversal,
                        isBidirectional: false,
                        isEnabled: true,
                        antiGravity: antiGravity,
                        planeZ: planeZ,
                        isSelected: isSelected);
                }

                Handles.color = pathColor;
                DrawDiamond(
                    to.Position,
                    SurfaceDebugPalette.RuntimeWaypointRadius,
                    lineWidth * 0.7f,
                    planeZ);
            }
        }

        private static void DrawDestinationMarker(
            Vector2 destination,
            Vector2 antiGravity,
            float planeZ,
            float lineWidth,
            bool isSelected)
        {
            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.RuntimeDestinationColor,
                isSelected);

            float radius = SurfaceDebugPalette.RuntimeDestinationRadius;
            DrawDiamond(destination, radius, lineWidth, planeZ);
            DrawDiamond(destination, radius * 0.55f, lineWidth * 0.8f, planeZ);

            Vector2 flagTop = destination + (antiGravity * (radius * 2.2f));
            DrawLineSegment(ToWorld3D(destination, planeZ), ToWorld3D(flagTop, planeZ), lineWidth * 0.85f);
        }

        private static void DrawActiveTraversal(
            in ActiveTraversalInfo traversal,
            Vector2 antiGravity,
            float planeZ,
            float lineWidth,
            bool isSelected)
        {
            TraversalSegment segment = traversal.Segment;
            if (Vector2.Distance(segment.StartPosition, segment.EndPosition) <= MinSegmentLength)
            {
                return;
            }

            if (segment.Kind != TraversalKind.Walk && segment.Kind != TraversalKind.Step)
            {
                SurfaceLinkGizmoRenderer.DrawLinkTrajectory(
                    segment.StartPosition,
                    segment.EndPosition,
                    segment.Kind,
                    isBidirectional: false,
                    isEnabled: true,
                    antiGravity: antiGravity,
                    planeZ: planeZ,
                    isSelected: true);
            }

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.RuntimeActiveTraversalColor,
                isSelected);
            DrawLineSegment(
                ToWorld3D(segment.StartPosition, planeZ),
                ToWorld3D(segment.EndPosition, planeZ),
                lineWidth * 1.25f);
        }

        private static void DrawAttachmentNormal(
            Vector2 origin,
            Vector2 normal,
            float planeZ,
            float lineWidth,
            bool isSelected)
        {
            if (normal.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return;
            }

            Vector2 unitNormal = normal.normalized;
            Vector2 perp = new Vector2(-unitNormal.y, unitNormal.x);
            Vector2 tip = origin + (unitNormal * SurfaceDebugPalette.RuntimeNormalLength);

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.RuntimeNormalColor,
                isSelected);
            DrawLineSegment(ToWorld3D(origin, planeZ), ToWorld3D(tip, planeZ), lineWidth * 0.85f);

            Vector2 wingBase = tip - (unitNormal * NormalArrowHeadLength);
            ChevronBuffer[0] = ToWorld3D(wingBase + (perp * NormalArrowHeadHalfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(wingBase - (perp * NormalArrowHeadHalfWidth), planeZ);
            Handles.DrawAAPolyLine(lineWidth * 0.85f, ChevronBuffer);
        }

        private static Vector2 ResolveAttachmentNormal(
            NavigationAgent2D agent,
            in ActiveTraversalInfo traversal)
        {
            if (traversal.IsActive
                && traversal.Segment.StartNormal.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return traversal.Segment.StartNormal;
            }

            if (agent.HasPath && agent.CurrentPath.WaypointCount > 0)
            {
                Vector2 normal = agent.CurrentPath.GetWaypoint(0).OutwardNormal;
                if (normal.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared)
                {
                    return normal;
                }
            }

            Vector3 up = agent.transform.up;
            Vector2 up2D = new Vector2(up.x, up.y);
            return up2D.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? up2D.normalized
                : Vector2.up;
        }

        private static Vector2 ResolveAgentGravity(NavigationAgent2D agent)
        {
            if (agent.HasPath && agent.CurrentPath.Surface != null)
            {
                return agent.CurrentPath.Surface.EffectiveGravityDirection;
            }

            Vector2 physicsGravity = Physics2D.gravity;
            return physicsGravity.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? physicsGravity
                : SurfaceOrientationMath.DefaultGravityDirection;
        }

        private static string GetCachedStatusLabel(NavigationAgent2D agent, in ActiveTraversalInfo traversal)
        {
            if (agent.IsStopped)
            {
                return "Stopped";
            }

            if (traversal.IsActive)
            {
                switch (traversal.Segment.Kind)
                {
                    case TraversalKind.Jump:
                        return "Jump";
                    case TraversalKind.Drop:
                        return "Drop";
                    case TraversalKind.Climb:
                        return "Climb";
                    case TraversalKind.Ladder:
                        return "Ladder";
                    case TraversalKind.Teleport:
                        return "Teleport";
                    default:
                        return "Traversal";
                }
            }

            switch (agent.PathStatus)
            {
                case PathStatus.Complete:
                    return "Moving";
                case PathStatus.Partial:
                    return "Partial";
                case PathStatus.Unreachable:
                    return "Unreachable";
                case PathStatus.InvalidStart:
                    return "InvalidStart";
                case PathStatus.InvalidGoal:
                    return "InvalidGoal";
                default:
                    return "Idle";
            }
        }

        private static bool IsAgentSelected(NavigationAgent2D agent)
        {
            Transform[] selectedTransforms = Selection.transforms;
            if (selectedTransforms == null || selectedTransforms.Length == 0)
            {
                return false;
            }

            Transform agentTransform = agent.transform;
            for (int i = 0; i < selectedTransforms.Length; i++)
            {
                Transform selected = selectedTransforms[i];
                if (selected == agentTransform || selected.IsChildOf(agentTransform))
                {
                    return true;
                }
            }

            return false;
        }

        private static void DrawDiamond(Vector2 center, float radius, float width, float planeZ)
        {
            DiamondBuffer[0] = ToWorld3D(center + new Vector2(0f, radius), planeZ);
            DiamondBuffer[1] = ToWorld3D(center + new Vector2(radius, 0f), planeZ);
            DiamondBuffer[2] = ToWorld3D(center + new Vector2(0f, -radius), planeZ);
            DiamondBuffer[3] = ToWorld3D(center + new Vector2(-radius, 0f), planeZ);
            DiamondBuffer[4] = DiamondBuffer[0];
            Handles.DrawAAPolyLine(width, DiamondBuffer);
        }

        private static void DrawLineSegment(Vector3 start, Vector3 end, float width)
        {
            SegmentBuffer[0] = start;
            SegmentBuffer[1] = end;
            Handles.DrawAAPolyLine(width, SegmentBuffer);
        }

        private static Vector3 ToWorld3D(Vector2 point, float planeZ)
        {
            return new Vector3(point.x, point.y, planeZ);
        }
    }
}
