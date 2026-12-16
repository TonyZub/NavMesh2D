// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Modular climbable ladder combining tiled Ori-style visuals, trigger zone, and Ladder link.

using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Samples.World
{
    /// <summary>
    /// Modular vertical ladder stacking <c>Env_Ladder_Bottom</c>, a tiled <c>Env_Ladder_Middle</c>
    /// section, and <c>Env_Ladder_Top</c>, paired with a bidirectional <see cref="NavigationLink2D"/>
    /// (<see cref="TraversalKind.Ladder"/>) and an <c>isTrigger</c> <see cref="BoxCollider2D"/> climb zone
    /// for <see cref="Player.SamplePlayerController2D"/> (see ShowcaseArtAndUxSpec section 4.2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleLadder2D : MonoBehaviour
    {
        private const int LadderSortingOrder = 8;
        private const float DefaultSectionHeight = 1.0f;
        private const float DefaultTriggerWidth = 0.85f;

        [Header("Modular Layout")]
        [Tooltip("Number of middle vertical sections stacked between Bottom and Top caps (>= 1).")]
        [Min(1)]
        [SerializeField] private int _middleSectionCount = 3;

        [Tooltip("Height of one modular ladder section in world units (1.0m at 128 PPU).")]
        [Min(0.25f)]
        [SerializeField] private float _sectionHeight = DefaultSectionHeight;

        [Header("Sprites (128 PPU)")]
        [Tooltip("Bottom ladder cap resting on the lower walkable floor.")]
        [SerializeField] private Sprite _bottomSprite;

        [Tooltip("Vertically tileable middle ladder section (Repeat wrap + FullRect mesh).")]
        [SerializeField] private Sprite _middleSprite;

        [Tooltip("Top ladder cap hooking onto the upper walkable ledge.")]
        [SerializeField] private Sprite _topSprite;

        [Header("Components")]
        [Tooltip("Bidirectional NavigationLink2D configured with TraversalKind.Ladder.")]
        [SerializeField] private NavigationLink2D _navigationLink;

        [Tooltip("Trigger BoxCollider2D allowing the player to grab and climb this ladder.")]
        [SerializeField] private BoxCollider2D _climbTrigger;

        [Tooltip("Optional one-way PlatformEffector2D hatch collider capping the top of the ladder shaft.")]
        [SerializeField] private Collider2D _topHatchCollider;

        /// <summary>
        /// Number of middle vertical sections between bottom and top caps.
        /// </summary>
        public int MiddleSectionCount => _middleSectionCount;

        /// <summary>
        /// Total climb height in world units from bottom anchor to top anchor.
        /// </summary>
        public float TotalHeight => (_middleSectionCount + 2) * _sectionHeight;

        /// <summary>
        /// World-space X coordinate of the ladder climb centerline.
        /// </summary>
        public float CenterX => transform.position.x;

        /// <summary>
        /// World-space Y coordinate of the ladder's bottom floor anchor.
        /// </summary>
        public float BottomY => transform.position.y;

        /// <summary>
        /// World-space Y coordinate of the ladder's top ledge anchor.
        /// </summary>
        public float TopY => transform.position.y + TotalHeight;

        /// <summary>
        /// Associated <see cref="NavigationLink2D"/> baked for <see cref="TraversalKind.Ladder"/> traversal.
        /// </summary>
        public NavigationLink2D NavigationLink => _navigationLink;

        /// <summary>
        /// Optional one-way top hatch <see cref="Collider2D"/> temporarily ignored when descending from top.
        /// </summary>
        public Collider2D TopHatchCollider
        {
            get => _topHatchCollider;
            set => _topHatchCollider = value;
        }

        /// <summary>
        /// Configures modular section count, sprites, and optional one-way top hatch collider, then
        /// rebuilds child visuals, trigger bounds, and <see cref="NavigationLink2D"/> anchors cleanly.
        /// </summary>
        /// <param name="middleSectionCount">Number of middle vertical sections (&gt;= 1).</param>
        /// <param name="bottomSprite">Bottom cap sprite.</param>
        /// <param name="middleSprite">Tiled middle section sprite.</param>
        /// <param name="topSprite">Top cap sprite.</param>
        /// <param name="sectionHeight">Height per section in world units.</param>
        /// <param name="topHatchCollider">Optional one-way PlatformEffector2D hatch collider at TopY.</param>
        public void Configure(
            int middleSectionCount,
            Sprite bottomSprite,
            Sprite middleSprite,
            Sprite topSprite,
            float sectionHeight = DefaultSectionHeight,
            Collider2D topHatchCollider = null)
        {
            _middleSectionCount = Mathf.Max(1, middleSectionCount);
            _sectionHeight = Mathf.Max(0.25f, sectionHeight);
            _bottomSprite = bottomSprite;
            _middleSprite = middleSprite;
            _topSprite = topSprite;
            _topHatchCollider = topHatchCollider;
            RebuildLadder();
        }

        /// <summary>
        /// Synchronizes child ladder sprite renderers, trigger collider, and <see cref="NavigationLink2D"/>
        /// anchor offsets to match <see cref="MiddleSectionCount"/> and <see cref="TotalHeight"/>.
        /// </summary>
        public void RebuildLadder()
        {
            _middleSectionCount = Mathf.Max(1, _middleSectionCount);
            _sectionHeight = Mathf.Max(0.25f, _sectionHeight);

            float totalHeight = TotalHeight;
            float middleHeight = _middleSectionCount * _sectionHeight;

            EnsureSpritePart(
                "Ladder_Bottom",
                _bottomSprite,
                new Vector3(0f, _sectionHeight * 0.5f, 0f),
                SpriteDrawMode.Simple,
                new Vector2(1f, _sectionHeight));

            EnsureSpritePart(
                "Ladder_Middle",
                _middleSprite,
                new Vector3(0f, _sectionHeight + (middleHeight * 0.5f), 0f),
                SpriteDrawMode.Tiled,
                new Vector2(1f, middleHeight));

            EnsureSpritePart(
                "Ladder_Top",
                _topSprite,
                new Vector3(0f, totalHeight - (_sectionHeight * 0.5f), 0f),
                SpriteDrawMode.Simple,
                new Vector2(1f, _sectionHeight));

            SyncClimbTrigger(totalHeight);
            SyncNavigationLink(totalHeight);
        }

        private void EnsureSpritePart(
            string childName,
            Sprite sprite,
            Vector3 localPosition,
            SpriteDrawMode drawMode,
            Vector2 tiledSize)
        {
            Transform existing = transform.Find(childName);
            GameObject partObj = existing != null ? existing.gameObject : new GameObject(childName);
            partObj.transform.SetParent(transform, false);
            partObj.transform.localPosition = localPosition;
            partObj.transform.localRotation = Quaternion.identity;
            partObj.transform.localScale = Vector3.one;

            if (!partObj.TryGetComponent(out SpriteRenderer sr))
            {
                sr = partObj.AddComponent<SpriteRenderer>();
            }

            sr.sprite = sprite;
            sr.sortingOrder = LadderSortingOrder;
            sr.color = Color.white;
            sr.drawMode = drawMode;
            if (drawMode == SpriteDrawMode.Tiled)
            {
                sr.tileMode = SpriteTileMode.Continuous;
                sr.size = tiledSize;
            }
        }

        private void SyncClimbTrigger(float totalHeight)
        {
            if (_climbTrigger == null && !TryGetComponent(out _climbTrigger))
            {
                _climbTrigger = gameObject.AddComponent<BoxCollider2D>();
            }

            // Extend the trigger slightly above TopY so standing on top of the one-way hatch overlaps it.
            _climbTrigger.isTrigger = true;
            _climbTrigger.size = new Vector2(DefaultTriggerWidth + 0.15f, totalHeight + 0.85f);
            _climbTrigger.offset = new Vector2(0f, (totalHeight * 0.5f) + 0.25f);
        }

        private void SyncNavigationLink(float totalHeight)
        {
            if (_navigationLink == null && !TryGetComponent(out _navigationLink))
            {
                _navigationLink = gameObject.AddComponent<NavigationLink2D>();
            }

            _navigationLink.TraversalKind = TraversalKind.Ladder;
            _navigationLink.IsBidirectional = true;
            _navigationLink.StartOffset = new Vector2(0f, 0.02f);
            _navigationLink.EndOffset = new Vector2(0f, totalHeight + 0.02f);
            _navigationLink.MaxAnchorSnapDistance = 1.25f;
            _navigationLink.SetCustomCapabilities(TraversalCapabilities.Ladder);
        }
    }
}
