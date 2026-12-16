// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: EditMode audit of Ori-style 128 PPU art pack, UPM Samples~ mirror, and InteractiveShowcase scene.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Traversal
{
    /// <summary>
    /// Verifies Sprint 6 Ori-style 2D art pack compliance (<c>128 PPU</c>, <c>Bilinear</c>,
    /// size budgets, 1:1 PNG and GUID mirroring in <c>Samples~/InteractiveShowcase/Art/</c>)
    /// and validates <c>InteractiveShowcase.unity</c> for zero missing sprites/scripts and clean
    /// <see cref="PolygonCollider2D"/> baking (see <c>ShowcaseArtAndUxSpec.md</c> section 5).
    /// </summary>
    [TestFixture]
    public sealed class ShowcaseArtPackAndSceneAuditTests
    {
        private const string AssetsArtRelativePath = "Assets/Samples/PlatformNavigation2D/Art";
        private const string SamplesArtRelativePath = "Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art";
        private const string ShowcaseScenePath = "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";

        private const int ExpectedMinimumArtTextures = 24;
        private const float ExpectedPixelsPerUnit = 128f;
        private const long MaxCharacterSheetBytes = 350L * 1024L;
        private const long MaxBackgroundBytes = 250L * 1024L;
        private const long MaxSingleSpriteBytes = 150L * 1024L;
        private const long MaxTotalArtDirectoryBytes = 6L * 1024L * 1024L;

        private static readonly Regex MetaGuidRegex = new Regex(
            @"^guid:\s*([0-9a-fA-F]{32})\s*$",
            RegexOptions.Multiline | RegexOptions.Compiled);

        private string _initialScenePath;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _initialScenePath = EditorSceneManager.GetActiveScene().path;
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (!string.IsNullOrEmpty(_initialScenePath))
            {
                EditorSceneManager.OpenScene(_initialScenePath, OpenSceneMode.Single);
            }
        }

        [Test]
        public void ShowcaseArtPack_All24Textures_Have128PpuBilinearAndWithinWeightBudget()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string assetsArtDir = Path.Combine(projectRoot, AssetsArtRelativePath);
            Assert.That(Directory.Exists(assetsArtDir), Is.True, "Missing art folder: " + assetsArtDir);

            string[] pngFiles = Directory.GetFiles(assetsArtDir, "*.png", SearchOption.AllDirectories);
            Assert.That(
                pngFiles.Length,
                Is.GreaterThanOrEqualTo(ExpectedMinimumArtTextures),
                "Expected at least 24 Ori-style art textures (4 character sheets + 20 environment/UI).");

            long totalBytes = 0L;
            for (int i = 0; i < pngFiles.Length; i++)
            {
                string fullPath = pngFiles[i];
                string relAssetPath = ToUnityAssetPath(projectRoot, fullPath);
                long fileBytes = new FileInfo(fullPath).Length;
                totalBytes += fileBytes;

                long maxAllowedBytes = ResolveMaxBytesForTexture(relAssetPath);
                Assert.That(
                    fileBytes,
                    Is.LessThanOrEqualTo(maxAllowedBytes),
                    relAssetPath + " exceeds weight budget (" + fileBytes + " B > " + maxAllowedBytes + " B).");

                TextureImporter importer = AssetImporter.GetAtPath(relAssetPath) as TextureImporter;
                Assert.That(importer, Is.Not.Null, "Missing TextureImporter for " + relAssetPath);
                Assert.That(
                    importer.textureType,
                    Is.EqualTo(TextureImporterType.Sprite),
                    relAssetPath + " must be imported as Sprite.");
                Assert.That(
                    importer.spritePixelsPerUnit,
                    Is.EqualTo(ExpectedPixelsPerUnit).Within(0.01f),
                    relAssetPath + " must use 128 PPU.");
                Assert.That(
                    importer.filterMode,
                    Is.EqualTo(FilterMode.Bilinear),
                    relAssetPath + " must use Bilinear filtering (strictly non-pixel-art).");
                Assert.That(
                    importer.mipmapEnabled,
                    Is.False,
                    relAssetPath + " must disable mipmaps.");
                Assert.That(
                    importer.alphaIsTransparency,
                    Is.True,
                    relAssetPath + " must enable alphaIsTransparency.");
            }

            Assert.That(
                totalBytes,
                Is.LessThanOrEqualTo(MaxTotalArtDirectoryBytes),
                "Total Art/ directory weight exceeds 6.0 MB hard budget: " + totalBytes + " B.");

            // Verify sliced sub-sprites on all 4 character sprite sheets.
            AssertMinimumSubSpriteCount(AssetsArtRelativePath + "/Characters/Char_Spirit_Body_Sheet.png", 18);
            AssertMinimumSubSpriteCount(AssetsArtRelativePath + "/Characters/Char_Spirit_EyesGlow_Sheet.png", 18);
            AssertMinimumSubSpriteCount(AssetsArtRelativePath + "/Characters/Char_HeavyBrute_Sheet.png", 8);
            AssertMinimumSubSpriteCount(AssetsArtRelativePath + "/Characters/Char_Crawler_Sheet.png", 8);
        }

        [Test]
        public void ShowcaseArtPack_UpmSamplesMirror_MatchesAssetsByteForByteAndGuidForGuid()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string assetsArtDir = Path.Combine(projectRoot, AssetsArtRelativePath);
            string samplesArtDir = Path.Combine(projectRoot, SamplesArtRelativePath);

            Assert.That(Directory.Exists(assetsArtDir), Is.True, "Missing Assets art directory.");
            Assert.That(Directory.Exists(samplesArtDir), Is.True, "Missing Samples~ art mirror directory.");

            string[] assetPngs = Directory.GetFiles(assetsArtDir, "*.png", SearchOption.AllDirectories);
            string[] samplePngs = Directory.GetFiles(samplesArtDir, "*.png", SearchOption.AllDirectories);
            Assert.That(
                samplePngs.Length,
                Is.EqualTo(assetPngs.Length),
                "PNG count mismatch between Assets/Samples/.../Art and Samples~/InteractiveShowcase/Art.");

            for (int i = 0; i < assetPngs.Length; i++)
            {
                string assetPng = assetPngs[i];
                string relPath = assetPng.Substring(assetsArtDir.Length + 1);
                string mirrorPng = Path.Combine(samplesArtDir, relPath);

                Assert.That(File.Exists(mirrorPng), Is.True, "Missing mirrored PNG in Samples~: " + relPath);

                byte[] assetBytes = File.ReadAllBytes(assetPng);
                byte[] mirrorBytes = File.ReadAllBytes(mirrorPng);
                Assert.That(
                    mirrorBytes.Length,
                    Is.EqualTo(assetBytes.Length),
                    "PNG byte length mismatch for mirrored asset: " + relPath);
                Assert.That(
                    AreBytesEqual(assetBytes, mirrorBytes),
                    Is.True,
                    "PNG byte content mismatch for mirrored asset: " + relPath);

                string assetMeta = assetPng + ".meta";
                string mirrorMeta = mirrorPng + ".meta";
                Assert.That(File.Exists(assetMeta), Is.True, "Missing .meta in Assets: " + relPath);
                Assert.That(File.Exists(mirrorMeta), Is.True, "Missing mirrored .meta in Samples~: " + relPath);

                string assetGuid = ExtractGuid(assetMeta);
                string mirrorGuid = ExtractGuid(mirrorMeta);
                Assert.That(assetGuid, Is.Not.Null.And.Not.Empty, "Invalid GUID in " + assetMeta);
                Assert.That(
                    mirrorGuid,
                    Is.EqualTo(assetGuid),
                    "GUID mismatch between Assets and Samples~ mirror for " + relPath);
            }
        }

        [Test]
        public void InteractiveShowcaseScene_EditModeAudit_HasCleanPolygonBakeLadderAndZeroMissingAssets()
        {
            EditorSceneManager.OpenScene(ShowcaseScenePath, OpenSceneMode.Single);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            Assert.That(world, Is.Not.Null, "InteractiveShowcase must contain NavigationWorld2D.");

            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(2), "InteractiveShowcase must have static + dynamic surfaces.");

            var spans = new List<DirectedSurfaceSpan>(256);
            var diagnostics = new List<GeometryDiagnostic>(16);
            bool foundStaticSurface = false;
            bool foundDynamicSurface = false;

            for (int i = 0; i < surfaces.Length; i++)
            {
                NavigationSurface2D surface = surfaces[i];
                Assert.That(surface.HasValidBake, Is.True, surface.name + " must have a valid baked asset.");
                Assert.That(surface.IsBakeStale, Is.False, surface.name + " bake must not be stale.");

                spans.Clear();
                diagnostics.Clear();
                surface.ExtractSpans(spans, diagnostics);
                Assert.That(
                    diagnostics.Count,
                    Is.EqualTo(0),
                    surface.name + " must extract with 0 diagnostics.");

                if (surface.Mobility == SurfaceMobility.Static)
                {
                    foundStaticSurface = true;
                }
                else if (surface.Mobility == SurfaceMobility.DynamicIsland)
                {
                    foundDynamicSurface = true;
                }
            }

            Assert.That(foundStaticSurface, Is.True, "InteractiveShowcase must have a static NavigationSurface2D.");
            Assert.That(foundDynamicSurface, Is.True, "InteractiveShowcase must have a DynamicIsland NavigationSurface2D.");

            // Verify organic PolygonCollider2D platforms/slopes and bidirectional Ladder NavigationLink2D.
            PolygonCollider2D[] polygons = UnityEngine.Object.FindObjectsByType<PolygonCollider2D>(FindObjectsSortMode.None);
            Assert.That(polygons.Length, Is.GreaterThanOrEqualTo(3), "InteractiveShowcase must use organic PolygonCollider2D geometry.");

            NavigationLink2D[] links = UnityEngine.Object.FindObjectsByType<NavigationLink2D>(FindObjectsSortMode.None);
            bool foundBidirectionalLadder = false;
            for (int i = 0; i < links.Length; i++)
            {
                if (links[i].TraversalKind == TraversalKind.Ladder && links[i].IsBidirectional)
                {
                    foundBidirectionalLadder = true;
                    break;
                }
            }

            Assert.That(foundBidirectionalLadder, Is.True, "InteractiveShowcase must contain a bidirectional TraversalKind.Ladder link.");

            // Audit every GameObject in the scene: 0 missing scripts, 0 missing sprites on SpriteRenderers & UI Images.
            GameObject[] allObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int checkedSpriteRenderers = 0;
            for (int i = 0; i < allObjects.Length; i++)
            {
                GameObject go = allObjects[i];
                Component[] components = go.GetComponents<Component>();
                for (int c = 0; c < components.Length; c++)
                {
                    Component comp = components[c];
                    Assert.That(comp, Is.Not.Null, "Missing script reference detected on GameObject: " + go.name);

                    if (comp is SpriteRenderer renderer)
                    {
                        checkedSpriteRenderers++;
                        Assert.That(
                            renderer.sprite,
                            Is.Not.Null,
                            "Null/Missing Sprite on SpriteRenderer: " + GetHierarchyPath(go.transform));
                    }
                    else if (comp.GetType().FullName == "UnityEngine.UI.Image")
                    {
                        var serialized = new SerializedObject(comp);
                        SerializedProperty spriteProp = serialized.FindProperty("m_Sprite");
                        if (spriteProp != null && spriteProp.objectReferenceInstanceIDValue != 0)
                        {
                            Assert.That(
                                spriteProp.objectReferenceValue,
                                Is.Not.Null,
                                "Broken/Missing UI Image sprite reference on: " + GetHierarchyPath(go.transform));
                        }
                    }
                }
            }

            Assert.That(checkedSpriteRenderers, Is.GreaterThanOrEqualTo(20), "Expected Ori-style SpriteRenderers across InteractiveShowcase.");
        }

        private static void AssertMinimumSubSpriteCount(string assetPath, int expectedCount)
        {
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath);
            int spriteCount = 0;
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Sprite)
                {
                    spriteCount++;
                }
            }

            Assert.That(
                spriteCount,
                Is.GreaterThanOrEqualTo(expectedCount),
                assetPath + " must contain at least " + expectedCount + " sliced sub-sprites (found " + spriteCount + ").");
        }

        private static long ResolveMaxBytesForTexture(string relAssetPath)
        {
            if (relAssetPath.Contains("/Characters/"))
            {
                return MaxCharacterSheetBytes;
            }

            if (Path.GetFileName(relAssetPath).StartsWith("BG_Cavern_", StringComparison.Ordinal))
            {
                return MaxBackgroundBytes;
            }

            return MaxSingleSpriteBytes;
        }

        private static string ToUnityAssetPath(string projectRoot, string fullPath)
        {
            string relative = fullPath.Substring(projectRoot.Length + 1);
            return relative.Replace('\\', '/');
        }

        private static string ExtractGuid(string metaFilePath)
        {
            string content = File.ReadAllText(metaFilePath);
            Match match = MetaGuidRegex.Match(content);
            return match.Success ? match.Groups[1].Value : string.Empty;
        }

        private static bool AreBytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetHierarchyPath(Transform transform)
        {
            string path = transform.name;
            Transform parent = transform.parent;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }

            return path;
        }
    }
}
