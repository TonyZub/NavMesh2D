// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: ScriptableObject asset wrapping pure serialized static navigation bake data.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Unity <see cref="ScriptableObject"/> wrapper storing a pure <see cref="BakedSurfaceData"/>
    /// static bake payload without scene object references (see ADR-004 section 3.2.4).
    /// </summary>
    [CreateAssetMenu(
        fileName = "NavigationBake2D",
        menuName = "Platform Navigation 2D/Navigation Bake Asset 2D")]
    public sealed class NavigationBakeAsset2D : ScriptableObject
    {
        [SerializeField] private BakedSurfaceData _data;

        private int _revision;

        /// <summary>
        /// Indicates whether this asset currently stores a non-null <see cref="BakedSurfaceData"/> payload.
        /// </summary>
        public bool HasData => _data != null;

        /// <summary>
        /// Underlying pure serialized bake payload, or <c>null</c> when cleared.
        /// </summary>
        public BakedSurfaceData Data => _data;

        /// <summary>
        /// Metadata header of the stored bake payload, or <c>default</c> when <see cref="HasData"/> is <c>false</c>.
        /// </summary>
        public BakedSurfaceHeader Header => _data != null ? _data.Header : default;

        /// <summary>
        /// Schema format version recorded in <see cref="Header"/>, or <c>0</c> if empty.
        /// </summary>
        public int FormatVersion => _data != null ? _data.Header.FormatVersion : 0;

        /// <summary>
        /// Deterministic 128-bit input hash used for stale-bake detection, or <see cref="BakeHash128.Empty"/>.
        /// </summary>
        public BakeHash128 SourceInputHash => _data != null ? _data.Header.SourceInputHash : BakeHash128.Empty;

        /// <summary>
        /// Deterministic 128-bit content integrity hash, or <see cref="BakeHash128.Empty"/>.
        /// </summary>
        public BakeHash128 ContentHash => _data != null ? _data.Header.ContentHash : BakeHash128.Empty;

        /// <summary>
        /// Number of baked <see cref="DirectedSurfaceSpan"/> entries stored in this asset.
        /// </summary>
        public int SpanCount => _data != null ? _data.SpanCount : 0;

        /// <summary>
        /// Indicates whether this bake stores island-local coordinates (<c>SurfaceMobility.DynamicIsland</c>)
        /// rather than static world coordinates (see ADR-007 section 3.1.1).
        /// </summary>
        public bool IsLocalSpace => _data != null && _data.Header.IsLocalSpace;

        /// <summary>
        /// Monotonic runtime revision incremented whenever <see cref="SetBakedData"/> or <see cref="Clear"/> runs.
        /// </summary>
        public int Revision => _revision;

        /// <summary>
        /// Validates the stored bake payload schema version, invariants, and optional content digest.
        /// </summary>
        /// <param name="verifyContentHash">
        /// When <c>true</c>, recomputes and verifies <see cref="BakedSurfaceHeader.ContentHash"/>.
        /// </param>
        /// <returns>Validation status reported by <see cref="BakeDataValidator"/>.</returns>
        public BakeValidationStatus Validate(bool verifyContentHash = true)
        {
            return BakeDataValidator.Validate(_data, verifyContentHash);
        }

        /// <summary>
        /// Clears <paramref name="destination"/> and copies all baked spans into it without intermediate allocations.
        /// </summary>
        /// <param name="destination">Reusable target list cleared and populated with baked spans.</param>
        /// <returns>Number of spans copied into <paramref name="destination"/>.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public int CopySpansTo(List<DirectedSurfaceSpan> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            if (_data == null)
            {
                destination.Clear();
                return 0;
            }

            return _data.CopySpansTo(destination);
        }

        /// <summary>
        /// Replaces the stored bake payload and increments <see cref="Revision"/>.
        /// </summary>
        /// <param name="data">New serialized bake payload (may be <c>null</c> to clear).</param>
        public void SetBakedData(BakedSurfaceData data)
        {
            _data = data;
            _revision++;
        }

        /// <summary>
        /// Clears the stored bake payload and increments <see cref="Revision"/>.
        /// </summary>
        public void Clear()
        {
            _data = null;
            _revision++;
        }
    }
}
