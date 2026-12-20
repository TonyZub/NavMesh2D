// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Sequential Unity Recorder batch runner producing launch-001 60 FPS MP4 clips, sidecars, and PNGs.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.MediaProduction.Runtime;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Editor
{
    /// <summary>
    /// Domain-reload-safe sequential capture queue runner for <c>launch-001</c> and custom capture jobs.
    /// Drives <see cref="ShowcaseDirector"/> + <see cref="RecorderController"/> across multiple scenes,
    /// writes Schema v1 <c>events/*.events.json</c> and <c>results/*.result.json</c> atomically,
    /// captures offscreen Variant A diagnostic PNGs, and emits <c>capture-summary.json</c>.
    /// </summary>
    [InitializeOnLoad]
    public static class MediaCaptureBatchRunner
    {
        private const string PrefPrefix = "PlatformNavigation2D.MediaProduction.BatchRunner.";
        private const string KeyActive = PrefPrefix + "Active";
        private const string KeyQueuePath = PrefPrefix + "QueuePath";
        private const string KeyCurrentIndex = PrefPrefix + "CurrentIndex";
        private const string KeyReturnScene = PrefPrefix + "ReturnScene";
        private const string KeyStatus = PrefPrefix + "Status";
        private const string KeyLastSummaryPath = PrefPrefix + "LastSummaryPath";

        private const string InteractiveShowcaseScene =
            "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";

        [Serializable]
        private sealed class BatchQueueState
        {
            public string runId = "launch-001";
            public string outputRoot = string.Empty;
            public string gitCommit = "0000000";
            public bool hideShowcaseHud = true;
            public CaptureDemoConfigDto[] jobs = Array.Empty<CaptureDemoConfigDto>();
            public List<CaptureSummaryClipDto> completedClips = new List<CaptureSummaryClipDto>();
            public List<CaptureSummaryPngDto> completedPngs = new List<CaptureSummaryPngDto>();
        }

        private static BatchQueueState _activeQueue;
        private static CaptureDemoConfigDto _activeJob;
        private static ShowcaseDirector _activeDirector;
        private static RecorderController _controller;
        private static RecorderControllerSettings _controllerSettings;
        private static MovieRecorderSettings _movieSettings;
        private static string _activeJobStartedUtc;
        private static bool _recorderStarted;
        private static bool _waitingForExit;
        private static double _nextLaunchAllowedTime;
        private static int _jobConsoleErrors;

        static MediaCaptureBatchRunner()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            EditorApplication.update += HandleEditorUpdate;
        }

        /// <summary>True while a capture batch queue is actively executing.</summary>
        public static bool IsBusy => SessionState.GetBool(KeyActive, false);

        /// <summary>Human-readable status of the current or most recent capture batch.</summary>
        public static string Status => SessionState.GetString(KeyStatus, "idle");

        /// <summary>Absolute path to the most recently written <c>capture-summary.json</c>.</summary>
        public static string LastSummaryPath => SessionState.GetString(KeyLastSummaryPath, string.Empty);

        /// <summary>
        /// Menu entry launching the full <c>launch-001</c> capture queue (8 MP4 clips + 4 diagnostic PNGs).
        /// </summary>
        [MenuItem("Tools/Platform Navigation 2D/Media Production/Run Launch-001 Capture Queue")]
        public static void RunLaunch001Menu()
        {
            StartLaunch001CaptureQueue("launch-001");
        }

        /// <summary>
        /// Captures all Variant A offscreen <c>1920x1080</c> diagnostic PNGs for <paramref name="runId"/>
        /// and starts the sequential 8-clip 60 FPS Unity Recorder queue into
        /// <c>NavMesh2D/Recordings/&lt;runId&gt;/</c>.
        /// </summary>
        /// <param name="runId">Run identifier (e.g. <c>launch-001</c>).</param>
        /// <param name="onlyDemoId">Optional single demo id filter (empty runs all 8 clips).</param>
        public static void StartLaunch001CaptureQueue(string runId = "launch-001", string onlyDemoId = "")
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Cannot start capture batch while already in Play Mode.");
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputRoot = Path.Combine(projectRoot, "Recordings", runId);
            Directory.CreateDirectory(outputRoot);
            Directory.CreateDirectory(Path.Combine(outputRoot, "captures"));
            Directory.CreateDirectory(Path.Combine(outputRoot, "events"));
            Directory.CreateDirectory(Path.Combine(outputRoot, "results"));
            Directory.CreateDirectory(Path.Combine(outputRoot, "png"));

            string returnScene = EditorSceneManager.GetActiveScene().path;
            SessionState.SetString(KeyReturnScene, returnScene ?? string.Empty);

            string gitCommit = ResolveGitCommitHash();
            List<CaptureSummaryPngDto> pngEntries = CaptureAllDiagnosticPngs(outputRoot);

            CaptureDemoConfigDto[] allJobs = BuildLaunch001DemoConfigs();
            if (!string.IsNullOrEmpty(onlyDemoId))
            {
                List<CaptureDemoConfigDto> filtered = new List<CaptureDemoConfigDto>(1);
                for (int i = 0; i < allJobs.Length; i++)
                {
                    if (string.Equals(allJobs[i].id, onlyDemoId, StringComparison.OrdinalIgnoreCase))
                    {
                        filtered.Add(allJobs[i]);
                    }
                }

                allJobs = filtered.ToArray();
            }

            BatchQueueState queue = new BatchQueueState
            {
                runId = runId,
                outputRoot = outputRoot,
                gitCommit = gitCommit,
                hideShowcaseHud = true,
                jobs = allJobs,
                completedClips = new List<CaptureSummaryClipDto>(),
                completedPngs = pngEntries
            };

            string queuePath = Path.Combine(outputRoot, "_queue.json");
            WriteAllTextAtomic(queuePath, JsonUtility.ToJson(queue, true));

            SessionState.SetString(KeyQueuePath, queuePath);
            SessionState.SetInt(KeyCurrentIndex, 0);
            SessionState.SetString(KeyStatus, "starting_queue (" + allJobs.Length + " jobs)");
            SessionState.SetBool(KeyActive, true);

            LaunchNextJobFromEditMode();
        }

        /// <summary>
        /// Builds the 8 standardized Schema v1 demo configs for the <c>launch-001</c> production run.
        /// All framing keeps core mechanics above the bottom 18% Remotion subtitle band.
        /// </summary>
        public static CaptureDemoConfigDto[] BuildLaunch001DemoConfigs()
        {
            return new CaptureDemoConfigDto[]
            {
                BuildHookConfig(),
                BuildGeometryConfig(),
                BuildProfilesConfig(),
                BuildCrawlerConfig(),
                BuildTraversalConfig(),
                BuildDynamicDoorConfig(),
                BuildMovingPlatformConfig(),
                BuildScalingConfig()
            };
        }

        private static List<CaptureSummaryPngDto> CaptureAllDiagnosticPngs(string outputRoot)
        {
            EditorSceneManager.OpenScene(InteractiveShowcaseScene, OpenSceneMode.Single);

            NavigationAgentType2D walker = AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(
                "Assets/Samples/PlatformNavigation2D/Settings/Showcase_Agent_GroundWalker.asset");
            NavigationAgentType2D brute = AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(
                "Assets/Samples/PlatformNavigation2D/Settings/Showcase_Agent_HeavyBrute.asset");

            Vector2 wideCenter = new Vector2(0.0f, 0.2f);
            const float wideOrtho = 8.4f;

            List<CaptureSummaryPngDto> pngs = new List<CaptureSummaryPngDto>(4);
            pngs.Add(CaptureSinglePng(
                outputRoot, "geometry", "png/geometry.png",
                SurfaceDebugDisplayMode.Geometry, walker, wideCenter, wideOrtho));
            pngs.Add(CaptureSinglePng(
                outputRoot, "editor-walkability", "png/editor-walkability.png",
                SurfaceDebugDisplayMode.Walkability, walker, wideCenter, wideOrtho));
            pngs.Add(CaptureSinglePng(
                outputRoot, "editor-clearance", "png/editor-clearance.png",
                SurfaceDebugDisplayMode.Clearance, brute, new Vector2(-1.2f, -1.2f), 5.2f));
            pngs.Add(CaptureSinglePng(
                outputRoot, "editor-graph", "png/editor-graph.png",
                SurfaceDebugDisplayMode.Graph, walker, wideCenter, wideOrtho));

            return pngs;
        }

        private static CaptureSummaryPngDto CaptureSinglePng(
            string outputRoot,
            string id,
            string relativePosixPath,
            SurfaceDebugDisplayMode mode,
            NavigationAgentType2D agentType,
            Vector2 center,
            float orthoSize)
        {
            string fullPath = Path.Combine(outputRoot, relativePosixPath.Replace('/', Path.DirectorySeparatorChar));
            EditorViewCaptureUtility.CaptureSummary summary = EditorViewCaptureUtility.CaptureSceneWithDebugOverlay(
                fullPath,
                mode,
                agentType,
                center,
                orthoSize,
                CaptureSchemaConstants.DefaultCaptureWidth,
                CaptureSchemaConstants.DefaultCaptureHeight);

            FileInfo fi = new FileInfo(summary.OutputPath);
            return new CaptureSummaryPngDto
            {
                id = id,
                path = relativePosixPath,
                source = "unity-editor-capture",
                displayMode = mode.ToString(),
                sha256 = ComputeSha256Hex(summary.OutputPath),
                bytes = fi.Exists ? fi.Length : 0L,
                width = summary.Width,
                height = summary.Height
            };
        }

        private static void LaunchNextJobFromEditMode()
        {
            if (!SessionState.GetBool(KeyActive, false))
            {
                return;
            }

            string queuePath = SessionState.GetString(KeyQueuePath, string.Empty);
            if (string.IsNullOrEmpty(queuePath) || !File.Exists(queuePath))
            {
                AbortQueue("Queue file missing: " + queuePath);
                return;
            }

            BatchQueueState queue = JsonUtility.FromJson<BatchQueueState>(File.ReadAllText(queuePath));
            int index = SessionState.GetInt(KeyCurrentIndex, 0);

            if (queue.jobs == null || index >= queue.jobs.Length)
            {
                CompleteEntireQueue(queue, queuePath);
                return;
            }

            CaptureDemoConfigDto job = queue.jobs[index];
            SessionState.SetString(
                KeyStatus,
                string.Format(CultureInfo.InvariantCulture, "launching [{0}/{1}] {2}",
                    index + 1, queue.jobs.Length, job.id));

            EditorSceneManager.OpenScene(job.sceneAsset, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KeyActive, false))
            {
                return;
            }

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                StartCurrentJobInPlayMode();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                OnExitedPlayModeAfterJob();
            }
        }

        private static void StartCurrentJobInPlayMode()
        {
            try
            {
                string queuePath = SessionState.GetString(KeyQueuePath, string.Empty);
                _activeQueue = JsonUtility.FromJson<BatchQueueState>(File.ReadAllText(queuePath));
                int index = SessionState.GetInt(KeyCurrentIndex, 0);
                if (_activeQueue == null || _activeQueue.jobs == null || index >= _activeQueue.jobs.Length)
                {
                    EditorApplication.isPlaying = false;
                    return;
                }

                _activeJob = _activeQueue.jobs[index];
                _activeJobStartedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                _recorderStarted = false;
                _waitingForExit = false;
                _jobConsoleErrors = 0;
                Application.logMessageReceived += HandleLogMessage;

                GameObject host = new GameObject("MediaProduction_RuntimeDirector");
                host.hideFlags = HideFlags.DontSave;
                _activeDirector = host.AddComponent<ShowcaseDirector>();

                SessionState.SetString(KeyStatus, "warmup " + _activeJob.id);
                _activeDirector.BeginCapture(
                    _activeJob,
                    _activeQueue.hideShowcaseHud,
                    OnWarmupCompleteStartRecorder,
                    OnDirectorCaptureCompleted);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[MediaCaptureBatchRunner] Start failed: " + ex);
                AbortQueue("Start failed: " + ex.Message);
            }
        }

        private static void OnWarmupCompleteStartRecorder()
        {
            if (_activeJob == null || _activeQueue == null || _recorderStarted)
            {
                return;
            }

            try
            {
                string outputNoExt = Path.Combine(_activeQueue.outputRoot, "captures", _activeJob.id);
                int width = _activeJob.capture.width;
                int height = _activeJob.capture.height;
                int fps = _activeJob.capture.fps;
                int frames = _activeJob.capture.frames;

                _controllerSettings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
                _controllerSettings.FrameRatePlayback = FrameRatePlayback.Constant;
                _controllerSettings.FrameRate = fps;
                _controllerSettings.CapFrameRate = true;
                _controllerSettings.ExitPlayMode = false;
                _controllerSettings.SetRecordModeToFrameInterval(0, frames - 1);

                _movieSettings = ScriptableObject.CreateInstance<MovieRecorderSettings>();
                _movieSettings.name = "Batch_" + _activeJob.id;
                _movieSettings.Enabled = true;
                _movieSettings.OutputFile = outputNoExt;
                _movieSettings.CaptureAudio = false;
                _movieSettings.CaptureAlpha = false;
                _movieSettings.EncoderSettings = new CoreEncoderSettings
                {
                    Codec = CoreEncoderSettings.OutputCodec.MP4,
                    EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
                };
                _movieSettings.ImageInputSettings = new GameViewInputSettings
                {
                    OutputWidth = width,
                    OutputHeight = height
                };

                _controllerSettings.AddRecorderSettings(_movieSettings);
                _controller = new RecorderController(_controllerSettings);
                _controller.PrepareRecording();
                if (!_controller.StartRecording())
                {
                    throw new InvalidOperationException("RecorderController.StartRecording returned false.");
                }

                _recorderStarted = true;
                SessionState.SetString(KeyStatus, "recording " + _activeJob.id);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[MediaCaptureBatchRunner] Recorder failed: " + ex);
                AbortQueue("Recorder start failed for " + _activeJob.id + ": " + ex.Message);
            }
        }

        private static void OnDirectorCaptureCompleted()
        {
            // Recorder stops automatically on frame interval end; Update loop waits for IsRecording() == false.
        }

        private static void HandleEditorUpdate()
        {
            if (!_recorderStarted && SessionState.GetBool(KeyActive, false))
            {
                if (!EditorApplication.isPlaying
                    && !EditorApplication.isPlayingOrWillChangePlaymode
                    && !EditorApplication.isCompiling
                    && EditorApplication.timeSinceStartup >= _nextLaunchAllowedTime)
                {
                    _nextLaunchAllowedTime = EditorApplication.timeSinceStartup + 0.5;
                    LaunchNextJobFromEditMode();
                }

                return;
            }

            if (!_recorderStarted || _waitingForExit || _controller == null)
            {
                return;
            }

            if (_controller.IsRecording())
            {
                return;
            }

            _waitingForExit = true;
            _recorderStarted = false;
            FinalizeActiveJobBeforePlayModeExit();
            EditorApplication.isPlaying = false;
        }

        private static void FinalizeActiveJobBeforePlayModeExit()
        {
            Application.logMessageReceived -= HandleLogMessage;

            try
            {
                _controller?.StopRecording();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[MediaCaptureBatchRunner] StopRecording exception: " + ex);
            }

            CleanupRecorderObjects();

            if (_activeQueue == null || _activeJob == null)
            {
                return;
            }

            string relMp4 = "captures/" + _activeJob.id + ".mp4";
            string relEvents = "events/" + _activeJob.id + ".events.json";
            string relResult = "results/" + _activeJob.id + ".result.json";

            string absMp4 = Path.Combine(_activeQueue.outputRoot, relMp4.Replace('/', Path.DirectorySeparatorChar));
            string absEvents = Path.Combine(
                _activeQueue.outputRoot, relEvents.Replace('/', Path.DirectorySeparatorChar));
            string absResult = Path.Combine(
                _activeQueue.outputRoot, relResult.Replace('/', Path.DirectorySeparatorChar));

            int recordedFrames = _activeJob.capture.frames;
            CaptureEventsSidecarDto sidecar = _activeDirector != null
                ? _activeDirector.EventProbe.BuildSidecar(_activeQueue.runId, _activeJob, recordedFrames)
                : new CaptureEventsSidecarDto
                {
                    runId = _activeQueue.runId,
                    demoId = _activeJob.id,
                    sceneAsset = _activeJob.sceneAsset,
                    fps = _activeJob.capture.fps,
                    warmupFrames = _activeJob.capture.warmupFrames,
                    recordedFrames = recordedFrames
                };

            WriteAllTextAtomic(absEvents, JsonUtility.ToJson(sidecar, true));

            bool allExpectationsPassed = true;
            CaptureExpectationResultDto[] expResults = _activeDirector != null
                ? _activeDirector.EventProbe.EvaluateExpectations(_activeJob.expectations, out allExpectationsPassed)
                : Array.Empty<CaptureExpectationResultDto>();

            bool mp4Exists = File.Exists(absMp4);
            long mp4Bytes = mp4Exists ? new FileInfo(absMp4).Length : 0L;
            bool passed = mp4Exists && mp4Bytes > 0 && _jobConsoleErrors == 0 && allExpectationsPassed;

            StringBuilder err = new StringBuilder();
            if (!mp4Exists || mp4Bytes <= 0)
            {
                err.Append("MP4 file missing or empty. ");
            }

            if (_jobConsoleErrors > 0)
            {
                err.Append("Console errors: ").Append(_jobConsoleErrors).Append(". ");
            }

            if (!allExpectationsPassed)
            {
                err.Append("One or more required expectations failed.");
            }

            CaptureResultDto result = new CaptureResultDto
            {
                schemaVersion = CaptureSchemaConstants.SchemaVersion,
                runId = _activeQueue.runId,
                demoId = _activeJob.id,
                status = passed ? "pass" : "failed",
                source = _activeJob.source,
                startedAtUtc = _activeJobStartedUtc,
                finishedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                recorderVersion = "5.1.8",
                sceneAsset = _activeJob.sceneAsset,
                gitCommit = _activeQueue.gitCommit,
                outputPath = relMp4,
                eventsPath = relEvents,
                width = _activeJob.capture.width,
                height = _activeJob.capture.height,
                fps = _activeJob.capture.fps,
                warmupFrames = _activeJob.capture.warmupFrames,
                recordedFrames = recordedFrames,
                consoleErrorsCount = _jobConsoleErrors,
                screenshots = Array.Empty<CaptureScreenshotResultDto>(),
                expectations = expResults,
                errorMessage = err.ToString().Trim()
            };

            WriteAllTextAtomic(absResult, JsonUtility.ToJson(result, true));

            _activeQueue.completedClips.Add(new CaptureSummaryClipDto
            {
                demoId = _activeJob.id,
                path = relMp4,
                eventsPath = relEvents,
                resultPath = relResult,
                source = _activeJob.source,
                sha256 = mp4Exists ? ComputeSha256Hex(absMp4) : string.Empty,
                bytes = mp4Bytes,
                width = _activeJob.capture.width,
                height = _activeJob.capture.height,
                fps = _activeJob.capture.fps,
                frameCount = recordedFrames,
                status = result.status
            });

            string queuePath = SessionState.GetString(KeyQueuePath, string.Empty);
            WriteAllTextAtomic(queuePath, JsonUtility.ToJson(_activeQueue, true));

            if (_activeDirector != null)
            {
                _activeDirector.Teardown();
                _activeDirector = null;
            }
        }

        private static void OnExitedPlayModeAfterJob()
        {
            CleanupRecorderObjects();
            _activeQueue = null;
            _activeJob = null;
            _activeDirector = null;
            _recorderStarted = false;
            _waitingForExit = false;

            int nextIndex = SessionState.GetInt(KeyCurrentIndex, 0) + 1;
            SessionState.SetInt(KeyCurrentIndex, nextIndex);
            _nextLaunchAllowedTime = EditorApplication.timeSinceStartup + 0.4;
        }

        private static void CompleteEntireQueue(BatchQueueState queue, string queuePath)
        {
            CaptureSummaryDto summary = new CaptureSummaryDto
            {
                schemaVersion = CaptureSchemaConstants.SchemaVersion,
                runId = queue.runId,
                generatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                recorderVersion = "5.1.8",
                gitCommit = queue.gitCommit,
                clips = queue.completedClips != null
                    ? queue.completedClips.ToArray()
                    : Array.Empty<CaptureSummaryClipDto>(),
                pngs = queue.completedPngs != null
                    ? queue.completedPngs.ToArray()
                    : Array.Empty<CaptureSummaryPngDto>()
            };

            string summaryPath = Path.Combine(queue.outputRoot, "capture-summary.json");
            WriteAllTextAtomic(summaryPath, JsonUtility.ToJson(summary, true));
            if (File.Exists(queuePath))
            {
                File.Delete(queuePath);
            }

            int passedCount = 0;
            for (int i = 0; i < summary.clips.Length; i++)
            {
                if (summary.clips[i].status == "pass")
                {
                    passedCount++;
                }
            }

            SessionState.SetString(KeyLastSummaryPath, summaryPath);
            SessionState.SetString(
                KeyStatus,
                string.Format(CultureInfo.InvariantCulture, "completed ({0}/{1} clips pass, {2} pngs)",
                    passedCount, summary.clips.Length, summary.pngs.Length));
            SessionState.SetBool(KeyActive, false);

            string returnScene = SessionState.GetString(KeyReturnScene, string.Empty);
            if (!string.IsNullOrEmpty(returnScene) && File.Exists(Path.GetFullPath(returnScene)))
            {
                EditorSceneManager.OpenScene(returnScene, OpenSceneMode.Single);
            }
        }

        private static void AbortQueue(string reason)
        {
            Application.logMessageReceived -= HandleLogMessage;
            CleanupRecorderObjects();
            SessionState.SetString(KeyStatus, "failed: " + reason);
            SessionState.SetBool(KeyActive, false);
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
            }
        }

        private static void HandleLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _jobConsoleErrors++;
            }
        }

        private static void CleanupRecorderObjects()
        {
            _controller = null;
            if (_movieSettings != null)
            {
                UnityEngine.Object.DestroyImmediate(_movieSettings);
                _movieSettings = null;
            }

            if (_controllerSettings != null)
            {
                UnityEngine.Object.DestroyImmediate(_controllerSettings);
                _controllerSettings = null;
            }
        }

        private static CaptureDemoConfigDto BuildHookConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "hook",
                sceneAsset = InteractiveShowcaseScene,
                seed = 101,
                capture = new CaptureSettingsDto { frames = 540, warmupFrames = 20 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 0.0f, posY = 0.2f, orthographicSize = 8.4f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto { atFrame = 0, type = "setNpcMode", actor = "*", npcMode = "Patrol" }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto { id = "hook-path", eventName = "path-calculated", beforeFrame = 180 },
                    new CaptureExpectationDto
                    {
                        id = "hook-jump", eventName = "traversal-started", actor = "agile-jumper", beforeFrame = 520
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildGeometryConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "geometry",
                sceneAsset = InteractiveShowcaseScene,
                seed = 102,
                capture = new CaptureSettingsDto { frames = 480, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 0.0f, posY = 0.2f, orthographicSize = 8.4f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto { atFrame = 0, type = "setNpcMode", actor = "*", npcMode = "Patrol" }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto { id = "geo-path", eventName = "path-calculated", beforeFrame = 180 }
                }
            };
        }

        private static CaptureDemoConfigDto BuildProfilesConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "profiles",
                sceneAsset = InteractiveShowcaseScene,
                seed = 103,
                capture = new CaptureSettingsDto { frames = 570, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = -2.2f, posY = -1.2f, orthographicSize = 5.8f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto
                    {
                        atFrame = 0, type = "setDestination", actor = "ground-walker", target = "tunnel-east"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 10, type = "setDestination", actor = "heavy-brute", target = "tunnel-east"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 140, type = "setDestination", actor = "heavy-brute", target = "hill-west"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 280, type = "setDestination", actor = "ground-walker", target = "tunnel-west"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 300, type = "setDestination", actor = "heavy-brute", target = "tunnel-west"
                    }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto
                    {
                        id = "walker-tunnel", eventName = "path-calculated", actor = "ground-walker", beforeFrame = 120
                    },
                    new CaptureExpectationDto
                    {
                        id = "brute-check", eventName = "path-calculated", actor = "heavy-brute", beforeFrame = 120
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildCrawlerConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "crawler",
                sceneAsset = InteractiveShowcaseScene,
                seed = 104,
                capture = new CaptureSettingsDto { frames = 570, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = -11.5f, posY = 4.35f, orthographicSize = 2.75f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto { atFrame = 0, type = "setNpcMode", actor = "crawler", npcMode = "Patrol" }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto
                    {
                        id = "crawler-wall", eventName = "wall-contact", actor = "crawler", beforeFrame = 420
                    },
                    new CaptureExpectationDto
                    {
                        id = "crawler-ceiling", eventName = "ceiling-contact", actor = "crawler", beforeFrame = 540
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildTraversalConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "traversal",
                sceneAsset = InteractiveShowcaseScene,
                seed = 105,
                capture = new CaptureSettingsDto { frames = 570, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 1.0f, posY = 0.4f, orthographicSize = 6.2f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto
                    {
                        atFrame = 0, type = "setLinkEnabled", target = "jump-left-center", enabled = true
                    },
                    new CaptureActionDto
                    {
                        atFrame = 0, type = "setDestination", actor = "agile-jumper", target = "island-right"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 30, type = "setDestination", actor = "ground-walker", target = "ladder-top"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 280, type = "setDestination", actor = "agile-jumper", target = "ladder-bottom"
                    }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto
                    {
                        id = "trav-start", eventName = "traversal-started", actor = "agile-jumper", beforeFrame = 360
                    },
                    new CaptureExpectationDto
                    {
                        id = "trav-finish", eventName = "traversal-finished", actor = "agile-jumper", beforeFrame = 480
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildDynamicDoorConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "dynamic-door",
                sceneAsset = InteractiveShowcaseScene,
                seed = 106,
                capture = new CaptureSettingsDto { frames = 540, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 4.8f, posY = -1.6f, orthographicSize = 5.2f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto
                    {
                        atFrame = 0, type = "setObstacleBlocking", target = "door-lower-gate", blocking = false
                    },
                    new CaptureActionDto
                    {
                        atFrame = 2, type = "setDestination", actor = "ground-walker", target = "door-east"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 32, type = "setObstacleBlocking", target = "door-lower-gate", blocking = true
                    },
                    new CaptureActionDto
                    {
                        atFrame = 230, type = "setObstacleBlocking", target = "door-lower-gate", blocking = false
                    }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto
                    {
                        id = "door-toggle", eventName = "obstacle-toggled", actor = "door-lower-gate", beforeFrame = 120
                    },
                    new CaptureExpectationDto
                    {
                        id = "door-inval", eventName = "path-invalidated", actor = "ground-walker", beforeFrame = 160
                    },
                    new CaptureExpectationDto
                    {
                        id = "door-replan",
                        eventName = "path-calculated",
                        actor = "ground-walker",
                        afterFrame = 32,
                        beforeFrame = 360
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildMovingPlatformConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "moving-platform",
                sceneAsset = InteractiveShowcaseScene,
                seed = 107,
                capture = new CaptureSettingsDto { frames = 570, warmupFrames = 15 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 7.0f, posY = 0.6f, orthographicSize = 4.6f },
                actions = new[]
                {
                    new CaptureActionDto { atFrame = 0, type = "setPathVisualizerVisible", visible = true },
                    new CaptureActionDto
                    {
                        atFrame = 0,
                        type = "snapMovingPlatform",
                        target = "moving-platform",
                        dock = "dockA",
                        moveSpeed = 1.6f,
                        dockDwellSeconds = 2.0f
                    },
                    new CaptureActionDto
                    {
                        atFrame = 6, type = "setDestination", actor = "ground-walker", target = "platform-dock-a"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 235, type = "setDestination", actor = "ground-walker", target = "dock-right"
                    },
                    new CaptureActionDto
                    {
                        atFrame = 350, type = "setDestination", actor = "ground-walker", target = "platform-dock-b"
                    }
                },
                expectations = new[]
                {
                    new CaptureExpectationDto
                    {
                        id = "mp-dock", eventName = "platform-docked", actor = "moving-platform", beforeFrame = 540
                    },
                    new CaptureExpectationDto
                    {
                        id = "mp-undock", eventName = "platform-undocked", actor = "moving-platform", beforeFrame = 360
                    },
                    new CaptureExpectationDto
                    {
                        id = "mp-path", eventName = "path-calculated", actor = "ground-walker", beforeFrame = 120
                    }
                }
            };
        }

        private static CaptureDemoConfigDto BuildScalingConfig()
        {
            return new CaptureDemoConfigDto
            {
                id = "scaling",
                sceneAsset = ScalingCaptureSceneBuilder.ScenePath,
                seed = 108,
                capture = new CaptureSettingsDto { frames = 540, warmupFrames = 20 },
                camera = new CaptureCameraDto { mode = "fixed", posX = 0.0f, posY = 1.4f, orthographicSize = 7.4f },
                actions = Array.Empty<CaptureActionDto>(),
                expectations = new[]
                {
                    new CaptureExpectationDto { id = "scaling-paths", eventName = "path-calculated", beforeFrame = 520 }
                }
            };
        }

        private static void WriteAllTextAtomic(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(tmp, path);
        }

        private static string ComputeSha256Hex(string filePath)
        {
            using (FileStream stream = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }

                return sb.ToString();
            }
        }

        private static string ResolveGitCommitHash()
        {
            try
            {
                string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
                ProcessStartInfo psi = new ProcessStartInfo("git", "rev-parse HEAD")
                {
                    WorkingDirectory = repoRoot,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        string output = proc.StandardOutput.ReadToEnd().Trim();
                        proc.WaitForExit(3000);
                        if (output.Length >= 7)
                        {
                            return output;
                        }
                    }
                }
            }
            catch
            {
                // Fallback below if git is unavailable on PATH.
            }

            return "0000000";
        }
    }
}
