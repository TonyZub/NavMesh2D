// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Swaps active/disabled crystal pad sprites on a toggleable NavigationLink2D with 0 B GC.

using UnityEngine;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Samples.World
{
    /// <summary>
    /// Visual companion for a runtime-toggleable <see cref="NavigationLink2D"/> that switches
    /// start and end crystal emitter sprites between active and disabled states with 0 B GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleLinkPadVisual2D : MonoBehaviour
    {
        [Tooltip("Target NavigationLink2D whose LinkEnabled state drives pad visuals.")]
        [SerializeField] private NavigationLink2D _link;

        [Tooltip("Sprite renderers updated whenever LinkEnabled changes.")]
        [SerializeField] private SpriteRenderer[] _padRenderers = System.Array.Empty<SpriteRenderer>();

        [Tooltip("Sprite displayed while NavigationLink2D.LinkEnabled is true.")]
        [SerializeField] private Sprite _activeSprite;

        [Tooltip("Sprite displayed while NavigationLink2D.LinkEnabled is false.")]
        [SerializeField] private Sprite _disabledSprite;

        private bool _lastAppliedEnabled;
        private bool _hasAppliedOnce;

        private void OnEnable()
        {
            RefreshVisuals(force: true);
        }

        private void LateUpdate()
        {
            RefreshVisuals(force: false);
        }

        /// <summary>
        /// Assigns the tracked link, pad sprite renderers, and active/disabled sprites.
        /// </summary>
        /// <param name="link">Tracked navigation link.</param>
        /// <param name="padRenderers">Start and end crystal pad renderers.</param>
        /// <param name="activeSprite">Active crystal sprite.</param>
        /// <param name="disabledSprite">Disabled crystal sprite.</param>
        public void Configure(
            NavigationLink2D link,
            SpriteRenderer[] padRenderers,
            Sprite activeSprite,
            Sprite disabledSprite)
        {
            _link = link;
            _padRenderers = padRenderers ?? System.Array.Empty<SpriteRenderer>();
            _activeSprite = activeSprite;
            _disabledSprite = disabledSprite;
            RefreshVisuals(force: true);
        }

        private void RefreshVisuals(bool force)
        {
            if (_link == null)
            {
                return;
            }

            bool isEnabled = _link.LinkEnabled;
            if (!force && _hasAppliedOnce && isEnabled == _lastAppliedEnabled)
            {
                return;
            }

            _hasAppliedOnce = true;
            _lastAppliedEnabled = isEnabled;
            Sprite targetSprite = isEnabled ? _activeSprite : _disabledSprite;
            Color targetColor = targetSprite != null
                ? Color.white
                : (isEnabled ? new Color(0.96f, 0.62f, 0.04f, 1f) : new Color(0.28f, 0.33f, 0.41f, 0.7f));

            for (int i = 0; i < _padRenderers.Length; i++)
            {
                SpriteRenderer sr = _padRenderers[i];
                if (sr == null)
                {
                    continue;
                }

                if (targetSprite != null)
                {
                    sr.sprite = targetSprite;
                }

                sr.color = targetColor;
            }
        }
    }
}
