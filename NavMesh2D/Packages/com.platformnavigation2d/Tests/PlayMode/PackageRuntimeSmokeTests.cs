// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies runtime package assemblies and PlayMode test harness execution.

using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core;
using PlatformNavigation2D.Unity;

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// Smoke tests confirming that runtime assemblies load in PlayMode and the
    /// Unity Test Framework advances frames cleanly with isolated scene objects.
    /// </summary>
    [TestFixture]
    public sealed class PackageRuntimeSmokeTests
    {
        private const string ExpectedPackageName = "com.platformnavigation2d";
        private const string ExpectedPackageVersion = "0.1.0";
        private const string ExpectedCoreAssemblyName = "PlatformNavigation2D.Core";
        private const string ExpectedUnityAssemblyName = "PlatformNavigation2D.Unity";
        private const string TemporaryObjectName = "NavigationPlayModeSmokeHost";

        private GameObject _temporaryObject;

        [TearDown]
        public void TearDown()
        {
            if (_temporaryObject == null)
            {
                return;
            }

            Object.DestroyImmediate(_temporaryObject);
            _temporaryObject = null;
        }

        [Test]
        public void RuntimeAssemblies_InPlayMode_ExposeConsistentPackageIdentity()
        {
            string corePackageName = NavigationCoreInfo.PackageName;
            string unityPackageName = NavigationUnityInfo.PackageName;
            string coreVersion = NavigationCoreInfo.PackageVersion;
            string unityVersion = NavigationUnityInfo.PackageVersion;
            string coreAssemblyName = NavigationCoreInfo.AssemblyName;
            string unityAssemblyName = NavigationUnityInfo.AssemblyName;

            Assert.That(corePackageName, Is.EqualTo(ExpectedPackageName));
            Assert.That(unityPackageName, Is.EqualTo(corePackageName));
            Assert.That(coreVersion, Is.EqualTo(ExpectedPackageVersion));
            Assert.That(unityVersion, Is.EqualTo(ExpectedPackageVersion));
            Assert.That(coreAssemblyName, Is.EqualTo(ExpectedCoreAssemblyName));
            Assert.That(unityAssemblyName, Is.EqualTo(ExpectedUnityAssemblyName));
        }

        [UnityTest]
        public IEnumerator PlayModeHost_AdvanceSingleFrame_KeepsTemporaryGameObjectActive()
        {
            _temporaryObject = new GameObject(TemporaryObjectName);
            int initialFrameCount = Time.frameCount;

            yield return null;

            Assert.That(_temporaryObject != null, Is.True);
            Assert.That(_temporaryObject.activeInHierarchy, Is.True);
            Assert.That(Time.frameCount, Is.GreaterThan(initialFrameCount));
        }
    }
}
