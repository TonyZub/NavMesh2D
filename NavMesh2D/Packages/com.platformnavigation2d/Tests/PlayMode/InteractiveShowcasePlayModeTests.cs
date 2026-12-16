// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: PlayMode integration tests for #13 InteractiveShowcase.unity and Golden_07_TraversalLinksAndDrops.

using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode integration tests verifying that <c>InteractiveShowcase.unity</c>
    /// (player + all 4 NPC archetypes) and <c>Golden_07_TraversalLinksAndDrops.unity</c>
    /// load and simulate cleanly without errors or NaN trajectories.
    /// </summary>
    [TestFixture]
    public sealed class InteractiveShowcasePlayModeTests
    {
        private const string ShowcaseScenePath = "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";
        private const string Golden07ScenePath = "Assets/Scenes/Golden/Golden_07_TraversalLinksAndDrops.unity";
        private const float SimulationDurationSeconds = 1.6f;

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_LoadsAndSimulatesAllFourNpcArchetypesWithoutErrors()
        {
#if UNITY_EDITOR
            AsyncOperation loadOperation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                ShowcaseScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOperation, Is.Not.Null, "Failed to start loading InteractiveShowcase.unity.");

            while (!loadOperation.isDone)
            {
                yield return null;
            }

            yield return null;

            GameObject player = GameObject.Find("Player");
            GameObject groundWalkerObj = GameObject.Find("NPC_GroundWalker");
            GameObject agileJumperObj = GameObject.Find("NPC_AgileJumper");
            GameObject heavyBruteObj = GameObject.Find("NPC_HeavyBrute");
            GameObject crawlerObj = GameObject.Find("NPC_WallCeilingCrawler");

            Assert.That(player, Is.Not.Null, "InteractiveShowcase must contain Player.");
            Assert.That(groundWalkerObj, Is.Not.Null, "InteractiveShowcase must contain NPC_GroundWalker.");
            Assert.That(agileJumperObj, Is.Not.Null, "InteractiveShowcase must contain NPC_AgileJumper.");
            Assert.That(heavyBruteObj, Is.Not.Null, "InteractiveShowcase must contain NPC_HeavyBrute.");
            Assert.That(crawlerObj, Is.Not.Null, "InteractiveShowcase must contain NPC_WallCeilingCrawler.");

            NavigationWorld2D world = Object.FindFirstObjectByType<NavigationWorld2D>();
            NavigationSurface2D surface = Object.FindFirstObjectByType<NavigationSurface2D>();
            Assert.That(world, Is.Not.Null, "InteractiveShowcase must contain NavigationWorld2D.");
            Assert.That(surface, Is.Not.Null, "InteractiveShowcase must contain NavigationSurface2D.");
            Assert.That(surface.HasValidBake, Is.True, "InteractiveShowcase surface must link a valid bake asset.");

            NavigationAgent2D[] agents =
            {
                groundWalkerObj.GetComponent<NavigationAgent2D>(),
                agileJumperObj.GetComponent<NavigationAgent2D>(),
                heavyBruteObj.GetComponent<NavigationAgent2D>(),
                crawlerObj.GetComponent<NavigationAgent2D>()
            };

            Vector2[] initialPositions = new Vector2[agents.Length];
            for (int i = 0; i < agents.Length; i++)
            {
                Assert.That(agents[i], Is.Not.Null, "NPC #" + i + " must have NavigationAgent2D.");
                initialPositions[i] = agents[i].transform.position;
            }

            float elapsed = 0f;
            while (elapsed < SimulationDurationSeconds)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            int movingAgentCount = 0;
            for (int i = 0; i < agents.Length; i++)
            {
                NavigationAgent2D agent = agents[i];
                Vector2 pos = agent.transform.position;

                Assert.That(float.IsNaN(pos.x) || float.IsInfinity(pos.x), Is.False, agent.name + " x is non-finite.");
                Assert.That(float.IsNaN(pos.y) || float.IsInfinity(pos.y), Is.False, agent.name + " y is non-finite.");
                Assert.That(
                    agent.HasPath || agent.PathStatus == PathStatus.Complete || agent.PathStatus == PathStatus.Partial,
                    Is.True,
                    agent.name + " failed to compute a valid path in InteractiveShowcase (status=" + agent.PathStatus + ").");

                if (Vector2.Distance(pos, initialPositions[i]) > 0.1f)
                {
                    movingAgentCount++;
                }
            }

            Assert.That(
                movingAgentCount,
                Is.EqualTo(agents.Length),
                "All 4 NPC archetypes should actively navigate and move during InteractiveShowcase simulation.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden07Scene_InPlayMode_LoadsNavigationWorldWithActiveLinks()
        {
#if UNITY_EDITOR
            AsyncOperation loadOperation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                Golden07ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOperation, Is.Not.Null, "Failed to start loading Golden_07_TraversalLinksAndDrops.unity.");

            while (!loadOperation.isDone)
            {
                yield return null;
            }

            yield return null;

            NavigationWorld2D world = Object.FindFirstObjectByType<NavigationWorld2D>();
            NavigationSurface2D surface = Object.FindFirstObjectByType<NavigationSurface2D>();
            NavigationLink2D[] links = Object.FindObjectsByType<NavigationLink2D>(FindObjectsSortMode.None);

            Assert.That(world, Is.Not.Null);
            Assert.That(surface, Is.Not.Null);
            Assert.That(links.Length, Is.GreaterThanOrEqualTo(4));
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }
    }
}
