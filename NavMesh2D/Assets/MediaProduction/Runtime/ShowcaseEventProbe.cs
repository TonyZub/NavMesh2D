// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Subscribes to public navigation events and records captureFrame-aligned Schema v1 event sidecars.

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Samples.Adapters;
using PlatformNavigation2D.Samples.World;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Observes live <see cref="NavigationAgent2D"/> events, crawler surface normals, and moving platform
    /// dock transitions using the exact <c>captureFrame</c> clock (recording strictly after warmup).
    /// </summary>
    public sealed class ShowcaseEventProbe
    {
        private sealed class AgentSubscription
        {
            public string ActorId;
            public NavigationAgent2D Agent;
            public SampleCrawlerMovementAdapter2D CrawlerAdapter;
            public Action<NavigationAgent2D, PathStatus> OnPathCalculated;
            public Action<NavigationAgent2D, ActiveTraversalInfo> OnTraversalStarted;
            public Action<NavigationAgent2D, ActiveTraversalInfo, TraversalOutcome> OnTraversalFinished;
            public Action<NavigationAgent2D> OnPathInvalidated;
            public int LastSurfaceBand;
        }

        private sealed class PlatformWatch
        {
            public string PlatformId;
            public SampleMovingPlatform2D Platform;
            public bool LastDocked;
            public bool Initialized;
        }

        private readonly List<CaptureEventEntryDto> _events = new List<CaptureEventEntryDto>(128);
        private readonly List<AgentSubscription> _subscriptions = new List<AgentSubscription>(8);
        private readonly List<PlatformWatch> _platformWatches = new List<PlatformWatch>(4);

        private int _currentCaptureFrame = -1;
        private float _currentSimulationTime;
        private bool _isCapturing;

        /// <summary>
        /// Recorded Schema v1 event entries.
        /// </summary>
        public IReadOnlyList<CaptureEventEntryDto> Events => _events;

        /// <summary>
        /// Subscribes to all agents and moving platforms in <paramref name="bindings"/>.
        /// </summary>
        public void Attach(ShowcaseBindings bindings)
        {
            Detach();
            _events.Clear();
            _currentCaptureFrame = -1;
            _currentSimulationTime = 0f;
            _isCapturing = false;

            if (bindings == null)
            {
                return;
            }

            IReadOnlyList<ShowcaseBindings.AgentBinding> agents = bindings.Agents;
            for (int i = 0; i < agents.Count; i++)
            {
                ShowcaseBindings.AgentBinding ab = agents[i];
                if (ab.agent == null)
                {
                    continue;
                }

                AgentSubscription sub = new AgentSubscription
                {
                    ActorId = ab.id,
                    Agent = ab.agent,
                    CrawlerAdapter = ab.crawlerAdapter,
                    LastSurfaceBand = -1
                };

                sub.OnPathCalculated = (agent, status) => RecordAgentEvent(
                    "path-calculated",
                    sub.ActorId,
                    agent.transform.position,
                    Vector2.up,
                    status.ToString(),
                    "rem=" + agent.RemainingDistance.ToString("F2", CultureInfo.InvariantCulture));

                sub.OnTraversalStarted = (agent, info) => RecordAgentEvent(
                    "traversal-started",
                    sub.ActorId,
                    agent.transform.position,
                    Vector2.up,
                    info.Segment.Kind.ToString(),
                    "token=" + info.ExecutionToken.ToString(CultureInfo.InvariantCulture));

                sub.OnTraversalFinished = (agent, info, outcome) => RecordAgentEvent(
                    "traversal-finished",
                    sub.ActorId,
                    agent.transform.position,
                    Vector2.up,
                    outcome.ToString(),
                    info.Segment.Kind.ToString());

                sub.OnPathInvalidated = agent => RecordAgentEvent(
                    "path-invalidated",
                    sub.ActorId,
                    agent.transform.position,
                    Vector2.up,
                    "Invalidated",
                    string.Empty);

                ab.agent.PathCalculated += sub.OnPathCalculated;
                ab.agent.TraversalStarted += sub.OnTraversalStarted;
                ab.agent.TraversalFinished += sub.OnTraversalFinished;
                ab.agent.PathInvalidated += sub.OnPathInvalidated;
                _subscriptions.Add(sub);
            }

            IReadOnlyList<ShowcaseBindings.MovingPlatformBinding> platforms = bindings.MovingPlatforms;
            for (int i = 0; i < platforms.Count; i++)
            {
                if (platforms[i].platform == null)
                {
                    continue;
                }

                _platformWatches.Add(new PlatformWatch
                {
                    PlatformId = platforms[i].id,
                    Platform = platforms[i].platform
                });
            }
        }

        /// <summary>
        /// Updates the active capture clock and polls crawler normals and platform dock states.
        /// </summary>
        public void SetFrame(int captureFrame, float simulationTime, bool isCapturing)
        {
            _currentCaptureFrame = captureFrame;
            _currentSimulationTime = Mathf.Max(0f, simulationTime);
            _isCapturing = isCapturing;

            if (!isCapturing)
            {
                return;
            }

            PollCrawlerSurfaceContacts();
            PollMovingPlatformDocks();
        }

        /// <summary>
        /// Records an explicit director event (e.g. <c>obstacle-toggled</c>, <c>link-toggled</c>).
        /// </summary>
        public void RecordEvent(
            string eventName,
            string actor,
            Vector2 position,
            Vector2 normal,
            string status,
            string detail)
        {
            if (!_isCapturing || _currentCaptureFrame < 0)
            {
                return;
            }

            _events.Add(new CaptureEventEntryDto
            {
                seq = _events.Count + 1,
                @event = eventName ?? string.Empty,
                captureFrame = _currentCaptureFrame,
                simulationTime = _currentSimulationTime,
                actor = actor ?? string.Empty,
                posX = position.x,
                posY = position.y,
                normalX = normal.x,
                normalY = normal.y,
                status = status ?? string.Empty,
                detail = detail ?? string.Empty
            });
        }

        /// <summary>
        /// Builds the Schema v1 sidecar DTO from all recorded events.
        /// </summary>
        public CaptureEventsSidecarDto BuildSidecar(
            string runId,
            CaptureDemoConfigDto config,
            int recordedFrames)
        {
            return new CaptureEventsSidecarDto
            {
                schemaVersion = CaptureSchemaConstants.SchemaVersion,
                runId = runId ?? string.Empty,
                demoId = config != null ? config.id : string.Empty,
                sceneAsset = config != null ? config.sceneAsset : string.Empty,
                fps = config != null && config.capture != null
                    ? config.capture.fps
                    : CaptureSchemaConstants.DefaultCaptureFps,
                warmupFrames = config != null && config.capture != null ? config.capture.warmupFrames : 0,
                recordedFrames = Mathf.Max(0, recordedFrames),
                events = _events.ToArray()
            };
        }

        /// <summary>
        /// Evaluates configured <paramref name="expectations"/> against the recorded event log.
        /// </summary>
        public CaptureExpectationResultDto[] EvaluateExpectations(
            CaptureExpectationDto[] expectations,
            out bool allRequiredPassed)
        {
            allRequiredPassed = true;
            if (expectations == null || expectations.Length == 0)
            {
                return Array.Empty<CaptureExpectationResultDto>();
            }

            CaptureExpectationResultDto[] results = new CaptureExpectationResultDto[expectations.Length];
            for (int i = 0; i < expectations.Length; i++)
            {
                CaptureExpectationDto exp = expectations[i];
                int matchedFrame = FindMatchingEventFrame(exp);
                bool passed = matchedFrame >= 0;
                if (!passed && exp.required)
                {
                    allRequiredPassed = false;
                }

                results[i] = new CaptureExpectationResultDto
                {
                    id = exp.id,
                    @event = exp.eventName,
                    passed = passed,
                    actualFrame = matchedFrame,
                    message = passed
                        ? string.Empty
                        : string.Format(
                            CultureInfo.InvariantCulture,
                            "Expected '{0}' (actor='{1}') in [{2}, {3}) not observed.",
                            exp.eventName,
                            exp.actor ?? string.Empty,
                            exp.afterFrame,
                            exp.beforeFrame)
                };
            }

            return results;
        }

        /// <summary>
        /// Detaches all event handlers from scene components.
        /// </summary>
        public void Detach()
        {
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                AgentSubscription sub = _subscriptions[i];
                if (sub.Agent != null)
                {
                    sub.Agent.PathCalculated -= sub.OnPathCalculated;
                    sub.Agent.TraversalStarted -= sub.OnTraversalStarted;
                    sub.Agent.TraversalFinished -= sub.OnTraversalFinished;
                    sub.Agent.PathInvalidated -= sub.OnPathInvalidated;
                }
            }

            _subscriptions.Clear();
            _platformWatches.Clear();
            _isCapturing = false;
        }

        private void RecordAgentEvent(
            string eventName,
            string actorId,
            Vector3 worldPos,
            Vector2 normal,
            string status,
            string detail)
        {
            RecordEvent(eventName, actorId, new Vector2(worldPos.x, worldPos.y), normal, status, detail);
        }

        private void PollCrawlerSurfaceContacts()
        {
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                AgentSubscription sub = _subscriptions[i];
                if (sub.CrawlerAdapter == null || sub.Agent == null)
                {
                    continue;
                }

                Vector2 n = sub.CrawlerAdapter.CurrentNormal;
                if (n.sqrMagnitude < 0.25f)
                {
                    continue;
                }

                n.Normalize();
                int band = ClassifyNormalBand(n);
                if (band == sub.LastSurfaceBand)
                {
                    continue;
                }

                sub.LastSurfaceBand = band;
                string evtName = band == 0 ? "floor-contact" : (band == 1 ? "wall-contact" : "ceiling-contact");
                string status = band == 0 ? "Floor" : (band == 1 ? "Wall" : "Ceiling");
                float angleDeg = Vector2.Angle(Vector2.up, n);
                Vector3 pos = sub.Agent.transform.position;
                RecordEvent(
                    evtName,
                    sub.ActorId,
                    new Vector2(pos.x, pos.y),
                    n,
                    status,
                    "angle=" + angleDeg.ToString("F1", CultureInfo.InvariantCulture));
            }
        }

        private void PollMovingPlatformDocks()
        {
            for (int i = 0; i < _platformWatches.Count; i++)
            {
                PlatformWatch watch = _platformWatches[i];
                if (watch.Platform == null)
                {
                    continue;
                }

                bool docked = watch.Platform.IsDocked;
                if (!watch.Initialized)
                {
                    watch.Initialized = true;
                    watch.LastDocked = docked;
                    if (docked)
                    {
                        Vector3 p = watch.Platform.transform.position;
                        RecordEvent(
                            "platform-docked",
                            watch.PlatformId,
                            new Vector2(p.x, p.y),
                            Vector2.up,
                            watch.Platform.DockStatusLabel,
                            string.Empty);
                    }

                    continue;
                }

                if (docked == watch.LastDocked)
                {
                    continue;
                }

                watch.LastDocked = docked;
                Vector3 pos = watch.Platform.transform.position;
                RecordEvent(
                    docked ? "platform-docked" : "platform-undocked",
                    watch.PlatformId,
                    new Vector2(pos.x, pos.y),
                    Vector2.up,
                    watch.Platform.DockStatusLabel,
                    string.Empty);
            }
        }

        private int FindMatchingEventFrame(CaptureExpectationDto exp)
        {
            for (int i = 0; i < _events.Count; i++)
            {
                CaptureEventEntryDto evt = _events[i];
                if (!string.Equals(evt.@event, exp.eventName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(exp.actor)
                    && !string.Equals(evt.actor, exp.actor, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (evt.captureFrame >= exp.afterFrame && evt.captureFrame < exp.beforeFrame)
                {
                    return evt.captureFrame;
                }
            }

            return -1;
        }

        private static int ClassifyNormalBand(Vector2 normalizedNormal)
        {
            if (normalizedNormal.y <= -0.7f)
            {
                return 2;
            }

            if (Mathf.Abs(normalizedNormal.x) >= 0.7f)
            {
                return 1;
            }

            return 0;
        }
    }
}
