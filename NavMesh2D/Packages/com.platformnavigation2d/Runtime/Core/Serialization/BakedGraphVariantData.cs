// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reserved serializable container slot for per-profile baked SurfaceGraph variants (ADR-004/005).

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable slot reserved inside <see cref="BakedSurfaceData"/> for profile-specific baked
    /// <c>SurfaceGraph</c> CSR payloads introduced in M2 (see ADR-004 section 3.2.1).
    /// </summary>
    [Serializable]
    public sealed class BakedGraphVariantData
    {
        [SerializeField] private BakeHash128 _profileHash;
        [SerializeField] private string _profileName;

        /// <summary>
        /// Deterministic hash identifying the agent profile that produced this graph variant.
        /// </summary>
        public BakeHash128 ProfileHash => _profileHash;

        /// <summary>
        /// Human-readable agent profile name for editor diagnostics.
        /// </summary>
        public string ProfileName => _profileName ?? string.Empty;

        /// <summary>
        /// Initializes an empty <see cref="BakedGraphVariantData"/> instance for Unity deserialization.
        /// </summary>
        public BakedGraphVariantData()
        {
            _profileHash = BakeHash128.Empty;
            _profileName = string.Empty;
        }

        /// <summary>
        /// Initializes a <see cref="BakedGraphVariantData"/> slot for a specific agent profile.
        /// </summary>
        /// <param name="profileHash">Deterministic hash of the agent profile configuration.</param>
        /// <param name="profileName">Human-readable name of the agent profile.</param>
        public BakedGraphVariantData(BakeHash128 profileHash, string profileName)
        {
            _profileHash = profileHash;
            _profileName = profileName ?? string.Empty;
        }
    }
}
