// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Optional lightweight runtime overlay displaying NavigationWorld2D and scheduler telemetry.

using System.Text;
using UnityEngine;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Optional runtime telemetry overlay component that displays live <see cref="NavigationWorld2D"/>
    /// island, bridge, obstacle, agent, memory, and <see cref="PathRequestScheduler"/> metrics
    /// (see ADR-008 section 3.2.5).
    /// </summary>
    /// <remarks>
    /// Intentionally defines no per-frame <c>Update</c> loop. When <see cref="ShowOverlay"/> is
    /// <c>false</c>, <c>OnGUI</c> exits immediately with zero allocations.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation Debug 2D")]
    public sealed class NavigationDebug2D : MonoBehaviour
    {
        private const float MinRefreshIntervalSeconds = 0.05f;
        private const float DefaultPanelWidth = 340f;
        private const float DefaultPanelHeight = 165f;
        private const double BytesPerKilobyte = 1024.0;

        [Header("Target & Visibility")]
        [Tooltip("Optional explicit NavigationWorld2D to inspect (defaults to NavigationWorld2D.Active).")]
        [SerializeField] private NavigationWorld2D _world;

        [Tooltip("Toggle the runtime telemetry HUD overlay.")]
        [SerializeField] private bool _showOverlay = true;

        [Tooltip("Minimum interval in seconds between formatted text refreshes.")]
        [Min(MinRefreshIntervalSeconds)]
        [SerializeField] private float _refreshIntervalSeconds = 0.25f;

        [Header("Layout")]
        [Tooltip("Top-left screen offset in pixels for the telemetry box.")]
        [SerializeField] private Vector2 _screenOffset = new Vector2(12f, 12f);

        private readonly StringBuilder _builder = new StringBuilder(384);
        private string _cachedOverlayText = string.Empty;
        private float _nextRefreshTime = -1f;
        private NavigationWorldTelemetrySnapshot _lastSnapshot;
        private bool _hasSnapshot;

        /// <summary>
        /// Target <see cref="NavigationWorld2D"/> inspected by this overlay (falls back to
        /// <see cref="NavigationWorld2D.Active"/>).
        /// </summary>
        public NavigationWorld2D World
        {
            get => _world != null ? _world : NavigationWorld2D.Active;
            set => _world = value;
        }

        /// <summary>
        /// Controls whether the runtime telemetry overlay is drawn.
        /// </summary>
        public bool ShowOverlay
        {
            get => _showOverlay;
            set => _showOverlay = value;
        }

        /// <summary>
        /// Minimum interval in seconds between text rebuilds (<c>&gt;= 0.05s</c>).
        /// </summary>
        public float RefreshIntervalSeconds
        {
            get => _refreshIntervalSeconds;
            set => _refreshIntervalSeconds = Mathf.Max(MinRefreshIntervalSeconds, value);
        }

        /// <summary>
        /// Most recently captured <see cref="NavigationWorldTelemetrySnapshot"/>.
        /// </summary>
        public NavigationWorldTelemetrySnapshot LastSnapshot => _lastSnapshot;

        /// <summary>
        /// Most recently formatted multi-line telemetry summary string.
        /// </summary>
        public string CachedOverlayText => _cachedOverlayText;

        private void OnValidate()
        {
            _refreshIntervalSeconds = Mathf.Max(MinRefreshIntervalSeconds, _refreshIntervalSeconds);
        }

        private void OnGUI()
        {
            if (!_showOverlay)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (!_hasSnapshot || now >= _nextRefreshTime)
            {
                RefreshTelemetryTextNow();
                _nextRefreshTime = now + Mathf.Max(MinRefreshIntervalSeconds, _refreshIntervalSeconds);
            }

            var panelRect = new Rect(
                _screenOffset.x,
                _screenOffset.y,
                DefaultPanelWidth,
                DefaultPanelHeight);

            GUI.Box(panelRect, GUIContent.none);
            var labelRect = new Rect(
                panelRect.x + 8f,
                panelRect.y + 6f,
                panelRect.width - 16f,
                panelRect.height - 12f);
            GUI.Label(labelRect, _cachedOverlayText);
        }

        /// <summary>
        /// Immediately captures a fresh <see cref="NavigationWorldTelemetrySnapshot"/> and rebuilds
        /// <see cref="CachedOverlayText"/>.
        /// </summary>
        public void RefreshTelemetryTextNow()
        {
            NavigationWorld2D world = World;
            _builder.Clear();

            if (world == null)
            {
                _lastSnapshot = default;
                _hasSnapshot = true;
                _builder.AppendLine("Platform Navigation 2D (" + NavigationUnityInfo.PackageVersion + ")");
                _builder.Append("No active NavigationWorld2D found.");
                _cachedOverlayText = _builder.ToString();
                return;
            }

            _lastSnapshot = world.CaptureTelemetrySnapshot();
            _hasSnapshot = true;
            FormatSnapshot(_lastSnapshot, _builder);
            _cachedOverlayText = _builder.ToString();
        }

        private static void FormatSnapshot(in NavigationWorldTelemetrySnapshot snapshot, StringBuilder builder)
        {
            PathSchedulerTelemetry sched = snapshot.Scheduler;
            double memoryKb = snapshot.EstimatedMemoryBytes / BytesPerKilobyte;

            builder.Append("Platform Navigation 2D v");
            builder.Append(NavigationUnityInfo.PackageVersion);
            builder.Append(" [");
            builder.Append(snapshot.ExecutionMode);
            builder.AppendLine("]");

            builder.Append("Agents: ").Append(snapshot.ActiveAgents);
            builder.Append(" | Topo v").Append(snapshot.WorldTopologyVersion);
            builder.Append(" | Mem: ").Append(memoryKb.ToString("F1")).AppendLine(" KB");

            builder.Append("Islands: ").Append(snapshot.ActiveIslands).Append('/').Append(snapshot.Islands);
            builder.Append(" | Bridges: ").Append(snapshot.Bridges);
            builder.Append(" | Obstacles: ").Append(snapshot.ActiveObstacles).Append('/').Append(snapshot.Obstacles);
            builder.AppendLine();

            builder.Append("Queue Pending: ").Append(sched.PendingCount);
            builder.Append(" | Last Batch: ").Append(sched.ProcessedInLastBatch);
            builder.Append(" (").Append(sched.LastBatchDurationMilliseconds.ToString("F3")).AppendLine(" ms)");

            builder.Append("Coalesced: ").Append(sched.CoalescedCount);
            builder.Append(" | Cancelled: ").Append(sched.CancelledCount);
            builder.Append(" | Completed: ").Append(sched.TotalCompletedCount);
        }
    }
}
