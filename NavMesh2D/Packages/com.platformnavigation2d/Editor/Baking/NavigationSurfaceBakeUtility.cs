// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Orchestrates static Bake, Clear, and Validate operations for NavigationSurface2D in Unity Editor.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Baking
{
    /// <summary>
    /// Editor utility executing static <c>Bake</c>, <c>Clear</c>, and <c>Validate</c> workflows
    /// for <see cref="NavigationSurface2D"/> components with <see cref="Undo"/>,
    /// <see cref="AssetDatabase"/> persistence, and Prefab Mode support (see ADR-004 and ADR-005).
    /// </summary>
    public static class NavigationSurfaceBakeUtility
    {
        private const string DefaultBakeFolder = "Assets/NavigationBakes";
        private const string BakeSubfolderName = "NavigationBakes";
        private const string BakeAssetSuffix = "_Bake.asset";
        private const string UndoBakeLabel = "Bake Navigation Surface 2D";
        private const string UndoClearLabel = "Clear Navigation Bake 2D";

        private static readonly List<DirectedSurfaceSpan> ValidationSpanScratch =
            new List<DirectedSurfaceSpan>(128);
        private static readonly List<GeometryDiagnostic> ValidationDiagnosticScratch =
            new List<GeometryDiagnostic>(16);

        /// <summary>
        /// Bakes a single <see cref="NavigationSurface2D"/> into its assigned <see cref="NavigationBakeAsset2D"/>,
        /// creating a new asset in the <see cref="AssetDatabase"/> if none is assigned.
        /// </summary>
        /// <param name="surface">Target navigation surface component.</param>
        /// <param name="diagnosticsOut">Optional reusable list cleared and populated with bake-time diagnostics.</param>
        /// <returns>The updated or newly created <see cref="NavigationBakeAsset2D"/>, or <c>null</c> on invalid input.</returns>
        public static NavigationBakeAsset2D Bake(
            NavigationSurface2D surface,
            List<GeometryDiagnostic> diagnosticsOut = null)
        {
            if (surface == null)
            {
                return null;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoBakeLabel);

            NavigationBakeAsset2D asset = EnsureBakeAsset(surface);
            if (asset == null)
            {
                return null;
            }

            BakedSurfaceData bakedData = surface.BuildBakedData(diagnosticsOut);

            Undo.RecordObject(asset, UndoBakeLabel);
            asset.SetBakedData(bakedData);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            Undo.CollapseUndoOperations(undoGroup);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
            return asset;
        }

        /// <summary>
        /// Bakes multiple <see cref="NavigationSurface2D"/> instances as a single undoable operation
        /// with an editor progress bar.
        /// </summary>
        /// <param name="surfaces">Array of surfaces to bake.</param>
        /// <returns>Number of surfaces successfully baked.</returns>
        public static int BakeMultiple(NavigationSurface2D[] surfaces)
        {
            if (surfaces == null || surfaces.Length == 0)
            {
                return 0;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoBakeLabel);

            int bakedCount = 0;
            try
            {
                for (int i = 0; i < surfaces.Length; i++)
                {
                    NavigationSurface2D surface = surfaces[i];
                    if (surface == null)
                    {
                        continue;
                    }

                    float progress = (float)i / surfaces.Length;
                    EditorUtility.DisplayProgressBar(
                        UndoBakeLabel,
                        "Baking " + surface.name + " (" + (i + 1) + "/" + surfaces.Length + ")",
                        progress);

                    NavigationBakeAsset2D asset = EnsureBakeAsset(surface);
                    if (asset == null)
                    {
                        continue;
                    }

                    BakedSurfaceData bakedData = surface.BuildBakedData();
                    Undo.RecordObject(asset, UndoBakeLabel);
                    asset.SetBakedData(bakedData);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                    bakedCount++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Undo.CollapseUndoOperations(undoGroup);
                NavigationSurfaceSceneDrawer.ForceRefreshAll();
            }

            return bakedCount;
        }

        /// <summary>
        /// Clears the baked payload stored in <paramref name="surface"/>'s assigned
        /// <see cref="NavigationBakeAsset2D"/> with full <see cref="Undo"/> support.
        /// </summary>
        /// <param name="surface">Target navigation surface component.</param>
        /// <returns><c>true</c> if an assigned bake asset was cleared; otherwise <c>false</c>.</returns>
        public static bool Clear(NavigationSurface2D surface)
        {
            if (surface == null || surface.BakedAsset == null)
            {
                return false;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoClearLabel);

            NavigationBakeAsset2D asset = surface.BakedAsset;
            Undo.RecordObject(asset, UndoClearLabel);
            asset.Clear();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            Undo.CollapseUndoOperations(undoGroup);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
            return true;
        }

        /// <summary>
        /// Clears baked payloads for multiple <see cref="NavigationSurface2D"/> instances as a single undoable step.
        /// </summary>
        /// <param name="surfaces">Array of surfaces whose assigned bake assets should be cleared.</param>
        /// <returns>Number of bake assets cleared.</returns>
        public static int ClearMultiple(NavigationSurface2D[] surfaces)
        {
            if (surfaces == null || surfaces.Length == 0)
            {
                return 0;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoClearLabel);

            int clearedCount = 0;
            try
            {
                for (int i = 0; i < surfaces.Length; i++)
                {
                    NavigationSurface2D surface = surfaces[i];
                    if (surface == null || surface.BakedAsset == null)
                    {
                        continue;
                    }

                    NavigationBakeAsset2D asset = surface.BakedAsset;
                    Undo.RecordObject(asset, UndoClearLabel);
                    asset.Clear();
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                    clearedCount++;
                }
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
                NavigationSurfaceSceneDrawer.ForceRefreshAll();
            }

            return clearedCount;
        }

        /// <summary>
        /// Validates the linked <see cref="NavigationBakeAsset2D"/>, checks staleness against live geometry
        /// and configured agent types, checks gravity fallback, and collects live <see cref="GeometryDiagnostic"/> records.
        /// </summary>
        /// <param name="surface">Target navigation surface component.</param>
        /// <param name="diagnosticsOut">Optional reusable list cleared and populated with live geometry diagnostics.</param>
        /// <returns>Structured <see cref="SurfaceBakeValidationReport"/> describing current surface state.</returns>
        public static SurfaceBakeValidationReport Validate(
            NavigationSurface2D surface,
            List<GeometryDiagnostic> diagnosticsOut = null)
        {
            if (surface == null)
            {
                diagnosticsOut?.Clear();
                return default;
            }

            List<GeometryDiagnostic> diagBuffer = diagnosticsOut ?? ValidationDiagnosticScratch;
            int liveSpanCount = surface.ExtractSpans(ValidationSpanScratch, diagBuffer);
            CountDiagnostics(diagBuffer, out int errorCount, out int warningCount, out int infoCount);

            BakeHash128 liveSourceHash = surface.ComputeCurrentSourceHash();
            bool usesZeroGravityFallback = IsUsingZeroGravityFallback(surface);

            NavigationBakeAsset2D asset = surface.BakedAsset;
            bool hasBakedAsset = asset != null;
            BakeValidationStatus assetStatus = hasBakedAsset
                ? asset.Validate(verifyContentHash: true)
                : BakeValidationStatus.NullData;

            bool isStale = assetStatus != BakeValidationStatus.Valid
                || !asset.SourceInputHash.Equals(liveSourceHash);

            int formatVersion = 0;
            int bakedSpanCount = 0;
            int sourceCount = 0;
            int contourCount = 0;
            int profileVariantCount = 0;
            int totalSubspans = 0;
            int totalNodes = 0;
            int totalEdges = 0;
            BakeHash128 bakedSourceHash = BakeHash128.Empty;
            BakeHash128 bakedContentHash = BakeHash128.Empty;

            if (hasBakedAsset && asset.HasData)
            {
                BakedSurfaceData data = asset.Data;
                BakedSurfaceHeader header = data.Header;
                formatVersion = header.FormatVersion;
                bakedSpanCount = data.SpanCount;
                sourceCount = header.SourceCount;
                contourCount = header.ContourCount;
                bakedSourceHash = header.SourceInputHash;
                bakedContentHash = header.ContentHash;

                IReadOnlyList<BakedGraphVariantData> variants = data.GraphVariants;
                profileVariantCount = variants.Count;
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

            return new SurfaceBakeValidationReport(
                hasBakedAsset,
                assetStatus,
                isStale,
                usesZeroGravityFallback,
                formatVersion,
                liveSpanCount,
                bakedSpanCount,
                sourceCount,
                contourCount,
                profileVariantCount,
                totalSubspans,
                totalNodes,
                totalEdges,
                errorCount,
                warningCount,
                infoCount,
                liveSourceHash,
                bakedSourceHash,
                bakedContentHash);
        }

        /// <summary>
        /// Checks whether <paramref name="surface"/> is falling back to the default <c>(0, -1)</c>
        /// gravity vector because its configured or global <see cref="Physics2D.gravity"/> is zero or non-finite.
        /// </summary>
        /// <param name="surface">Surface to inspect.</param>
        /// <returns><c>true</c> if a zero or non-finite gravity source triggered the ADR-003 fallback.</returns>
        public static bool IsUsingZeroGravityFallback(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return false;
            }

            Vector2 configured = surface.OverrideGravity ? surface.GravityOverride : Physics2D.gravity;
            if (float.IsNaN(configured.x) || float.IsInfinity(configured.x)
                || float.IsNaN(configured.y) || float.IsInfinity(configured.y))
            {
                return true;
            }

            return configured.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared;
        }

        private static NavigationBakeAsset2D EnsureBakeAsset(NavigationSurface2D surface)
        {
            if (surface.BakedAsset != null)
            {
                return surface.BakedAsset;
            }

            string assetPath = ResolveDefaultBakeAssetPath(surface);
            string folder = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(folder))
            {
                EnsureAssetFolderExists(folder);
            }

            string uniquePath = AssetDatabase.GenerateUniqueAssetPath(assetPath);
            NavigationBakeAsset2D createdAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            AssetDatabase.CreateAsset(createdAsset, uniquePath);

            Undo.RecordObject(surface, UndoBakeLabel);
            surface.BakedAsset = createdAsset;
            EditorUtility.SetDirty(surface);
            PrefabUtility.RecordPrefabInstancePropertyModifications(surface);

            return createdAsset;
        }

        private static string ResolveDefaultBakeAssetPath(NavigationSurface2D surface)
        {
            string baseFolder = DefaultBakeFolder;
            string contextPrefix = string.Empty;

            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null
                && prefabStage.IsPartOfPrefabContents(surface.gameObject)
                && !string.IsNullOrEmpty(prefabStage.assetPath))
            {
                string prefabDir = Path.GetDirectoryName(prefabStage.assetPath)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(prefabDir) && prefabDir.StartsWith("Assets", StringComparison.Ordinal))
                {
                    baseFolder = prefabDir + "/" + BakeSubfolderName;
                }

                contextPrefix = SanitizeFileName(Path.GetFileNameWithoutExtension(prefabStage.assetPath)) + "_";
            }
            else if (PrefabUtility.IsPartOfPrefabAsset(surface.gameObject))
            {
                string prefabAssetPath = AssetDatabase.GetAssetPath(surface.gameObject);
                string prefabDir = !string.IsNullOrEmpty(prefabAssetPath)
                    ? Path.GetDirectoryName(prefabAssetPath)?.Replace('\\', '/')
                    : null;
                if (!string.IsNullOrEmpty(prefabDir) && prefabDir.StartsWith("Assets", StringComparison.Ordinal))
                {
                    baseFolder = prefabDir + "/" + BakeSubfolderName;
                }

                if (!string.IsNullOrEmpty(prefabAssetPath))
                {
                    contextPrefix = SanitizeFileName(Path.GetFileNameWithoutExtension(prefabAssetPath)) + "_";
                }
            }
            else if (surface.gameObject.scene.IsValid() && !string.IsNullOrEmpty(surface.gameObject.scene.path))
            {
                string scenePath = surface.gameObject.scene.path;
                string sceneDir = Path.GetDirectoryName(scenePath)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(sceneDir) && sceneDir.StartsWith("Assets", StringComparison.Ordinal))
                {
                    baseFolder = sceneDir + "/" + BakeSubfolderName;
                }

                contextPrefix = SanitizeFileName(Path.GetFileNameWithoutExtension(scenePath)) + "_";
            }

            string surfaceName = SanitizeFileName(surface.gameObject.name);
            return baseFolder + "/" + contextPrefix + surfaceName + BakeAssetSuffix;
        }

        private static void EnsureAssetFolderExists(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string[] segments = assetFolderPath.Split('/');
            if (segments.Length == 0 || !string.Equals(segments[0], "Assets", StringComparison.Ordinal))
            {
                return;
            }

            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                if (string.IsNullOrEmpty(segments[i]))
                {
                    continue;
                }

                string next = current + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, segments[i]);
                }

                current = next;
            }
        }

        private static string SanitizeFileName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName))
            {
                return "NavigationSurface2D";
            }

            var builder = new StringBuilder(rawName.Length);
            for (int i = 0; i < rawName.Length; i++)
            {
                char ch = rawName[i];
                bool isAllowed = char.IsLetterOrDigit(ch) || ch == '_' || ch == '-';
                builder.Append(isAllowed ? ch : '_');
            }

            return builder.Length > 0 ? builder.ToString() : "NavigationSurface2D";
        }

        private static void CountDiagnostics(
            List<GeometryDiagnostic> diagnostics,
            out int errors,
            out int warnings,
            out int infos)
        {
            errors = 0;
            warnings = 0;
            infos = 0;

            if (diagnostics == null)
            {
                return;
            }

            for (int i = 0; i < diagnostics.Count; i++)
            {
                switch (diagnostics[i].Severity)
                {
                    case GeometryDiagnosticSeverity.Error:
                        errors++;
                        break;
                    case GeometryDiagnosticSeverity.Warning:
                        warnings++;
                        break;
                    default:
                        infos++;
                        break;
                }
            }
        }
    }
}
