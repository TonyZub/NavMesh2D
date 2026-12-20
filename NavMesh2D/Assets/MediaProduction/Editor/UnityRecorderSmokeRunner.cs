// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Dev-only Unity Recorder controller driving deterministic 60 FPS Game View MP4 smoke captures.

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using PlatformNavigation2D.MediaProduction.Runtime;

namespace PlatformNavigation2D.MediaProduction.Editor
{
    /// <summary>
    /// Coordinates domain-reload-safe Play Mode Game View video capture via <see cref="RecorderController"/>.
    /// </summary>
    [InitializeOnLoad]
    public static class UnityRecorderSmokeRunner
    {
        private const string PrefPrefix = "PlatformNavigation2D.MediaProduction.SmokeRecorder.";
        private const string KeyActive = PrefPrefix + "Active";
        private const string KeyOutputPathNoExt = PrefPrefix + "OutputPathNoExt";
        private const string KeyWidth = PrefPrefix + "Width";
        private const string KeyHeight = PrefPrefix + "Height";
        private const string KeyFps = PrefPrefix + "Fps";
        private const string KeyFrames = PrefPrefix + "Frames";
        private const string KeyLastStatus = PrefPrefix + "LastStatus";
        private const string KeyLastOutputFile = PrefPrefix + "LastOutputFile";
        private const string KeyReturnScene = PrefPrefix + "ReturnScene";

        private const string DefaultShowcaseScene =
            "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";

        private static RecorderController _controller;
        private static RecorderControllerSettings _controllerSettings;
        private static MovieRecorderSettings _movieSettings;
        private static bool _hasStartedRecording;
        private static bool _hasCompletedRecording;

        static UnityRecorderSmokeRunner()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            EditorApplication.update += HandleEditorUpdate;
        }

        /// <summary>
        /// Returns <c>true</c> while a smoke capture job is queued or actively recording.
        /// </summary>
        public static bool IsBusy => SessionState.GetBool(KeyActive, false);

        /// <summary>
        /// Human-readable status string of the most recent capture job.
        /// </summary>
        public static string LastStatus => SessionState.GetString(KeyLastStatus, "idle");

        /// <summary>
        /// Full path to the most recently finalized MP4 output file.
        /// </summary>
        public static string LastOutputFile => SessionState.GetString(KeyLastOutputFile, string.Empty);

        /// <summary>
        /// Menu entry for manually launching the 2-second 60 FPS 1080p InteractiveShowcase smoke spike.
        /// </summary>
        [MenuItem("Tools/Platform Navigation 2D/Media Production/Run P0 GameView Smoke Capture")]
        public static void RunDefaultSmokeCaptureMenu()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outputNoExt = Path.Combine(repoRoot, "sandbox", "unity", "p0_smoke_gameview");
            StartGameViewSmokeCapture(
                DefaultShowcaseScene,
                outputNoExt,
                CaptureSchemaConstants.DefaultCaptureWidth,
                CaptureSchemaConstants.DefaultCaptureHeight,
                CaptureSchemaConstants.DefaultCaptureFps,
                120);
        }

        /// <summary>
        /// Opens <paramref name="sceneAssetPath"/>, enters Play Mode, records <paramref name="frames"/>
        /// at constant <paramref name="fps"/> via <see cref="GameViewInputSettings"/>, and exits Play Mode.
        /// </summary>
        /// <param name="sceneAssetPath">Unity project-relative scene path to capture.</param>
        /// <param name="outputPathWithoutExtension">Absolute output file path without the <c>.mp4</c> suffix.</param>
        /// <param name="width">Output width in pixels (default 1920).</param>
        /// <param name="height">Output height in pixels (default 1080).</param>
        /// <param name="fps">Constant capture frame rate (default 60).</param>
        /// <param name="frames">Exact number of frames to capture (interval <c>0 .. frames - 1</c>).</param>
        public static void StartGameViewSmokeCapture(
            string sceneAssetPath,
            string outputPathWithoutExtension,
            int width = CaptureSchemaConstants.DefaultCaptureWidth,
            int height = CaptureSchemaConstants.DefaultCaptureHeight,
            int fps = CaptureSchemaConstants.DefaultCaptureFps,
            int frames = 120)
        {
            if (string.IsNullOrWhiteSpace(sceneAssetPath))
            {
                throw new ArgumentException("Scene asset path is required.", nameof(sceneAssetPath));
            }

            if (string.IsNullOrWhiteSpace(outputPathWithoutExtension))
            {
                throw new ArgumentException("Output path is required.", nameof(outputPathWithoutExtension));
            }

            string normalizedOutputNoExt = Path.GetFullPath(outputPathWithoutExtension);
            string directory = Path.GetDirectoryName(normalizedOutputNoExt);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string currentScenePath = EditorSceneManager.GetActiveScene().path;
            SessionState.SetString(KeyReturnScene, currentScenePath ?? string.Empty);
            SessionState.SetString(KeyOutputPathNoExt, normalizedOutputNoExt);
            SessionState.SetInt(KeyWidth, Mathf.Max(64, width));
            SessionState.SetInt(KeyHeight, Mathf.Max(64, height));
            SessionState.SetInt(KeyFps, Mathf.Max(1, fps));
            SessionState.SetInt(KeyFrames, Mathf.Max(1, frames));
            SessionState.SetString(KeyLastOutputFile, normalizedOutputNoExt + ".mp4");
            SessionState.SetString(KeyLastStatus, "entering_play_mode");
            SessionState.SetBool(KeyActive, true);

            if (!EditorApplication.isPlaying)
            {
                if (!string.Equals(currentScenePath, sceneAssetPath, StringComparison.OrdinalIgnoreCase))
                {
                    EditorSceneManager.OpenScene(sceneAssetPath, OpenSceneMode.Single);
                }

                EditorApplication.isPlaying = true;
            }
            else
            {
                BeginRecordingInPlayMode();
            }
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KeyActive, false))
            {
                return;
            }

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                BeginRecordingInPlayMode();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                FinalizeAfterExitingPlayMode();
            }
        }

        private static void BeginRecordingInPlayMode()
        {
            try
            {
                string outputNoExt = SessionState.GetString(KeyOutputPathNoExt, string.Empty);
                int width = SessionState.GetInt(KeyWidth, CaptureSchemaConstants.DefaultCaptureWidth);
                int height = SessionState.GetInt(KeyHeight, CaptureSchemaConstants.DefaultCaptureHeight);
                int fps = SessionState.GetInt(KeyFps, CaptureSchemaConstants.DefaultCaptureFps);
                int frames = SessionState.GetInt(KeyFrames, 120);

                _controllerSettings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
                _controllerSettings.FrameRatePlayback = FrameRatePlayback.Constant;
                _controllerSettings.FrameRate = fps;
                _controllerSettings.CapFrameRate = true;
                _controllerSettings.ExitPlayMode = false;
                _controllerSettings.SetRecordModeToFrameInterval(0, frames - 1);

                _movieSettings = ScriptableObject.CreateInstance<MovieRecorderSettings>();
                _movieSettings.name = "P0_Smoke_GameView_MP4";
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

                bool started = _controller.StartRecording();
                if (!started)
                {
                    FailAndAbort("RecorderController.StartRecording returned false.");
                    return;
                }

                _hasStartedRecording = true;
                _hasCompletedRecording = false;
                SessionState.SetString(KeyLastStatus, "recording");
            }
            catch (Exception ex)
            {
                FailAndAbort("Recorder start failed: " + ex.Message);
            }
        }

        private static void HandleEditorUpdate()
        {
            if (!_hasStartedRecording || _hasCompletedRecording || _controller == null)
            {
                return;
            }

            if (_controller.IsRecording())
            {
                return;
            }

            _hasCompletedRecording = true;
            _hasStartedRecording = false;
            try
            {
                _controller.StopRecording();
                SessionState.SetString(KeyLastStatus, "finalizing_exit_play_mode");
            }
            catch (Exception ex)
            {
                SessionState.SetString(KeyLastStatus, "error_stop: " + ex.Message);
            }
            finally
            {
                CleanupSettingsInstances();
                EditorApplication.isPlaying = false;
            }
        }

        private static void FinalizeAfterExitingPlayMode()
        {
            CleanupSettingsInstances();
            _hasStartedRecording = false;
            _hasCompletedRecording = false;

            string currentStatus = SessionState.GetString(KeyLastStatus, string.Empty);
            string outputFile = SessionState.GetString(KeyLastOutputFile, string.Empty);
            if (currentStatus == "finalizing_exit_play_mode")
            {
                bool exists = !string.IsNullOrEmpty(outputFile) && File.Exists(outputFile);
                long bytes = exists ? new FileInfo(outputFile).Length : 0L;
                SessionState.SetString(
                    KeyLastStatus,
                    exists && bytes > 0
                        ? "succeeded (" + bytes + " bytes)"
                        : "error_missing_output");
            }

            string returnScene = SessionState.GetString(KeyReturnScene, string.Empty);
            SessionState.SetBool(KeyActive, false);

            if (!string.IsNullOrEmpty(returnScene) && File.Exists(Path.GetFullPath(returnScene)))
            {
                EditorSceneManager.OpenScene(returnScene, OpenSceneMode.Single);
            }
        }

        private static void FailAndAbort(string reason)
        {
            Debug.LogError("[MediaProduction] " + reason);
            SessionState.SetString(KeyLastStatus, "failed: " + reason);
            CleanupSettingsInstances();
            _hasStartedRecording = false;
            _hasCompletedRecording = false;
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
            }
            else
            {
                SessionState.SetBool(KeyActive, false);
            }
        }

        private static void CleanupSettingsInstances()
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
    }
}
