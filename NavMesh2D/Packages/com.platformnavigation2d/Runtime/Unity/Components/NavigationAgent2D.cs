// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Controller-independent 2D navigation agent orchestrating debounced repathing and traversal.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Runtime navigation agent that queries <see cref="NavigationWorld2D"/>, applies debounced repath
    /// scheduling, follows surface segments via <see cref="SurfacePathFollower"/>, and delegates actual
    /// locomotion to an <see cref="IMovementAdapter2D"/> without requiring <see cref="Rigidbody2D"/>
    /// (see ADR-006 section 3.3.4).
    /// </summary>
    /// <remarks>
    /// <c>Update</c> is strictly a thin orchestrator with 0 B GC allocations in steady-state.
    /// Static registries reset on <see cref="RuntimeInitializeLoadType.SubsystemRegistration"/> for
    /// safe execution when Unity Enter Play Mode Options disable domain reload.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation Agent 2D")]
    public sealed class NavigationAgent2D : MonoBehaviour, IPathRequestReceiver
    {
        private static readonly List<NavigationAgent2D> RegisteredAgents = new List<NavigationAgent2D>();

        [Header("Navigation Identity")]
        [Tooltip("Agent profile asset specifying dimensions, orientation mode, and traversal capabilities.")]
        [SerializeField] private NavigationAgentType2D _agentType;

        [Tooltip("Optional explicit NavigationWorld2D reference (defaults to NavigationWorld2D.Active).")]
        [SerializeField] private NavigationWorld2D _world;

        [Tooltip("32-bit navigation area mask override (defaults to all areas).")]
        [SerializeField] private int _areaMask = AgentProfile.AllAreasMask;

        [Header("Pathing & Debounce Policy")]
        [Tooltip("Maximum distance in world units for projecting start and destination onto walkable surfaces.")]
        [Min(0.1f)]
        [SerializeField] private float _maxProjectionDistance = PathRequest.DefaultMaxProjectionDistance;

        [Tooltip("Allow partial paths to the closest reachable node when destination is unreachable.")]
        [SerializeField] private bool _allowPartialPath = false;

        [Tooltip("Minimum interval in seconds between consecutive debounced A* queries.")]
        [Min(0f)]
        [SerializeField] private float _minRepathIntervalSeconds = RepathPolicy.DefaultMinRepathIntervalSeconds;

        [Tooltip("Minimum destination movement in world units before triggering a debounced repath.")]
        [Min(0f)]
        [SerializeField] private float _destinationChangeThreshold = RepathPolicy.DefaultDestinationChangeThreshold;

        [Tooltip("Defer pending repaths while an off-mesh traversal is actively executing.")]
        [SerializeField] private bool _deferRepathDuringTraversal = true;

        [Tooltip("Queue priority tier used when NavigationWorld2D runs in PathExecutionMode.Scheduled (ADR-008).")]
        [SerializeField] private PathRequestPriority _pathPriority = PathRequestPriority.Normal;

        [Header("Path Following & Traversal")]
        [Tooltip("Arrival radius in world units for linear Walk/Step waypoints.")]
        [Min(0.01f)]
        [SerializeField] private float _waypointArrivalRadius = SurfacePathFollower.DefaultWaypointArrivalRadius;

        [Tooltip("Approach radius in world units before handing off an off-mesh link to the movement adapter.")]
        [Min(0.01f)]
        [SerializeField] private float _linkApproachRadius = SurfacePathFollower.DefaultLinkApproachRadius;

        [Tooltip("Timeout in seconds for active off-mesh traversals (0 = unlimited).")]
        [Min(0f)]
        [SerializeField] private float _traversalTimeoutSeconds = SurfacePathFollower.DefaultTimeoutSeconds;

        [Tooltip("Recovery strategy applied when an off-mesh traversal fails or times out.")]
        [SerializeField] private TraversalFailurePolicy _failurePolicy = TraversalFailurePolicy.ReplanImmediately;

        [Tooltip("Cooldown in seconds before replanning after a failure when ReplanAfterCooldown is selected.")]
        [Min(0f)]
        [SerializeField] private float _failureReplanCooldownSeconds =
            SurfacePathFollower.DefaultFailureCooldownSeconds;

        private const float RidingSampleMaxDistance = 0.25f;
        private const float RidingDeltaEpsilonSquared = 1e-12f;

        [Tooltip("Maximum consecutive traversal failures before automatic retries stop (0 = unlimited).")]
        [Min(0)]
        [SerializeField] private int _maxConsecutiveFailures = SurfacePathFollower.DefaultMaxConsecutiveFailures;

        [Tooltip("Carry the agent with an underlying DynamicIsland surface when standing or moving on it.")]
        [SerializeField] private bool _rideDynamicIslands = true;

        private NavigationPathBuffer2D _currentPath;
        private NavigationPathBuffer2D _scheduledPathBuffer;
        private SurfacePathFollower _pathFollower;
        private RepathScheduler _repathScheduler;
        private IMovementAdapter2D _movementAdapter;
        private Action<int> _onAdapterCompleted;
        private Action<int> _onAdapterFailed;

        private bool _isInitialized;
        private bool _isStopped;
        private bool _hasTrackedGraphVersion;
        private int _trackedTopologyVersion;
        private int _trackedBakeRevision;
        private DynamicNavigationWorld _cachedDynamicWorld;
        private PathRequestTicket _pendingTicket;
        private NavigationWorld2D _pendingWorld;
        private Vector2 _pendingDestination;
        private bool _hasPendingForceFlag;
        private NavigationSurface2D _ridingSurface;
        private IslandTransform2D _lastRidingIslandTransform;
        private Vector2 _lastRidingDelta;

        /// <summary>
        /// Raised whenever a pathfinding query completes with its resulting <see cref="PathStatus"/>.
        /// </summary>
        public event Action<NavigationAgent2D, PathStatus> PathCalculated;

        /// <summary>
        /// Raised once when an off-mesh traversal transitions into <see cref="TraversalState.Executing"/>.
        /// </summary>
        public event Action<NavigationAgent2D, ActiveTraversalInfo> TraversalStarted;

        /// <summary>
        /// Raised strictly once when an executing traversal ends (<c>Completed</c>, <c>Failed</c>,
        /// <c>Cancelled</c>, or <c>TimedOut</c>).
        /// </summary>
        public event Action<NavigationAgent2D, ActiveTraversalInfo, TraversalOutcome> TraversalFinished;

        /// <summary>
        /// Raised when the backing <see cref="SurfaceGraph"/> topology version or bake revision changes
        /// while the agent holds an active path.
        /// </summary>
        public event Action<NavigationAgent2D> PathInvalidated;

        /// <summary>
        /// Read-only list of currently enabled <see cref="NavigationAgent2D"/> instances for editor gizmos.
        /// </summary>
        public static IReadOnlyList<NavigationAgent2D> ActiveAgents => RegisteredAgents;

        /// <summary>
        /// Configured <see cref="NavigationAgentType2D"/> profile asset.
        /// </summary>
        public NavigationAgentType2D AgentType
        {
            get => _agentType;
            set
            {
                if (ReferenceEquals(_agentType, value))
                {
                    return;
                }

                _agentType = value;
                _hasTrackedGraphVersion = false;
                _cachedDynamicWorld = null;
                CancelPendingPathRequest();
                if (_isInitialized && _repathScheduler.HasDestination)
                {
                    _hasPendingForceFlag = true;
                    _repathScheduler.ForceRepath();
                }
            }
        }

        /// <summary>
        /// Target <see cref="NavigationWorld2D"/> service (falls back to <see cref="NavigationWorld2D.Active"/>).
        /// </summary>
        public NavigationWorld2D World
        {
            get => _world != null ? _world : NavigationWorld2D.Active;
            set
            {
                _world = value;
                _hasTrackedGraphVersion = false;
                _cachedDynamicWorld = null;
                CancelPendingPathRequest();
            }
        }

        /// <summary>
        /// 32-bit runtime navigation area mask applied to pathfinding queries.
        /// </summary>
        public int AreaMask
        {
            get => _areaMask;
            set => _areaMask = value;
        }

        /// <summary>
        /// Current pathfinding status of <see cref="CurrentPath"/>.
        /// </summary>
        public PathStatus PathStatus => _currentPath != null ? _currentPath.Status : PathStatus.InvalidGraph;

        /// <summary>
        /// Remaining Euclidean path distance in world units (0 B GC).
        /// </summary>
        public float RemainingDistance => _pathFollower != null ? _pathFollower.RemainingDistance : 0f;

        /// <summary>
        /// Priority tier assigned to pathfinding requests when <see cref="World"/> operates in
        /// <see cref="PathExecutionMode.Scheduled"/> (see ADR-008 section 3.2.4).
        /// </summary>
        public PathRequestPriority PathPriority
        {
            get => _pathPriority;
            set => _pathPriority = value;
        }

        /// <summary>
        /// Returns <c>true</c> while a scheduled path request ticket is awaiting execution in
        /// <see cref="NavigationWorld2D"/> (see ADR-008 section 3.2.4).
        /// </summary>
        public bool IsPathPending => _pendingTicket.IsValid;

        /// <summary>
        /// Returns <c>true</c> while the agent holds a valid usable path.
        /// </summary>
        public bool HasPath => _currentPath != null && _currentPath.HasPath;

        /// <summary>
        /// Returns <c>true</c> while movement and path following are paused via <see cref="Stop"/>.
        /// </summary>
        public bool IsStopped => _isStopped;

        /// <summary>
        /// Snapshot of the active or most recent off-mesh traversal.
        /// </summary>
        public ActiveTraversalInfo CurrentTraversal =>
            _pathFollower != null ? _pathFollower.CurrentTraversal : ActiveTraversalInfo.None;

        /// <summary>
        /// Most recently requested world-space destination.
        /// </summary>
        public Vector2 Destination =>
            _repathScheduler != null ? _repathScheduler.RequestedDestination : Vector2.zero;

        /// <summary>
        /// Most recently resolved <see cref="DynamicNavigationWorld"/> backing this agent's profile, or <c>null</c>.
        /// </summary>
        public DynamicNavigationWorld ActiveDynamicWorld => _cachedDynamicWorld;

        /// <summary>
        /// Read-only view of this agent's internal path buffer.
        /// </summary>
        public NavigationPathBuffer2D CurrentPath
        {
            get
            {
                EnsureInitialized();
                return _currentPath;
            }
        }

        /// <summary>
        /// Active repath debounce and retry scheduling policy.
        /// </summary>
        public RepathPolicy RepathPolicy
        {
            get
            {
                EnsureInitialized();
                return _repathScheduler.Policy;
            }
            set
            {
                EnsureInitialized();
                _minRepathIntervalSeconds = value.MinRepathIntervalSeconds;
                _destinationChangeThreshold = value.DestinationChangeThreshold;
                _deferRepathDuringTraversal = value.DeferDuringActiveTraversal;
                _maxConsecutiveFailures = value.MaxConsecutiveFailureRetries;
                _failureReplanCooldownSeconds = value.FailureRetryCooldownSeconds;
                _repathScheduler.Policy = value;
            }
        }

        /// <summary>
        /// Failure recovery policy applied on traversal failure or timeout.
        /// </summary>
        public TraversalFailurePolicy FailurePolicy
        {
            get => _failurePolicy;
            set
            {
                _failurePolicy = value;
                if (_pathFollower != null)
                {
                    _pathFollower.FailurePolicy = value;
                }
            }
        }

        /// <summary>
        /// When <c>true</c>, carries the agent smoothly along with an underlying
        /// <see cref="SurfaceMobility.DynamicIsland"/> surface while standing or moving on it (0 B GC).
        /// </summary>
        public bool RideDynamicIslands
        {
            get => _rideDynamicIslands;
            set
            {
                _rideDynamicIslands = value;
                if (!value)
                {
                    ClearRidingDynamicIsland();
                }
            }
        }

        /// <summary>
        /// Currently ridden <see cref="SurfaceMobility.DynamicIsland"/> surface, or <c>null</c> otherwise.
        /// </summary>
        public NavigationSurface2D RidingSurface => _ridingSurface;

        /// <summary>
        /// World-space displacement applied by <see cref="RidingSurface"/> during the latest agent tick.
        /// </summary>
        public Vector2 LastRidingDelta => _lastRidingDelta;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            RegisteredAgents.Clear();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (!RegisteredAgents.Contains(this))
            {
                RegisteredAgents.Add(this);
            }

            if (_movementAdapter == null)
            {
                _movementAdapter = GetComponent<IMovementAdapter2D>();
            }
        }

        private void Update()
        {
            if (!CanTickAgent())
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            ApplyRidingDynamicIslandMotion();
            CheckGraphInvalidation();
            ProcessScheduledRepath(deltaTime);
            StepPathFollowing(deltaTime);
            RefreshRidingDynamicIsland();
        }

        private void OnDisable()
        {
            RegisteredAgents.Remove(this);
            ClearRidingDynamicIsland();
            CancelPendingPathRequest();
            CancelActiveTraversalInternal(notifyEvent: true);
            _movementAdapter?.StopMovement();
        }

        private void OnDestroy()
        {
            RegisteredAgents.Remove(this);
            ClearRidingDynamicIsland();
            CancelPendingPathRequest();
        }

        private void OnValidate()
        {
            _maxProjectionDistance = Mathf.Max(0.1f, _maxProjectionDistance);
            _minRepathIntervalSeconds = Mathf.Max(0f, _minRepathIntervalSeconds);
            _destinationChangeThreshold = Mathf.Max(0f, _destinationChangeThreshold);
            _waypointArrivalRadius = Mathf.Max(0.01f, _waypointArrivalRadius);
            _linkApproachRadius = Mathf.Max(0.01f, _linkApproachRadius);
            _traversalTimeoutSeconds = Mathf.Max(0f, _traversalTimeoutSeconds);
            _failureReplanCooldownSeconds = Mathf.Max(0f, _failureReplanCooldownSeconds);
            _maxConsecutiveFailures = Mathf.Max(0, _maxConsecutiveFailures);

            if (_isInitialized)
            {
                ApplySerializedPolicies();
            }
        }

        /// <summary>
        /// Requests navigation toward <paramref name="destination"/> subject to <see cref="RepathPolicy"/>
        /// debouncing so per-frame calls never spam A* queries.
        /// </summary>
        /// <param name="destination">Target world-space destination.</param>
        public void SetDestination(Vector2 destination)
        {
            EnsureInitialized();
            _isStopped = false;
            _repathScheduler.RequestDestination(destination);
        }

        /// <summary>
        /// Forces a path recalculation toward the current <see cref="Destination"/> on the next eligible tick.
        /// </summary>
        public void ForceRepath()
        {
            EnsureInitialized();
            _hasPendingForceFlag = true;
            _repathScheduler.ForceRepath();
        }

        /// <summary>
        /// Copies the agent's current path into a caller-owned <see cref="NavigationPathBuffer2D"/>
        /// without GC allocations.
        /// </summary>
        /// <param name="destinationBuffer">Reusable buffer cleared and populated with the current path.</param>
        /// <returns><c>true</c> if the agent currently has a usable path; otherwise <c>false</c>.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destinationBuffer"/> is <c>null</c>.
        /// </exception>
        public bool TryGetPath(NavigationPathBuffer2D destinationBuffer)
        {
            if (destinationBuffer == null)
            {
                throw new ArgumentNullException(nameof(destinationBuffer));
            }

            EnsureInitialized();
            if (!_currentPath.HasPath)
            {
                destinationBuffer.Clear();
                return false;
            }

            destinationBuffer.CopyFrom(_currentPath);
            return true;
        }

        /// <summary>
        /// Returns a read-only reference to the agent's internal <see cref="NavigationPathBuffer2D"/>
        /// if a valid path is active.
        /// </summary>
        /// <param name="path">Agent's path buffer when available; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if the agent currently holds a usable path; otherwise <c>false</c>.</returns>
        public bool TryGetPath(out NavigationPathBuffer2D path)
        {
            EnsureInitialized();
            if (_currentPath.HasPath)
            {
                path = _currentPath;
                return true;
            }

            path = null;
            return false;
        }

        /// <summary>
        /// Pauses path following, cancels any pending scheduled path request, stops the movement adapter,
        /// and atomically cancels any active traversal.
        /// </summary>
        public void Stop()
        {
            EnsureInitialized();
            _isStopped = true;
            CancelPendingPathRequest();
            CancelActiveTraversalInternal(notifyEvent: true);
            _movementAdapter?.StopMovement();
        }

        /// <summary>
        /// Resumes path following after <see cref="Stop"/> and schedules a repath if a destination is set.
        /// </summary>
        public void Resume()
        {
            EnsureInitialized();
            if (!_isStopped)
            {
                return;
            }

            _isStopped = false;
            if (_repathScheduler.HasDestination)
            {
                _hasPendingForceFlag = true;
                _repathScheduler.ForceRepath();
            }
        }

        /// <summary>
        /// Atomically cancels any active off-mesh traversal, clears the interrupted path so the
        /// cancelled maneuver does not immediately re-trigger on the next frame, notifies the
        /// movement adapter, and raises <see cref="TraversalFinished"/> with
        /// <see cref="TraversalOutcome.Cancelled"/>.
        /// </summary>
        public void CancelTraversal()
        {
            EnsureInitialized();
            if (_pathFollower.ClearPath(out ActiveTraversalInfo cancelled))
            {
                _movementAdapter?.CancelTraversal(cancelled.ExecutionToken);
                TraversalFinished?.Invoke(this, cancelled, TraversalOutcome.Cancelled);
            }

            _currentPath.Clear();
            _movementAdapter?.StopMovement();
        }

        /// <summary>
        /// Reports external failure of the currently executing traversal (equivalent to the movement adapter
        /// invoking its failure callback with the active execution token).
        /// </summary>
        public void ReportTraversalFailed()
        {
            EnsureInitialized();
            ActiveTraversalInfo active = _pathFollower.CurrentTraversal;
            if (active.State == TraversalState.Executing && active.ExecutionToken != 0)
            {
                HandleAdapterTraversalFailed(active.ExecutionToken);
            }
        }

        /// <summary>
        /// Assigns a custom <see cref="IMovementAdapter2D"/> implementation at runtime.
        /// </summary>
        /// <param name="adapter">Movement adapter instance (may be <c>null</c> to detach).</param>
        public void SetMovementAdapter(IMovementAdapter2D adapter)
        {
            EnsureInitialized();
            if (ReferenceEquals(_movementAdapter, adapter))
            {
                return;
            }

            CancelActiveTraversalInternal(notifyEvent: true);
            _movementAdapter?.StopMovement();
            _movementAdapter = adapter;
        }

        /// <summary>
        /// Executes one deterministic agent tick using an explicit <paramref name="deltaTime"/>
        /// (useful for deterministic PlayMode/EditMode testing without waiting for frame loops).
        /// </summary>
        /// <param name="deltaTime">Simulated frame duration in seconds.</param>
        public void ManualTick(float deltaTime)
        {
            EnsureInitialized();
            if (_isStopped)
            {
                return;
            }

            ApplyRidingDynamicIslandMotion();
            CheckGraphInvalidation();
            ProcessScheduledRepath(deltaTime);
            StepPathFollowing(deltaTime);
            RefreshRidingDynamicIsland();
        }

        private bool CanTickAgent()
        {
            return _isInitialized && !_isStopped;
        }

        private void ApplyRidingDynamicIslandMotion()
        {
            _lastRidingDelta = Vector2.zero;
            if (!_rideDynamicIslands
                || _ridingSurface == null
                || !_ridingSurface.isActiveAndEnabled
                || !_ridingSurface.IsDynamicIsland
                || (_pathFollower != null && _pathFollower.IsExecutingTraversal))
            {
                return;
            }

            IslandTransform2D currentTransform = _ridingSurface.GetCurrentIslandTransform();
            Vector2 contactBefore = GetCurrentActorPosition();
            Vector2 localContact = _lastRidingIslandTransform.WorldToLocalPoint(contactBefore);
            Vector2 contactAfter = currentTransform.LocalToWorldPoint(localContact);
            Vector2 delta = contactAfter - contactBefore;

            _lastRidingIslandTransform = currentTransform;
            if (delta.sqrMagnitude > RidingDeltaEpsilonSquared)
            {
                Vector3 pos = transform.position;
                transform.position = new Vector3(pos.x + delta.x, pos.y + delta.y, pos.z);
                _lastRidingDelta = delta;
            }
        }

        private void RefreshRidingDynamicIsland()
        {
            if (!_rideDynamicIslands
                || (_pathFollower != null && _pathFollower.IsExecutingTraversal))
            {
                _ridingSurface = null;
                return;
            }

            NavigationWorld2D world = World;
            if (world == null || !HasAnyActiveDynamicIsland(world))
            {
                _ridingSurface = null;
                return;
            }

            if (world.TrySamplePosition(
                GetCurrentActorPosition(),
                _agentType,
                RidingSampleMaxDistance,
                out SurfaceSample2D hit)
                && hit.IsValid
                && hit.Surface != null
                && hit.Surface.isActiveAndEnabled
                && hit.Surface.IsDynamicIsland)
            {
                _ridingSurface = hit.Surface;
                _lastRidingIslandTransform = hit.Surface.GetCurrentIslandTransform();
                return;
            }

            _ridingSurface = null;
        }

        private void ClearRidingDynamicIsland()
        {
            _ridingSurface = null;
            _lastRidingDelta = Vector2.zero;
        }

        private static bool HasAnyActiveDynamicIsland(NavigationWorld2D world)
        {
            IReadOnlyList<NavigationSurface2D> surfaces = world.RegisteredSurfaces;
            for (int i = 0; i < surfaces.Count; i++)
            {
                NavigationSurface2D surface = surfaces[i];
                if (surface != null && surface.isActiveAndEnabled && surface.IsDynamicIsland)
                {
                    return true;
                }
            }

            return false;
        }

        private void CheckGraphInvalidation()
        {
            NavigationWorld2D world = World;
            if (world == null)
            {
                return;
            }

            // Lazily flush dynamic island and obstacle batches at most once per frame (0 B GC).
            world.EnsureDynamicStateFlushedForCurrentFrame();

            if (!_hasTrackedGraphVersion)
            {
                return;
            }

            bool hasUsablePath = _currentPath.HasPath;
            bool waitingForUnblock = !hasUsablePath
                && _repathScheduler.HasDestination
                && (_currentPath.Status == PathStatus.Unreachable || _currentPath.Status == PathStatus.Partial);

            if (!hasUsablePath && !waitingForUnblock)
            {
                return;
            }

            if (!world.TryGetWorldTopologyVersion(_agentType, out int topologyVersion, out int bakeRevision))
            {
                return;
            }

            if (topologyVersion == _trackedTopologyVersion && bakeRevision == _trackedBakeRevision)
            {
                return;
            }

            int previousTopologyVersion = _trackedTopologyVersion;
            bool bakeRevisionChanged = bakeRevision != _trackedBakeRevision;
            _trackedTopologyVersion = topologyVersion;
            _trackedBakeRevision = bakeRevision;

            world.TryGetDynamicWorld(_agentType, out DynamicNavigationWorld dynamicWorld);
            _cachedDynamicWorld = dynamicWorld;

            bool isAffected = bakeRevisionChanged
                || dynamicWorld == null
                || _pathFollower.IsRemainingPathAffected(
                    dynamicWorld,
                    previousTopologyVersion,
                    _currentPath.Status,
                    _repathScheduler.RequestedDestination);

            if (!isAffected)
            {
                return;
            }

            if (hasUsablePath)
            {
                PathInvalidated?.Invoke(this);

                if (_repathScheduler.HasDestination)
                {
                    _hasPendingForceFlag = true;
                    _repathScheduler.ForceRepath();
                }

                return;
            }

            // Waiting for unblock without an active path: do not raise PathInvalidated,
            // and debounce rapid topology changes (such as moving platforms) via MinRepathIntervalSeconds.
            if (_repathScheduler.HasDestination)
            {
                _repathScheduler.RequestDebouncedRepath();
            }
        }

        private void ProcessScheduledRepath(float deltaTime)
        {
            bool hasValidOrPendingPath = (_currentPath.HasPath && _pathFollower.HasActivePath)
                || _pendingTicket.IsValid;
            if (!_repathScheduler.ShouldRepathNow(
                deltaTime,
                hasValidOrPendingPath,
                _pathFollower.IsExecutingTraversal,
                out Vector2 targetDestination))
            {
                return;
            }

            ExecuteRepath(targetDestination);
        }

        private void ExecuteRepath(Vector2 targetDestination)
        {
            NavigationWorld2D world = World;
            if (world == null)
            {
                CancelPendingPathRequest();
                _currentPath.Clear();
                _repathScheduler.NotifyRepathCompleted(targetDestination, succeeded: false);
                PathCalculated?.Invoke(this, PathStatus.InvalidGraph);
                return;
            }

            AgentProfile profile = ResolveEffectiveProfile(world);
            Vector2 startPosition = GetCurrentActorPosition();

            if (world.EffectiveExecutionMode == PathExecutionMode.Scheduled)
            {
                EnqueueScheduledRepath(world, startPosition, targetDestination, in profile);
                return;
            }

            CancelPendingPathRequest();

            bool hasPath = world.TryCalculatePath(
                startPosition,
                targetDestination,
                profile,
                _currentPath,
                _allowPartialPath,
                _maxProjectionDistance);

            ApplyCompletedPath(world, in profile, targetDestination, hasPath);
        }

        private void EnqueueScheduledRepath(
            NavigationWorld2D world,
            Vector2 startPosition,
            Vector2 targetDestination,
            in AgentProfile profile)
        {
            if (_pendingTicket.IsValid && ReferenceEquals(_pendingWorld, world) && !_hasPendingForceFlag)
            {
                float thresholdSq = _destinationChangeThreshold * _destinationChangeThreshold;
                if ((targetDestination - _pendingDestination).sqrMagnitude < thresholdSq)
                {
                    return;
                }
            }

            if (_pendingTicket.IsValid && !ReferenceEquals(_pendingWorld, world))
            {
                CancelPendingPathRequest();
            }

            BakeHash128 profileHash = _agentType != null
                ? _agentType.BakeProfileHash
                : profile.ComputeBakeProfileHash();

            var request = new PathRequest(
                startPosition,
                targetDestination,
                profile,
                _maxProjectionDistance,
                _allowPartialPath);

            _pendingTicket = world.EnqueuePathRequest(
                GetInstanceID(),
                in request,
                profileHash,
                _scheduledPathBuffer.CoreResult,
                this,
                _pathPriority);
            _pendingWorld = world;
            _pendingDestination = targetDestination;
            _hasPendingForceFlag = false;
        }

        /// <inheritdoc />
        void IPathRequestReceiver.OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)
        {
            if (!_pendingTicket.IsValid || !ticket.Equals(_pendingTicket) || _isStopped || !isActiveAndEnabled)
            {
                return;
            }

            NavigationWorld2D completedWorld = _pendingWorld;
            Vector2 completedDestination = _pendingDestination;
            _pendingTicket = PathRequestTicket.Invalid;
            _pendingWorld = null;
            _hasPendingForceFlag = false;

            // O(1) double-buffer swap (0 B GC) so the active path remained intact while awaiting scheduling.
            NavigationPathBuffer2D completedBuffer = _scheduledPathBuffer;
            _scheduledPathBuffer = _currentPath;
            _currentPath = completedBuffer;

            if (completedWorld == null)
            {
                _repathScheduler.NotifyRepathCompleted(completedDestination, _currentPath.HasPath);
                PathCalculated?.Invoke(this, _currentPath.Status);
                return;
            }

            AgentProfile profile = ResolveEffectiveProfile(completedWorld);
            if (completedWorld.TryGetDynamicWorld(profile, out DynamicNavigationWorld dynamicWorld)
                && _currentPath.WaypointCount > 0
                && completedWorld.TryGetSurfaceForIsland(
                    dynamicWorld,
                    _currentPath.GetWaypoint(0).IslandId,
                    out NavigationSurface2D startSurface))
            {
                _currentPath.SetSurface(startSurface);
            }
            else
            {
                _currentPath.SetSurface(null);
            }

            ApplyCompletedPath(completedWorld, in profile, completedDestination, _currentPath.HasPath);
        }

        private void ApplyCompletedPath(
            NavigationWorld2D world,
            in AgentProfile profile,
            Vector2 targetDestination,
            bool hasPath)
        {
            world.TryGetDynamicWorld(profile, out DynamicNavigationWorld dynamicWorld);
            _cachedDynamicWorld = dynamicWorld;

            if (world.TryGetWorldTopologyVersion(_agentType, out int topologyVersion, out int bakeRevision))
            {
                _hasTrackedGraphVersion = true;
                _trackedTopologyVersion = topologyVersion;
                _trackedBakeRevision = bakeRevision;
            }

            bool cancelledExecuting;
            ActiveTraversalInfo cancelled;
            if (dynamicWorld != null)
            {
                cancelledExecuting = _pathFollower.SetPath(_currentPath.CoreResult, dynamicWorld, out cancelled);
            }
            else
            {
                world.TryGetGraph(profile, out SurfaceGraph graph);
                cancelledExecuting = _pathFollower.SetPath(_currentPath.CoreResult, graph, out cancelled);
            }

            if (cancelledExecuting)
            {
                NotifyAdapterCancelled(cancelled);
            }

            _repathScheduler.NotifyRepathCompleted(targetDestination, hasPath);
            PathCalculated?.Invoke(this, _currentPath.Status);
        }

        private void CancelPendingPathRequest()
        {
            if (!_pendingTicket.IsValid)
            {
                return;
            }

            _pendingWorld?.CancelPathRequest(_pendingTicket);
            _pendingTicket = PathRequestTicket.Invalid;
            _pendingWorld = null;
            _hasPendingForceFlag = false;
        }

        private void StepPathFollowing(float deltaTime)
        {
            Vector2 actorPosition = GetCurrentActorPosition();
            IIslandTransformProvider transformProvider = ResolveTransformProvider();
            SurfaceFollowCommand command = _pathFollower.Tick(actorPosition, deltaTime, transformProvider);

            switch (command.Kind)
            {
                case SurfaceFollowCommandKind.MoveAlongSurface:
                    _movementAdapter?.MoveAlongSurface(command, deltaTime);
                    break;

                case SurfaceFollowCommandKind.StartTraversal:
                    HandleStartTraversal(command.Traversal);
                    break;

                case SurfaceFollowCommandKind.ContinueTraversal:
                    _movementAdapter?.TickTraversal(command.Traversal, deltaTime);
                    break;

                case SurfaceFollowCommandKind.CancelTraversal:
                    _movementAdapter?.CancelTraversal(command.Traversal.ExecutionToken);
                    TraversalFinished?.Invoke(this, command.Traversal, TraversalOutcome.TimedOut);
                    if (!_isStopped && _failurePolicy != TraversalFailurePolicy.StopOnFailure)
                    {
                        _repathScheduler.RequestFailureReplan();
                    }
                    break;

                case SurfaceFollowCommandKind.Arrived:
                    _movementAdapter?.StopMovement();
                    break;

                case SurfaceFollowCommandKind.RequestReplan:
                    if (command.Traversal.ExecutionToken != 0
                        && command.Traversal.State == TraversalState.Cancelled)
                    {
                        NotifyAdapterCancelled(command.Traversal);
                    }

                    _movementAdapter?.StopMovement();
                    _hasPendingForceFlag = true;
                    _repathScheduler.ForceRepath();
                    break;
            }
        }

        private IIslandTransformProvider ResolveTransformProvider()
        {
            if (_cachedDynamicWorld != null)
            {
                return _cachedDynamicWorld;
            }

            NavigationWorld2D world = World;
            if (world != null && world.TryGetDynamicWorld(_agentType, out DynamicNavigationWorld dynamicWorld))
            {
                _cachedDynamicWorld = dynamicWorld;
                return dynamicWorld;
            }

            return null;
        }

        private void HandleStartTraversal(in ActiveTraversalInfo traversal)
        {
            TraversalStarted?.Invoke(this, traversal);

            // Guard against re-entrant CancelTraversal, Stop, ReportTraversalFailed,
            // SetDestination, or component disabling inside a TraversalStarted subscriber.
            if (_isStopped || !isActiveAndEnabled || !IsExecutionTokenActive(traversal.ExecutionToken))
            {
                return;
            }

            if (_movementAdapter != null)
            {
                _movementAdapter.BeginTraversal(traversal, _onAdapterCompleted, _onAdapterFailed);
            }
            else
            {
                HandleAdapterTraversalFailed(traversal.ExecutionToken);
            }
        }

        private bool IsExecutionTokenActive(int executionToken)
        {
            if (_pathFollower == null || executionToken == 0)
            {
                return false;
            }

            ActiveTraversalInfo current = _pathFollower.CurrentTraversal;
            return current.State == TraversalState.Executing
                && current.ExecutionToken == executionToken;
        }

        private void HandleAdapterTraversalCompleted(int executionToken)
        {
            if (!_pathFollower.NotifyTraversalCompleted(executionToken, out ActiveTraversalInfo completed))
            {
                return;
            }

            TraversalFinished?.Invoke(this, completed, TraversalOutcome.Completed);
        }

        private void HandleAdapterTraversalFailed(int executionToken)
        {
            if (!_pathFollower.NotifyTraversalFailed(executionToken, out ActiveTraversalInfo failed))
            {
                return;
            }

            _movementAdapter?.CancelTraversal(executionToken);
            TraversalFinished?.Invoke(this, failed, TraversalOutcome.Failed);

            if (!_isStopped && _failurePolicy != TraversalFailurePolicy.StopOnFailure)
            {
                _repathScheduler.RequestFailureReplan();
            }
        }

        private void CancelActiveTraversalInternal(bool notifyEvent)
        {
            if (_pathFollower == null)
            {
                return;
            }

            if (_pathFollower.CancelActiveTraversal(out ActiveTraversalInfo cancelled))
            {
                _movementAdapter?.CancelTraversal(cancelled.ExecutionToken);
                if (notifyEvent)
                {
                    TraversalFinished?.Invoke(this, cancelled, TraversalOutcome.Cancelled);
                }
            }
        }

        private void NotifyAdapterCancelled(in ActiveTraversalInfo cancelled)
        {
            _movementAdapter?.CancelTraversal(cancelled.ExecutionToken);
            TraversalFinished?.Invoke(this, cancelled, TraversalOutcome.Cancelled);
        }

        private AgentProfile ResolveEffectiveProfile(NavigationWorld2D world)
        {
            AgentProfile baseProfile = _agentType != null
                ? _agentType.ToCoreProfile(world.AreaCatalog)
                : AgentProfile.DefaultGroundWalker;

            int effectiveMask = baseProfile.AreaMask & _areaMask;
            return effectiveMask == baseProfile.AreaMask
                ? baseProfile
                : baseProfile.WithRuntimeAreaSettings(effectiveMask, baseProfile.AreaCosts);
        }

        private Vector2 GetCurrentActorPosition()
        {
            if (_movementAdapter != null)
            {
                return _movementAdapter.CurrentPosition;
            }

            Vector3 pos = transform.position;
            return new Vector2(pos.x, pos.y);
        }

        private void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            _currentPath = new NavigationPathBuffer2D();
            _scheduledPathBuffer = new NavigationPathBuffer2D();
            _pathFollower = new SurfacePathFollower();
            _repathScheduler = new RepathScheduler();
            _onAdapterCompleted = HandleAdapterTraversalCompleted;
            _onAdapterFailed = HandleAdapterTraversalFailed;
            _movementAdapter = GetComponent<IMovementAdapter2D>();
            ApplySerializedPolicies();
            _isInitialized = true;
        }

        private void ApplySerializedPolicies()
        {
            _repathScheduler.Policy = new RepathPolicy(
                _minRepathIntervalSeconds,
                _destinationChangeThreshold,
                _deferRepathDuringTraversal,
                _maxConsecutiveFailures,
                _failureReplanCooldownSeconds);

            _pathFollower.WaypointArrivalRadius = _waypointArrivalRadius;
            _pathFollower.LinkApproachRadius = _linkApproachRadius;
            _pathFollower.DefaultTraversalTimeoutSeconds = _traversalTimeoutSeconds;
            _pathFollower.FailurePolicy = _failurePolicy;
            _pathFollower.FailureReplanCooldownSeconds = _failureReplanCooldownSeconds;
            _pathFollower.MaxConsecutiveFailures = _maxConsecutiveFailures;
        }
    }
}
