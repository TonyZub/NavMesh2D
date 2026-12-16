// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines severity levels for geometry extraction and normalization diagnostics.

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Severity level of a <see cref="GeometryDiagnostic"/> entry.
    /// </summary>
    public enum GeometryDiagnosticSeverity : byte
    {
        /// <summary>
        /// Informational notice that does not prevent span generation.
        /// </summary>
        Info = 0,

        /// <summary>
        /// Recoverable geometry issue such as a skipped degenerate contour or self-intersection.
        /// </summary>
        Warning = 1,

        /// <summary>
        /// Invalid geometry input (for example non-finite coordinates or singular transform).
        /// </summary>
        Error = 2
    }
}
