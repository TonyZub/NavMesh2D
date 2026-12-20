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

        [Test]
        public void ShowcaseArtPack_AlphaEdgePixels_HaveNoBrightWhiteHaloArtifacts()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string assetsArtDir = Path.Combine(projectRoot, AssetsArtRelativePath);
            string[] pngFiles = Directory.GetFiles(assetsArtDir, "*.png", SearchOption.AllDirectories);
            Assert.That(pngFiles.Length, Is.GreaterThanOrEqualTo(ExpectedMinimumArtTextures));

            int auditedCount = 0;
            for (int i = 0; i < pngFiles.Length; i++)
            {
                string fullPath = pngFiles[i];
                string fileName = Path.GetFileName(fullPath);

                // Skip intentionally white/emissive glow assets (neutral tintable spirit body, eyes glow, beacon, UI, full-opaque far sky, subtle mist).
                if (IsIntentionallyWhiteOrEmissiveAsset(fileName))
                {
                    continue;
                }

                auditedCount++;
                int brightHaloPixels = CountBrightDesaturatedAlphaEdgePixels(fullPath);
                int maxAllowed = string.Equals(fileName, "Char_Crawler_Sheet.png", StringComparison.Ordinal) ? 10 : 2;

                Assert.That(
                    brightHaloPixels,
                    Is.LessThanOrEqualTo(maxAllowed),
                    fileName + " contains " + brightHaloPixels + " bright white/grey halo pixels on semi-transparent edges (max " + maxAllowed + ").");
            }

            Assert.That(auditedCount, Is.GreaterThanOrEqualTo(18), "Expected at least 18 environment/character textures audited for alpha halos.");
        }

        [Test]
        public void InteractiveShowcaseScene_BackgroundComposition_UsesPanoramicFarMidAndSubtleTiledMist()
        {
            EditorSceneManager.OpenScene(ShowcaseScenePath, OpenSceneMode.Single);

            GameObject farObj = GameObject.Find("BG_Cavern_Far");
            GameObject midObj = GameObject.Find("BG_Cavern_Mid");
            GameObject mistObj = GameObject.Find("BG_Cavern_NearMist");

            Assert.That(farObj, Is.Not.Null, "Missing BG_Cavern_Far.");
            Assert.That(midObj, Is.Not.Null, "Missing BG_Cavern_Mid.");
            Assert.That(mistObj, Is.Not.Null, "Missing BG_Cavern_NearMist.");

            SpriteRenderer farRenderer = farObj.GetComponent<SpriteRenderer>();
            SpriteRenderer midRenderer = midObj.GetComponent<SpriteRenderer>();
            SpriteRenderer mistRenderer = mistObj.GetComponent<SpriteRenderer>();

            Assert.That(farRenderer, Is.Not.Null);
            Assert.That(midRenderer, Is.Not.Null);
            Assert.That(mistRenderer, Is.Not.Null);

            Assert.That(farRenderer.drawMode, Is.Not.EqualTo(SpriteDrawMode.Tiled), "BG_Cavern_Far must be panoramic (non-tiled).");
            Assert.That(midRenderer.drawMode, Is.Not.EqualTo(SpriteDrawMode.Tiled), "BG_Cavern_Mid must be panoramic (non-tiled).");
            Assert.That(mistRenderer.drawMode, Is.EqualTo(SpriteDrawMode.Tiled), "BG_Cavern_NearMist must use SpriteDrawMode.Tiled.");
            Assert.That(mistRenderer.color.a, Is.LessThanOrEqualTo(0.22f), "BG_Cavern_NearMist alpha must stay subtle (<= 0.22).");
        }

        [Test]
        public void InteractiveShowcaseScene_PlatformColliders_AlignWithVisibleTopArtEdgeWithinTolerance()
        {
            const float maxAllowedGapWorldUnits = 0.085f;
            EditorSceneManager.OpenScene(ShowcaseScenePath, OpenSceneMode.Single);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string[] platformNames =
            {
                "Island_JumpLeft_West",
                "Island_JumpLeft_East",
                "Island_JumpCenter",
                "Island_JumpRight",
                "DockLedge_Left",
                "DockLedge_Right",
                "OneWay_StepUp",
                "MovingPlatform_DynamicIsland",
                "Floor_LowerMain"
            };

            var decodedTextures = new Dictionary<string, Texture2D>(16);
            try
            {
                int checkedPlatforms = 0;
                for (int i = 0; i < platformNames.Length; i++)
                {
                    GameObject platform = GameObject.Find(platformNames[i]);
                    Assert.That(platform, Is.Not.Null, "Missing platform in InteractiveShowcase: " + platformNames[i]);

                    Collider2D collider = platform.GetComponent<Collider2D>();
                    Assert.That(collider, Is.Not.Null, platformNames[i] + " must have a Collider2D.");

                    SpriteRenderer visual = FindRepresentativePlatformSpriteRenderer(platform);
                    Assert.That(visual, Is.Not.Null, platformNames[i] + " must have a visual SpriteRenderer.");
                    Assert.That(visual.sprite, Is.Not.Null);

                    float sampleWorldX = visual.transform.position.x;
                    float artTopWorldY = ComputeVisibleTopArtWorldY(projectRoot, visual, decodedTextures);
                    float colliderTopWorldY = EvaluateColliderTopWorldYAtX(collider, sampleWorldX);
                    float verticalDelta = Mathf.Abs(colliderTopWorldY - artTopWorldY);

                    Assert.That(
                        verticalDelta,
                        Is.LessThanOrEqualTo(maxAllowedGapWorldUnits),
                        platformNames[i] + " collider top Y (" + colliderTopWorldY.ToString("F3")
                        + ") diverges from visible top art Y (" + artTopWorldY.ToString("F3")
                        + ") by " + verticalDelta.ToString("F3") + "m (max " + maxAllowedGapWorldUnits.ToString("F3") + "m).");

                    checkedPlatforms++;
                }

                Assert.That(checkedPlatforms, Is.EqualTo(platformNames.Length));
            }
            finally
            {
                foreach (KeyValuePair<string, Texture2D> pair in decodedTextures)
                {
                    if (pair.Value != null)
                    {
                        UnityEngine.Object.DestroyImmediate(pair.Value);
                    }
                }
            }
        }

        [Test]
        public void InteractiveShowcaseScene_BlockCrawlerCeilingLoop_BottomArchColliderMatchesVisibleArtWithinTolerance()
        {
            const float maxAllowedGapWorldUnits = 0.085f;
            const int sampleColumns = 9;
            EditorSceneManager.OpenScene(ShowcaseScenePath, OpenSceneMode.Single);

            GameObject crawlerBlock = GameObject.Find("Block_CrawlerCeilingLoop");
            Assert.That(crawlerBlock, Is.Not.Null, "Missing Block_CrawlerCeilingLoop in InteractiveShowcase.");

            PolygonCollider2D polygon = crawlerBlock.GetComponent<PolygonCollider2D>();
            Assert.That(polygon, Is.Not.Null, "Block_CrawlerCeilingLoop must use PolygonCollider2D matching its underside arch.");

            SpriteRenderer visual = FindRepresentativePlatformSpriteRenderer(crawlerBlock);
            Assert.That(visual, Is.Not.Null, "Block_CrawlerCeilingLoop must have a visual SpriteRenderer.");
            Assert.That(visual.sprite, Is.Not.Null);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var decodedTextures = new Dictionary<string, Texture2D>(2);
            try
            {
                Texture2D decoded = LoadDecodedSpriteTexture(projectRoot, visual.sprite, decodedTextures);
                Color32[] pixels = decoded.GetPixels32();
                int texWidth = decoded.width;
                Rect rect = visual.sprite.rect;
                int minY = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, decoded.height - 1);
                int maxY = Mathf.Clamp(Mathf.RoundToInt(rect.yMax) - 1, minY, decoded.height - 1);

                // 1. Audit the central arch ceiling apex (45%..55%): per-column |colliderY(x) - visibleArtY(x)|
                //    median must stay <= 0.085 m (evaluates curved collider at each column's exact worldX to avoid peak bias).
                int apexMinX = Mathf.Clamp(Mathf.RoundToInt(rect.x + (rect.width * 0.45f)), 0, texWidth - 1);
                int apexMaxX = Mathf.Clamp(Mathf.RoundToInt(rect.x + (rect.width * 0.55f)), apexMinX, texWidth - 1);
                var apexDeltas = new List<float>(apexMaxX - apexMinX + 1);
                for (int x = apexMinX; x <= apexMaxX; x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (pixels[(y * texWidth) + x].a > 32)
                        {
                            float localX = (x - rect.x - visual.sprite.pivot.x) / visual.sprite.pixelsPerUnit;
                            float localY = (y - rect.y - visual.sprite.pivot.y) / visual.sprite.pixelsPerUnit;
                            Vector3 worldPoint = visual.transform.TransformPoint(new Vector3(localX, localY, 0f));
                            float colY = EvaluateColliderBottomWorldYAtX(polygon, worldPoint.x);
                            apexDeltas.Add(Mathf.Abs(colY - worldPoint.y));
                            break;
                        }
                    }
                }

                Assert.That(apexDeltas.Count, Is.GreaterThan(0), "Expected opaque pixels in Block_CrawlerCeilingLoop central arch band.");
                apexDeltas.Sort();
                float medianApexGap = apexDeltas[apexDeltas.Count / 2];
                float apexColliderWorldY = EvaluateColliderBottomWorldYAtX(polygon, visual.transform.position.x);

                Assert.That(
                    medianApexGap,
                    Is.LessThanOrEqualTo(maxAllowedGapWorldUnits),
                    "Block_CrawlerCeilingLoop central arch collider median vertical delta (" + medianApexGap.ToString("F3")
                    + "m) exceeds max tolerance (" + maxAllowedGapWorldUnits.ToString("F3") + "m).");

                // 2. Across the full underside span (15%..85%), ensure the collider never hangs below visible art
                //    into empty air (<= 0.085 m air gap), while allowing thin decorative crystal tips to protrude downward.
                float shoulderLeftColliderY = 0f;
                float shoulderRightColliderY = 0f;
                int verifiedSamples = 0;
                for (int i = 0; i < sampleColumns; i++)
                {
                    float t = Mathf.Lerp(0.15f, 0.85f, i / (float)(sampleColumns - 1));
                    int pixelX = Mathf.Clamp(Mathf.RoundToInt(rect.x + (rect.width * t)), 0, texWidth - 1);
                    float localX = (pixelX - rect.x - visual.sprite.pivot.x) / visual.sprite.pixelsPerUnit;
                    float worldX = visual.transform.TransformPoint(new Vector3(localX, 0f, 0f)).x;

                    int bottomOpaqueRow = -1;
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (pixels[(y * texWidth) + pixelX].a > 32)
                        {
                            bottomOpaqueRow = y;
                            break;
                        }
                    }

                    Assert.That(
                        bottomOpaqueRow,
                        Is.GreaterThanOrEqualTo(0),
                        "Expected opaque pixels in Block_CrawlerCeilingLoop column t=" + t.ToString("F2"));

                    float localBottomY = (bottomOpaqueRow - rect.y - visual.sprite.pivot.y) / visual.sprite.pixelsPerUnit;
                    float artBottomWorldY = visual.transform.TransformPoint(new Vector3(localX, localBottomY, 0f)).y;
                    float colliderBottomWorldY = EvaluateColliderBottomWorldYAtX(polygon, worldX);
                    float airGapBelowArt = artBottomWorldY - colliderBottomWorldY;

                    Assert.That(
                        airGapBelowArt,
                        Is.LessThanOrEqualTo(maxAllowedGapWorldUnits),
                        "Block_CrawlerCeilingLoop collider hangs in empty air below visible underside art at t="
                        + t.ToString("F2") + " (artY=" + artBottomWorldY.ToString("F3")
                        + ", colY=" + colliderBottomWorldY.ToString("F3")
                        + ", airGap=" + airGapBelowArt.ToString("F3") + "m).");

                    if (i == 0)
                    {
                        shoulderLeftColliderY = colliderBottomWorldY;
                    }
                    else if (i == sampleColumns - 1)
                    {
                        shoulderRightColliderY = colliderBottomWorldY;
                    }

                    verifiedSamples++;
                }

                Assert.That(verifiedSamples, Is.EqualTo(sampleColumns));
                Assert.That(
                    apexColliderWorldY - Mathf.Max(shoulderLeftColliderY, shoulderRightColliderY),
                    Is.GreaterThanOrEqualTo(0.50f),
                    "Block_CrawlerCeilingLoop underside collider must follow the curved arch (apex >= 0.50 m above shoulders).");
            }
            finally
            {
                foreach (KeyValuePair<string, Texture2D> pair in decodedTextures)
                {
                    if (pair.Value != null)
                    {
                        UnityEngine.Object.DestroyImmediate(pair.Value);
                    }
                }
            }
        }

        [Test]
        public void InteractiveShowcaseScene_AllSpriteRenderers_UseValidUnlitMaterialWithoutSpriteLitShader()
        {
            EditorSceneManager.OpenScene(ShowcaseScenePath, OpenSceneMode.Single);

            SpriteRenderer[] renderers = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(20));

            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                Material mat = sr.sharedMaterial;
                Assert.That(mat, Is.Not.Null, "Null material on SpriteRenderer: " + GetHierarchyPath(sr.transform));
                Assert.That(mat.shader, Is.Not.Null, "Null shader on SpriteRenderer: " + GetHierarchyPath(sr.transform));

                string shaderName = mat.shader.name ?? string.Empty;
                Assert.That(
                    shaderName.Contains("Error"),
                    Is.False,
                    "Broken/Error shader on SpriteRenderer: " + GetHierarchyPath(sr.transform) + " (" + shaderName + ")");
                Assert.That(
                    shaderName.Contains("Sprite-Lit"),
                    Is.False,
                    "InteractiveShowcase SpriteRenderer must not use Sprite-Lit shader (0 Light2Ds in scene): "
                    + GetHierarchyPath(sr.transform) + " uses " + shaderName);
                Assert.That(
                    shaderName.Contains("Unlit") || string.Equals(shaderName, "Sprites/Default", StringComparison.Ordinal),
                    Is.True,
                    "InteractiveShowcase SpriteRenderer must use an Unlit sprite shader: "
                    + GetHierarchyPath(sr.transform) + " uses " + shaderName);
            }
        }

        private static bool IsIntentionallyWhiteOrEmissiveAsset(string fileName)
        {
            return string.Equals(fileName, "Char_Spirit_Body_Sheet.png", StringComparison.Ordinal)
                || string.Equals(fileName, "Char_Spirit_EyesGlow_Sheet.png", StringComparison.Ordinal)
                || string.Equals(fileName, "FX_TargetBeacon.png", StringComparison.Ordinal)
                || string.Equals(fileName, "UI_BadgeFrame_9Slice.png", StringComparison.Ordinal)
                || string.Equals(fileName, "BG_Cavern_Far.png", StringComparison.Ordinal)
                || string.Equals(fileName, "BG_Cavern_NearMist.png", StringComparison.Ordinal);
        }

        private static int CountBrightDesaturatedAlphaEdgePixels(string pngFullPath)
        {
            byte[] pngBytes = File.ReadAllBytes(pngFullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
            try
            {
                Assert.That(tex.LoadImage(pngBytes, markNonReadable: false), Is.True, "Failed to decode PNG: " + pngFullPath);
                Color32[] pixels = tex.GetPixels32();
                int count = 0;

                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 p = pixels[i];
                    if (p.a < 8 || p.a > 200)
                    {
                        continue;
                    }

                    byte maxC = p.r > p.g ? (p.r > p.b ? p.r : p.b) : (p.g > p.b ? p.g : p.b);
                    byte minC = p.r < p.g ? (p.r < p.b ? p.r : p.b) : (p.g < p.b ? p.g : p.b);
                    if (p.r > 215 && p.g > 215 && p.b > 215 && (maxC - minC) < 25)
                    {
                        count++;
                    }
                }

                return count;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static SpriteRenderer FindRepresentativePlatformSpriteRenderer(GameObject platform)
        {
            SpriteRenderer direct = platform.GetComponent<SpriteRenderer>();
            if (direct != null && direct.sprite != null)
            {
                return direct;
            }

            SpriteRenderer[] children = platform.GetComponentsInChildren<SpriteRenderer>(includeInactive: false);
            if (children.Length == 0)
            {
                return null;
            }

            // Pick a central moss/platform tile closest to the platform's center X.
            float centerX = platform.transform.position.x;
            SpriteRenderer best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].sprite == null)
                {
                    continue;
                }

                float d = Mathf.Abs(children[i].transform.position.x - centerX);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = children[i];
                }
            }

            return best;
        }

        private static Texture2D LoadDecodedSpriteTexture(
            string projectRoot,
            Sprite sprite,
            Dictionary<string, Texture2D> textureCache)
        {
            string assetPath = AssetDatabase.GetAssetPath(sprite.texture);
            Assert.That(assetPath, Is.Not.Null.And.Not.Empty, "Missing asset path for sprite " + sprite.name);

            if (!textureCache.TryGetValue(assetPath, out Texture2D decoded))
            {
                string fullPath = Path.Combine(projectRoot, assetPath);
                decoded = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
                Assert.That(decoded.LoadImage(File.ReadAllBytes(fullPath), markNonReadable: false), Is.True);
                textureCache[assetPath] = decoded;
            }

            return decoded;
        }

        private static float ComputeVisibleTopArtWorldY(
            string projectRoot,
            SpriteRenderer renderer,
            Dictionary<string, Texture2D> textureCache)
        {
            Sprite sprite = renderer.sprite;
            Texture2D decoded = LoadDecodedSpriteTexture(projectRoot, sprite, textureCache);

            Rect rect = sprite.rect;
            int minX = Mathf.Clamp(Mathf.RoundToInt(rect.x + (rect.width * 0.25f)), 0, decoded.width - 1);
            int maxX = Mathf.Clamp(Mathf.RoundToInt(rect.x + (rect.width * 0.75f)), minX, decoded.width - 1);
            int minY = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, decoded.height - 1);
            int maxY = Mathf.Clamp(Mathf.RoundToInt(rect.yMax) - 1, minY, decoded.height - 1);

            Color32[] pixels = decoded.GetPixels32();
            int texWidth = decoded.width;
            var columnTopRows = new List<int>(maxX - minX + 1);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = maxY; y >= minY; y--)
                {
                    if (pixels[(y * texWidth) + x].a > 32)
                    {
                        columnTopRows.Add(y);
                        break;
                    }
                }
            }

            Assert.That(columnTopRows.Count, Is.GreaterThan(0), "No opaque pixels found in central band of " + sprite.name);
            columnTopRows.Sort();
            int medianTopRow = columnTopRows[columnTopRows.Count / 2];

            float localTopY = (medianTopRow - rect.y - sprite.pivot.y) / sprite.pixelsPerUnit;
            return renderer.transform.TransformPoint(new Vector3(0f, localTopY, 0f)).y;
        }

        private static float EvaluateColliderTopWorldYAtX(Collider2D collider, float worldX)
        {
            if (collider is PolygonCollider2D polygon)
            {
                float bestY = float.NegativeInfinity;
                bool foundIntersection = false;
                Transform tr = polygon.transform;

                for (int p = 0; p < polygon.pathCount; p++)
                {
                    Vector2[] pts = polygon.GetPath(p);
                    int n = pts.Length;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 a = tr.TransformPoint(pts[i] + polygon.offset);
                        Vector2 b = tr.TransformPoint(pts[(i + 1) % n] + polygon.offset);

                        float xMin = Mathf.Min(a.x, b.x);
                        float xMax = Mathf.Max(a.x, b.x);
                        if (worldX < xMin - 1e-4f || worldX > xMax + 1e-4f)
                        {
                            continue;
                        }

                        float spanX = b.x - a.x;
                        float yAtX = Mathf.Abs(spanX) > 1e-5f
                            ? Mathf.Lerp(a.y, b.y, Mathf.Clamp01((worldX - a.x) / spanX))
                            : Mathf.Max(a.y, b.y);

                        if (yAtX > bestY)
                        {
                            bestY = yAtX;
                            foundIntersection = true;
                        }
                    }
                }

                if (foundIntersection)
                {
                    return bestY;
                }
            }

            return collider.bounds.max.y;
        }

        private static float EvaluateColliderBottomWorldYAtX(PolygonCollider2D polygon, float worldX)
        {
            float bestY = float.PositiveInfinity;
            bool foundIntersection = false;
            Transform tr = polygon.transform;

            for (int p = 0; p < polygon.pathCount; p++)
            {
                Vector2[] pts = polygon.GetPath(p);
                int n = pts.Length;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = tr.TransformPoint(pts[i] + polygon.offset);
                    Vector2 b = tr.TransformPoint(pts[(i + 1) % n] + polygon.offset);

                    float xMin = Mathf.Min(a.x, b.x);
                    float xMax = Mathf.Max(a.x, b.x);
                    if (worldX < xMin - 1e-4f || worldX > xMax + 1e-4f)
                    {
                        continue;
                    }

                    float spanX = b.x - a.x;
                    float yAtX = Mathf.Abs(spanX) > 1e-5f
                        ? Mathf.Lerp(a.y, b.y, Mathf.Clamp01((worldX - a.x) / spanX))
                        : Mathf.Min(a.y, b.y);

                    if (yAtX < bestY)
                    {
                        bestY = yAtX;
                        foundIntersection = true;
                    }
                }
            }

            Assert.That(foundIntersection, Is.True, "PolygonCollider2D has no underside edge intersecting worldX=" + worldX.ToString("F2"));
            return bestY;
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
