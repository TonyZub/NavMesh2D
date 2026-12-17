// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Stores a single scene diagnostic entry displayed in the Navigation2DWindow Diagnostics tab.

using UnityEngine;
using UnityEditor;

namespace PlatformNavigation2D.Editor.Windows
{
    /// <summary>
    /// Immutable diagnostic item shown in the <see cref="Navigation2DWindow"/> Diagnostics tab
    /// with optional target object selection and Scene View focus coordinates.
    /// </summary>
    internal readonly struct NavigationWindowDiagnosticEntry
    {
        public MessageType Severity { get; }

        public string Category { get; }

        public string Message { get; }

        public Object ContextObject { get; }

        public bool HasWorldPosition { get; }

        public Vector2 WorldPosition { get; }

        public float PlaneZ { get; }

        public string FormattedLabel { get; }

        public NavigationWindowDiagnosticEntry(
            MessageType severity,
            string category,
            string message,
            Object contextObject,
            bool hasWorldPosition,
            Vector2 worldPosition,
            float planeZ)
        {
            Severity = severity;
            Category = category ?? string.Empty;
            Message = message ?? string.Empty;
            ContextObject = contextObject;
            HasWorldPosition = hasWorldPosition;
            WorldPosition = worldPosition;
            PlaneZ = planeZ;
            FormattedLabel = "[" + severity + "] " + Category + ": " + Message;
        }
    }
}
