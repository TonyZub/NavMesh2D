// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Variant A offscreen 1080p diagnostic capture and guarded Editor window capture utility.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Editor.Windows;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Editor
{
    /// <summary>
    /// Programmatic high-resolution PNG capture helpers for Variant A Editor/Diagnostic shots.
    /// <see cref="CaptureSceneWithDebugOverlay"/> renders 100% offscreen into a <see cref="RenderTexture"/>,
    /// and <see cref="CaptureEditorWindowOffscreen"/> / <see cref="CaptureObjectInspector"/> render real Unity
    /// IMGUI windows and custom inspectors 100% offscreen via <c>GUIView.GrabPixels</c> (immune to OS occlusion).
    /// </summary>
    public static class EditorViewCaptureUtility
    {
        private const string InteractiveShowcaseScenePath =
            "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";
        private const string CrawlerAgentTypeAssetPath =
            "Assets/Settings/Navigation/Agent_WallCeilingCrawler.asset";
        private const string FallbackCrawlerAgentTypeAssetPath =
            "Assets/Samples/PlatformNavigation2D/Settings/Showcase_Agent_WallCeilingCrawler.asset";
        private const int BottomCropPaddingPixels = 16;

        private static readonly BindingFlags InternalInstanceFlags =
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static readonly FieldInfo WindowParentField =
            typeof(EditorWindow).GetField("m_Parent", InternalInstanceFlags);
        private static readonly Color FloorColor = new Color(0.18f, 0.90f, 0.54f, 1.0f);
        private static readonly Color WallColor = new Color(1.00f, 0.68f, 0.20f, 1.0f);
        private static readonly Color CeilingColor = new Color(0.86f, 0.42f, 1.00f, 1.0f);
        private static readonly Color WalkableSubspanColor = new Color(0.14f, 0.94f, 0.54f, 1.0f);
        private static readonly Color BlockedSlopeColor = new Color(0.48f, 0.54f, 0.62f, 0.72f);
        private static readonly Color ClearanceComfortColor = new Color(0.18f, 0.90f, 0.78f, 0.92f);
        private static readonly Color ClearanceTightColor = new Color(1.00f, 0.72f, 0.16f, 0.98f);
        private static readonly Color ClearanceBlockedColor = new Color(1.00f, 0.28f, 0.32f, 0.96f);
        private static readonly Color GraphNodeColor = new Color(0.98f, 0.99f, 1.00f, 1.0f);
        private static readonly Color GraphWalkEdgeColor = new Color(0.24f, 0.76f, 1.00f, 0.96f);
        private static readonly Color GraphStepEdgeColor = new Color(1.00f, 0.84f, 0.18f, 1.0f);
        private static readonly Color GraphOneWayEdgeColor = new Color(0.96f, 0.44f, 0.72f, 1.0f);
        private static readonly Color LinkJumpColor = new Color(0.14f, 0.84f, 0.96f, 1.0f);
        private static readonly Color LinkDropColor = new Color(1.00f, 0.58f, 0.22f, 1.0f);
        private static readonly Color LinkClimbColor = new Color(0.64f, 0.92f, 0.22f, 1.0f);
        private static readonly Color LinkDisabledColor = new Color(0.48f, 0.52f, 0.58f, 0.72f);
        private static readonly Color ObstacleBlockingColor = new Color(1.00f, 0.26f, 0.26f, 0.96f);
        private static readonly Color ObstacleOpenColor = new Color(0.30f, 0.86f, 0.52f, 0.82f);

        /// <summary>
        /// Summary metrics returned after saving a Variant A capture PNG.
        /// </summary>
        public readonly struct CaptureSummary
        {
            /// <summary>
            /// Absolute path to the saved PNG file.
            /// </summary>
            public readonly string OutputPath;

            /// <summary>
            /// Final saved PNG width in pixels.
            /// </summary>
            public readonly int Width;

            /// <summary>
            /// Final saved PNG height in pixels.
            /// </summary>
            public readonly int Height;

            /// <summary>
            /// Number of baked spans drawn into the diagnostic overlay (0 for plain window captures).
            /// </summary>
            public readonly int DrawnSpans;

            /// <summary>
            /// Number of graph edges drawn into the diagnostic overlay.
            /// </summary>
            public readonly int DrawnEdges;

            /// <summary>
            /// Number of explicit <see cref="NavigationLink2D"/> overlays drawn.
            /// </summary>
            public readonly int DrawnLinks;

            /// <summary>
            /// Initializes a new <see cref="CaptureSummary"/>.
            /// </summary>
            public CaptureSummary(
                string outputPath,
                int width,
                int height,
                int drawnSpans,
                int drawnEdges,
                int drawnLinks)
            {
                OutputPath = outputPath;
                Width = width;
                Height = height;
                DrawnSpans = drawnSpans;
                DrawnEdges = drawnEdges;
                DrawnLinks = drawnLinks;
            }
        }

        /// <summary>
        /// Renders the active scene offscreen at exact <paramref name="width"/>x<paramref name="height"/>
        /// and overlays real baked <see cref="NavigationSurface2D"/> spans, normals, <see cref="SurfaceGraph"/>
        /// nodes/edges, <see cref="NavigationLink2D"/> trajectories, and <see cref="NavigationObstacle2D"/> bounds
        /// using <see cref="GL"/> directly on the target <see cref="RenderTexture"/> (100% immune to OS occlusion).
        /// </summary>
        /// <param name="outputPngPath">Destination PNG file path.</param>
        /// <param name="displayMode">Diagnostic visualization mode (Geometry, Walkability, Graph, or Links).</param>
        /// <param name="agentType">Optional agent type profile to select a specific baked graph variant.</param>
        /// <param name="center">World-space camera center.</param>
        /// <param name="orthographicSize">Camera half-height in world units.</param>
        /// <param name="width">Output width in pixels (default 1920).</param>
        /// <param name="height">Output height in pixels (default 1080).</param>
        /// <returns>Summary of saved dimensions and drawn navigation primitives.</returns>
        public static CaptureSummary CaptureSceneWithDebugOverlay(
            string outputPngPath,
            SurfaceDebugDisplayMode displayMode,
            NavigationAgentType2D agentType,
            Vector2 center,
            float orthographicSize,
            int width = 1920,
            int height = 1080)
        {
            string fullPath = PrepareOutputPath(outputPngPath);
            Camera sourceCam = Camera.main;
            GameObject camObj = new GameObject("MediaProduction_OffscreenDebugCam");
            camObj.hideFlags = HideFlags.HideAndDontSave;

            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(0.5f, orthographicSize);
            cam.nearClipPlane = -50f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = sourceCam != null
                ? sourceCam.backgroundColor
                : new Color(0.035f, 0.055f, 0.102f, 1f);
            cam.cullingMask = sourceCam != null ? sourceCam.cullingMask : ~0;
            cam.transform.position = new Vector3(center.x, center.y, -10f);
            cam.transform.rotation = Quaternion.identity;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            rt.Create();

            Material glMat = CreateOverlayMaterial();
            RenderTexture prevActive = RenderTexture.active;
            int drawnSpans = 0;
            int drawnEdges = 0;
            int drawnLinks = 0;

            try
            {
                cam.targetTexture = rt;
                cam.aspect = (float)width / Mathf.Max(1, height);
                cam.Render();

                RenderTexture.active = rt;
                GL.PushMatrix();
                GL.LoadProjectionMatrix(cam.projectionMatrix);
                GL.modelview = cam.worldToCameraMatrix;

                float worldUnitsPerPixel = (2f * cam.orthographicSize) / Mathf.Max(1, height);
                glMat.SetPass(0);

                DrawAllSurfaceOverlays(
                    displayMode,
                    agentType,
                    worldUnitsPerPixel,
                    ref drawnSpans,
                    ref drawnEdges);
                drawnLinks = DrawExplicitLinks(worldUnitsPerPixel);
                DrawObstacles(worldUnitsPerPixel);

                GL.PopMatrix();

                Texture2D outputTex = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    outputTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    outputTex.Apply(false, false);
                    File.WriteAllBytes(fullPath, outputTex.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(outputTex);
                }

                return new CaptureSummary(fullPath, width, height, drawnSpans, drawnEdges, drawnLinks);
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(glMat);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(camObj);
            }
        }

        /// <summary>
        /// Menu entry capturing all 5 offscreen Variant A inspector and <see cref="Navigation2DWindow"/> PNGs
        /// for <c>launch-001</c> into <c>NavMesh2D/Recordings/launch-001/inspectors/</c>.
        /// </summary>
        [MenuItem("Tools/Platform Navigation 2D/Media Production/Capture Launch-001 Inspectors (Offscreen)")]
        public static void CaptureLaunch001InspectorsMenu()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputDir = Path.Combine(projectRoot, "Recordings", "launch-001", "inspectors");
            CaptureAllLaunch001Inspectors(outputDir);
        }

        /// <summary>
        /// Captures all 5 genuine Unity 6 offscreen PNGs (<c>window-navigation2d.png</c>,
        /// <c>inspector-surface.png</c>, <c>inspector-agent-type.png</c>, <c>inspector-agent.png</c>,
        /// <c>inspector-link.png</c>) from <c>InteractiveShowcase.unity</c> into <paramref name="outputDir"/>.
        /// </summary>
        /// <param name="outputDir">Destination directory for the 5 PNG files.</param>
        /// <returns>Array of 5 <see cref="CaptureSummary"/> entries in deterministic order.</returns>
        public static CaptureSummary[] CaptureAllLaunch001Inspectors(string outputDir)
        {
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                throw new ArgumentException("Output directory is required.", nameof(outputDir));
            }

            Directory.CreateDirectory(outputDir);
            string previousScenePath = EditorSceneManager.GetActiveScene().path;
            bool openedShowcase = !string.Equals(
                previousScenePath,
                InteractiveShowcaseScenePath,
                StringComparison.OrdinalIgnoreCase);

            try
            {
                if (openedShowcase)
                {
                    EditorSceneManager.OpenScene(InteractiveShowcaseScenePath, OpenSceneMode.Single);
                }

                GameObject surfaceObj = GameObject.Find("NavigationSurfaceRoot");
                NavigationSurface2D staticSurface = surfaceObj != null
                    ? surfaceObj.GetComponent<NavigationSurface2D>()
                    : UnityEngine.Object.FindFirstObjectByType<NavigationSurface2D>();

                NavigationAgentType2D crawlerType =
                    AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(CrawlerAgentTypeAssetPath)
                    ?? AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(FallbackCrawlerAgentTypeAssetPath);

                GameObject agentObj = GameObject.Find("NPC_AgileJumper") ?? GameObject.Find("NPC_GroundWalker");
                NavigationAgent2D agent = agentObj != null
                    ? agentObj.GetComponent<NavigationAgent2D>()
                    : UnityEngine.Object.FindFirstObjectByType<NavigationAgent2D>();

                GameObject linkObj = GameObject.Find("Link_Jump_LeftToCenter_Toggleable")
                    ?? GameObject.Find("Link_JumpGap");
                NavigationLink2D link = linkObj != null
                    ? linkObj.GetComponentInChildren<NavigationLink2D>()
                    : UnityEngine.Object.FindFirstObjectByType<NavigationLink2D>();

                CaptureSummary[] results = new CaptureSummary[5];
                results[0] = CaptureNavigation2DWindow(
                    Path.Combine(outputDir, "window-navigation2d.png"),
                    Navigation2DWindow.TabSurfaces,
                    540,
                    620);
                results[1] = CaptureObjectInspector(
                    staticSurface,
                    Path.Combine(outputDir, "inspector-surface.png"),
                    540,
                    1120);
                results[2] = CaptureObjectInspector(
                    crawlerType,
                    Path.Combine(outputDir, "inspector-agent-type.png"),
                    460,
                    720);
                results[3] = CaptureObjectInspector(
                    agent,
                    Path.Combine(outputDir, "inspector-agent.png"),
                    480,
                    760);
                results[4] = CaptureObjectInspector(
                    link,
                    Path.Combine(outputDir, "inspector-link.png"),
                    450,
                    560);

                return results;
            }
            finally
            {
                if (openedShowcase
                    && !string.IsNullOrEmpty(previousScenePath)
                    && File.Exists(Path.GetFullPath(previousScenePath)))
                {
                    EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
                }
            }
        }

        /// <summary>
        /// Opens a temporary <see cref="Navigation2DWindow"/> on <paramref name="tabIndex"/>, refreshes its data,
        /// and captures it 100% offscreen via <c>GUIView.GrabPixels</c> (immune to OS window occlusion).
        /// </summary>
        /// <param name="outputPngPath">Destination PNG file path.</param>
        /// <param name="tabIndex">Window tab index (0..3).</param>
        /// <param name="widthPt">Window width in logical points.</param>
        /// <param name="heightPt">Window height in logical points.</param>
        /// <returns>Summary of saved window dimensions.</returns>
        public static CaptureSummary CaptureNavigation2DWindow(
            string outputPngPath,
            int tabIndex = Navigation2DWindow.TabSurfaces,
            int widthPt = 540,
            int heightPt = 620)
        {
            Navigation2DWindow window = ScriptableObject.CreateInstance<Navigation2DWindow>();
            try
            {
                window.titleContent = new GUIContent("Navigation 2D");
                window.minSize = new Vector2(widthPt, heightPt);
                window.maxSize = new Vector2(widthPt, heightPt);
                window.position = new Rect(60f, 60f, widthPt, heightPt);
                window.ShowUtility();
                window.SelectedTab = tabIndex;
                window.RefreshAllData();

                return CaptureEditorWindowOffscreen(window, outputPngPath, autoCropBottom: true);
            }
            finally
            {
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        /// <summary>
        /// Renders the genuine Unity custom or default Inspector for <paramref name="target"/> inside a temporary
        /// utility <see cref="InspectorCaptureHostWindow"/> and captures it 100% offscreen via
        /// <c>GUIView.GrabPixels</c>.
        /// </summary>
        /// <param name="target">Unity component or ScriptableObject to inspect.</param>
        /// <param name="outputPngPath">Destination PNG file path.</param>
        /// <param name="widthPt">Inspector width in logical points.</param>
        /// <param name="heightPt">Initial window height in logical points (trimmed to content when cropped).</param>
        /// <param name="autoCropBottom">When <c>true</c>, crops trailing empty background rows below content.</param>
        /// <returns>Summary of saved PNG dimensions.</returns>
        public static CaptureSummary CaptureObjectInspector(
            UnityEngine.Object target,
            string outputPngPath,
            int widthPt = 450,
            int heightPt = 760,
            bool autoCropBottom = true)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            InspectorCaptureHostWindow host = ScriptableObject.CreateInstance<InspectorCaptureHostWindow>();
            try
            {
                host.titleContent = new GUIContent("Inspector");
                host.SetTarget(target);
                host.minSize = new Vector2(widthPt, 240f);
                host.maxSize = new Vector2(widthPt, 1600f);
                host.position = new Rect(60f, 60f, widthPt, heightPt);
                host.ShowUtility();

                // Run two immediate layout/repaint passes so GUILayout resolves final content height.
                InvokeGuiViewRepaintImmediately(host);
                InvokeGuiViewRepaintImmediately(host);

                if (autoCropBottom && host.MeasuredContentHeight > 64f)
                {
                    float tightHeight = Mathf.Clamp(
                        Mathf.Ceil(host.MeasuredContentHeight + BottomCropPaddingPixels),
                        240f,
                        1400f);
                    host.position = new Rect(60f, 60f, widthPt, tightHeight);
                    InvokeGuiViewRepaintImmediately(host);
                }

                return CaptureEditorWindowOffscreen(host, outputPngPath, autoCropBottom);
            }
            finally
            {
                host.Close();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>
        /// Captures any <see cref="EditorWindow"/> 100% offscreen via internal <c>GUIView.GrabPixels</c>,
        /// correcting DX12 vertical UV orientation and optionally trimming trailing blank background rows.
        /// </summary>
        /// <param name="window">Initialized EditorWindow instance.</param>
        /// <param name="outputPngPath">Destination PNG file path.</param>
        /// <param name="autoCropBottom">When <c>true</c>, trims uniform empty background rows from the bottom.</param>
        /// <returns>Summary of saved PNG dimensions.</returns>
        public static CaptureSummary CaptureEditorWindowOffscreen(
            EditorWindow window,
            string outputPngPath,
            bool autoCropBottom = true)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            object guiView = WindowParentField != null ? WindowParentField.GetValue(window) : null;
            if (guiView == null)
            {
                throw new InvalidOperationException(
                    "EditorWindow m_Parent (GUIView) is null; ensure window is shown.");
            }

            Type guiViewType = guiView.GetType();
            MethodInfo repaintImmediate = FindMethodInHierarchy(guiViewType, "RepaintImmediately", Type.EmptyTypes);
            MethodInfo grabPixels = FindMethodInHierarchy(
                guiViewType,
                "GrabPixels",
                new[] { typeof(RenderTexture), typeof(Rect) });

            if (grabPixels == null)
            {
                throw new InvalidOperationException(
                    "GUIView.GrabPixels(RenderTexture, Rect) not found in Unity Editor.");
            }

            repaintImmediate?.Invoke(guiView, null);
            repaintImmediate?.Invoke(guiView, null);

            float dpi = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            int pxWidth = Mathf.Max(1, Mathf.RoundToInt(window.position.width * dpi));
            int pxHeight = Mathf.Max(1, Mathf.RoundToInt(window.position.height * dpi));

            RenderTextureDescriptor desc = new RenderTextureDescriptor(pxWidth, pxHeight, RenderTextureFormat.ARGB32, 0)
            {
                sRGB = true
            };
            RenderTexture rt = RenderTexture.GetTemporary(desc);
            RenderTexture prevActive = RenderTexture.active;
            Texture2D rawTex = new Texture2D(pxWidth, pxHeight, TextureFormat.RGB24, false);

            try
            {
                grabPixels.Invoke(guiView, new object[] { rt, new Rect(0f, 0f, pxWidth, pxHeight) });
                RenderTexture.active = rt;
                rawTex.ReadPixels(new Rect(0f, 0f, pxWidth, pxHeight), 0, 0);
                rawTex.Apply(false, false);

                Color32[] pixels = rawTex.GetPixels32();
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    FlipPixelsVertically(pixels, pxWidth, pxHeight);
                }

                int savedHeight = pxHeight;
                if (autoCropBottom)
                {
                    savedHeight = ComputeCroppedHeight(pixels, pxWidth, pxHeight, BottomCropPaddingPixels);
                }

                string fullPath = PrepareOutputPath(outputPngPath);
                Texture2D finalTex = new Texture2D(pxWidth, savedHeight, TextureFormat.RGB24, false);
                try
                {
                    // In Texture2D (row 0 = bottom), cropping empty bottom rows keeps the top savedHeight rows.
                    int rowOffset = pxHeight - savedHeight;
                    if (rowOffset == 0)
                    {
                        finalTex.SetPixels32(pixels);
                    }
                    else
                    {
                        Color32[] cropped = new Color32[pxWidth * savedHeight];
                        Array.Copy(pixels, rowOffset * pxWidth, cropped, 0, cropped.Length);
                        finalTex.SetPixels32(cropped);
                    }

                    finalTex.Apply(false, false);
                    File.WriteAllBytes(fullPath, finalTex.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(finalTex);
                }

                return new CaptureSummary(fullPath, pxWidth, savedHeight, 0, 0, 0);
            }
            finally
            {
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(rawTex);
            }
        }

        private static void InvokeGuiViewRepaintImmediately(EditorWindow window)
        {
            object guiView = WindowParentField != null ? WindowParentField.GetValue(window) : null;
            if (guiView == null)
            {
                return;
            }

            MethodInfo repaintImmediate = FindMethodInHierarchy(
                guiView.GetType(),
                "RepaintImmediately",
                Type.EmptyTypes);
            repaintImmediate?.Invoke(guiView, null);
        }

        private static MethodInfo FindMethodInHierarchy(Type startType, string name, Type[] parameterTypes)
        {
            for (Type t = startType; t != null && t != typeof(object); t = t.BaseType)
            {
                MethodInfo method = t.GetMethod(
                    name,
                    InternalInstanceFlags | BindingFlags.DeclaredOnly,
                    null,
                    parameterTypes,
                    null);
                if (method != null)
                {
                    return method;
                }
            }

            return null;
        }

        private static void FlipPixelsVertically(Color32[] pixels, int width, int height)
        {
            int halfHeight = height / 2;
            Color32[] rowBuffer = new Color32[width];
            for (int y = 0; y < halfHeight; y++)
            {
                int topOffset = (height - 1 - y) * width;
                int bottomOffset = y * width;
                Array.Copy(pixels, bottomOffset, rowBuffer, 0, width);
                Array.Copy(pixels, topOffset, pixels, bottomOffset, width);
                Array.Copy(rowBuffer, 0, pixels, topOffset, width);
            }
        }

        private static int ComputeCroppedHeight(Color32[] pixels, int width, int height, int padding)
        {
            if (height <= 64 || width <= 8)
            {
                return height;
            }

            // Sample bottom-row background reference color and scan upward from y = 0 (Texture2D bottom).
            Color32 bg = pixels[width / 2];
            int firstContentRowFromBottom = 0;
            bool foundContent = false;

            for (int y = 0; y < height; y++)
            {
                int rowStart = y * width;
                for (int x = 4; x < width - 4; x++)
                {
                    Color32 c = pixels[rowStart + x];
                    if (Math.Abs(c.r - bg.r) > 6 || Math.Abs(c.g - bg.g) > 6 || Math.Abs(c.b - bg.b) > 6)
                    {
                        firstContentRowFromBottom = y;
                        foundContent = true;
                        break;
                    }
                }

                if (foundContent)
                {
                    break;
                }
            }

            if (!foundContent)
            {
                return height;
            }

            int trimmedBottomRows = Mathf.Max(0, firstContentRowFromBottom - padding);
            return Mathf.Clamp(height - trimmedBottomRows, 120, height);
        }

        private static void DrawAllSurfaceOverlays(
            SurfaceDebugDisplayMode displayMode,
            NavigationAgentType2D agentType,
            float worldUnitsPerPixel,
            ref int drawnSpans,
            ref int drawnEdges)
        {
            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            List<DirectedSurfaceSpan> spanBuffer = new List<DirectedSurfaceSpan>(128);
            string preferredProfileName = agentType != null ? agentType.name : string.Empty;

            for (int s = 0; s < surfaces.Length; s++)
            {
                NavigationSurface2D surface = surfaces[s];
                if (surface == null || !surface.isActiveAndEnabled || !surface.HasValidBake)
                {
                    continue;
                }

                BakedSurfaceData bakedData = surface.BakedAsset.Data;
                spanBuffer.Clear();
                bakedData.CopySpansTo(spanBuffer);
                if (spanBuffer.Count == 0)
                {
                    continue;
                }

                bool isLocal = bakedData.Header.IsLocalSpace;
                IslandTransform2D islandTransform = isLocal
                    ? surface.GetCurrentIslandTransform()
                    : IslandTransform2D.Identity;

                float lineWidth = Mathf.Max(0.055f, worldUnitsPerPixel * 3.8f);
                bool showNormals = displayMode == SurfaceDebugDisplayMode.Geometry
                    || displayMode == SurfaceDebugDisplayMode.Walkability;

                // Draw contour spans and outward normal arrows.
                for (int i = 0; i < spanBuffer.Count; i++)
                {
                    DirectedSurfaceSpan span = spanBuffer[i];
                    Vector2 a = isLocal ? islandTransform.LocalToWorldPoint(span.Start) : span.Start;
                    Vector2 b = isLocal ? islandTransform.LocalToWorldPoint(span.End) : span.End;
                    Vector2 normal = isLocal
                        ? islandTransform.LocalToWorldDirection(span.OutwardNormal)
                        : span.OutwardNormal;

                    Color spanColor = ResolveSpanColor(span, normal, displayMode);
                    DrawThickSegment(a, b, lineWidth, spanColor);
                    drawnSpans++;

                    if (showNormals && span.Length >= 0.45f)
                    {
                        Vector2 mid = (a + b) * 0.5f;
                        Vector2 tip = mid + (normal * 0.34f);
                        DrawArrow(mid, tip, lineWidth * 0.65f, 0.13f, spanColor);
                    }
                }

                if (displayMode != SurfaceDebugDisplayMode.Graph
                    && displayMode != SurfaceDebugDisplayMode.Walkability
                    && displayMode != SurfaceDebugDisplayMode.Clearance)
                {
                    continue;
                }

                BakedGraphVariantData variant = ResolveGraphVariant(bakedData, preferredProfileName);
                if (variant == null)
                {
                    continue;
                }

                DirectedSurfaceSpan[] sharedSpans = spanBuffer.ToArray();
                SurfaceGraph graph = variant.ToSurfaceGraph(sharedSpans, bakedData.Header.GravityDirection);
                float agentHeight = agentType != null ? agentType.Height : 1.0f;
                DrawGraphOverlay(
                    graph,
                    isLocal,
                    islandTransform,
                    displayMode,
                    agentHeight,
                    worldUnitsPerPixel,
                    ref drawnEdges);
            }
        }

        private static void DrawGraphOverlay(
            SurfaceGraph graph,
            bool isLocal,
            in IslandTransform2D islandTransform,
            SurfaceDebugDisplayMode displayMode,
            float agentHeight,
            float worldUnitsPerPixel,
            ref int drawnEdges)
        {
            if (graph == null)
            {
                return;
            }

            float edgeWidth = Mathf.Max(0.048f, worldUnitsPerPixel * 3.2f);
            float nodeRadius = Mathf.Max(0.09f, worldUnitsPerPixel * 5.2f);

            if (displayMode == SurfaceDebugDisplayMode.Clearance)
            {
                DrawClearanceOverlay(graph, isLocal, islandTransform, agentHeight, edgeWidth);
                return;
            }

            if (displayMode == SurfaceDebugDisplayMode.Walkability)
            {
                ReadOnlySpan<WalkableSubspan> subspans = graph.Subspans;
                for (int i = 0; i < subspans.Length; i++)
                {
                    WalkableSubspan sub = subspans[i];
                    if (sub.SpanId < 0 || sub.SpanId >= graph.SpanCount)
                    {
                        continue;
                    }

                    DirectedSurfaceSpan span = graph.GetSpan(sub.SpanId);
                    Vector2 a = Vector2.Lerp(span.Start, span.End, sub.StartT);
                    Vector2 b = Vector2.Lerp(span.Start, span.End, sub.EndT);
                    Vector2 n = span.OutwardNormal;
                    if (isLocal)
                    {
                        a = islandTransform.LocalToWorldPoint(a);
                        b = islandTransform.LocalToWorldPoint(b);
                        n = islandTransform.LocalToWorldDirection(n);
                    }

                    DrawThickSegment(a + (n * 0.06f), b + (n * 0.06f), edgeWidth * 1.45f, WalkableSubspanColor);
                }

                return;
            }

            ReadOnlySpan<SurfaceNode> nodes = graph.Nodes;
            ReadOnlySpan<GraphEdge> edges = graph.Edges;
            for (int i = 0; i < edges.Length; i++)
            {
                GraphEdge edge = edges[i];
                if (!edge.IsEnabled
                    || edge.LinkId >= 0
                    || edge.FromNodeId < 0 || edge.FromNodeId >= nodes.Length
                    || edge.ToNodeId < 0 || edge.ToNodeId >= nodes.Length)
                {
                    continue;
                }

                SurfaceNode from = nodes[edge.FromNodeId];
                SurfaceNode to = nodes[edge.ToNodeId];
                Vector2 p0 = isLocal ? islandTransform.LocalToWorldPoint(from.Position) : from.Position;
                Vector2 p1 = isLocal ? islandTransform.LocalToWorldPoint(to.Position) : to.Position;
                Vector2 n0 = isLocal ? islandTransform.LocalToWorldDirection(from.OutwardNormal) : from.OutwardNormal;
                Vector2 n1 = isLocal ? islandTransform.LocalToWorldDirection(to.OutwardNormal) : to.OutwardNormal;

                p0 += n0 * 0.11f;
                p1 += n1 * 0.11f;

                Color color = edge.Kind == TraversalKind.Step
                    ? GraphStepEdgeColor
                    : (edge.IsOneWay ? GraphOneWayEdgeColor : GraphWalkEdgeColor);

                if (edge.Kind == TraversalKind.Step)
                {
                    DrawParabolicArc(p0, p1, 0.22f, edgeWidth, color, 8);
                }
                else
                {
                    DrawThickSegment(p0, p1, edgeWidth, color);
                }

                drawnEdges++;
            }

            for (int i = 0; i < nodes.Length; i++)
            {
                SurfaceNode node = nodes[i];
                Vector2 p = isLocal ? islandTransform.LocalToWorldPoint(node.Position) : node.Position;
                Vector2 n = isLocal ? islandTransform.LocalToWorldDirection(node.OutwardNormal) : node.OutwardNormal;
                DrawDiamond(p + (n * 0.11f), nodeRadius, GraphNodeColor);
            }
        }

        private static int DrawExplicitLinks(float worldUnitsPerPixel)
        {
            NavigationLink2D[] links = UnityEngine.Object.FindObjectsByType<NavigationLink2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            float lineWidth = Mathf.Max(0.06f, worldUnitsPerPixel * 4.2f);
            float anchorRadius = Mathf.Max(0.13f, worldUnitsPerPixel * 7.0f);
            int count = 0;

            for (int i = 0; i < links.Length; i++)
            {
                NavigationLink2D link = links[i];
                if (link == null || !link.isActiveAndEnabled)
                {
                    continue;
                }

                Vector2 start = link.WorldStart;
                Vector2 end = link.WorldEnd;
                Color color = ResolveLinkColor(link.TraversalKind, link.LinkEnabled);

                if (link.TraversalKind == TraversalKind.Jump)
                {
                    float lift = Mathf.Clamp(Vector2.Distance(start, end) * 0.28f, 0.65f, 2.2f);
                    DrawParabolicArc(start, end, lift, lineWidth, color, 16);
                }
                else
                {
                    DrawThickSegment(start, end, lineWidth, color);
                }

                DrawDiamond(start, anchorRadius, color);
                DrawDiamond(end, anchorRadius, color);
                count++;
            }

            return count;
        }

        private static void DrawObstacles(float worldUnitsPerPixel)
        {
            NavigationObstacle2D[] obstacles = UnityEngine.Object.FindObjectsByType<NavigationObstacle2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            float lineWidth = Mathf.Max(0.06f, worldUnitsPerPixel * 4.0f);
            for (int i = 0; i < obstacles.Length; i++)
            {
                NavigationObstacle2D obs = obstacles[i];
                if (obs == null || !obs.isActiveAndEnabled)
                {
                    continue;
                }

                obs.GetWorldObstacleBox(out Vector2 center, out Vector2 halfExtents, out float rotationRadians);
                float cos = Mathf.Cos(rotationRadians);
                float sin = Mathf.Sin(rotationRadians);
                Vector2 axisX = new Vector2(cos, sin) * halfExtents.x;
                Vector2 axisY = new Vector2(-sin, cos) * halfExtents.y;

                Color color = obs.EffectiveIsBlocking ? ObstacleBlockingColor : ObstacleOpenColor;
                Vector2 bl = center - axisX - axisY;
                Vector2 br = center + axisX - axisY;
                Vector2 tr = center + axisX + axisY;
                Vector2 tl = center - axisX + axisY;

                DrawThickSegment(bl, br, lineWidth, color);
                DrawThickSegment(br, tr, lineWidth, color);
                DrawThickSegment(tr, tl, lineWidth, color);
                DrawThickSegment(tl, bl, lineWidth, color);
                DrawThickSegment(bl, tr, lineWidth * 0.7f, color);
            }
        }

        private static BakedGraphVariantData ResolveGraphVariant(BakedSurfaceData bakedData, string preferredName)
        {
            IReadOnlyList<BakedGraphVariantData> variants = bakedData.GraphVariants;
            if (variants == null || variants.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(preferredName))
            {
                for (int i = 0; i < variants.Count; i++)
                {
                    if (string.Equals(variants[i].ProfileName, preferredName, StringComparison.OrdinalIgnoreCase))
                    {
                        return variants[i];
                    }
                }
            }

            return variants[0];
        }

        private static void DrawClearanceOverlay(
            SurfaceGraph graph,
            bool isLocal,
            in IslandTransform2D islandTransform,
            float agentHeight,
            float lineWidth)
        {
            float reqHeight = Mathf.Max(0.25f, agentHeight);
            float tightThreshold = reqHeight * 1.35f;
            float maxVisualHeight = reqHeight * 1.5f;

            // Mark walkable floor spans with clearance envelopes and blocked floor gaps in vivid red.
            ReadOnlySpan<DirectedSurfaceSpan> spans = graph.Spans;
            ReadOnlySpan<WalkableSubspan> subspans = graph.Subspans;
            bool[] hasSubspan = new bool[spans.Length];

            for (int i = 0; i < subspans.Length; i++)
            {
                WalkableSubspan sub = subspans[i];
                if (sub.SpanId < 0 || sub.SpanId >= spans.Length)
                {
                    continue;
                }

                hasSubspan[sub.SpanId] = true;
                DirectedSurfaceSpan span = spans[sub.SpanId];
                Vector2 a = Vector2.Lerp(span.Start, span.End, sub.StartT);
                Vector2 b = Vector2.Lerp(span.Start, span.End, sub.EndT);
                Vector2 n = span.OutwardNormal;
                if (isLocal)
                {
                    a = islandTransform.LocalToWorldPoint(a);
                    b = islandTransform.LocalToWorldPoint(b);
                    n = islandTransform.LocalToWorldDirection(n);
                }

                float clearance = float.IsInfinity(sub.MeasuredClearance)
                    ? maxVisualHeight
                    : Mathf.Min(sub.MeasuredClearance, maxVisualHeight);
                Color color = sub.MeasuredClearance < reqHeight
                    ? ClearanceBlockedColor
                    : (sub.MeasuredClearance < tightThreshold ? ClearanceTightColor : ClearanceComfortColor);

                DrawThickSegment(a + (n * 0.05f), b + (n * 0.05f), lineWidth * 1.4f, color);
                DrawThickSegment(a + (n * clearance), b + (n * clearance), lineWidth * 0.75f, color);
                DrawThickSegment(a, a + (n * clearance), lineWidth * 0.65f, color);
                DrawThickSegment(b, b + (n * clearance), lineWidth * 0.65f, color);
            }

            // Highlight floor segments that lost walkability due to insufficient headroom (e.g. 1.0m tunnel).
            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                Vector2 a = isLocal ? islandTransform.LocalToWorldPoint(span.Start) : span.Start;
                Vector2 b = isLocal ? islandTransform.LocalToWorldPoint(span.End) : span.End;
                Vector2 n = isLocal ? islandTransform.LocalToWorldDirection(span.OutwardNormal) : span.OutwardNormal;
                if (n.y < 0.7f)
                {
                    continue;
                }

                // Draw blocked gap intervals between subspans on this floor span.
                List<(float s, float e)> covered = new List<(float, float)>(4);
                for (int j = 0; j < subspans.Length; j++)
                {
                    if (subspans[j].SpanId == i)
                    {
                        covered.Add((subspans[j].StartT, subspans[j].EndT));
                    }
                }

                covered.Sort((x, y) => x.s.CompareTo(y.s));
                float cursor = 0f;
                for (int c = 0; c <= covered.Count; c++)
                {
                    float nextStart = c < covered.Count ? covered[c].s : 1f;
                    if (nextStart - cursor > 0.02f)
                    {
                        Vector2 ga = Vector2.Lerp(a, b, cursor);
                        Vector2 gb = Vector2.Lerp(a, b, nextStart);
                        DrawThickSegment(ga + (n * 0.06f), gb + (n * 0.06f), lineWidth * 1.8f, ClearanceBlockedColor);
                        DrawThickSegment(ga + (n * 0.95f), gb + (n * 0.95f), lineWidth * 0.9f, ClearanceBlockedColor);
                        DrawThickSegment(ga + (n * 0.06f), ga + (n * 0.95f), lineWidth * 0.7f, ClearanceBlockedColor);
                        DrawThickSegment(gb + (n * 0.06f), gb + (n * 0.95f), lineWidth * 0.7f, ClearanceBlockedColor);
                    }

                    if (c < covered.Count)
                    {
                        cursor = Mathf.Max(cursor, covered[c].e);
                    }
                }
            }
        }

        private static Color ResolveSpanColor(
            in DirectedSurfaceSpan span,
            Vector2 worldNormal,
            SurfaceDebugDisplayMode mode)
        {
            if (mode == SurfaceDebugDisplayMode.Walkability)
            {
                return BlockedSlopeColor;
            }

            float alpha = mode == SurfaceDebugDisplayMode.Graph ? 0.55f : 0.95f;
            Color baseColor;
            if (worldNormal.y >= 0.5f)
            {
                baseColor = FloorColor;
            }
            else if (worldNormal.y <= -0.5f)
            {
                baseColor = CeilingColor;
            }
            else
            {
                baseColor = WallColor;
            }

            return new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
        }

        private static Color ResolveLinkColor(TraversalKind kind, bool isEnabled)
        {
            if (!isEnabled)
            {
                return LinkDisabledColor;
            }

            switch (kind)
            {
                case TraversalKind.Jump:
                    return LinkJumpColor;
                case TraversalKind.Drop:
                    return LinkDropColor;
                case TraversalKind.Ladder:
                case TraversalKind.Climb:
                case TraversalKind.RidePlatform:
                    return LinkClimbColor;
                default:
                    return GraphOneWayEdgeColor;
            }
        }

        private static void DrawThickSegment(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 delta = b - a;
            float len = delta.magnitude;
            if (len < 1e-4f)
            {
                return;
            }

            Vector2 perp = new Vector2(-delta.y, delta.x) * ((width * 0.5f) / len);
            GL.Begin(GL.QUADS);
            GL.Color(color);
            GL.Vertex3(a.x - perp.x, a.y - perp.y, 0f);
            GL.Vertex3(a.x + perp.x, a.y + perp.y, 0f);
            GL.Vertex3(b.x + perp.x, b.y + perp.y, 0f);
            GL.Vertex3(b.x - perp.x, b.y - perp.y, 0f);
            GL.End();
        }

        private static void DrawArrow(Vector2 start, Vector2 tip, float width, float headSize, Color color)
        {
            DrawThickSegment(start, tip, width, color);
            Vector2 dir = (tip - start).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 basePt = tip - (dir * headSize);

            GL.Begin(GL.TRIANGLES);
            GL.Color(color);
            GL.Vertex3(tip.x, tip.y, 0f);
            GL.Vertex3(basePt.x + (perp.x * headSize * 0.55f), basePt.y + (perp.y * headSize * 0.55f), 0f);
            GL.Vertex3(basePt.x - (perp.x * headSize * 0.55f), basePt.y - (perp.y * headSize * 0.55f), 0f);
            GL.End();
        }

        private static void DrawParabolicArc(
            Vector2 start,
            Vector2 end,
            float arcLift,
            float width,
            Color color,
            int segments)
        {
            Vector2 prev = start;
            for (int i = 1; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector2 curr = Vector2.Lerp(start, end, t);
                curr.y += 4f * arcLift * t * (1f - t);
                DrawThickSegment(prev, curr, width, color);
                prev = curr;
            }
        }

        private static void DrawDiamond(Vector2 center, float radius, Color color)
        {
            GL.Begin(GL.QUADS);
            GL.Color(color);
            GL.Vertex3(center.x, center.y + radius, 0f);
            GL.Vertex3(center.x + radius, center.y, 0f);
            GL.Vertex3(center.x, center.y - radius, 0f);
            GL.Vertex3(center.x - radius, center.y, 0f);
            GL.End();
        }

        private static Material CreateOverlayMaterial()
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            Material mat = new Material(shader);
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            return mat;
        }

        private static string PrepareOutputPath(string outputPngPath)
        {
            if (string.IsNullOrWhiteSpace(outputPngPath))
            {
                throw new ArgumentException("Output PNG path is required.", nameof(outputPngPath));
            }

            string fullPath = Path.GetFullPath(outputPngPath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            return fullPath;
        }
    }
}
