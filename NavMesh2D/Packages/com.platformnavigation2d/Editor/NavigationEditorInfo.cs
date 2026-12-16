// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Exposes assembly identity constants for the Unity Editor tooling layer.

using PlatformNavigation2D.Core;
using PlatformNavigation2D.Unity;

namespace PlatformNavigation2D.Editor
{
    /// <summary>
    /// Provides compile-time assembly identity constants for <c>PlatformNavigation2D.Editor</c>.
    /// </summary>
    public static class NavigationEditorInfo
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
        /// Assembly definition name of the Unity Editor tooling layer.
        /// </summary>
        public const string AssemblyName = "PlatformNavigation2D.Editor";

        /// <summary>
        /// Assembly definition name of the referenced Unity runtime integration layer.
        /// </summary>
        public const string RuntimeAssemblyName = NavigationUnityInfo.AssemblyName;
    }
}
