// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Schema version constants shared across the isolated dev-only MediaProduction runtime layer.

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Version constants for the Unity-to-Node capture JSON contracts (see <c>docs/media-pipeline/Decisions.md</c>).
    /// </summary>
    public static class CaptureSchemaConstants
    {
        /// <summary>
        /// Current JSON contract schema version shared with <c>MediaProduction/</c>.
        /// </summary>
        public const int SchemaVersion = 1;

        /// <summary>
        /// Default target capture framerate for Unity Recorder game view clips.
        /// </summary>
        public const int DefaultCaptureFps = 60;

        /// <summary>
        /// Default horizontal capture resolution in pixels.
        /// </summary>
        public const int DefaultCaptureWidth = 1920;

        /// <summary>
        /// Default vertical capture resolution in pixels.
        /// </summary>
        public const int DefaultCaptureHeight = 1080;
    }
}
