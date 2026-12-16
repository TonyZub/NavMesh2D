// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a structured diagnostic message emitted during geometry processing.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Read-only diagnostic record produced by <see cref="ContourNormalizer"/> and geometry extractors.
    /// </summary>
    public readonly struct GeometryDiagnostic : IEquatable<GeometryDiagnostic>
    {
        /// <summary>
        /// Machine-readable diagnostic code.
        /// </summary>
        public GeometryDiagnosticCode Code { get; }

        /// <summary>
        /// Severity level of the diagnostic.
        /// </summary>
        public GeometryDiagnosticSeverity Severity { get; }

        /// <summary>
        /// Identifier of the source collider or contour that triggered this diagnostic.
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Representative 2D position in target graph space for editor gizmo highlighting.
        /// </summary>
        public Vector2 Position { get; }

        /// <summary>
        /// Human-readable diagnostic description for editor inspectors and validation reports.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// Initializes a new <see cref="GeometryDiagnostic"/>.
        /// </summary>
        /// <param name="code">Diagnostic classification code.</param>
        /// <param name="severity">Diagnostic severity level.</param>
        /// <param name="sourceId">Identifier of the originating geometry source.</param>
        /// <param name="position">Representative position in target graph space.</param>
        /// <param name="message">Short human-readable explanation.</param>
        public GeometryDiagnostic(
            GeometryDiagnosticCode code,
            GeometryDiagnosticSeverity severity,
            int sourceId,
            Vector2 position,
            string message)
        {
            Code = code;
            Severity = severity;
            SourceId = sourceId;
            Position = position;
            Message = message ?? string.Empty;
        }

        /// <inheritdoc />
        public bool Equals(GeometryDiagnostic other)
        {
            return Code == other.Code
                && Severity == other.Severity
                && SourceId == other.SourceId
                && Position.Equals(other.Position)
                && string.Equals(Message, other.Message, StringComparison.Ordinal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GeometryDiagnostic other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Code, Severity, SourceId, Position, Message);
        }
    }
}
