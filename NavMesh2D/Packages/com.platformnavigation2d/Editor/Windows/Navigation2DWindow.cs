// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Central Unity Editor window for baking, inspecting agent types, scene diagnostics, and live telemetry.

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Editor.Baking;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Windows
{
    /// <summary>
    /// Central <see cref="EditorWindow"/> (<c>Window/AI/Navigation 2D</c> and
    /// <c>Tools/Platform Navigation 2D/Navigation 2D Window</c>) aggregating scene surface baking,
    /// project agent types and settings, scene diagnostics, and live runtime telemetry
    /// (see ADR-008 section 3.3 and Plan Section 12).
    /// </summary>
    public sealed class Navigation2DWindow : EditorWindow
    {
        /// <summary>
        /// Tab index for the <c>Surfaces &amp; Baking</c> tab.
        /// </summary>
        public const int TabSurfaces = 0;

        /// <summary>
        /// Tab index for the <c>Agent Types &amp; Areas</c> tab.
        /// </summary>
        public const int TabAgentTypes = 1;

        /// <summary>
        /// Tab index for the <c>Diagnostics</c> tab.
        /// </summary>
        public const int TabDiagnostics = 2;

        /// <summary>
        /// Tab index for the <c>Debug &amp; Telemetry</c> tab.
        /// </summary>
        public const int TabDebugAndTelemetry = 3;

        private const string WindowTitle = "Navigation 2D";
        private const float MinWindowWidth = 420f;
        private const float MinWindowHeight = 320f;
        private const float ActionButtonHeight = 24f;
        private const float SmallButtonWidth = 56f;
        private const float PreviewButtonWidth = 64f;
        private const float FrameFocusSize = 5.0f;
        private const double PlayModeRepaintIntervalSeconds = 0.15;
        private const float BytesPerKilobyte = 1024f;

        private static readonly string HeaderTitleLabel =
            "Platform Navigation 2D  v" + NavigationEditorInfo.PackageVersion;

        private static readonly string[] TabLabels = new string[]
        {
            "Surfaces & Baking",
            "Agent Types & Areas",
            "Diagnostics",
            "Debug & Telemetry"
        };

        private static readonly string[] DisplayModeLabels = new string[]
        {
            "Geometry",
            "Walkability",
            "Clearance",
            "Graph",
            "Links",
            "Runtime"
        };

        private readonly List<NavigationSurface2D> _sceneSurfaces = new List<NavigationSurface2D>(16);
        private readonly List<NavigationAgentType2D> _projectAgentTypes = new List<NavigationAgentType2D>(16);
        private readonly List<NavigationAreaCatalog2D> _projectAreaCatalogs = new List<NavigationAreaCatalog2D>(4);
        private readonly List<NavigationSettings2D> _projectSettings = new List<NavigationSettings2D>(4);
        private readonly List<NavigationWindowDiagnosticEntry> _diagnostics =
            new List<NavigationWindowDiagnosticEntry>(32);
        private readonly List<GeometryDiagnostic> _geometryDiagnosticScratch = new List<GeometryDiagnostic>(16);
        private readonly List<NavigationSurface2D> _batchSurfaceScratch = new List<NavigationSurface2D>(16);
        private readonly Dictionary<int, SurfaceRowCacheEntry> _surfaceRowCache =
            new Dictionary<int, SurfaceRowCacheEntry>(16);
        private readonly Dictionary<int, AgentTypeRowCacheEntry> _agentTypeRowCache =
            new Dictionary<int, AgentTypeRowCacheEntry>(16);
        private readonly Dictionary<int, SettingsRowCacheEntry> _settingsRowCache =
            new Dictionary<int, SettingsRowCacheEntry>(4);
        private readonly Dictionary<int, string> _areaCatalogNameCache =
            new Dictionary<int, string>(4);

        private int _selectedTab;
        private Vector2 _scrollPosition;
        private bool _isSceneCacheDirty = true;
        private bool _isProjectAssetCacheDirty = true;
        private bool _hasRunDiagnostics;
        private int _diagnosticErrors;
        private int _diagnosticWarnings;
        private int _diagnosticInfos;
        private double _nextPlayModeRepaintTime;
        private string _projectAssetsSummaryLabel = string.Empty;
        private string _diagnosticsSummaryLabel = string.Empty;
        private TelemetryDisplayCache _telemetryCache;

        /// <summary>
        /// Active tab index in <c>[TabSurfaces, TabDebugAndTelemetry]</c>.
        /// </summary>
        public int SelectedTab
        {
            get => _selectedTab;
            set => _selectedTab = Mathf.Clamp(value, TabSurfaces, TabDebugAndTelemetry);
        }

        /// <summary>
        /// Number of <see cref="NavigationSurface2D"/> instances discovered in currently open scenes.
        /// </summary>
        public int DiscoveredSurfaceCount
        {
            get
            {
                EnsureSceneCacheUpToDate();
                return _sceneSurfaces.Count;
            }
        }

        /// <summary>
        /// Number of <see cref="NavigationAgentType2D"/> assets discovered in the project.
        /// </summary>
        public int DiscoveredAgentTypeCount
        {
            get
            {
                EnsureProjectAssetCacheUpToDate();
                return _projectAgentTypes.Count;
            }
        }

        /// <summary>
        /// Number of diagnostic entries recorded by the most recent <see cref="RunSceneDiagnostics"/> pass.
        /// </summary>
        public int DiagnosticCount => _diagnostics.Count;

        /// <summary>
        /// Opens or focuses the <see cref="Navigation2DWindow"/> from Unity's Window menu.
        /// </summary>
        /// <returns>Active <see cref="Navigation2DWindow"/> instance.</returns>
        [MenuItem("Window/AI/Navigation 2D", false, 200)]
        public static Navigation2DWindow OpenWindow()
        {
            Navigation2DWindow window = GetWindow<Navigation2DWindow>(utility: false, title: WindowTitle, focus: true);
            window.minSize = new Vector2(MinWindowWidth, MinWindowHeight);
            window.RefreshAllData();
            window.Show();
            return window;
        }

        [MenuItem("Tools/Platform Navigation 2D/Navigation 2D Window", false, 10)]
        private static void OpenWindowFromToolsMenu()
        {
            OpenWindow();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent(WindowTitle);
            minSize = new Vector2(MinWindowWidth, MinWindowHeight);

            EditorApplication.hierarchyChanged += HandleSceneChanged;
            EditorSceneManager.sceneOpened += HandleSceneOpened;
            EditorSceneManager.sceneClosed += HandleSceneClosed;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            Undo.undoRedoPerformed += HandleSceneChanged;
            EditorApplication.update += HandleEditorUpdate;

            RefreshAllData();
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= HandleSceneChanged;
            EditorSceneManager.sceneOpened -= HandleSceneOpened;
            EditorSceneManager.sceneClosed -= HandleSceneClosed;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            Undo.undoRedoPerformed -= HandleSceneChanged;
            EditorApplication.update -= HandleEditorUpdate;
        }

        private void OnGUI()
        {
            DrawHeaderBar();
            _selectedTab = GUILayout.Toolbar(_selectedTab, TabLabels);
            EditorGUILayout.Space(4f);

            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPosition))
            {
                _scrollPosition = scroll.scrollPosition;
                switch (_selectedTab)
                {
                    case TabSurfaces:
                        DrawSurfacesTab();
                        break;
                    case TabAgentTypes:
                        DrawAgentTypesTab();
                        break;
                    case TabDiagnostics:
                        DrawDiagnosticsTab();
                        break;
                    case TabDebugAndTelemetry:
                        DrawDebugAndTelemetryTab();
                        break;
                }
            }
        }

        /// <summary>
        /// Invalidates cached scene and project asset lists so they reload on next inspection or repaint.
        /// </summary>
        public void RefreshAllData()
        {
            _isSceneCacheDirty = true;
            _isProjectAssetCacheDirty = true;
            InvalidateSurfaceRowCache();
            InvalidateProjectRowCaches();
            InvalidateTelemetryCache();
            EnsureSceneCacheUpToDate();
            EnsureProjectAssetCacheUpToDate();
            Repaint();
        }

        /// <summary>
        /// Runs a full scene-wide diagnostic sweep across surfaces, links, obstacles, and world setup.
        /// </summary>
        /// <returns>Total number of diagnostic entries collected.</returns>
        public int RunSceneDiagnostics()
        {
            EnsureSceneCacheUpToDate();
            InvalidateSurfaceRowCache();
            _diagnostics.Clear();
            _diagnosticErrors = 0;
            _diagnosticWarnings = 0;
            _diagnosticInfos = 0;

            ValidateSceneWorldPresence();
            ValidateSceneSurfaces();
            ValidateSceneLinks();
            ValidateSceneObstacles();

            _diagnosticsSummaryLabel =
                "Summary — Errors: " + _diagnosticErrors
                + "  |  Warnings: " + _diagnosticWarnings
                + "  |  Info: " + _diagnosticInfos;
            _hasRunDiagnostics = true;
            Repaint();
            return _diagnostics.Count;
        }

        private void DrawHeaderBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(HeaderTitleLabel, EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                {
                    RefreshAllData();
                    NavigationSurfaceSceneDrawer.ForceRefreshAll();
                }
            }
        }

        private void DrawSurfacesTab()
        {
            EnsureSceneCacheUpToDate();
            DrawBatchBakeToolbar();
            EditorGUILayout.Space(4f);

            if (_sceneSurfaces.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "No active NavigationSurface2D components found in open scenes.",
                    MessageType.Info);
                return;
            }

            for (int i = 0; i < _sceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _sceneSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                DrawSurfaceRow(surface);
            }
        }

        private void DrawBatchBakeToolbar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Bake All Static", GUILayout.Height(ActionButtonHeight)))
                {
                    ExecuteBatchBake(staticOnly: true);
                }

                if (GUILayout.Button("Bake All", GUILayout.Height(ActionButtonHeight)))
                {
                    ExecuteBatchBake(staticOnly: false);
                }

                if (GUILayout.Button("Validate All", GUILayout.Height(ActionButtonHeight)))
                {
                    RunSceneDiagnostics();
                    _selectedTab = TabDiagnostics;
                }

                if (GUILayout.Button("Clear All", GUILayout.Height(ActionButtonHeight)))
                {
                    ExecuteBatchClear();
                }
            }
        }

        private void DrawSurfaceRow(NavigationSurface2D surface)
        {
            SurfaceRowCacheEntry cachedRow = GetOrBuildSurfaceRowCache(surface);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(cachedRow.TitleLabel, EditorStyles.boldLabel);

                    if (GUILayout.Button("Select", EditorStyles.miniButtonLeft, GUILayout.Width(SmallButtonWidth)))
                    {
                        Selection.activeGameObject = surface.gameObject;
                    }

                    if (GUILayout.Button("Frame", EditorStyles.miniButtonMid, GUILayout.Width(SmallButtonWidth)))
                    {
                        Selection.activeGameObject = surface.gameObject;
                        FrameTransformInSceneView(surface.transform);
                    }

                    if (GUILayout.Button("Bake", EditorStyles.miniButtonRight, GUILayout.Width(SmallButtonWidth)))
                    {
                        NavigationSurfaceBakeUtility.Bake(surface);
                        InvalidateSurfaceRowCache();
                        Repaint();
                    }
                }

                EditorGUILayout.LabelField(cachedRow.StatusLabel, EditorStyles.miniLabel);
            }
        }

        private void DrawAgentTypesTab()
        {
            EnsureProjectAssetCacheUpToDate();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(_projectAssetsSummaryLabel, EditorStyles.miniBoldLabel);

                if (GUILayout.Button("Refresh Assets", EditorStyles.miniButton, GUILayout.Width(100f)))
                {
                    _isProjectAssetCacheDirty = true;
                    EnsureProjectAssetCacheUpToDate();
                }
            }

            EditorGUILayout.Space(4f);
            DrawAgentTypesList();
            EditorGUILayout.Space(4f);
            DrawAreaCatalogsList();
            EditorGUILayout.Space(4f);
            DrawSettingsAssetsList();
        }

        private void DrawAgentTypesList()
        {
            EditorGUILayout.LabelField("NavigationAgentType2D Assets", EditorStyles.boldLabel);
            if (_projectAgentTypes.Count == 0)
            {
                EditorGUILayout.HelpBox("No NavigationAgentType2D assets found in project.", MessageType.Info);
                return;
            }

            for (int i = 0; i < _projectAgentTypes.Count; i++)
            {
                NavigationAgentType2D agentType = _projectAgentTypes[i];
                if (agentType == null)
                {
                    continue;
                }

                AgentTypeRowCacheEntry cachedRow = GetOrBuildAgentTypeRowCache(agentType);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(cachedRow.TitleLabel, EditorStyles.boldLabel);

                        if (GUILayout.Button("Select", EditorStyles.miniButtonLeft, GUILayout.Width(SmallButtonWidth)))
                        {
                            Selection.activeObject = agentType;
                            EditorGUIUtility.PingObject(agentType);
                        }

                        if (GUILayout.Button("Preview", EditorStyles.miniButtonRight, GUILayout.Width(PreviewButtonWidth)))
                        {
                            ActivateProfilePreview(agentType);
                        }
                    }

                    EditorGUILayout.LabelField(cachedRow.DetailsLabel, EditorStyles.miniLabel);
                }
            }
        }

        private void DrawAreaCatalogsList()
        {
            EditorGUILayout.LabelField("NavigationAreaCatalog2D Assets", EditorStyles.boldLabel);
            if (_projectAreaCatalogs.Count == 0)
            {
                EditorGUILayout.LabelField("No NavigationAreaCatalog2D assets found.", EditorStyles.miniLabel);
                return;
            }

            for (int i = 0; i < _projectAreaCatalogs.Count; i++)
            {
                NavigationAreaCatalog2D catalog = _projectAreaCatalogs[i];
                if (catalog == null)
                {
                    continue;
                }

                string catalogName = GetOrCacheAreaCatalogName(catalog);
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(catalogName, EditorStyles.miniBoldLabel);
                    if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(SmallButtonWidth)))
                    {
                        Selection.activeObject = catalog;
                        EditorGUIUtility.PingObject(catalog);
                    }
                }
            }
        }

        private void DrawSettingsAssetsList()
        {
            EditorGUILayout.LabelField("NavigationSettings2D Assets", EditorStyles.boldLabel);
            if (_projectSettings.Count == 0)
            {
                EditorGUILayout.LabelField("No NavigationSettings2D assets found.", EditorStyles.miniLabel);
                return;
            }

            for (int i = 0; i < _projectSettings.Count; i++)
            {
                NavigationSettings2D settings = _projectSettings[i];
                if (settings == null)
                {
                    continue;
                }

                SettingsRowCacheEntry cachedRow = GetOrBuildSettingsRowCache(settings);
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(cachedRow.DisplayLabel, EditorStyles.miniLabel);

                    if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(SmallButtonWidth)))
                    {
                        Selection.activeObject = settings;
                        EditorGUIUtility.PingObject(settings);
                    }
                }
            }
        }

        private void DrawDiagnosticsTab()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Run Scene Validation", GUILayout.Height(ActionButtonHeight)))
                {
                    RunSceneDiagnostics();
                }
            }

            EditorGUILayout.Space(4f);
            if (!_hasRunDiagnostics)
            {
                EditorGUILayout.HelpBox(
                    "Click 'Run Scene Validation' to inspect world setup, stale bakes, geometry warnings, off-mesh link snaps, and dynamic obstacles.",
                    MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(_diagnosticsSummaryLabel, EditorStyles.boldLabel);

            if (_diagnostics.Count == 0)
            {
                EditorGUILayout.HelpBox("No issues detected across open scenes.", MessageType.Info);
                return;
            }

            for (int i = 0; i < _diagnostics.Count; i++)
            {
                DrawDiagnosticRow(_diagnostics[i]);
            }
        }

        private static void DrawDiagnosticRow(in NavigationWindowDiagnosticEntry entry)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(entry.FormattedLabel, EditorStyles.wordWrappedMiniLabel);

                if (entry.ContextObject != null
                    && GUILayout.Button("Select", EditorStyles.miniButtonLeft, GUILayout.Width(SmallButtonWidth)))
                {
                    Selection.activeObject = entry.ContextObject;
                }

                if ((entry.HasWorldPosition || entry.ContextObject is Component)
                    && GUILayout.Button("Frame", EditorStyles.miniButtonRight, GUILayout.Width(SmallButtonWidth)))
                {
                    if (entry.HasWorldPosition)
                    {
                        FramePointInSceneView(entry.WorldPosition, entry.PlaneZ);
                    }
                    else if (entry.ContextObject is Component comp)
                    {
                        FrameTransformInSceneView(comp.transform);
                    }
                }
            }
        }

        private void DrawDebugAndTelemetryTab()
        {
            DrawDebugSettingsSection();
            EditorGUILayout.Space(6f);
            DrawLiveTelemetrySection();
        }

        private static void DrawDebugSettingsSection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Scene View Visualization Settings", EditorStyles.boldLabel);

                SurfaceDebugSettings.IsEnabled = EditorGUILayout.ToggleLeft(
                    "Enable Scene View Debug Gizmos",
                    SurfaceDebugSettings.IsEnabled);

                using (new EditorGUI.DisabledScope(!SurfaceDebugSettings.IsEnabled))
                {
                    int currentMode = (int)SurfaceDebugSettings.DisplayMode;
                    int nextMode = EditorGUILayout.Popup("Display Mode", currentMode, DisplayModeLabels);
                    if (nextMode != currentMode)
                    {
                        SurfaceDebugSettings.DisplayMode = (SurfaceDebugDisplayMode)nextMode;
                    }

                    SurfaceDebugSettings.ActiveAgentType = (NavigationAgentType2D)EditorGUILayout.ObjectField(
                        "Active Agent Profile",
                        SurfaceDebugSettings.ActiveAgentType,
                        typeof(NavigationAgentType2D),
                        false);

                    SurfaceDebugSettings.PreferBakedGraphs = EditorGUILayout.ToggleLeft(
                        "Prefer Baked Graph Variants",
                        SurfaceDebugSettings.PreferBakedGraphs);
                    SurfaceDebugSettings.ShowContours = EditorGUILayout.ToggleLeft(
                        "Show Contours",
                        SurfaceDebugSettings.ShowContours);
                    SurfaceDebugSettings.ShowTraversalDirection = EditorGUILayout.ToggleLeft(
                        "Show Traversal Direction",
                        SurfaceDebugSettings.ShowTraversalDirection);
                    SurfaceDebugSettings.ShowOutwardNormals = EditorGUILayout.ToggleLeft(
                        "Show Outward Normals",
                        SurfaceDebugSettings.ShowOutwardNormals);
                    SurfaceDebugSettings.ShowSpanIds = EditorGUILayout.ToggleLeft(
                        "Show Labels (Span / Node / Status)",
                        SurfaceDebugSettings.ShowSpanIds);
                    SurfaceDebugSettings.ShowSurfaceAngles = EditorGUILayout.ToggleLeft(
                        "Show Surface Angles (\u00B0)",
                        SurfaceDebugSettings.ShowSurfaceAngles);
                    SurfaceDebugSettings.ShowDiagnostics = EditorGUILayout.ToggleLeft(
                        "Show Geometry Diagnostics",
                        SurfaceDebugSettings.ShowDiagnostics);
                    SurfaceDebugSettings.ShowObstacles = EditorGUILayout.ToggleLeft(
                        "Show Dynamic Obstacles",
                        SurfaceDebugSettings.ShowObstacles);
                    SurfaceDebugSettings.ShowDynamicBridges = EditorGUILayout.ToggleLeft(
                        "Show Dynamic Inter-Island Bridges",
                        SurfaceDebugSettings.ShowDynamicBridges);
                    SurfaceDebugSettings.ShowUnselectedSurfaces = EditorGUILayout.ToggleLeft(
                        "Show Unselected Surfaces",
                        SurfaceDebugSettings.ShowUnselectedSurfaces);
                    SurfaceDebugSettings.ShowOnlySelectedAgentRuntime = EditorGUILayout.ToggleLeft(
                        "Runtime Mode: Selected Agent Only",
                        SurfaceDebugSettings.ShowOnlySelectedAgentRuntime);

                    SurfaceDebugSettings.NormalLength = EditorGUILayout.Slider(
                        "Normal Length",
                        SurfaceDebugSettings.NormalLength,
                        SurfaceDebugSettings.MinNormalLength,
                        SurfaceDebugSettings.MaxNormalLength);
                    SurfaceDebugSettings.MaxLabelDistance = EditorGUILayout.Slider(
                        "Label Cull Distance",
                        SurfaceDebugSettings.MaxLabelDistance,
                        SurfaceDebugSettings.MinLabelDistanceLimit,
                        SurfaceDebugSettings.MaxLabelDistanceLimit);
                }

                EditorGUILayout.Space(2f);
                if (GUILayout.Button("Reset Visualization Settings", EditorStyles.miniButton))
                {
                    SurfaceDebugSettings.ResetToDefaults();
                }
            }
        }

        private void DrawLiveTelemetrySection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("NavigationWorld2D & Scheduler Telemetry", EditorStyles.boldLabel);

                NavigationWorld2D world = ResolveActiveWorld();
                if (world == null)
                {
                    EditorGUILayout.HelpBox(
                        "No active NavigationWorld2D found in open scenes.",
                        MessageType.Info);
                    return;
                }

                NavigationWorldTelemetrySnapshot snapshot = world.CaptureTelemetrySnapshot();
                UpdateTelemetryCacheIfNeeded(world, snapshot);

                EditorGUILayout.LabelField("World Object", _telemetryCache.WorldName);
                EditorGUILayout.LabelField("Execution Mode", _telemetryCache.ExecutionModeLabel);
                EditorGUILayout.LabelField("Active Agents", _telemetryCache.ActiveAgentsLabel);
                EditorGUILayout.LabelField("Islands / Bridges", _telemetryCache.IslandsAndBridgesLabel);
                EditorGUILayout.LabelField("Obstacles / Topology", _telemetryCache.ObstaclesAndTopologyLabel);
                EditorGUILayout.LabelField("Estimated Graph Memory", _telemetryCache.MemoryLabel);

                EditorGUILayout.Space(2f);
                EditorGUILayout.LabelField("PathRequestScheduler", EditorStyles.miniBoldLabel);
                EditorGUILayout.LabelField("Queue & Batch", _telemetryCache.QueueAndBatchLabel);
                EditorGUILayout.LabelField("Lifetime Counters", _telemetryCache.LifetimeCountersLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Flush Dynamic Updates", GUILayout.Height(ActionButtonHeight)))
                    {
                        world.FlushDynamicUpdates();
                        InvalidateTelemetryCache();
                        NavigationSurfaceSceneDrawer.ForceRefreshAll();
                    }

                    using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                    {
                        if (GUILayout.Button("Process Queue Now", GUILayout.Height(ActionButtonHeight)))
                        {
                            world.ProcessScheduledRequestsNow();
                            InvalidateTelemetryCache();
                        }
                    }
                }
            }
        }

        private void ExecuteBatchBake(bool staticOnly)
        {
            EnsureSceneCacheUpToDate();
            _batchSurfaceScratch.Clear();

            for (int i = 0; i < _sceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _sceneSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (staticOnly && surface.IsDynamicIsland)
                {
                    continue;
                }

                _batchSurfaceScratch.Add(surface);
            }

            if (_batchSurfaceScratch.Count > 0)
            {
                NavigationSurfaceBakeUtility.BakeMultiple(_batchSurfaceScratch.ToArray());
                InvalidateSurfaceRowCache();
                Repaint();
            }
        }

        private void ExecuteBatchClear()
        {
            EnsureSceneCacheUpToDate();
            if (_sceneSurfaces.Count > 0)
            {
                NavigationSurfaceBakeUtility.ClearMultiple(_sceneSurfaces.ToArray());
                InvalidateSurfaceRowCache();
                Repaint();
            }
        }

        private void ValidateSceneWorldPresence()
        {
            NavigationWorld2D world = ResolveActiveWorld();
            if (world == null && _sceneSurfaces.Count > 0)
            {
                AddDiagnostic(
                    MessageType.Warning,
                    "World",
                    "Open scenes contain NavigationSurface2D components but no active NavigationWorld2D.",
                    null,
                    hasPos: false,
                    Vector2.zero,
                    0f);
            }
        }

        private void ValidateSceneSurfaces()
        {
            for (int i = 0; i < _sceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _sceneSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                SurfaceBakeValidationReport report = NavigationSurfaceBakeUtility.Validate(
                    surface,
                    _geometryDiagnosticScratch);
                IslandTransform2D islandTransform = surface.GetCurrentIslandTransform();
                float planeZ = surface.transform.position.z;

                if (!report.HasBakedAsset || report.AssetStatus == BakeValidationStatus.NullData)
                {
                    AddDiagnostic(
                        MessageType.Warning,
                        "Bake",
                        surface.name + " has no baked NavigationBakeAsset2D.",
                        surface,
                        hasPos: false,
                        Vector2.zero,
                        planeZ);
                }
                else if (report.AssetStatus != BakeValidationStatus.Valid)
                {
                    AddDiagnostic(
                        MessageType.Error,
                        "Bake",
                        surface.name + " bake asset failed validation (" + report.AssetStatus + ").",
                        surface,
                        hasPos: false,
                        Vector2.zero,
                        planeZ);
                }
                else if (surface.BakedAsset.IsLocalSpace != surface.IsDynamicIsland)
                {
                    AddDiagnostic(
                        MessageType.Warning,
                        "Bake",
                        surface.name + " bake space mismatches SurfaceMobility (" + surface.Mobility + ").",
                        surface,
                        hasPos: false,
                        Vector2.zero,
                        planeZ);
                }
                else if (report.IsBakeStale)
                {
                    AddDiagnostic(
                        MessageType.Warning,
                        "Bake",
                        surface.name + " static bake is stale relative to current geometry or profiles.",
                        surface,
                        hasPos: false,
                        Vector2.zero,
                        planeZ);
                }

                if (report.UsesZeroGravityFallback)
                {
                    AddDiagnostic(
                        MessageType.Warning,
                        "Gravity",
                        surface.name + " uses fallback gravity (0, -1) because configured gravity is zero.",
                        surface,
                        hasPos: false,
                        Vector2.zero,
                        planeZ);
                }

                for (int d = 0; d < _geometryDiagnosticScratch.Count; d++)
                {
                    GeometryDiagnostic diag = _geometryDiagnosticScratch[d];
                    MessageType severity = diag.Severity == GeometryDiagnosticSeverity.Error
                        ? MessageType.Error
                        : (diag.Severity == GeometryDiagnosticSeverity.Warning ? MessageType.Warning : MessageType.Info);
                    Vector2 worldPos = islandTransform.LocalToWorldPoint(diag.Position);
                    AddDiagnostic(
                        severity,
                        "Geometry",
                        surface.name + " [" + diag.Code + "]: " + diag.Message,
                        surface,
                        hasPos: true,
                        worldPos,
                        planeZ);
                }
            }
        }

        private void ValidateSceneLinks()
        {
            NavigationLink2D[] links = FindObjectsByType<NavigationLink2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < links.Length; i++)
            {
                NavigationLink2D link = links[i];
                if (link == null)
                {
                    continue;
                }

                float planeZ = link.transform.position.z;
                if (!link.LinkEnabled)
                {
                    AddDiagnostic(
                        MessageType.Info,
                        "Link",
                        link.name + " (" + link.TraversalKind + ") is initially disabled.",
                        link,
                        hasPos: true,
                        (link.WorldStart + link.WorldEnd) * 0.5f,
                        planeZ);
                }

                bool startOk = NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                    link.WorldStart,
                    link.MaxAnchorSnapDistance,
                    out _);
                bool endOk = NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                    link.WorldEnd,
                    link.MaxAnchorSnapDistance,
                    out _);

                if (!startOk || !endOk)
                {
                    Vector2 focus = !startOk ? link.WorldStart : link.WorldEnd;
                    AddDiagnostic(
                        MessageType.Warning,
                        "Link",
                        link.name + " has unresolved anchor(s) outside MaxAnchorSnapDistance.",
                        link,
                        hasPos: true,
                        focus,
                        planeZ);
                }
            }
        }

        private void ValidateSceneObstacles()
        {
            NavigationObstacle2D[] obstacles = FindObjectsByType<NavigationObstacle2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < obstacles.Length; i++)
            {
                NavigationObstacle2D obstacle = obstacles[i];
                if (obstacle == null)
                {
                    continue;
                }

                obstacle.GetWorldObstacleBox(out Vector2 center, out _, out _);
                string state = obstacle.EffectiveIsBlocking ? "Blocking" : "Open";
                AddDiagnostic(
                    MessageType.Info,
                    "Obstacle",
                    obstacle.name + " is active (" + state + ").",
                    obstacle,
                    hasPos: true,
                    center,
                    obstacle.transform.position.z);
            }
        }

        private void AddDiagnostic(
            MessageType severity,
            string category,
            string message,
            Object contextObject,
            bool hasPos,
            Vector2 worldPos,
            float planeZ)
        {
            _diagnostics.Add(new NavigationWindowDiagnosticEntry(
                severity,
                category,
                message,
                contextObject,
                hasPos,
                worldPos,
                planeZ));

            if (severity == MessageType.Error)
            {
                _diagnosticErrors++;
            }
            else if (severity == MessageType.Warning)
            {
                _diagnosticWarnings++;
            }
            else
            {
                _diagnosticInfos++;
            }
        }

        private void EnsureSceneCacheUpToDate()
        {
            if (!_isSceneCacheDirty)
            {
                return;
            }

            _isSceneCacheDirty = false;
            _sceneSurfaces.Clear();

            NavigationSurface2D[] found = FindObjectsByType<NavigationSurface2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
            {
                _sceneSurfaces.Add(found[i]);
            }
        }

        private void EnsureProjectAssetCacheUpToDate()
        {
            if (!_isProjectAssetCacheDirty)
            {
                return;
            }

            _isProjectAssetCacheDirty = false;
            LoadAssetsOfType("t:NavigationAgentType2D", _projectAgentTypes);
            LoadAssetsOfType("t:NavigationAreaCatalog2D", _projectAreaCatalogs);
            LoadAssetsOfType("t:NavigationSettings2D", _projectSettings);
            InvalidateProjectRowCaches();
            _projectAssetsSummaryLabel =
                "Project Assets (Agent Types: " + _projectAgentTypes.Count
                + ", Catalogs: " + _projectAreaCatalogs.Count
                + ", Settings: " + _projectSettings.Count + ")";
        }

        private SurfaceRowCacheEntry GetOrBuildSurfaceRowCache(NavigationSurface2D surface)
        {
            int surfaceId = surface.GetInstanceID();
            NavigationBakeAsset2D asset = surface.BakedAsset;
            int assetId = asset != null ? asset.GetInstanceID() : 0;
            int assetRev = asset != null ? asset.Revision : -1;
            int geomVersion = NavigationSurfaceSceneDrawer.GeometryVersion;
            SurfaceMobility mobility = surface.Mobility;
            bool isPlaying = EditorApplication.isPlaying;

            if (_surfaceRowCache.TryGetValue(surfaceId, out SurfaceRowCacheEntry cached)
                && cached.GeometryVersion == geomVersion
                && cached.AssetInstanceId == assetId
                && cached.AssetRevision == assetRev
                && cached.Mobility == mobility
                && cached.IsPlaying == isPlaying)
            {
                return cached;
            }

            string mobilityTag = surface.IsDynamicIsland ? "DynamicIsland" : "Static";
            string statusTag = ResolveSurfaceStatusLabel(surface, checkStaleHash: !isPlaying);
            bool hasPayload = HasPopulatedBakePayload(asset);
            int bakedSpans = hasPayload ? asset.SpanCount : 0;
            int variants = hasPayload ? asset.Data.GraphVariants.Count : 0;

            var updated = new SurfaceRowCacheEntry
            {
                GeometryVersion = geomVersion,
                AssetInstanceId = assetId,
                AssetRevision = assetRev,
                Mobility = mobility,
                IsPlaying = isPlaying,
                TitleLabel = surface.name + "  [" + mobilityTag + "]",
                StatusLabel =
                    "Status: " + statusTag
                    + "  |  Baked Spans: " + bakedSpans
                    + "  |  Variants: " + variants
            };

            _surfaceRowCache[surfaceId] = updated;
            return updated;
        }

        private AgentTypeRowCacheEntry GetOrBuildAgentTypeRowCache(NavigationAgentType2D agentType)
        {
            int instanceId = agentType.GetInstanceID();
            bool isPreviewActive = ReferenceEquals(SurfaceDebugSettings.ActiveAgentType, agentType);
            float radius = agentType.Radius;
            float height = agentType.Height;
            AgentOrientationMode orientationMode = agentType.OrientationMode;
            float maxSlope = agentType.MaxGroundSlopeDegrees;
            float maxStep = agentType.MaxStepHeight;

            if (_agentTypeRowCache.TryGetValue(instanceId, out AgentTypeRowCacheEntry cached)
                && cached.IsPreviewActive == isPreviewActive
                && cached.Radius.Equals(radius)
                && cached.Height.Equals(height)
                && cached.OrientationMode == orientationMode
                && cached.MaxGroundSlopeDegrees.Equals(maxSlope)
                && cached.MaxStepHeight.Equals(maxStep))
            {
                return cached;
            }

            var updated = new AgentTypeRowCacheEntry
            {
                IsPreviewActive = isPreviewActive,
                Radius = radius,
                Height = height,
                OrientationMode = orientationMode,
                MaxGroundSlopeDegrees = maxSlope,
                MaxStepHeight = maxStep,
                TitleLabel = agentType.name + (isPreviewActive ? "  (Active Gizmo Profile)" : string.Empty),
                DetailsLabel =
                    "R: " + radius.ToString("0.00", CultureInfo.InvariantCulture)
                    + "  |  H: " + height.ToString("0.00", CultureInfo.InvariantCulture)
                    + "  |  Mode: " + orientationMode
                    + "  |  Slope: " + maxSlope.ToString("0.#", CultureInfo.InvariantCulture) + "\u00B0"
                    + "  |  Step: " + maxStep.ToString("0.00", CultureInfo.InvariantCulture)
            };

            _agentTypeRowCache[instanceId] = updated;
            return updated;
        }

        private SettingsRowCacheEntry GetOrBuildSettingsRowCache(NavigationSettings2D settings)
        {
            int instanceId = settings.GetInstanceID();
            PathExecutionMode mode = settings.ExecutionMode;
            int maxRequests = settings.MaxPathRequestsPerFrame;
            double maxBudgetMs = settings.MaxPathBudgetMillisecondsPerFrame;

            if (_settingsRowCache.TryGetValue(instanceId, out SettingsRowCacheEntry cached)
                && cached.ExecutionMode == mode
                && cached.MaxRequestsPerFrame == maxRequests
                && cached.MaxBudgetMilliseconds.Equals(maxBudgetMs))
            {
                return cached;
            }

            var updated = new SettingsRowCacheEntry
            {
                ExecutionMode = mode,
                MaxRequestsPerFrame = maxRequests,
                MaxBudgetMilliseconds = maxBudgetMs,
                DisplayLabel =
                    settings.name + "  (" + mode
                    + ", MaxReq:" + maxRequests
                    + ", Budget:" + maxBudgetMs.ToString("0.0", CultureInfo.InvariantCulture) + "ms)"
            };

            _settingsRowCache[instanceId] = updated;
            return updated;
        }

        private string GetOrCacheAreaCatalogName(NavigationAreaCatalog2D catalog)
        {
            int instanceId = catalog.GetInstanceID();
            if (_areaCatalogNameCache.TryGetValue(instanceId, out string cachedName))
            {
                return cachedName;
            }

            string catalogName = catalog.name;
            _areaCatalogNameCache[instanceId] = catalogName;
            return catalogName;
        }

        private void UpdateTelemetryCacheIfNeeded(
            NavigationWorld2D world,
            in NavigationWorldTelemetrySnapshot snapshot)
        {
            int worldId = world.GetInstanceID();
            if (_telemetryCache.IsValid
                && _telemetryCache.WorldInstanceId == worldId
                && _telemetryCache.Snapshot.Equals(snapshot))
            {
                return;
            }

            PathSchedulerTelemetry sched = snapshot.Scheduler;
            float memoryKb = snapshot.EstimatedMemoryBytes / BytesPerKilobyte;
            string worldName = _telemetryCache.IsValid && _telemetryCache.WorldInstanceId == worldId
                ? _telemetryCache.WorldName
                : world.name;

            _telemetryCache = new TelemetryDisplayCache
            {
                IsValid = true,
                WorldInstanceId = worldId,
                Snapshot = snapshot,
                WorldName = worldName,
                ExecutionModeLabel = snapshot.ExecutionMode.ToString(),
                ActiveAgentsLabel = snapshot.ActiveAgents.ToString(CultureInfo.InvariantCulture),
                IslandsAndBridgesLabel =
                    "Islands: " + snapshot.ActiveIslands + "/" + snapshot.Islands
                    + "  |  Bridges: " + snapshot.Bridges
                    + "  |  Profile Worlds: " + snapshot.CachedProfileWorlds,
                ObstaclesAndTopologyLabel =
                    "Blocking: " + snapshot.ActiveObstacles + "/" + snapshot.Obstacles
                    + "  |  Topology v" + snapshot.WorldTopologyVersion,
                MemoryLabel =
                    memoryKb.ToString("0.0", CultureInfo.InvariantCulture) + " KB ("
                    + snapshot.EstimatedMemoryBytes + " B)",
                QueueAndBatchLabel =
                    "Pending: " + sched.PendingCount
                    + "  |  Processed: " + sched.ProcessedInLastBatch
                    + "  |  LastBatch: "
                    + sched.LastBatchDurationMilliseconds.ToString("0.000", CultureInfo.InvariantCulture) + " ms",
                LifetimeCountersLabel =
                    "Completed: " + sched.TotalCompletedCount
                    + "  |  Coalesced: " + sched.CoalescedCount
                    + "  |  Cancelled: " + sched.CancelledCount
                    + "  |  Cap: " + sched.Capacity
            };
        }

        private void InvalidateSurfaceRowCache()
        {
            _surfaceRowCache.Clear();
        }

        private void InvalidateProjectRowCaches()
        {
            _agentTypeRowCache.Clear();
            _settingsRowCache.Clear();
            _areaCatalogNameCache.Clear();
        }

        private void InvalidateTelemetryCache()
        {
            _telemetryCache.IsValid = false;
        }

        private static bool HasPopulatedBakePayload(NavigationBakeAsset2D asset)
        {
            if (asset == null || !asset.HasData)
            {
                return false;
            }

            return asset.FormatVersion != 0
                || asset.SpanCount > 0
                || !asset.ContentHash.IsEmpty;
        }

        private static void LoadAssetsOfType<T>(string filter, List<T> destination) where T : Object
        {
            destination.Clear();
            string[] guids = AssetDatabase.FindAssets(filter);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null)
                {
                    destination.Add(asset);
                }
            }
        }

        private static string ResolveSurfaceStatusLabel(NavigationSurface2D surface, bool checkStaleHash)
        {
            NavigationBakeAsset2D asset = surface.BakedAsset;
            if (!HasPopulatedBakePayload(asset))
            {
                return "Not Baked";
            }

            BakeValidationStatus status = asset.Validate(verifyContentHash: false);
            if (status != BakeValidationStatus.Valid)
            {
                return "Invalid (" + status + ")";
            }

            if (asset.IsLocalSpace != surface.IsDynamicIsland)
            {
                return "Space Mismatch";
            }

            if (!checkStaleHash)
            {
                return "Baked (Play Mode)";
            }

            return surface.IsBakeStale ? "Stale" : "Up to date";
        }

        private static void ActivateProfilePreview(NavigationAgentType2D agentType)
        {
            SurfaceDebugSettings.ActiveAgentType = agentType;
            SurfaceDebugSettings.IsEnabled = true;
            if (SurfaceDebugSettings.DisplayMode == SurfaceDebugDisplayMode.Geometry)
            {
                SurfaceDebugSettings.DisplayMode = SurfaceDebugDisplayMode.Walkability;
            }

            SceneView.RepaintAll();
        }

        private static NavigationWorld2D ResolveActiveWorld()
        {
            if (NavigationWorld2D.Active != null)
            {
                return NavigationWorld2D.Active;
            }

            return FindFirstObjectByType<NavigationWorld2D>();
        }

        private static void FrameTransformInSceneView(Transform targetTransform)
        {
            if (targetTransform == null)
            {
                return;
            }

            Vector3 pos = targetTransform.position;
            FramePointInSceneView(new Vector2(pos.x, pos.y), pos.z);
        }

        private static void FramePointInSceneView(Vector2 worldPoint, float planeZ)
        {
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView == null)
            {
                return;
            }

            sceneView.LookAt(new Vector3(worldPoint.x, worldPoint.y, planeZ), sceneView.rotation, FrameFocusSize);
            sceneView.Repaint();
        }

        private void HandleSceneChanged()
        {
            _isSceneCacheDirty = true;
            InvalidateSurfaceRowCache();
            InvalidateTelemetryCache();
            Repaint();
        }

        private void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            _isSceneCacheDirty = true;
            _hasRunDiagnostics = false;
            _diagnostics.Clear();
            InvalidateSurfaceRowCache();
            InvalidateTelemetryCache();
            Repaint();
        }

        private void HandleSceneClosed(Scene scene)
        {
            _isSceneCacheDirty = true;
            InvalidateSurfaceRowCache();
            InvalidateTelemetryCache();
            Repaint();
        }

        private void HandlePlayModeStateChanged(PlayModeStateChange change)
        {
            InvalidateSurfaceRowCache();
            InvalidateTelemetryCache();
            Repaint();
        }

        private void HandleEditorUpdate()
        {
            if (!EditorApplication.isPlaying || _selectedTab != TabDebugAndTelemetry)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextPlayModeRepaintTime)
            {
                return;
            }

            _nextPlayModeRepaintTime = now + PlayModeRepaintIntervalSeconds;
            Repaint();
        }

        private struct SurfaceRowCacheEntry
        {
            public int GeometryVersion;
            public int AssetInstanceId;
            public int AssetRevision;
            public SurfaceMobility Mobility;
            public bool IsPlaying;
            public string TitleLabel;
            public string StatusLabel;
        }

        private struct AgentTypeRowCacheEntry
        {
            public bool IsPreviewActive;
            public float Radius;
            public float Height;
            public AgentOrientationMode OrientationMode;
            public float MaxGroundSlopeDegrees;
            public float MaxStepHeight;
            public string TitleLabel;
            public string DetailsLabel;
        }

        private struct SettingsRowCacheEntry
        {
            public PathExecutionMode ExecutionMode;
            public int MaxRequestsPerFrame;
            public double MaxBudgetMilliseconds;
            public string DisplayLabel;
        }

        private struct TelemetryDisplayCache
        {
            public bool IsValid;
            public int WorldInstanceId;
            public NavigationWorldTelemetrySnapshot Snapshot;
            public string WorldName;
            public string ExecutionModeLabel;
            public string ActiveAgentsLabel;
            public string IslandsAndBridgesLabel;
            public string ObstaclesAndTopologyLabel;
            public string MemoryLabel;
            public string QueueAndBatchLabel;
            public string LifetimeCountersLabel;
        }
    }
}
