// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Modern uGUI Canvas HUD displaying live showcase NPC statuses and interactive toggle buttons.

using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.AI;
using PlatformNavigation2D.Samples.Player;
using PlatformNavigation2D.Samples.Visuals;
using PlatformNavigation2D.Samples.World;

namespace PlatformNavigation2D.Samples.UI
{
    /// <summary>
    /// Modern Screen-Space Overlay uGUI Canvas HUD for the Interactive Showcase. Displays interactive
    /// buttons (<c>Mode</c>, <c>Bridge Link [E]</c>, <c>Gate [F]</c>, <c>Camera [C]</c>, <c>Paths [V]</c>),
    /// dynamic platform dock status, live rows for all four NPC archetypes, and a compact bottom
    /// controls bar using Unity's built-in <c>LegacyRuntime.ttf</c> (see ShowcaseArtAndUxSpec section 4.6).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleShowcaseHud : MonoBehaviour
    {
        private const int HudSortingOrder = 100;
        private const float RefreshIntervalSeconds = 0.15f;

        private static readonly Color PanelBackgroundColor = new Color(0.05f, 0.09f, 0.16f, 0.88f);
        private static readonly Color ButtonBackgroundColor = new Color(0.14f, 0.23f, 0.36f, 0.95f);
        private static readonly Color TitleColor = new Color(0.49f, 0.97f, 0.90f, 1.0f);
        private static readonly Color HintTextColor = new Color(0.76f, 0.86f, 0.96f, 0.95f);

        [Header("Showcase References")]
        [Tooltip("Showcase player controller exposing interactive hotkeys and toggle handlers.")]
        [SerializeField] private SamplePlayerController2D _player;

        [Tooltip("Toggleable jump bridge link displayed in the HUD.")]
        [SerializeField] private NavigationLink2D _toggleableLink;

        [Tooltip("Optional dynamic door obstacle toggled from the HUD or F key.")]
        [SerializeField] private SampleDoorController2D _doorController;

        [Tooltip("Optional moving platform shuttle whose docking state is displayed live.")]
        [SerializeField] private SampleMovingPlatform2D _movingPlatform;

        [Tooltip("Optional showcase camera toggled from the HUD or C key.")]
        [SerializeField] private SampleShowcaseCamera2D _showcaseCamera;

        [Tooltip("Four showcase NPC brains whose status is rendered live.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Runtime path line visualizer toggled from the HUD.")]
        [SerializeField] private SampleRuntimePathVisualizer2D _pathVisualizer;

        [Tooltip("Optional 9-slice UI frame sprite (UI_BadgeFrame_9Slice).")]
        [SerializeField] private Sprite _frameSprite;

        [Header("Generated uGUI Elements")]
        [SerializeField] private Text _modeButtonLabel;
        [SerializeField] private Text _linkButtonLabel;
        [SerializeField] private Text _doorButtonLabel;
        [SerializeField] private Text _cameraButtonLabel;
        [SerializeField] private Text _pathsButtonLabel;
        [SerializeField] private Text _platformStatusLabel;
        [SerializeField] private Text[] _npcStatusLabels = Array.Empty<Text>();

        private float _nextRefreshTime;

        private void Awake()
        {
            EnsureEventSystemExists();
            if (_modeButtonLabel == null)
            {
                BuildCanvasHierarchy();
            }

            BindButtonListeners();
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (now < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = now + RefreshIntervalSeconds;
            RefreshHudLabels();
        }

        /// <summary>
        /// Binds showcase scene references displayed and controlled by this HUD, building or updating
        /// its Screen-Space Overlay uGUI Canvas cleanly.
        /// </summary>
        public void Configure(
            SamplePlayerController2D player,
            NavigationLink2D toggleableLink,
            SampleNpcBrain2D[] npcBrains,
            SampleRuntimePathVisualizer2D pathVisualizer,
            SampleDoorController2D doorController = null,
            SampleMovingPlatform2D movingPlatform = null,
            SampleShowcaseCamera2D showcaseCamera = null,
            Sprite frameSprite = null)
        {
            _player = player;
            _toggleableLink = toggleableLink;
            _npcBrains = npcBrains ?? Array.Empty<SampleNpcBrain2D>();
            _pathVisualizer = pathVisualizer;
            _doorController = doorController;
            _movingPlatform = movingPlatform;
            _showcaseCamera = showcaseCamera;
            if (frameSprite != null)
            {
                _frameSprite = frameSprite;
            }

            EnsureEventSystemExists();
            BuildCanvasHierarchy();
            BindButtonListeners();
            RefreshHudLabels();
        }

        private void BuildCanvasHierarchy()
        {
            Transform existing = transform.Find("ShowcaseHudCanvas");
            if (existing != null)
            {
                DestroyImmediate(existing.gameObject);
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasObj = new GameObject("ShowcaseHudCanvas");
            canvasObj.transform.SetParent(transform, false);

            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = HudSortingOrder;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            BuildTopLeftPanel(canvasObj.transform, font);
            BuildBottomControlsBar(canvasObj.transform, font);
        }

        private void BuildTopLeftPanel(Transform canvasRoot, Font font)
        {
            int npcCount = _npcBrains != null ? _npcBrains.Length : 0;
            float panelHeight = 166f + (npcCount * 26f);

            GameObject panel = CreatePanel(
                canvasRoot,
                "TopLeftPanel",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -18f),
                new Vector2(540f, panelHeight));

            Text title = CreateText(
                panel.transform,
                "TitleText",
                "Platform Navigation 2D  |  Interactive Showcase",
                font,
                20,
                FontStyle.Bold,
                TitleColor,
                TextAnchor.MiddleLeft,
                new Vector2(16f, -12f),
                new Vector2(508f, 28f));
            title.raycastTarget = false;

            _modeButtonLabel = CreateActionButton(
                panel.transform,
                "Btn_Mode",
                "Mode: Patrol",
                font,
                new Vector2(16f, -48f),
                new Vector2(124f, 34f));

            _linkButtonLabel = CreateActionButton(
                panel.transform,
                "Btn_Link",
                "Link [E]: ON",
                font,
                new Vector2(146f, -48f),
                new Vector2(96f, 34f));

            _doorButtonLabel = CreateActionButton(
                panel.transform,
                "Btn_Door",
                "Gate [F]: OPEN",
                font,
                new Vector2(248f, -48f),
                new Vector2(114f, 34f));

            _cameraButtonLabel = CreateActionButton(
                panel.transform,
                "Btn_Camera",
                "Cam [C]",
                font,
                new Vector2(368f, -48f),
                new Vector2(78f, 34f));

            _pathsButtonLabel = CreateActionButton(
                panel.transform,
                "Btn_Paths",
                "Paths [V]",
                font,
                new Vector2(452f, -48f),
                new Vector2(72f, 34f));

            _platformStatusLabel = CreateText(
                panel.transform,
                "PlatformStatusText",
                "Dynamic Lift: Left Dock  |  Click Arena to Place Target Beacon",
                font,
                14,
                FontStyle.Normal,
                HintTextColor,
                TextAnchor.MiddleLeft,
                new Vector2(16f, -92f),
                new Vector2(508f, 24f));

            _npcStatusLabels = new Text[npcCount];
            for (int i = 0; i < npcCount; i++)
            {
                Color accent = _npcBrains[i] != null ? _npcBrains[i].AccentColor : Color.white;
                _npcStatusLabels[i] = CreateText(
                    panel.transform,
                    "NpcRow_" + i,
                    string.Empty,
                    font,
                    15,
                    FontStyle.Normal,
                    accent,
                    TextAnchor.MiddleLeft,
                    new Vector2(16f, -124f - (i * 26f)),
                    new Vector2(508f, 24f));
            }
        }

        private void BuildBottomControlsBar(Transform canvasRoot, Font font)
        {
            GameObject bar = CreatePanel(
                canvasRoot,
                "BottomControlsBar",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 16f),
                new Vector2(1160f, 38f));

            Text hint = CreateText(
                bar.transform,
                "ControlsHintText",
                "A/D Move  |  Space Jump  |  W/S Ladder  |  Click Arena: Target Beacon  |  "
                + "E Bridge Link  |  F Gate  |  C Camera  |  Scroll Zoom  |  Tab Mode  |  V Paths",
                font,
                15,
                FontStyle.Normal,
                HintTextColor,
                TextAnchor.MiddleCenter,
                new Vector2(16f, -5f),
                new Vector2(1128f, 28f));
            hint.raycastTarget = false;
        }

        private void BindButtonListeners()
        {
            Transform canvas = transform.Find("ShowcaseHudCanvas");
            if (canvas == null)
            {
                return;
            }

            BindButton(canvas, "TopLeftPanel/Btn_Mode", HandleModeClicked);
            BindButton(canvas, "TopLeftPanel/Btn_Link", HandleLinkClicked);
            BindButton(canvas, "TopLeftPanel/Btn_Door", HandleDoorClicked);
            BindButton(canvas, "TopLeftPanel/Btn_Camera", HandleCameraClicked);
            BindButton(canvas, "TopLeftPanel/Btn_Paths", HandlePathsClicked);
        }

        private static void BindButton(Transform root, string path, UnityEngine.Events.UnityAction handler)
        {
            Transform btnTransform = root.Find(path);
            if (btnTransform == null || !btnTransform.TryGetComponent(out Button button))
            {
                return;
            }

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(handler);
        }

        private void HandleModeClicked()
        {
            _player?.ToggleNpcBehaviorMode();
            RefreshHudLabels();
        }

        private void HandleLinkClicked()
        {
            _player?.ToggleBridgeLink();
            RefreshHudLabels();
        }

        private void HandleDoorClicked()
        {
            _player?.ToggleDoor();
            RefreshHudLabels();
        }

        private void HandleCameraClicked()
        {
            _player?.ToggleCameraMode();
            RefreshHudLabels();
        }

        private void HandlePathsClicked()
        {
            if (_pathVisualizer != null)
            {
                _pathVisualizer.IsVisible = !_pathVisualizer.IsVisible;
            }

            RefreshHudLabels();
        }

        private void RefreshHudLabels()
        {
            if (_modeButtonLabel != null)
            {
                SampleNpcMode mode = _npcBrains != null && _npcBrains.Length > 0 && _npcBrains[0] != null
                    ? _npcBrains[0].Mode
                    : SampleNpcMode.Patrol;
                _modeButtonLabel.text = mode == SampleNpcMode.Patrol
                    ? "Mode: Patrol"
                    : (mode == SampleNpcMode.ChasePlayer ? "Mode: Chase" : "Mode: Beacon");
            }

            if (_linkButtonLabel != null)
            {
                bool linkOn = _toggleableLink != null && _toggleableLink.LinkEnabled;
                _linkButtonLabel.text = linkOn ? "Link [E]: ON" : "Link [E]: OFF";
            }

            if (_doorButtonLabel != null)
            {
                bool closed = _doorController != null && _doorController.IsClosed;
                _doorButtonLabel.text = closed ? "Gate [F]: SHUT" : "Gate [F]: OPEN";
            }

            if (_cameraButtonLabel != null)
            {
                string camLabel = _showcaseCamera != null ? _showcaseCamera.ModeLabel : "Overview";
                _cameraButtonLabel.text = "Cam: " + camLabel;
            }

            if (_pathsButtonLabel != null)
            {
                bool visible = _pathVisualizer != null && _pathVisualizer.IsVisible;
                _pathsButtonLabel.text = visible ? "Paths: ON" : "Paths: OFF";
            }

            if (_platformStatusLabel != null)
            {
                string dock = _movingPlatform != null ? _movingPlatform.DockStatusLabel : "Idle";
                _platformStatusLabel.text = "Dynamic Lift: " + dock + "   |   Click Arena to Move Target Beacon";
            }

            if (_npcBrains == null || _npcStatusLabels == null)
            {
                return;
            }

            int count = Mathf.Min(_npcBrains.Length, _npcStatusLabels.Length);
            for (int i = 0; i < count; i++)
            {
                SampleNpcBrain2D brain = _npcBrains[i];
                Text row = _npcStatusLabels[i];
                if (brain == null || row == null)
                {
                    continue;
                }

                NavigationAgent2D agent = brain.Agent;
                if (agent == null)
                {
                    continue;
                }

                ActiveTraversalInfo traversal = agent.CurrentTraversal;
                string action = agent.PathStatus == PathStatus.Unreachable
                    ? "Blocked / Reroute"
                    : (traversal.IsActive ? traversal.Segment.Kind.ToString() : "Surface");
                row.text = brain.DisplayName
                    + "  —  " + agent.PathStatus
                    + "  |  " + action
                    + "  |  Rem: " + agent.RemainingDistance.ToString("F1") + "m";
            }
        }

        private GameObject CreatePanel(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 size)
        {
            var panel = new GameObject(name);
            panel.transform.SetParent(parent, false);

            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Image image = panel.AddComponent<Image>();
            image.sprite = _frameSprite;
            image.type = _frameSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.color = _frameSprite != null ? new Color(1f, 1f, 1f, 0.94f) : PanelBackgroundColor;
            return panel;
        }

        private Text CreateActionButton(
            Transform parent,
            string name,
            string label,
            Font font,
            Vector2 anchoredPos,
            Vector2 size)
        {
            var btnObj = new GameObject(name);
            btnObj.transform.SetParent(parent, false);

            RectTransform rect = btnObj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Image img = btnObj.AddComponent<Image>();
            img.sprite = _frameSprite;
            img.type = _frameSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.color = ButtonBackgroundColor;

            Button button = btnObj.AddComponent<Button>();
            button.targetGraphic = img;

            var textObj = new GameObject("Label");
            textObj.transform.SetParent(btnObj.transform, false);
            RectTransform textRect = textObj.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            Text text = textObj.AddComponent<Text>();
            text.text = label;
            text.font = font;
            text.fontSize = 14;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static Text CreateText(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment,
            Vector2 anchoredPos,
            Vector2 size)
        {
            var textObj = new GameObject(name);
            textObj.transform.SetParent(parent, false);

            RectTransform rect = textObj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Text text = textObj.AddComponent<Text>();
            text.text = content;
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static void EnsureEventSystemExists()
        {
            if (FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            var esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            esObj.AddComponent<InputSystemUIInputModule>();
#else
            esObj.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
