// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Builds and bakes the isolated ScalingCapture.unity stress fixture with 360+ live Scheduled agents.

using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PlatformNavigation2D.Editor.Baking;
using PlatformNavigation2D.MediaProduction.Runtime;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Editor
{
    /// <summary>
    /// Creates and bakes <c>Assets/MediaProduction/Scenes/ScalingCapture.unity</c> for the live
    /// multi-hundred-agent scaling showcase clip without touching <c>Samples~/</c> or Golden scenes.
    /// </summary>
    public static class ScalingCaptureSceneBuilder
    {
        /// <summary>Project-relative path of the generated scaling capture scene.</summary>
        public const string ScenePath = "Assets/MediaProduction/Scenes/ScalingCapture.unity";

        private const string BakeAssetPath = "Assets/MediaProduction/Settings/ScalingCapture_BakeAsset.asset";
        private const string NavSettingsPath = "Assets/MediaProduction/Settings/ScalingCapture_NavSettings.asset";
        private const string GroundWalkerTypePath =
            "Assets/Samples/PlatformNavigation2D/Settings/Showcase_Agent_GroundWalker.asset";
        private const string AreaCatalogPath =
            "Assets/Samples/PlatformNavigation2D/Settings/Showcase_AreaCatalog.asset";
        private const string BgFarPath =
            "Assets/Samples/PlatformNavigation2D/Art/Environment/BG_Cavern_Far.png";
        private const string BgMidPath =
            "Assets/Samples/PlatformNavigation2D/Art/Environment/BG_Cavern_Mid.png";
        private const string BgMistPath =
            "Assets/Samples/PlatformNavigation2D/Art/Environment/BG_Cavern_NearMist.png";
        private const string PlatformSpritePath =
            "Assets/Samples/PlatformNavigation2D/Art/Environment/Env_Platform_MossPlateau.png";
        private const string SpiritBodySheetPath =
            "Assets/Samples/PlatformNavigation2D/Art/Characters/Char_Spirit_Body_Sheet.png";
        private const string SpiritGlowSheetPath =
            "Assets/Samples/PlatformNavigation2D/Art/Characters/Char_Spirit_EyesGlow_Sheet.png";

        private static readonly float[] TierTopYs = new float[] { -2.40f, 0.20f, 2.80f, 5.40f };

        /// <summary>
        /// Rebuilds and bakes <see cref="ScenePath"/> with 4 Ori-styled moss terraces and 360 live agents.
        /// </summary>
        [MenuItem("Tools/Platform Navigation 2D/Media Production/Build ScalingCapture Scene")]
        public static void BuildAndBakeScene()
        {
            EnsureFolder("Assets/MediaProduction/Scenes");
            EnsureFolder("Assets/MediaProduction/Settings");

            NavigationAgentType2D walkerType =
                AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(GroundWalkerTypePath);
            NavigationAreaCatalog2D areaCatalog =
                AssetDatabase.LoadAssetAtPath<NavigationAreaCatalog2D>(AreaCatalogPath);
            Material unlitMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            NavigationSettings2D navSettings = CreateOrUpdateNavSettings(areaCatalog);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            CreateCamera();
            CreateBackdrop(unlitMat);

            GameObject worldObj = new GameObject("NavigationWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.Settings = navSettings;
            world.AreaCatalog = areaCatalog;

            GameObject surfaceRoot = new GameObject("NavigationSurfaceRoot");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(
                walkerType != null ? new[] { walkerType } : System.Array.Empty<NavigationAgentType2D>());

            Sprite platformSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlatformSpritePath);
            for (int i = 0; i < TierTopYs.Length; i++)
            {
                CreateTerracePlatform(surfaceRoot.transform, i, TierTopYs[i], platformSprite, unlitMat);
            }

            NavigationBakeAsset2D bakeAsset = AssetDatabase.LoadAssetAtPath<NavigationBakeAsset2D>(BakeAssetPath);
            if (bakeAsset == null)
            {
                bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
                AssetDatabase.CreateAsset(bakeAsset, BakeAssetPath);
            }

            surface.BakedAsset = bakeAsset;
            NavigationSurfaceBakeUtility.Bake(surface);

            GameObject swarmObj = new GameObject("ScalingSwarmController");
            ScalingCaptureSceneController controller = swarmObj.AddComponent<ScalingCaptureSceneController>();
            Sprite bodySprite = LoadFirstSprite(SpiritBodySheetPath);
            Sprite glowSprite = LoadFirstSprite(SpiritGlowSheetPath);
            controller.Configure(world, walkerType, bodySprite, glowSprite, 360);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        private static NavigationSettings2D CreateOrUpdateNavSettings(NavigationAreaCatalog2D catalog)
        {
            NavigationSettings2D settings = AssetDatabase.LoadAssetAtPath<NavigationSettings2D>(NavSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<NavigationSettings2D>();
                AssetDatabase.CreateAsset(settings, NavSettingsPath);
            }

            SerializedObject so = new SerializedObject(settings);
            SetEnumProperty(so, "_executionMode", (int)PathExecutionMode.Scheduled);
            SetIntProperty(so, "_maxPathRequestsPerFrame", 32);
            SetFloatProperty(so, "_maxPathBudgetMillisecondsPerFrame", 1.5f);
            SetIntProperty(so, "_initialSchedulerCapacity", 512);
            if (catalog != null)
            {
                SerializedProperty catProp = so.FindProperty("_defaultAreaCatalog");
                if (catProp != null)
                {
                    catProp.objectReferenceValue = catalog;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static void CreateCamera()
        {
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.position = new Vector3(0f, 1.4f, -10f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.4f;
            cam.backgroundColor = new Color(0.035f, 0.055f, 0.102f, 1f);
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        private static void CreateBackdrop(Material unlitMat)
        {
            GameObject root = new GameObject("BackgroundCavern");
            CreateBgLayer(root.transform, "BG_Cavern_Far", BgFarPath, new Vector3(0f, 1.4f, 0f),
                new Vector3(5.2f, 4.4f, 1f), new Color(0.85f, 0.90f, 1f, 1f), -30, false, unlitMat);
            CreateBgLayer(root.transform, "BG_Cavern_Mid", BgMidPath, new Vector3(0f, 1.4f, 0f),
                new Vector3(5.0f, 4.0f, 1f), new Color(0.75f, 0.85f, 0.95f, 0.85f), -20, false, unlitMat);
            CreateBgLayer(root.transform, "BG_Cavern_NearMist", BgMistPath, new Vector3(0f, -3.5f, 0f),
                Vector3.one, new Color(0.55f, 0.95f, 1f, 0.14f), -10, true, unlitMat);
        }

        private static void CreateBgLayer(
            Transform parent,
            string name,
            string spritePath,
            Vector3 pos,
            Vector3 scale,
            Color tint,
            int sortingOrder,
            bool tiled,
            Material unlitMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            sr.color = tint;
            sr.sortingOrder = sortingOrder;
            sr.sharedMaterial = unlitMat;
            if (tiled)
            {
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(44f, 4.2f);
            }
        }

        private static void CreateTerracePlatform(
            Transform parent,
            int tierIndex,
            float topSurfaceY,
            Sprite platformSprite,
            Material unlitMat)
        {
            const float terraceWidth = 28.0f;
            const float colliderHeight = 0.72f;
            const float spriteTopOffset = 0.58f;

            GameObject go = new GameObject("Terrace_Tier_" + tierIndex);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, topSurfaceY - (colliderHeight * 0.5f), 0f);

            BoxCollider2D box = go.AddComponent<BoxCollider2D>();
            box.size = new Vector2(terraceWidth, colliderHeight);

            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localPosition = new Vector3(0f, (colliderHeight * 0.5f) - spriteTopOffset, 0f);

            SpriteRenderer sr = vis.AddComponent<SpriteRenderer>();
            sr.sprite = platformSprite;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = new Vector2(terraceWidth, 1.40f);
            sr.sortingOrder = 0;
            sr.sharedMaterial = unlitMat;
        }

        private static Sprite LoadFirstSprite(string assetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite sprite)
                {
                    return sprite;
                }
            }

            return null;
        }

        private static void EnsureFolder(string assetPath)
        {
            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(full);
        }

        private static void SetEnumProperty(SerializedObject so, string propName, int value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.enumValueIndex = value;
            }
        }

        private static void SetIntProperty(SerializedObject so, string propName, int value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.intValue = value;
            }
        }

        private static void SetFloatProperty(SerializedObject so, string propName, float value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.floatValue = value;
            }
        }
    }
}
