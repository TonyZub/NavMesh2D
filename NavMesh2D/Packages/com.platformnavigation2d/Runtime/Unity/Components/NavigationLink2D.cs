// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Scene component authoring manual off-mesh traversal links and runtime toggle state.

using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Scene component defining a manual 2D off-mesh traversal link (<c>Jump</c>, <c>Drop</c>,
    /// <c>Climb</c>, <c>Ladder</c>, <c>RidePlatform</c>, <c>Teleport</c>, or <c>Custom</c>)
    /// baked into <see cref="NavigationSurface2D"/> graphs and toggleable at runtime in <c>O(1)</c>
    /// without rebaking (see ADR-006 section 3.3.2).
    /// </summary>
    [AddComponentMenu("Platform Navigation 2D/Navigation Link 2D")]
    public sealed class NavigationLink2D : MonoBehaviour
    {
        /// <summary>
        /// Maximum valid navigation area index (<c>31</c>).
        /// </summary>
        public const int MaxAreaId = AreaCostTable.AreaCount - 1;

        private const float MinSnapDistance = 0.05f;

        [Header("Link Anchors")]
        [Tooltip("Local start anchor offset relative to this Transform when Start Anchor Transform is unset.")]
        [SerializeField] private Vector2 _startOffset = new Vector2(-1f, 0f);

        [Tooltip("Local-space end anchor offset relative to this Transform (used when End Anchor Transform is unset).")]
        [SerializeField] private Vector2 _endOffset = new Vector2(1f, 0f);

        [Tooltip("Optional child or scene Transform overriding Start Offset in world space.")]
        [SerializeField] private Transform _startAnchorTransform;

        [Tooltip("Optional child or scene Transform overriding End Offset in world space.")]
        [SerializeField] private Transform _endAnchorTransform;

        [Header("Traversal Semantics")]
        [Tooltip("Semantic traversal kind emitted to IMovementAdapter2D when crossing this link.")]
        [SerializeField] private TraversalKind _traversalKind = TraversalKind.Jump;

        [Tooltip("When true, agents may cross Start <-> End; when false, only Start -> End (one-way).")]
        [SerializeField] private bool _isBidirectional = true;

        [Tooltip("Navigation area index (0..31) evaluated against runtime AreaMask and AreaCostTable.")]
        [Range(0, MaxAreaId)]
        [SerializeField] private int _areaId = 0;

        [Tooltip("Static metric cost multiplier (>= 1.0) applied when Cost Override is 0.")]
        [Min(1f)]
        [SerializeField] private float _costMultiplier = 1f;

        [Tooltip("Optional fixed traversal cost (> 0 overrides Euclidean distance; 0 = automatic).")]
        [Min(0f)]
        [SerializeField] private float _costOverride = 0f;

        [Tooltip("Marks this link as non-metric (automatically enabled for Teleport links).")]
        [SerializeField] private bool _isNonMetric = false;

        [Header("Anchor Snapping & Filtering")]
        [Tooltip("Maximum Euclidean distance in world units allowed when snapping anchors onto walkable surfaces.")]
        [Min(MinSnapDistance)]
        [SerializeField] private float _maxAnchorSnapDistance = RawOffMeshLink2D.DefaultMaxAnchorSnapDistance;

        [Tooltip("Maximum allowed agent radius in world units (0 = unlimited).")]
        [Min(0f)]
        [SerializeField] private float _maxAllowedAgentRadius = 0f;

        [Tooltip("Maximum allowed agent height in world units (0 = unlimited).")]
        [Min(0f)]
        [SerializeField] private float _maxAllowedAgentHeight = 0f;

        [Tooltip("Override the default TraversalCapabilities requirement derived from Traversal Kind.")]
        [SerializeField] private bool _useCustomCapabilities = false;

        [Tooltip("Explicit TraversalCapabilities mask required when Use Custom Capabilities is enabled.")]
        [SerializeField] private TraversalCapabilities _requiredCapabilities = TraversalCapabilities.Jump;

        [Tooltip("Non-negative executor identifier forwarded for TraversalKind.Custom links.")]
        [Min(0)]
        [SerializeField] private int _executorId = 0;

        [Header("Runtime State & Validation")]
        [Tooltip("Controls whether this link is currently traversable at runtime (O(1) toggle without rebake).")]
        [SerializeField] private bool _linkEnabled = true;

        [Tooltip("Editor/bake validation policy (AnchorsOnly default, or ParabolicEnvelope for jumps).")]
        [SerializeField] private LinkValidationPolicy _validationPolicy = LinkValidationPolicy.AnchorsOnly;

        /// <summary>
        /// Local-space start anchor offset relative to <see cref="Component.transform"/>.
        /// </summary>
        public Vector2 StartOffset
        {
            get => _startOffset;
            set => _startOffset = value;
        }

        /// <summary>
        /// Local-space end anchor offset relative to <see cref="Component.transform"/>.
        /// </summary>
        public Vector2 EndOffset
        {
            get => _endOffset;
            set => _endOffset = value;
        }

        /// <summary>
        /// World-space start anchor position.
        /// </summary>
        public Vector2 WorldStart
        {
            get
            {
                Vector3 world = _startAnchorTransform != null
                    ? _startAnchorTransform.position
                    : transform.TransformPoint(new Vector3(_startOffset.x, _startOffset.y, 0f));
                return new Vector2(world.x, world.y);
            }
        }

        /// <summary>
        /// World-space end anchor position.
        /// </summary>
        public Vector2 WorldEnd
        {
            get
            {
                Vector3 world = _endAnchorTransform != null
                    ? _endAnchorTransform.position
                    : transform.TransformPoint(new Vector3(_endOffset.x, _endOffset.y, 0f));
                return new Vector2(world.x, world.y);
            }
        }

        /// <summary>
        /// Semantic traversal action type for this link.
        /// </summary>
        public TraversalKind TraversalKind
        {
            get => _traversalKind;
            set => _traversalKind = SanitizeTraversalKind(value);
        }

        /// <summary>
        /// When <c>true</c>, the link is bidirectional (Start &lt;-&gt; End); otherwise one-way (Start -&gt; End).
        /// </summary>
        public bool IsBidirectional
        {
            get => _isBidirectional;
            set => _isBidirectional = value;
        }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> assigned to this link.
        /// </summary>
        public byte AreaId
        {
            get => (byte)Mathf.Clamp(_areaId, 0, MaxAreaId);
            set => _areaId = Mathf.Clamp(value, 0, MaxAreaId);
        }

        /// <summary>
        /// Static cost multiplier (<c>&gt;= 1.0</c>) applied when <see cref="CostOverride"/> is zero.
        /// </summary>
        public float CostMultiplier
        {
            get => _costMultiplier;
            set => _costMultiplier = Mathf.Max(1f, value);
        }

        /// <summary>
        /// Optional explicit fixed cost (<c>0</c> = derive automatically from Euclidean anchor distance).
        /// </summary>
        public float CostOverride
        {
            get => _costOverride;
            set => _costOverride = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Indicates whether this link is non-metric (always <c>true</c> for <see cref="TraversalKind.Teleport"/>).
        /// </summary>
        public bool IsNonMetric
        {
            get => _isNonMetric || _traversalKind == TraversalKind.Teleport;
            set => _isNonMetric = value;
        }

        /// <summary>
        /// Maximum anchor snap radius in world units.
        /// </summary>
        public float MaxAnchorSnapDistance
        {
            get => _maxAnchorSnapDistance;
            set => _maxAnchorSnapDistance = Mathf.Max(MinSnapDistance, value);
        }

        /// <summary>
        /// Maximum permitted agent radius in world units (<c>0</c> = unlimited).
        /// </summary>
        public float MaxAllowedAgentRadius
        {
            get => _maxAllowedAgentRadius;
            set => _maxAllowedAgentRadius = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Maximum permitted agent height in world units (<c>0</c> = unlimited).
        /// </summary>
        public float MaxAllowedAgentHeight
        {
            get => _maxAllowedAgentHeight;
            set => _maxAllowedAgentHeight = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Effective <see cref="TraversalCapabilities"/> mask required for an agent to use this link.
        /// </summary>
        public TraversalCapabilities RequiredCapabilities => _useCustomCapabilities
            ? _requiredCapabilities
            : (TraversalCapabilities)RawOffMeshLink2D.GetDefaultCapabilityMask(_traversalKind);

        /// <summary>
        /// Non-negative custom executor identifier for <see cref="TraversalKind.Custom"/> links.
        /// </summary>
        public int ExecutorId
        {
            get => _executorId;
            set => _executorId = Mathf.Max(0, value);
        }

        /// <summary>
        /// Validation policy used during editor inspection and optional parabolic reachability checks.
        /// </summary>
        public LinkValidationPolicy ValidationPolicy
        {
            get => _validationPolicy;
            set => _validationPolicy = value;
        }

        /// <summary>
        /// Runtime enabled state of this link. Updating this property in PlayMode updates the active
        /// <see cref="NavigationWorld2D"/> in <c>O(1)</c> with 0 B GC without rebaking (see ADR-006).
        /// </summary>
        public bool LinkEnabled
        {
            get => _linkEnabled;
            set
            {
                if (_linkEnabled == value)
                {
                    return;
                }

                _linkEnabled = value;
                SyncRuntimeEnabledState(value && isActiveAndEnabled);
            }
        }

        private void OnEnable()
        {
            SyncRuntimeEnabledState(_linkEnabled);
        }

        private void OnDisable()
        {
            SyncRuntimeEnabledState(false);
        }

        private void OnValidate()
        {
            _traversalKind = SanitizeTraversalKind(_traversalKind);
            _areaId = Mathf.Clamp(_areaId, 0, MaxAreaId);
            _costMultiplier = SanitizeMin(_costMultiplier, 1f, 1f);
            _costOverride = SanitizeMin(_costOverride, 0f, 0f);
            _maxAnchorSnapDistance = SanitizeMin(
                _maxAnchorSnapDistance,
                MinSnapDistance,
                RawOffMeshLink2D.DefaultMaxAnchorSnapDistance);
            _maxAllowedAgentRadius = SanitizeMin(_maxAllowedAgentRadius, 0f, 0f);
            _maxAllowedAgentHeight = SanitizeMin(_maxAllowedAgentHeight, 0f, 0f);
            _executorId = Mathf.Max(0, _executorId);

            if (!_useCustomCapabilities)
            {
                _requiredCapabilities =
                    (TraversalCapabilities)RawOffMeshLink2D.GetDefaultCapabilityMask(_traversalKind);
            }
        }

        /// <summary>
        /// Configures explicit custom capability requirements instead of the default derived from
        /// <see cref="TraversalKind"/>.
        /// </summary>
        /// <param name="capabilities">Explicit required <see cref="TraversalCapabilities"/> mask.</param>
        public void SetCustomCapabilities(TraversalCapabilities capabilities)
        {
            _useCustomCapabilities = true;
            _requiredCapabilities = capabilities;
        }

        /// <summary>
        /// Converts this component into a pure <see cref="RawOffMeshLink2D"/> descriptor for Core baking
        /// and deterministic source hashing in world space (see ADR-006 section 3.1.2).
        /// </summary>
        /// <returns>
        /// Immutable <see cref="RawOffMeshLink2D"/> matching this component's current transform and settings.
        /// </returns>
        public RawOffMeshLink2D ToRawLink()
        {
            return ToRawLinkInternal(WorldStart, WorldEnd);
        }

        /// <summary>
        /// Converts this component into a pure <see cref="RawOffMeshLink2D"/> descriptor expressed in
        /// the local coordinate space of <paramref name="localSpaceRoot"/> for <c>DynamicIsland</c> baking
        /// (see ADR-007 section 3.1.1).
        /// </summary>
        /// <param name="localSpaceRoot">
        /// Island root transform, or <c>null</c> to emit world-space coordinates.
        /// </param>
        /// <returns>Immutable <see cref="RawOffMeshLink2D"/> in island-local or world coordinates.</returns>
        public RawOffMeshLink2D ToRawLink(Transform localSpaceRoot)
        {
            if (localSpaceRoot == null)
            {
                return ToRawLinkInternal(WorldStart, WorldEnd);
            }

            Vector2 localStart = ResolveAnchorInLocalSpace(_startAnchorTransform, _startOffset, localSpaceRoot);
            Vector2 localEnd = ResolveAnchorInLocalSpace(_endAnchorTransform, _endOffset, localSpaceRoot);
            return ToRawLinkInternal(localStart, localEnd);
        }

        private RawOffMeshLink2D ToRawLinkInternal(Vector2 startPosition, Vector2 endPosition)
        {
            uint? capabilityOverride = _useCustomCapabilities ? (uint)_requiredCapabilities : (uint?)null;
            bool effectiveEnabled = _linkEnabled && enabled && gameObject.activeInHierarchy;

            return new RawOffMeshLink2D(
                sourceId: GetInstanceID(),
                startPosition: startPosition,
                endPosition: endPosition,
                kind: SanitizeTraversalKind(_traversalKind),
                isBidirectional: _isBidirectional,
                areaId: AreaId,
                costMultiplier: Mathf.Max(1f, _costMultiplier),
                explicitCost: Mathf.Max(0f, _costOverride),
                isNonMetric: IsNonMetric,
                isEnabled: effectiveEnabled,
                maxAnchorSnapDistance: Mathf.Max(MinSnapDistance, _maxAnchorSnapDistance),
                maxAllowedAgentRadius: Mathf.Max(0f, _maxAllowedAgentRadius),
                maxAllowedAgentHeight: Mathf.Max(0f, _maxAllowedAgentHeight),
                requiredCapabilityMask: capabilityOverride,
                executorId: Mathf.Max(0, _executorId));
        }

        private Vector2 ResolveAnchorInLocalSpace(
            Transform anchorTransform,
            Vector2 localOffset,
            Transform localSpaceRoot)
        {
            if (anchorTransform != null)
            {
                Vector3 localAnchor = localSpaceRoot.InverseTransformPoint(anchorTransform.position);
                return new Vector2(localAnchor.x, localAnchor.y);
            }

            if (ReferenceEquals(transform, localSpaceRoot))
            {
                return localOffset;
            }

            Vector3 worldPoint = transform.TransformPoint(new Vector3(localOffset.x, localOffset.y, 0f));
            Vector3 localPoint = localSpaceRoot.InverseTransformPoint(worldPoint);
            return new Vector2(localPoint.x, localPoint.y);
        }

        private void SyncRuntimeEnabledState(bool effectiveEnabled)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            NavigationWorld2D world = NavigationWorld2D.Active;
            if (world != null)
            {
                world.SetLinkEnabled(
                    GetInstanceID(),
                    WorldStart,
                    WorldEnd,
                    SanitizeTraversalKind(_traversalKind),
                    _maxAnchorSnapDistance,
                    effectiveEnabled);
            }
        }

        private static TraversalKind SanitizeTraversalKind(TraversalKind kind)
        {
            return kind == TraversalKind.Walk || kind == TraversalKind.Step
                ? TraversalKind.Jump
                : kind;
        }

        private static float SanitizeMin(float value, float min, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < min ? min : value;
        }
    }
}
