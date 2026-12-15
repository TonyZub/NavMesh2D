// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Exposes assembly identity constants for the Unity integration layer.

using PlatformNavigation2D.Core;

namespace PlatformNavigation2D.Unity
{
    /// <summary>
    /// Provides compile-time assembly identity constants for <c>PlatformNavigation2D.Unity</c>.
    /// </summary>
    public static class NavigationUnityInfo
    {
        /// <summary>
        /// Unity Package Manager identifier shared with the core navigation assembly.
        /// </summary>
        public const string PackageName = NavigationCoreInfo.PackageName;

        /// <summary>
        /// Current semantic version shared with the core navigation assembly.
        /// </summary>
        public const string PackageVersion = NavigationCoreInfo.PackageVersion;

        /// <summary>
        /// Assembly definition name of the Unity integration layer.
        /// </summary>
        public const string AssemblyName = "PlatformNavigation2D.Unity";
    }
}
