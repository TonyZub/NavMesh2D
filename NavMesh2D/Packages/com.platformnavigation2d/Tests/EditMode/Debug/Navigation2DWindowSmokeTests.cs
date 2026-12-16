// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: EditMode smoke tests for Navigation2DWindow tabs, scene diagnostics, and NavigationDebug2D formatting.

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Editor.Windows;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Debug
{
    /// <summary>
    /// Verifies <see cref="Navigation2DWindow"/> lifecycle, tab switching across all four tabs,
    /// scene-wide validation sweep (<see cref="Navigation2DWindow.RunSceneDiagnostics"/>),
    /// and <see cref="NavigationDebug2D.RefreshTelemetryTextNow"/> without throwing exceptions (see ADR-008).
    /// </summary>
    [TestFixture]
    public sealed class Navigation2DWindowSmokeTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();
        private Navigation2DWindow _openedWindow;

        [TearDown]
        public void TearDown()
        {
            if (_openedWindow != null)
            {
                _openedWindow.Close();
                _openedWindow = null;
            }

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        [Test]
        public void Navigation2DWindow_OpenSwitchTabsAndRunDiagnostics_SucceedsWithoutExceptions()
        {
            GameObject worldObj = CreateTracked("SmokeNavWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();

            GameObject surfaceObj = CreateTracked("SmokeNavSurface");
            surfaceObj.AddComponent<BoxCollider2D>().size = new Vector2(8f, 1f);
            NavigationSurface2D surface = surfaceObj.AddComponent<NavigationSurface2D>();

            GameObject obstacleObj = CreateTracked("SmokeNavDoor");
            obstacleObj.AddComponent<BoxCollider2D>().size = new Vector2(0.8f, 1.8f);
            obstacleObj.AddComponent<NavigationObstacle2D>();

            world.RegisterSurface(surface);

            _openedWindow = Navigation2DWindow.OpenWindow();
            Assert.That(_openedWindow, Is.Not.Null);

            // Switch through all 4 tabs defined in ADR-008 section 3.3.
            int[] tabs =
            {
                Navigation2DWindow.TabSurfaces,
                Navigation2DWindow.TabAgentTypes,
                Navigation2DWindow.TabDiagnostics,
                Navigation2DWindow.TabDebugAndTelemetry
            };

            for (int i = 0; i < tabs.Length; i++)
            {
                _openedWindow.SelectedTab = tabs[i];
                Assert.That(_openedWindow.SelectedTab, Is.EqualTo(tabs[i]));
                _openedWindow.RefreshAllData();
            }

            Assert.That(_openedWindow.DiscoveredSurfaceCount, Is.GreaterThanOrEqualTo(1));

            int diagnosticCount = _openedWindow.RunSceneDiagnostics();
            Assert.That(diagnosticCount, Is.EqualTo(_openedWindow.DiagnosticCount));
            Assert.That(diagnosticCount, Is.GreaterThanOrEqualTo(1), "Unbaked smoke surface should emit at least one diagnostic.");
        }

        [Test]
        public void NavigationDebug2D_RefreshTelemetryTextNow_FormatsVersionAndWorldStats()
        {
            GameObject worldObj = CreateTracked("DebugTelemetryWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();

            GameObject debugObj = CreateTracked("DebugTelemetryHud");
            NavigationDebug2D debug = debugObj.AddComponent<NavigationDebug2D>();
            debug.World = world;
            debug.ShowOverlay = false;

            debug.RefreshTelemetryTextNow();

            Assert.That(debug.CachedOverlayText, Is.Not.Null.And.Not.Empty);
            Assert.That(debug.CachedOverlayText.Contains("0.1.0"), Is.True, "Telemetry HUD text must include package version 0.1.0.");
            Assert.That(debug.CachedOverlayText.Contains("Agents:"), Is.True);
            Assert.That(debug.CachedOverlayText.Contains("Queue Pending:"), Is.True);
        }

        private GameObject CreateTracked(string name)
        {
            var obj = new GameObject(name);
            _createdObjects.Add(obj);
            return obj;
        }
    }
}
