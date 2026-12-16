// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Exposes assembly identity constants for the isolated interactive showcase samples.

using PlatformNavigation2D.Core;
using PlatformNavigation2D.Unity;

namespace PlatformNavigation2D.Samples
{
    /// <summary>
    /// Provides compile-time assembly identity constants for <c>PlatformNavigation2D.Samples</c>.
    /// </summary>
    public static class NavigationSamplesInfo
    {
        /// <summary>
        /// Unity Package Manager identifier of the package demonstrated by these samples.
        /// </summary>
        public const string PackageName = NavigationCoreInfo.PackageName;

        /// <summary>
        /// Semantic package version demonstrated by these samples.
        /// </summary>
        public const string PackageVersion = NavigationCoreInfo.PackageVersion;

        /// <summary>
        /// Name of the Unity integration assembly consumed by the samples via its public API.
        /// </summary>
        public const string UnityAssemblyName = NavigationUnityInfo.AssemblyName;

        /// <summary>
        /// Assembly definition name of the isolated showcase samples.
        /// </summary>
        public const string AssemblyName = "PlatformNavigation2D.Samples";
    }
}
