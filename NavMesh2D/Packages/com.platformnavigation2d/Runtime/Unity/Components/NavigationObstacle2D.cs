// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Scene component representing a dynamic 2D topology obstacle (door, gate, or temporary blocker).

using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Scene component defining a dynamic 2D topology blocker (such as a door, gate, or retractable barrier)
    /// that toggles graph edges and subspans inside <see cref="NavigationWorld2D"/> without running
    /// <c>GeometryExtractor2D</c> and with strictly 0 B GC on blocking toggles (see ADR-007 section 3.5.2).
    /// </summary>
    /// <remarks>
    /// Intentionally defines no per-frame <c>Update</c> loop. Transform and blocking updates are applied in
    /// batches by <see cref="NavigationWorld2D.FlushDynamicUpdates"/>. Static registries reset on
    /// <see cref="RuntimeInitializeLoadType.SubsystemRegistration"/> for disabled domain reload safety.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation Obstacle 2D")]
    public sealed class NavigationObstacle2D : MonoBehaviour
    {
        private static readonly List<NavigationObstacle2D> RegisteredObstacles = new List<NavigationObstacle2D>();

        [Header("Obstacle Geometry")]
        [Tooltip("Derive obstacle bounds from an attached Collider2D (BoxCollider2D preferred for OBB rotation).")]
        [SerializeField] private bool _useAttachedColliderBounds = true;

        [Tooltip("Manual local-space obstacle width and height when not using an attached collider.")]
        [SerializeField] private Vector2 _size = new Vector2(1f, 2f);

        [Tooltip("Manual local-space center offset when not using an attached collider.")]
        [SerializeField] private Vector2 _offset = Vector2.zero;

        [Header("Blocking Policy")]
        [Tooltip("Controls whether this obstacle currently blocks navigation topology (0 B GC runtime toggle).")]
        [SerializeField] private bool _isBlocking = true;

        [Tooltip("32-bit bitmask of navigation areas blocked by this obstacle (default: all areas).")]
        [SerializeField] private int _affectedAreaMask = AgentProfile.AllAreasMask;

        [Tooltip("Inflate blocking OBB by each agent profile's collision radius when evaluating blocked edges.")]
        [SerializeField] private bool _expandByAgentRadius = true;

        private Collider2D _cachedCollider;
        private bool _hasCachedCollider;
        private Vector2 _lastValidCenter;
        private Vector2 _lastValidHalfExtents = new Vector2(0.5f, 1f);
        private bool _hasLastValidColliderBounds;

        /// <summary>
        /// Read-only list of currently enabled <see cref="NavigationObstacle2D"/> instances for world and editor use.
        /// </summary>
        public static IReadOnlyList<NavigationObstacle2D> ActiveObstacles => RegisteredObstacles;

        /// <summary>
        /// When <c>true</c>, derives world OBB dimensions from an attached <see cref="Collider2D"/>.
        /// </summary>
        public bool UseAttachedColliderBounds
        {
            get => _useAttachedColliderBounds;
            set
            {
                if (_useAttachedColliderBounds == value)
                {
                    return;
                }

                _useAttachedColliderBounds = value;
                _hasCachedCollider = false;
                MarkGeometryDirty();
            }
        }

        /// <summary>
        /// Manual local-space obstacle width and height in world units (used when
        /// <see cref="UseAttachedColliderBounds"/> is <c>false</c> or no collider is attached).
        /// </summary>
        public Vector2 Size
        {
            get => _size;
            set
            {
                Vector2 sanitized = SanitizeSize(value);
                if (_size == sanitized)
                {
                    return;
                }

                _size = sanitized;
                MarkGeometryDirty();
            }
        }

        /// <summary>
        /// Manual local-space center offset relative to <see cref="Component.transform"/>.
        /// </summary>
        public Vector2 Offset
        {
            get => _offset;
            set
            {
                Vector2 sanitized = SanitizeVector(value);
                if (_offset == sanitized)
                {
                    return;
                }

                _offset = sanitized;
                MarkGeometryDirty();
            }
        }

        /// <summary>
        /// Runtime blocking state of this obstacle. Toggling this property marks the obstacle dirty in
        /// <see cref="NavigationWorld2D"/> with strictly 0 B GC and without triggering a full rebake.
        /// </summary>
        public bool IsBlocking
        {
            get => _isBlocking;
            set
            {
                if (_isBlocking == value)
                {
                    return;
                }

                _isBlocking = value;
                NavigationWorld2D.NotifyObstacleBlockingChanged(this);
            }
        }

        /// <summary>
        /// 32-bit bitmask of navigation areas affected by this obstacle.
        /// </summary>
        public int AffectedAreaMask
        {
            get => _affectedAreaMask;
            set
            {
                if (_affectedAreaMask == value)
                {
                    return;
                }

                _affectedAreaMask = value;
                MarkGeometryDirty();
            }
        }

        /// <summary>
        /// When <c>true</c>, expands the obstacle OBB by each agent profile's radius during blocking checks.
        /// </summary>
        public bool ExpandByAgentRadius
        {
            get => _expandByAgentRadius;
            set
            {
                if (_expandByAgentRadius == value)
                {
                    return;
                }

                _expandByAgentRadius = value;
                MarkGeometryDirty();
            }
        }

        /// <summary>
        /// Returns <c>true</c> when this component is enabled in an active hierarchy and
        /// <see cref="IsBlocking"/> is set.
        /// </summary>
        public bool EffectiveIsBlocking => _isBlocking && isActiveAndEnabled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            RegisteredObstacles.Clear();
        }

        private void Awake()
        {
            RefreshCachedCollider();
        }

        private void OnEnable()
        {
            RefreshCachedCollider();
            if (!RegisteredObstacles.Contains(this))
            {
                RegisteredObstacles.Add(this);
            }

            NavigationWorld2D.NotifyObstacleEnabled(this);
        }

        private void OnDisable()
        {
            RegisteredObstacles.Remove(this);
            NavigationWorld2D.NotifyObstacleDisabled(this);
        }

        private void OnDestroy()
        {
            RegisteredObstacles.Remove(this);
            NavigationWorld2D.NotifyObstacleDestroyed(this);
        }

        private void OnValidate()
        {
            _size = SanitizeSize(_size);
            _offset = SanitizeVector(_offset);
            _hasCachedCollider = false;
        }

        /// <summary>
        /// Marks this obstacle's geometry, offset, or area mask dirty so <see cref="NavigationWorld2D"/>
        /// recomputes its affected edge and subspan cache on the next dynamic flush.
        /// </summary>
        public void MarkGeometryDirty()
        {
            NavigationWorld2D.NotifyObstacleGeometryDirty(this);
        }

        /// <summary>
        /// Computes the world-space oriented bounding box (<paramref name="center"/>,
        /// <paramref name="halfExtents"/>, <paramref name="rotationRadians"/>) representing this obstacle (0 B GC).
        /// </summary>
        /// <param name="center">World-space OBB center.</param>
        /// <param name="halfExtents">Non-negative OBB half-extents along local X and Y axes.</param>
        /// <param name="rotationRadians">Counter-clockwise Z rotation in radians.</param>
        public void GetWorldObstacleBox(out Vector2 center, out Vector2 halfExtents, out float rotationRadians)
        {
            if (_useAttachedColliderBounds)
            {
                Collider2D attached = GetAttachedCollider();
                if (attached is BoxCollider2D box)
                {
                    ComputeBoxColliderObb(box, out center, out halfExtents, out rotationRadians);
                    return;
                }

                if (attached != null)
                {
                    ComputeGenericColliderBounds(attached, out center, out halfExtents, out rotationRadians);
                    return;
                }
            }

            ComputeManualObb(out center, out halfExtents, out rotationRadians);
        }

        /// <summary>
        /// Builds an immutable <see cref="ObstacleBlocker2D"/> snapshot from this component's current pose
        /// and blocking settings (0 B GC).
        /// </summary>
        /// <param name="obstacleId">
        /// Obstacle identifier (or <see cref="ObstacleBlocker2D.InvalidId"/> before registration).
        /// </param>
        /// <returns>Immutable pure Core <see cref="ObstacleBlocker2D"/>.</returns>
        public ObstacleBlocker2D ToCoreBlocker(int obstacleId = ObstacleBlocker2D.InvalidId)
        {
            GetWorldObstacleBox(out Vector2 center, out Vector2 halfExtents, out float rotationRadians);
            return new ObstacleBlocker2D(
                obstacleId: obstacleId,
                sourceId: GetInstanceID(),
                center: center,
                halfExtents: halfExtents,
                rotationRadians: rotationRadians,
                isBlocking: EffectiveIsBlocking,
                affectedAreaMask: _affectedAreaMask,
                expandByAgentRadius: _expandByAgentRadius);
        }

        private Collider2D GetAttachedCollider()
        {
            if (!_hasCachedCollider)
            {
                RefreshCachedCollider();
            }

            return _cachedCollider;
        }

        private void RefreshCachedCollider()
        {
            TryGetComponent(out _cachedCollider);
            _hasCachedCollider = true;
        }

        private void ComputeBoxColliderObb(
            BoxCollider2D box,
            out Vector2 center,
            out Vector2 halfExtents,
            out float rotationRadians)
        {
            // Derive OBB directly from BoxCollider2D.size/offset/transform so opening a door by disabling
            // its BoxCollider2D never collapses bounds to zero (Unity returns empty Bounds when disabled).
            Transform tr = box.transform;
            Vector3 worldCenter = tr.TransformPoint(new Vector3(box.offset.x, box.offset.y, 0f));
            center = new Vector2(worldCenter.x, worldCenter.y);

            Vector3 lossyScale = tr.lossyScale;
            float edgePad = Mathf.Max(0f, box.edgeRadius);
            float halfX = (Mathf.Abs(box.size.x * lossyScale.x) * 0.5f) + edgePad;
            float halfY = (Mathf.Abs(box.size.y * lossyScale.y) * 0.5f) + edgePad;
            halfExtents = new Vector2(Mathf.Max(0f, halfX), Mathf.Max(0f, halfY));
            rotationRadians = ExtractRotationRadians(tr.localToWorldMatrix);
        }

        private void ComputeGenericColliderBounds(
            Collider2D collider,
            out Vector2 center,
            out Vector2 halfExtents,
            out float rotationRadians)
        {
            rotationRadians = 0f;
            if (collider.enabled && collider.gameObject.activeInHierarchy)
            {
                Bounds bounds = collider.bounds;
                Vector3 c = bounds.center;
                Vector3 ext = bounds.extents;
                center = new Vector2(c.x, c.y);
                halfExtents = new Vector2(Mathf.Max(0f, ext.x), Mathf.Max(0f, ext.y));
                _lastValidCenter = center;
                _lastValidHalfExtents = halfExtents;
                _hasLastValidColliderBounds = true;
                return;
            }

            if (_hasLastValidColliderBounds)
            {
                center = _lastValidCenter;
                halfExtents = _lastValidHalfExtents;
                return;
            }

            ComputeManualObb(out center, out halfExtents, out rotationRadians);
        }

        private void ComputeManualObb(out Vector2 center, out Vector2 halfExtents, out float rotationRadians)
        {
            Transform tr = transform;
            Vector3 worldCenter = tr.TransformPoint(new Vector3(_offset.x, _offset.y, 0f));
            center = new Vector2(worldCenter.x, worldCenter.y);

            Vector3 lossyScale = tr.lossyScale;
            Vector2 sanitizedSize = SanitizeSize(_size);
            halfExtents = new Vector2(
                Mathf.Abs(sanitizedSize.x * lossyScale.x) * 0.5f,
                Mathf.Abs(sanitizedSize.y * lossyScale.y) * 0.5f);
            rotationRadians = ExtractRotationRadians(tr.localToWorldMatrix);
        }

        private static float ExtractRotationRadians(in Matrix4x4 localToWorld)
        {
            float axisX = localToWorld.m00;
            float axisY = localToWorld.m10;
            return (axisX * axisX) + (axisY * axisY) > 1e-12f
                ? Mathf.Atan2(axisY, axisX)
                : 0f;
        }

        private static Vector2 SanitizeSize(Vector2 size)
        {
            return new Vector2(
                SanitizeNonNegative(size.x, 1f),
                SanitizeNonNegative(size.y, 2f));
        }

        private static Vector2 SanitizeVector(Vector2 value)
        {
            return new Vector2(
                float.IsNaN(value.x) || float.IsInfinity(value.x) ? 0f : value.x,
                float.IsNaN(value.y) || float.IsInfinity(value.y) ? 0f : value.y);
        }

        private static float SanitizeNonNegative(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < 0f ? 0f : value;
        }
    }
}
