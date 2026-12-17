// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Custom Inspector for NavigationSurface2D with Bake/Clear/Validate, stale detection, and diagnostics.

using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Editor.Baking;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Inspectors
{
    /// <summary>
    /// Custom Inspector for <see cref="NavigationSurface2D"/> supporting <c>Bake</c>, <c>Clear</c>,
    /// and <c>Validate</c> workflows, stale-bake detection, per-profile graph statistics,
    /// <see cref="GeometryDiagnostic"/> inspection, <see cref="Undo"/>/<c>Redo</c>, multi-object editing,
    /// and Prefab Mode (see ADR-004, ADR-005, and Plan Section 12).
    /// </summary>
    [CustomEditor(typeof(NavigationSurface2D))]
    [CanEditMultipleObjects]
    public sealed class NavigationSurface2DEditor : UnityEditor.Editor
    {
        private const float ActionButtonHeight = 24f;
        private const float CopyButtonWidth = 46f;
        private const float InspectButtonWidth = 54f;
        private const float FrameButtonWidth = 52f;
        private const float FrameFocusSize = 4.0f;
        private const int ShortHashLength = 12;
        private const int MaxDisplayedDiagnostics = 32;

        private static readonly string[] ExcludedProperties = new string[]
        {
            "m_Script"
        };

        private readonly List<GeometryDiagnostic> _diagnostics = new List<GeometryDiagnostic>(16);

        private bool _hasCachedStatus;
        private int _cachedGeometryVersion = -1;
        private int _cachedAssetInstanceId;
        private int _cachedAssetRevision = -1;
        private SurfaceMobility _cachedMobility;
        private bool _cachedIsPlaying;
        private BakeValidationStatus _cachedAssetStatus;
        private bool _cachedIsStale;
        private bool _cachedZeroGravityFallback;
        private bool _hasValidationRun;
        private SurfaceBakeValidationReport _lastValidationReport;
        private bool _showVariantsFoldout = true;
        private bool _showDiagnosticsFoldout = true;

        private void OnEnable()
        {
            InvalidateCachedStatus();
            Undo.undoRedoPerformed += HandleUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= HandleUndoRedo;
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawScriptHeader();
            DrawBakeStatusSection();
            DrawActionButtonsSection();

            if (!serializedObject.isEditingMultipleObjects)
            {
                NavigationSurface2D surface = (NavigationSurface2D)target;
                DrawBakeStatisticsSection(surface);
                DrawDiagnosticsSection(surface);
            }

            EditorGUILayout.Space(4f);
            DrawPropertiesExcluding(serializedObject, ExcludedProperties);

            if (serializedObject.ApplyModifiedProperties())
            {
                InvalidateCachedStatus();
                NavigationSurfaceSceneDrawer.ForceRefreshAll();
            }
        }

        private void DrawScriptHeader()
        {
            using (new EditorGUI.DisabledScope(true))
            {
                SerializedProperty scriptProp = serializedObject.FindProperty("m_Script");
                if (scriptProp != null)
                {
                    EditorGUILayout.PropertyField(scriptProp);
                }
            }
        }

        private void DrawBakeStatusSection()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.HelpBox(
                    "Editing " + targets.Length + " NavigationSurface2D components. Bake and Clear apply to all selected surfaces.",
                    MessageType.Info);
                return;
            }

            NavigationSurface2D surface = (NavigationSurface2D)target;
            RefreshCachedStatusIfNeeded(surface);

            DrawMobilityBanner(surface);

            NavigationBakeAsset2D asset = surface.BakedAsset;
            if (!HasPopulatedBakePayload(asset))
            {
                EditorGUILayout.HelpBox(
                    surface.IsDynamicIsland
                        ? "Not Baked — no local-space NavigationBakeAsset2D stored. Click Bake to generate a reusable DynamicIsland bake."
                        : "Not Baked — no static NavigationBakeAsset2D data is stored. Click Bake to generate spans and per-profile SurfaceGraphs.",
                    MessageType.Info);
            }
            else if (_cachedAssetStatus != BakeValidationStatus.Valid)
            {
                EditorGUILayout.HelpBox(
                    FormatInvalidBakeMessage(_cachedAssetStatus, asset.FormatVersion),
                    MessageType.Error);
            }
            else if (asset.IsLocalSpace != surface.IsDynamicIsland)
            {
                string bakedSpace = asset.IsLocalSpace ? "DynamicIsland (Local Space)" : "Static (World Space)";
                string targetSpace = surface.IsDynamicIsland ? "DynamicIsland (Local Space)" : "Static (World Space)";
                EditorGUILayout.HelpBox(
                    "Stale / Space Mismatch — linked asset was baked as " + bakedSpace
                    + ", but this surface is configured as " + targetSpace + ". Click Bake to rebuild.",
                    MessageType.Warning);
            }
            else if (_cachedIsStale)
            {
                EditorGUILayout.HelpBox(
                    "Stale — source geometry, settings, gravity, or agent profiles changed since the last bake.",
                    MessageType.Warning);
            }
            else
            {
                string spaceSuffix = asset.IsLocalSpace ? ", Local Space" : ", World Space";
                EditorGUILayout.HelpBox(
                    "Up to date — bake matches current geometry and agent profiles (Format v"
                    + asset.FormatVersion + spaceSuffix + ").",
                    MessageType.Info);
            }

            if (_cachedZeroGravityFallback)
            {
                EditorGUILayout.HelpBox(
                    "Gravity vector is zero or non-finite; falling back to (0, -1) per ADR-003.",
                    MessageType.Warning);
            }
        }

        private static void DrawMobilityBanner(NavigationSurface2D surface)
        {
            if (surface.IsDynamicIsland)
            {
                EditorGUILayout.HelpBox(
                    "Mobility: Dynamic Island (Local Space) — bakes in root-local coordinates for moving platforms and Prefab reuse; moving or rotating the root does not invalidate the bake.",
                    MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "Mobility: Static World (World Space) — bakes directly in world space.",
                    MessageType.None);
            }
        }

        private void DrawActionButtonsSection()
        {
            bool isMulti = serializedObject.isEditingMultipleObjects;
            bool canClear = HasAnyClearableBake();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Bake", GUILayout.Height(ActionButtonHeight)))
                {
                    ExecuteBake();
                }

                using (new EditorGUI.DisabledScope(!canClear))
                {
                    if (GUILayout.Button("Clear", GUILayout.Height(ActionButtonHeight)))
                    {
                        ExecuteClear();
                    }
                }

                using (new EditorGUI.DisabledScope(isMulti))
                {
                    if (GUILayout.Button("Validate", GUILayout.Height(ActionButtonHeight)))
                    {
                        ExecuteValidate();
                    }
                }
            }

            if (EditorApplication.isPlaying && !isMulti)
            {
                NavigationSurface2D surface = (NavigationSurface2D)target;
                if (surface.IsDynamicIsland
                    && GUILayout.Button("Rebuild Dynamic Island (Runtime)", GUILayout.Height(ActionButtonHeight)))
                {
                    surface.RequestLocalRebuild();
                    NavigationWorld2D activeWorld = NavigationWorld2D.Active;
                    if (activeWorld != null)
                    {
                        activeWorld.FlushDynamicUpdates();
                    }

                    NavigationSurfaceSceneDrawer.ForceRefreshAll();
                }
            }
        }

        private void DrawBakeStatisticsSection(NavigationSurface2D surface)
        {
            NavigationBakeAsset2D asset = surface.BakedAsset;
            if (!HasPopulatedBakePayload(asset))
            {
                return;
            }

            BakedSurfaceData data = asset.Data;
            BakedSurfaceHeader header = data.Header;
            IReadOnlyList<BakedGraphVariantData> variants = data.GraphVariants;

            ComputeVariantTotals(variants, out int totalSubspans, out int totalNodes, out int totalEdges);

            EditorGUILayout.Space(3f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Static Bake Summary", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    "Geometry",
                    "Spans: " + data.SpanCount
                    + "  |  Contours: " + header.ContourCount
                    + "  |  Sources: " + header.SourceCount);
                EditorGUILayout.LabelField(
                    "Graph Totals",
                    "Profiles: " + variants.Count
                    + "  |  Subspans: " + totalSubspans
                    + "  |  Nodes: " + totalNodes
                    + "  |  Edges: " + totalEdges);

                DrawHashRow("Source Hash", header.SourceInputHash);
                DrawHashRow("Content Hash", header.ContentHash);

                if (variants.Count > 0)
                {
                    DrawVariantsFoldout(surface, variants);
                }
            }
        }

        private void DrawVariantsFoldout(
            NavigationSurface2D surface,
            IReadOnlyList<BakedGraphVariantData> variants)
        {
            _showVariantsFoldout = EditorGUILayout.Foldout(
                _showVariantsFoldout,
                "Baked Profile Variants (" + variants.Count + ")",
                true);

            if (!_showVariantsFoldout)
            {
                return;
            }

            EditorGUI.indentLevel++;
            for (int i = 0; i < variants.Count; i++)
            {
                BakedGraphVariantData variant = variants[i];
                if (variant == null)
                {
                    continue;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    string displayName = string.IsNullOrEmpty(variant.ProfileName)
                        ? "Profile #" + i
                        : variant.ProfileName;
                    EditorGUILayout.LabelField(
                        displayName,
                        "Sub:" + variant.SubspanCount
                        + "  N:" + variant.NodeCount
                        + "  E:" + variant.EdgeCount,
                        EditorStyles.miniLabel);

                    if (GUILayout.Button("Inspect", EditorStyles.miniButton, GUILayout.Width(InspectButtonWidth)))
                    {
                        InspectBakedVariant(surface, variant);
                    }
                }
            }

            EditorGUI.indentLevel--;
        }

        private void DrawDiagnosticsSection(NavigationSurface2D surface)
        {
            if (!_hasValidationRun && _diagnostics.Count == 0)
            {
                return;
            }

            EditorGUILayout.Space(3f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                string title = _diagnostics.Count == 0
                    ? "Validation: 0 Geometry Diagnostics"
                    : "Geometry Diagnostics (" + _diagnostics.Count + ")";

                _showDiagnosticsFoldout = EditorGUILayout.Foldout(_showDiagnosticsFoldout, title, true);
                if (!_showDiagnosticsFoldout)
                {
                    return;
                }

                if (_hasValidationRun)
                {
                    EditorGUILayout.LabelField(
                        "Live Spans: " + _lastValidationReport.LiveSpanCount
                        + "  |  Errors: " + _lastValidationReport.ErrorCount
                        + "  |  Warnings: " + _lastValidationReport.WarningCount
                        + "  |  Info: " + _lastValidationReport.InfoCount,
                        EditorStyles.miniLabel);
                }

                int displayCount = Mathf.Min(_diagnostics.Count, MaxDisplayedDiagnostics);
                for (int i = 0; i < displayCount; i++)
                {
                    DrawDiagnosticRow(surface, _diagnostics[i]);
                }

                if (_diagnostics.Count > MaxDisplayedDiagnostics)
                {
                    EditorGUILayout.LabelField(
                        "... and " + (_diagnostics.Count - MaxDisplayedDiagnostics) + " more diagnostic(s).",
                        EditorStyles.miniLabel);
                }
            }
        }

        private static void DrawDiagnosticRow(NavigationSurface2D surface, in GeometryDiagnostic diagnostic)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string prefix = "[" + diagnostic.Severity + "] " + diagnostic.Code + ": ";
                EditorGUILayout.LabelField(prefix + diagnostic.Message, EditorStyles.wordWrappedMiniLabel);

                if (GUILayout.Button("Frame", EditorStyles.miniButton, GUILayout.Width(FrameButtonWidth)))
                {
                    FramePointInSceneView(diagnostic.Position, surface.transform.position.z);
                }
            }
        }

        private static void DrawHashRow(string label, BakeHash128 hash)
        {
            string fullHex = hash.ToHexString();
            string shortHex = fullHex.Length > ShortHashLength
                ? fullHex.Substring(0, ShortHashLength) + "..."
                : fullHex;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, shortHex, EditorStyles.miniLabel);
                if (GUILayout.Button("Copy", EditorStyles.miniButton, GUILayout.Width(CopyButtonWidth)))
                {
                    EditorGUIUtility.systemCopyBuffer = fullHex;
                }
            }
        }

        private void ExecuteBake()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                NavigationSurface2D[] surfaces = CollectTargetSurfaces();
                NavigationSurfaceBakeUtility.BakeMultiple(surfaces);
                InvalidateCachedStatus();
                return;
            }

            NavigationSurface2D surface = (NavigationSurface2D)target;
            NavigationSurfaceBakeUtility.Bake(surface, _diagnostics);
            _hasValidationRun = false;
            InvalidateCachedStatus();
        }

        private void ExecuteClear()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                NavigationSurface2D[] surfaces = CollectTargetSurfaces();
                NavigationSurfaceBakeUtility.ClearMultiple(surfaces);
                InvalidateCachedStatus();
                return;
            }

            NavigationSurface2D surface = (NavigationSurface2D)target;
            NavigationSurfaceBakeUtility.Clear(surface);
            _hasValidationRun = false;
            InvalidateCachedStatus();
        }

        private void ExecuteValidate()
        {
            NavigationSurface2D surface = (NavigationSurface2D)target;
            _lastValidationReport = NavigationSurfaceBakeUtility.Validate(surface, _diagnostics);
            _hasValidationRun = true;
            _showDiagnosticsFoldout = true;
            InvalidateCachedStatus();
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }

        private void RefreshCachedStatusIfNeeded(NavigationSurface2D surface)
        {
            NavigationBakeAsset2D asset = surface.BakedAsset;
            int assetId = asset != null ? asset.GetInstanceID() : 0;
            int assetRev = asset != null ? asset.Revision : -1;
            int geomVersion = NavigationSurfaceSceneDrawer.GeometryVersion;
            SurfaceMobility mobility = surface.Mobility;
            bool isPlaying = EditorApplication.isPlaying;

            if (_hasCachedStatus
                && _cachedGeometryVersion == geomVersion
                && _cachedAssetInstanceId == assetId
                && _cachedAssetRevision == assetRev
                && _cachedMobility == mobility
                && _cachedIsPlaying == isPlaying)
            {
                return;
            }

            _hasCachedStatus = true;
            _cachedGeometryVersion = geomVersion;
            _cachedAssetInstanceId = assetId;
            _cachedAssetRevision = assetRev;
            _cachedMobility = mobility;
            _cachedIsPlaying = isPlaying;
            _cachedZeroGravityFallback = NavigationSurfaceBakeUtility.IsUsingZeroGravityFallback(surface);
            _cachedAssetStatus = asset != null
                ? asset.Validate(verifyContentHash: false)
                : BakeValidationStatus.NullData;

            // Skip full collider-hash recomputation during PlayMode to avoid per-frame Editor overhead.
            _cachedIsStale = _cachedAssetStatus != BakeValidationStatus.Valid
                || (!isPlaying && surface.IsBakeStale);
        }

        private void InvalidateCachedStatus()
        {
            _hasCachedStatus = false;
        }

        private void HandleUndoRedo()
        {
            InvalidateCachedStatus();
            Repaint();
        }

        private bool HasAnyClearableBake()
        {
            for (int i = 0; i < targets.Length; i++)
            {
                NavigationSurface2D surface = targets[i] as NavigationSurface2D;
                if (surface != null && HasPopulatedBakePayload(surface.BakedAsset))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasPopulatedBakePayload(NavigationBakeAsset2D asset)
        {
            if (asset == null || !asset.HasData)
            {
                return false;
            }

            // Unity Undo/Redo deserializes cleared [SerializeField] reference-type fields as
            // default-constructed instances (FormatVersion == 0, SpanCount == 0, empty hashes).
            BakedSurfaceHeader header = asset.Header;
            return header.FormatVersion != 0
                || asset.SpanCount > 0
                || header.SourceCount > 0
                || !header.ContentHash.IsEmpty;
        }

        private NavigationSurface2D[] CollectTargetSurfaces()
        {
            NavigationSurface2D[] result = new NavigationSurface2D[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                result[i] = targets[i] as NavigationSurface2D;
            }

            return result;
        }

        private static void InspectBakedVariant(NavigationSurface2D surface, BakedGraphVariantData variant)
        {
            NavigationAgentType2D matched = FindMatchingAgentType(surface, variant.ProfileHash);
            if (matched != null)
            {
                SurfaceDebugSettings.ActiveAgentType = matched;
            }

            SurfaceDebugSettings.IsEnabled = true;
            SurfaceDebugSettings.PreferBakedGraphs = true;
            if (SurfaceDebugSettings.DisplayMode == SurfaceDebugDisplayMode.Geometry)
            {
                SurfaceDebugSettings.DisplayMode = SurfaceDebugDisplayMode.Walkability;
            }

            SceneView.RepaintAll();
        }

        private static NavigationAgentType2D FindMatchingAgentType(
            NavigationSurface2D surface,
            BakeHash128 profileHash)
        {
            IReadOnlyList<NavigationAgentType2D> types = surface.AgentTypes;
            for (int i = 0; i < types.Count; i++)
            {
                NavigationAgentType2D candidate = types[i];
                if (candidate != null && candidate.BakeProfileHash.Equals(profileHash))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static void ComputeVariantTotals(
            IReadOnlyList<BakedGraphVariantData> variants,
            out int totalSubspans,
            out int totalNodes,
            out int totalEdges)
        {
            totalSubspans = 0;
            totalNodes = 0;
            totalEdges = 0;

            for (int i = 0; i < variants.Count; i++)
            {
                BakedGraphVariantData variant = variants[i];
                if (variant == null)
                {
                    continue;
                }

                totalSubspans += variant.SubspanCount;
                totalNodes += variant.NodeCount;
                totalEdges += variant.EdgeCount;
            }
        }

        private static string FormatInvalidBakeMessage(BakeValidationStatus status, int version)
        {
            switch (status)
            {
                case BakeValidationStatus.UnsupportedVersionTooOld:
                    return "Invalid Bake — format v" + version
                        + " is older than minimum supported v" + BakeFormatVersion.MinSupported
                        + ". Click Bake to regenerate.";
                case BakeValidationStatus.UnsupportedVersionTooNew:
                    return "Invalid Bake — format v" + version
                        + " is newer than current v" + BakeFormatVersion.Current
                        + ". Upgrade package or click Bake to overwrite.";
                case BakeValidationStatus.CorruptedData:
                    return "Invalid Bake — payload failed structural or content hash validation. Click Bake to rebuild.";
                default:
                    return "Invalid Bake — status: " + status + ". Click Bake to rebuild.";
            }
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
    }
}
