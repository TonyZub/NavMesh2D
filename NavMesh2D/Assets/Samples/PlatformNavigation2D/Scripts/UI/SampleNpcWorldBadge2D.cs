// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Horizontal world-space uGUI badge hovering above each showcase NPC with live action state.

using UnityEngine;
using UnityEngine.UI;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.Adapters;
using PlatformNavigation2D.Samples.AI;

namespace PlatformNavigation2D.Samples.UI
{
    /// <summary>
    /// World-Space uGUI floating badge hovering above a showcase NPC. Pins world rotation to
    /// <see cref="Quaternion.identity"/> in <c>LateUpdate</c> so labels over <c>Wall / Ceiling Crawler</c>
    /// stay upright and horizontal even on 90 deg walls and 180 deg ceilings (see ShowcaseArtAndUxSpec 4.5).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleNpcWorldBadge2D : MonoBehaviour
    {
        private const int BadgeSortingOrder = 35;
        private const float WorldCanvasScale = 0.01f;
        private const float MinStatusRefreshSeconds = 0.15f;

        private static readonly Color FrameTint = new Color(0.06f, 0.10f, 0.18f, 0.86f);
        private static readonly Color ActionTextColor = new Color(0.86f, 0.94f, 1.0f, 1.0f);

        [Tooltip("Target NPC brain whose archetype name, color, and NavigationAgent2D state are displayed.")]
        [SerializeField] private SampleNpcBrain2D _npcBrain;

        [Tooltip("Vertical world-space offset above the NPC root position.")]
        [SerializeField] private float _verticalOffset = 0.95f;

        [Tooltip("Optional 9-slice badge background frame sprite (UI_BadgeFrame_9Slice).")]
        [SerializeField] private Sprite _frameSprite;

        [Tooltip("Name label Text component.")]
        [SerializeField] private Text _nameLabel;

        [Tooltip("Live semantic action Text component.")]
        [SerializeField] private Text _actionLabel;

        private SampleCrawlerMovementAdapter2D _crawlerAdapter;
        private Transform _targetTransform;
        private string _lastActionText = string.Empty;
        private float _nextRefreshTime;

        private void Awake()
        {
            ResolveTargetReferences();
            ApplyStaticIdentity();
        }

        private void LateUpdate()
        {
            KeepUprightAboveTarget();
            RefreshActionLabelThrottled();
        }

        /// <summary>
        /// Builds and binds the World-Space uGUI Canvas hierarchy for this badge cleanly.
        /// </summary>
        /// <param name="npcBrain">Owning showcase NPC brain.</param>
        /// <param name="verticalOffset">World-space height above the NPC root.</param>
        /// <param name="frameSprite">Optional 9-slice frame sprite.</param>
        public void Configure(SampleNpcBrain2D npcBrain, float verticalOffset, Sprite frameSprite)
        {
            _npcBrain = npcBrain;
            _verticalOffset = verticalOffset;
            _frameSprite = frameSprite;
            ResolveTargetReferences();
            EnsureBadgeCanvasHierarchy();
            ApplyStaticIdentity();
            RefreshActionLabel(force: true);
        }

        private void ResolveTargetReferences()
        {
            if (_npcBrain == null)
            {
                _npcBrain = GetComponentInParent<SampleNpcBrain2D>();
            }

            if (_npcBrain != null)
            {
                _targetTransform = _npcBrain.transform;
                _npcBrain.TryGetComponent(out _crawlerAdapter);
            }
        }

        private void EnsureBadgeCanvasHierarchy()
        {
            if (!TryGetComponent(out Canvas canvas))
            {
                canvas = gameObject.AddComponent<Canvas>();
            }

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.overrideSorting = true;
            canvas.sortingOrder = BadgeSortingOrder;

            RectTransform rootRect = GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(180f, 52f);
            rootRect.localScale = new Vector3(WorldCanvasScale, WorldCanvasScale, WorldCanvasScale);

            if (!TryGetComponent(out Image bgImage))
            {
                bgImage = gameObject.AddComponent<Image>();
            }

            bgImage.sprite = _frameSprite;
            bgImage.type = _frameSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bgImage.color = _frameSprite != null ? Color.white : FrameTint;
            bgImage.raycastTarget = false;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _nameLabel = EnsureTextChild(
                "NameText",
                new Vector2(0f, 11f),
                new Vector2(170f, 22f),
                16,
                FontStyle.Bold,
                font);
            _actionLabel = EnsureTextChild(
                "ActionText",
                new Vector2(0f, -11f),
                new Vector2(170f, 20f),
                14,
                FontStyle.Normal,
                font);
            _actionLabel.color = ActionTextColor;
        }

        private Text EnsureTextChild(
            string childName,
            Vector2 anchoredPosition,
            Vector2 size,
            int fontSize,
            FontStyle style,
            Font font)
        {
            Transform existing = transform.Find(childName);
            GameObject child = existing != null ? existing.gameObject : new GameObject(childName);
            child.transform.SetParent(transform, false);

            if (!child.TryGetComponent(out RectTransform rect))
            {
                rect = child.AddComponent<RectTransform>();
            }

            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            if (!child.TryGetComponent(out Text text))
            {
                text = child.AddComponent<Text>();
            }

            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void ApplyStaticIdentity()
        {
            if (_npcBrain == null || _nameLabel == null)
            {
                return;
            }

            _nameLabel.text = _npcBrain.DisplayName;
            _nameLabel.color = _npcBrain.AccentColor;
        }

        private void KeepUprightAboveTarget()
        {
            if (_targetTransform == null)
            {
                return;
            }

            Vector3 targetPos = _targetTransform.position;
            transform.SetPositionAndRotation(
                new Vector3(targetPos.x, targetPos.y + _verticalOffset, -0.3f),
                Quaternion.identity);
        }

        private void RefreshActionLabelThrottled()
        {
            float now = Time.unscaledTime;
            if (now < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = now + MinStatusRefreshSeconds;
            RefreshActionLabel(force: false);
        }

        private void RefreshActionLabel(bool force)
        {
            if (_npcBrain == null || _actionLabel == null)
            {
                return;
            }

            string actionText = ResolveSemanticActionLabel();
            if (!force && ReferenceEquals(actionText, _lastActionText))
            {
                return;
            }

            _lastActionText = actionText;
            _actionLabel.text = actionText;
        }

        private string ResolveSemanticActionLabel()
        {
            NavigationAgent2D agent = _npcBrain.Agent;
            if (agent == null)
            {
                return "Idle";
            }

            if (agent.PathStatus == PathStatus.Unreachable)
            {
                return "Blocked / Reroute";
            }

            ActiveTraversalInfo traversal = agent.CurrentTraversal;
            if (traversal.IsActive)
            {
                switch (traversal.Segment.Kind)
                {
                    case TraversalKind.Jump:
                        return "Jump";
                    case TraversalKind.Drop:
                        return "Drop";
                    case TraversalKind.Ladder:
                        return "Ladder";
                    case TraversalKind.Climb:
                        return "Climb";
                    case TraversalKind.Teleport:
                        return "Teleport";
                }
            }

            if (_crawlerAdapter != null)
            {
                Vector2 normal = _crawlerAdapter.CurrentNormal;
                if (normal.y < -0.55f)
                {
                    return "Ceiling 180 deg";
                }

                if (Mathf.Abs(normal.x) > 0.65f)
                {
                    return "Wall 90 deg";
                }
            }

            return agent.HasPath && agent.RemainingDistance > 0.15f ? "Walk" : "Idle";
        }
    }
}
