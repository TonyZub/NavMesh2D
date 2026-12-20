// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: JsonUtility-compatible Schema v1 DTOs matching MediaProduction/config/schemas/*.schema.json.

using System;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Root Schema v1 capture demo configuration matching <c>capture-demo.schema.json</c>.
    /// </summary>
    [Serializable]
    public sealed class CaptureDemoConfigDto
    {
        /// <summary>Schema contract version (must equal 1).</summary>
        public int schemaVersion = CaptureSchemaConstants.SchemaVersion;

        /// <summary>Unique lowercase demo identifier (e.g. <c>crawler</c>, <c>dynamic-door</c>).</summary>
        public string id = string.Empty;

        /// <summary>Unity project-relative scene asset path.</summary>
        public string sceneAsset = string.Empty;

        /// <summary>Capture source kind (unity-gameview, unity-editor-capture, or manual-import).</summary>
        public string source = "unity-gameview";

        /// <summary>Deterministic seed applied before warmup.</summary>
        public int seed = 42;

        /// <summary>Video/frame recording settings.</summary>
        public CaptureSettingsDto capture = new CaptureSettingsDto();

        /// <summary>Initial camera framing settings.</summary>
        public CaptureCameraDto camera = new CaptureCameraDto();

        /// <summary>Ordered frame-timed director actions.</summary>
        public CaptureActionDto[] actions = Array.Empty<CaptureActionDto>();

        /// <summary>Required and optional event expectations validated after capture.</summary>
        public CaptureExpectationDto[] expectations = Array.Empty<CaptureExpectationDto>();

        /// <summary>Optional event-aligned screenshot definitions.</summary>
        public CaptureScreenshotDto[] screenshots = Array.Empty<CaptureScreenshotDto>();
    }

    /// <summary>
    /// Resolution, frame rate, and duration parameters for a capture demo.
    /// </summary>
    [Serializable]
    public sealed class CaptureSettingsDto
    {
        /// <summary>Output width in pixels.</summary>
        public int width = CaptureSchemaConstants.DefaultCaptureWidth;

        /// <summary>Output height in pixels.</summary>
        public int height = CaptureSchemaConstants.DefaultCaptureHeight;

        /// <summary>Constant capture frame rate (30 or 60).</summary>
        public int fps = CaptureSchemaConstants.DefaultCaptureFps;

        /// <summary>Exact recorded frame count after warmup.</summary>
        public int frames = 540;

        /// <summary>Warmup frames simulated before <c>captureFrame == 0</c>.</summary>
        public int warmupFrames = 20;

        /// <summary>Whether audio capture is enabled (false for v1 silent clips).</summary>
        public bool audio;

        /// <summary>Output format (<c>mp4</c> or <c>png-sequence</c>).</summary>
        public string format = "mp4";
    }

    /// <summary>
    /// Camera framing configuration applied by <see cref="ShowcaseCameraRig"/>.
    /// </summary>
    [Serializable]
    public sealed class CaptureCameraDto
    {
        /// <summary>Camera binding identifier (default <c>main-camera</c>).</summary>
        public string binding = "main-camera";

        /// <summary>Framing mode (<c>fixed</c>, <c>follow</c>, or <c>fullArena</c>).</summary>
        public string mode = "fixed";

        /// <summary>World-space camera X coordinate for <c>fixed</c> mode.</summary>
        public float posX;

        /// <summary>World-space camera Y coordinate for <c>fixed</c> mode.</summary>
        public float posY = 0.4f;

        /// <summary>Orthographic camera half-height in world units.</summary>
        public float orthographicSize = 8.4f;

        /// <summary>Whether to disable <c>SampleShowcaseCamera2D</c> during capture.</summary>
        public bool disableSampleCamera = true;
    }

    /// <summary>
    /// Single whitelisted frame-timed director command matching <c>capture-demo.schema.json</c>.
    /// </summary>
    [Serializable]
    public sealed class CaptureActionDto
    {
        /// <summary>0-based <c>captureFrame</c> at which to execute this command.</summary>
        public int atFrame;

        /// <summary>Whitelisted action type name.</summary>
        public string type = string.Empty;

        /// <summary>Actor binding id (e.g. <c>crawler</c>, <c>ground-walker</c>, <c>*</c>).</summary>
        public string actor = string.Empty;

        /// <summary>Target object or waypoint binding id.</summary>
        public string target = string.Empty;

        /// <summary>When <c>true</c>, <see cref="posX"/>/<see cref="posY"/> override <see cref="target"/>.</summary>
        public bool hasPosition;

        /// <summary>World-space X coordinate for destination or camera pose.</summary>
        public float posX;

        /// <summary>World-space Y coordinate for destination or camera pose.</summary>
        public float posY;

        /// <summary>When <c>true</c>, disables <c>SampleNpcBrain2D</c> before setting destination.</summary>
        public bool disableNpcBrain = true;

        /// <summary>Link enabled flag for <c>setLinkEnabled</c>.</summary>
        public bool enabled = true;

        /// <summary>Blocking state for <c>setObstacleBlocking</c>.</summary>
        public bool blocking;

        /// <summary>Camera mode string for <c>setCameraPose</c>.</summary>
        public string cameraMode = "fixed";

        /// <summary>Camera orthographic size for <c>setCameraPose</c>.</summary>
        public float orthographicSize = 8.4f;

        /// <summary>Smooth interpolation toggle for <c>setCameraPose</c>.</summary>
        public bool smooth;

        /// <summary>NPC brain mode (<c>Patrol</c>, <c>ChasePlayer</c>, <c>MoveToBeacon</c>).</summary>
        public string npcMode = "Patrol";

        /// <summary>Visibility flag for <c>setPathVisualizerVisible</c>.</summary>
        public bool visible = true;

        /// <summary>Dock identifier (<c>dockA</c> or <c>dockB</c>) for <c>snapMovingPlatform</c>.</summary>
        public string dock = "dockA";

        /// <summary>Optional moving platform speed override (&gt; 0 applies).</summary>
        public float moveSpeed;

        /// <summary>Optional moving platform dwell duration override (&gt;= 0).</summary>
        public float dockDwellSeconds = -1f;
    }

    /// <summary>
    /// Required or optional event assertion checked against recorded capture events.
    /// </summary>
    [Serializable]
    public sealed class CaptureExpectationDto
    {
        /// <summary>Unique expectation id.</summary>
        public string id = string.Empty;

        /// <summary>Expected event name (e.g. <c>wall-contact</c>, <c>path-invalidated</c>).</summary>
        public string eventName = string.Empty;

        /// <summary>Optional actor filter (empty matches any actor).</summary>
        public string actor = string.Empty;

        /// <summary>Inclusive minimum <c>captureFrame</c>.</summary>
        public int afterFrame;

        /// <summary>Exclusive upper bound <c>captureFrame</c>.</summary>
        public int beforeFrame = 540;

        /// <summary>When <c>true</c>, missing event fails the capture result.</summary>
        public bool required = true;
    }

    /// <summary>
    /// Event-aligned screenshot request stored inside a demo config.
    /// </summary>
    [Serializable]
    public sealed class CaptureScreenshotDto
    {
        /// <summary>Screenshot identifier.</summary>
        public string id = string.Empty;

        /// <summary>Event name trigger (or empty when <see cref="atFrame"/> &gt;= 0).</summary>
        public string eventName = string.Empty;

        /// <summary>Explicit <c>captureFrame</c> (-1 uses <see cref="eventName"/>).</summary>
        public int atFrame = -1;

        /// <summary>Frame offset added to the trigger event frame.</summary>
        public int offsetFrames;

        /// <summary>Relative POSIX output path.</summary>
        public string filename = string.Empty;
    }

    /// <summary>
    /// Schema v1 events sidecar matching <c>capture-events.schema.json</c> (<c>additionalProperties: false</c>).
    /// </summary>
    [Serializable]
    public sealed class CaptureEventsSidecarDto
    {
        /// <summary>Schema version (1).</summary>
        public int schemaVersion = CaptureSchemaConstants.SchemaVersion;

        /// <summary>Run identifier (e.g. <c>launch-001</c>).</summary>
        public string runId = string.Empty;

        /// <summary>Demo identifier (e.g. <c>crawler</c>).</summary>
        public string demoId = string.Empty;

        /// <summary>Unity project-relative scene path.</summary>
        public string sceneAsset = string.Empty;

        /// <summary>Recorded frame rate.</summary>
        public float fps = CaptureSchemaConstants.DefaultCaptureFps;

        /// <summary>Warmup frames simulated before frame 0.</summary>
        public int warmupFrames;

        /// <summary>Total frames recorded.</summary>
        public int recordedFrames;

        /// <summary>Chronological event list.</summary>
        public CaptureEventEntryDto[] events = Array.Empty<CaptureEventEntryDto>();
    }

    /// <summary>
    /// Single captured runtime event matching <c>capture-events.schema.json</c>.
    /// </summary>
    [Serializable]
    public sealed class CaptureEventEntryDto
    {
        /// <summary>1-based monotonic sequence number.</summary>
        public int seq;

        /// <summary>Standardized event type name.</summary>
        public string @event = string.Empty;

        /// <summary>0-based <c>captureFrame</c> index after warmup.</summary>
        public int captureFrame;

        /// <summary>Elapsed simulation time in seconds since <c>captureFrame == 0</c>.</summary>
        public float simulationTime;

        /// <summary>Actor binding id associated with the event.</summary>
        public string actor = string.Empty;

        /// <summary>Actor or object world X coordinate.</summary>
        public float posX;

        /// <summary>Actor or object world Y coordinate.</summary>
        public float posY;

        /// <summary>Support surface normal X (for contact events).</summary>
        public float normalX;

        /// <summary>Support surface normal Y (for contact events).</summary>
        public float normalY;

        /// <summary>Event status or classification string.</summary>
        public string status = string.Empty;

        /// <summary>Compact numeric detail string.</summary>
        public string detail = string.Empty;
    }

    /// <summary>
    /// Schema v1 capture result matching <c>capture-result.schema.json</c> (<c>additionalProperties: false</c>).
    /// </summary>
    [Serializable]
    public sealed class CaptureResultDto
    {
        /// <summary>Schema version (1).</summary>
        public int schemaVersion = CaptureSchemaConstants.SchemaVersion;

        /// <summary>Run identifier.</summary>
        public string runId = string.Empty;

        /// <summary>Demo identifier.</summary>
        public string demoId = string.Empty;

        /// <summary>Outcome (<c>pass</c>, <c>failed</c>, or <c>cancelled</c>).</summary>
        public string status = "pass";

        /// <summary>Capture source kind.</summary>
        public string source = "unity-gameview";

        /// <summary>ISO-8601 UTC start timestamp.</summary>
        public string startedAtUtc = string.Empty;

        /// <summary>ISO-8601 UTC completion timestamp.</summary>
        public string finishedAtUtc = string.Empty;

        /// <summary>Unity Editor version string.</summary>
        public string unityVersion = string.Empty;

        /// <summary>Unity Recorder package version string.</summary>
        public string recorderVersion = "5.1.8";

        /// <summary>Unity project-relative scene path.</summary>
        public string sceneAsset = string.Empty;

        /// <summary>Git HEAD commit hash.</summary>
        public string gitCommit = string.Empty;

        /// <summary>Relative POSIX path to output MP4 or PNG.</summary>
        public string outputPath = string.Empty;

        /// <summary>Relative POSIX path to events JSON sidecar.</summary>
        public string eventsPath = string.Empty;

        /// <summary>Output width in pixels.</summary>
        public int width;

        /// <summary>Output height in pixels.</summary>
        public int height;

        /// <summary>Output frame rate.</summary>
        public float fps;

        /// <summary>Warmup frames simulated.</summary>
        public int warmupFrames;

        /// <summary>Exact recorded frame count.</summary>
        public int recordedFrames;

        /// <summary>Unity console error count observed during capture.</summary>
        public int consoleErrorsCount;

        /// <summary>Captured screenshot records.</summary>
        public CaptureScreenshotResultDto[] screenshots = Array.Empty<CaptureScreenshotResultDto>();

        /// <summary>Evaluated expectation records.</summary>
        public CaptureExpectationResultDto[] expectations = Array.Empty<CaptureExpectationResultDto>();

        /// <summary>Failure message (empty on pass).</summary>
        public string errorMessage = string.Empty;
    }

    /// <summary>
    /// Saved screenshot entry inside <see cref="CaptureResultDto"/>.
    /// </summary>
    [Serializable]
    public sealed class CaptureScreenshotResultDto
    {
        /// <summary>Screenshot identifier.</summary>
        public string id = string.Empty;

        /// <summary>Relative POSIX path to PNG.</summary>
        public string path = string.Empty;

        /// <summary>0-based <c>captureFrame</c> index.</summary>
        public int captureFrame;

        /// <summary>PNG width in pixels.</summary>
        public int width;

        /// <summary>PNG height in pixels.</summary>
        public int height;
    }

    /// <summary>
    /// Evaluated expectation entry inside <see cref="CaptureResultDto"/>.
    /// </summary>
    [Serializable]
    public sealed class CaptureExpectationResultDto
    {
        /// <summary>Expectation identifier.</summary>
        public string id = string.Empty;

        /// <summary>Expected event name.</summary>
        public string @event = string.Empty;

        /// <summary>Whether expectation passed.</summary>
        public bool passed;

        /// <summary>First matching <c>captureFrame</c> or <c>-1</c> when unmet.</summary>
        public int actualFrame = -1;

        /// <summary>Diagnostic message (empty when passed).</summary>
        public string message = string.Empty;
    }

    /// <summary>
    /// Run-level handover manifest written to <c>NavMesh2D/Recordings/&lt;runId&gt;/capture-summary.json</c>.
    /// </summary>
    [Serializable]
    public sealed class CaptureSummaryDto
    {
        /// <summary>Schema version (1).</summary>
        public int schemaVersion = CaptureSchemaConstants.SchemaVersion;

        /// <summary>Run identifier (e.g. <c>launch-001</c>).</summary>
        public string runId = string.Empty;

        /// <summary>ISO-8601 UTC generation timestamp.</summary>
        public string generatedAtUtc = string.Empty;

        /// <summary>Unity Editor version string.</summary>
        public string unityVersion = string.Empty;

        /// <summary>Unity Recorder version string.</summary>
        public string recorderVersion = "5.1.8";

        /// <summary>Git HEAD commit hash.</summary>
        public string gitCommit = string.Empty;

        /// <summary>Recorded video clip entries.</summary>
        public CaptureSummaryClipDto[] clips = Array.Empty<CaptureSummaryClipDto>();

        /// <summary>Recorded diagnostic PNG entries.</summary>
        public CaptureSummaryPngDto[] pngs = Array.Empty<CaptureSummaryPngDto>();
    }

    /// <summary>
    /// Recorded MP4 clip summary entry inside <see cref="CaptureSummaryDto"/>.
    /// </summary>
    [Serializable]
    public sealed class CaptureSummaryClipDto
    {
        /// <summary>Demo identifier.</summary>
        public string demoId = string.Empty;

        /// <summary>Relative POSIX path to MP4 file.</summary>
        public string path = string.Empty;

        /// <summary>Relative POSIX path to events sidecar JSON.</summary>
        public string eventsPath = string.Empty;

        /// <summary>Relative POSIX path to capture result JSON.</summary>
        public string resultPath = string.Empty;

        /// <summary>Capture source kind.</summary>
        public string source = "unity-gameview";

        /// <summary>Lowercase hex SHA-256 hash of the MP4 file.</summary>
        public string sha256 = string.Empty;

        /// <summary>File size in bytes.</summary>
        public long bytes;

        /// <summary>Video width in pixels.</summary>
        public int width;

        /// <summary>Video height in pixels.</summary>
        public int height;

        /// <summary>Video frame rate.</summary>
        public float fps;

        /// <summary>Recorded frame count.</summary>
        public int frameCount;

        /// <summary>Capture outcome (<c>pass</c> or <c>failed</c>).</summary>
        public string status = "pass";
    }

    /// <summary>
    /// Diagnostic PNG summary entry inside <see cref="CaptureSummaryDto"/>.
    /// </summary>
    [Serializable]
    public sealed class CaptureSummaryPngDto
    {
        /// <summary>Logical screenshot id (e.g. <c>geometry</c>, <c>editor-graph</c>).</summary>
        public string id = string.Empty;

        /// <summary>Relative POSIX path to PNG file.</summary>
        public string path = string.Empty;

        /// <summary>Capture source kind (<c>unity-editor-capture</c>).</summary>
        public string source = "unity-editor-capture";

        /// <summary>Diagnostic mode name (Geometry, Walkability, Clearance, or Graph).</summary>
        public string displayMode = string.Empty;

        /// <summary>Lowercase hex SHA-256 hash of the PNG file.</summary>
        public string sha256 = string.Empty;

        /// <summary>File size in bytes.</summary>
        public long bytes;

        /// <summary>Image width in pixels.</summary>
        public int width;

        /// <summary>Image height in pixels.</summary>
        public int height;
    }
}
