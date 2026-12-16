// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies package assembly identity and layer dependency boundaries in EditMode.

using System;
using System.Reflection;
using NUnit.Framework;
using PlatformNavigation2D.Core;
using PlatformNavigation2D.Editor;
using PlatformNavigation2D.Unity;

namespace PlatformNavigation2D.Tests.EditMode
{
    /// <summary>
    /// Smoke tests validating that the package assemblies compile, load, and obey
    /// the acyclic layer boundaries defined in AssemblyLayout.md.
    /// </summary>
    [TestFixture]
    public sealed class PackageAssemblySmokeTests
    {
        private const string ExpectedPackageName = "com.platformnavigation2d";
        private const string ExpectedPackageVersion = "0.1.0";
        private const string CoreAssemblyName = "PlatformNavigation2D.Core";
        private const string UnityAssemblyName = "PlatformNavigation2D.Unity";
        private const string EditorAssemblyName = "PlatformNavigation2D.Editor";
        private const string SamplesAssemblyName = "PlatformNavigation2D.Samples";
        private const string UnityEditorAssemblyPrefix = "UnityEditor";

        [Test]
        public void CoreAssembly_IdentityConstants_MatchPackageContract()
        {
            string packageName = NavigationCoreInfo.PackageName;
            string packageVersion = NavigationCoreInfo.PackageVersion;
            string assemblyName = NavigationCoreInfo.AssemblyName;

            Assert.That(packageName, Is.EqualTo(ExpectedPackageName));
            Assert.That(packageVersion, Is.EqualTo(ExpectedPackageVersion));
            Assert.That(assemblyName, Is.EqualTo(CoreAssemblyName));
        }

        [Test]
        public void UnityAssembly_IdentityConstants_MatchCorePackage()
        {
            string packageName = NavigationUnityInfo.PackageName;
            string packageVersion = NavigationUnityInfo.PackageVersion;
            string assemblyName = NavigationUnityInfo.AssemblyName;

            Assert.That(packageName, Is.EqualTo(NavigationCoreInfo.PackageName));
            Assert.That(packageVersion, Is.EqualTo(NavigationCoreInfo.PackageVersion));
            Assert.That(assemblyName, Is.EqualTo(UnityAssemblyName));
        }

        [Test]
        public void EditorAssembly_IdentityConstants_MatchRuntimeContract()
        {
            string packageName = NavigationEditorInfo.PackageName;
            string packageVersion = NavigationEditorInfo.PackageVersion;
            string assemblyName = NavigationEditorInfo.AssemblyName;
            string runtimeAssemblyName = NavigationEditorInfo.RuntimeAssemblyName;

            Assert.That(packageName, Is.EqualTo(NavigationCoreInfo.PackageName));
            Assert.That(packageVersion, Is.EqualTo(NavigationCoreInfo.PackageVersion));
            Assert.That(assemblyName, Is.EqualTo(EditorAssemblyName));
            Assert.That(runtimeAssemblyName, Is.EqualTo(NavigationUnityInfo.AssemblyName));
        }

        [Test]
        public void CoreAssembly_LayerBoundary_DoesNotReferenceUpperOrEditorLayers()
        {
            Assembly coreAssembly = typeof(NavigationCoreInfo).Assembly;

            bool referencesUnityLayer = HasAssemblyReference(coreAssembly, UnityAssemblyName);
            bool referencesEditorLayer = HasAssemblyReference(coreAssembly, EditorAssemblyName);
            bool referencesSamplesLayer = HasAssemblyReference(coreAssembly, SamplesAssemblyName);
            bool referencesUnityEditor = HasAssemblyReferenceWithPrefix(
                coreAssembly,
                UnityEditorAssemblyPrefix);

            Assert.That(coreAssembly.GetName().Name, Is.EqualTo(CoreAssemblyName));
            Assert.That(referencesUnityLayer, Is.False);
            Assert.That(referencesEditorLayer, Is.False);
            Assert.That(referencesSamplesLayer, Is.False);
            Assert.That(referencesUnityEditor, Is.False);
        }

        [Test]
        public void UnityAssembly_LayerBoundary_DoesNotReferenceEditorOrSamples()
        {
            Assembly unityAssembly = typeof(NavigationUnityInfo).Assembly;

            bool referencesEditorLayer = HasAssemblyReference(unityAssembly, EditorAssemblyName);
            bool referencesSamplesLayer = HasAssemblyReference(unityAssembly, SamplesAssemblyName);
            bool referencesUnityEditor = HasAssemblyReferenceWithPrefix(
                unityAssembly,
                UnityEditorAssemblyPrefix);

            Assert.That(unityAssembly.GetName().Name, Is.EqualTo(UnityAssemblyName));
            Assert.That(referencesEditorLayer, Is.False);
            Assert.That(referencesSamplesLayer, Is.False);
            Assert.That(referencesUnityEditor, Is.False);
        }

        [Test]
        public void EditorAssembly_LayerBoundary_DoesNotReferenceSamples()
        {
            Assembly editorAssembly = typeof(NavigationEditorInfo).Assembly;

            bool referencesSamplesLayer = HasAssemblyReference(editorAssembly, SamplesAssemblyName);

            Assert.That(editorAssembly.GetName().Name, Is.EqualTo(EditorAssemblyName));
            Assert.That(referencesSamplesLayer, Is.False);
        }

        private static bool HasAssemblyReference(Assembly assembly, string targetAssemblyName)
        {
            AssemblyName[] references = assembly.GetReferencedAssemblies();
            for (int i = 0; i < references.Length; i++)
            {
                if (string.Equals(references[i].Name, targetAssemblyName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasAssemblyReferenceWithPrefix(Assembly assembly, string prefix)
        {
            AssemblyName[] references = assembly.GetReferencedAssemblies();
            for (int i = 0; i < references.Length; i++)
            {
                string referenceName = references[i].Name;
                if (referenceName != null
                    && referenceName.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
