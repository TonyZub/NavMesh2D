// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines immutable structural and runtime navigation capabilities for a 2D agent class.

using System;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Core.Profiles
{
    /// <summary>
    /// Immutable agent navigation profile describing body clearance dimensions, surface inclination
    /// capabilities, corner attachment rules, step height, and runtime area filters/costs (see ADR-003 and ADR-005).
    /// </summary>
    public readonly struct AgentProfile : IEquatable<AgentProfile>
    {
        /// <summary>
        /// Maximum permitted ground slope angle in degrees (strictly less than 90 deg per ADR-003).
        /// </summary>
        public const float MaxAllowedGroundSlopeDegrees = 89f;

        /// <summary>
        /// Angular boundary tolerance in degrees applied in <see cref="CanStandOnSurfaceAngle"/>
        /// to prevent floating-point jitter from rejecting exact threshold surfaces (such as 45 or 90 deg).
        /// </summary>
        public const float AngleToleranceDegrees = 0.25f;

        /// <summary>
        /// Default 32-bit area mask enabling all navigation areas (<c>~0</c>).
        /// </summary>
        public const int AllAreasMask = ~0;

        /// <summary>
        /// Reference preset for a standard ground walker (<c>Radius = 0.30</c>, <c>Height = 0.85</c>,
        /// <c>MaxGroundSlope = 45</c> deg, <c>MaxStepHeight = 0.40</c>, see ADR-005 section 3.1.3).
        /// </summary>
        public static readonly AgentProfile DefaultGroundWalker = new AgentProfile(
            radius: 0.30f,
            height: 0.85f,
            maxGroundSlopeDegrees: 45f,
            orientationMode: AgentOrientationMode.GroundOnly,
            attachmentMode: SurfaceAttachmentMode.GravityBound,
            maxStepHeight: 0.40f);

        /// <summary>
        /// Reference preset for an agile jumper (<c>Radius = 0.25</c>, <c>Height = 0.80</c>,
        /// <c>MaxGroundSlope = 50</c> deg, <c>MaxStepHeight = 0.45</c>, see ADR-005 section 3.1.3).
        /// </summary>
        public static readonly AgentProfile DefaultAgileJumper = new AgentProfile(
            radius: 0.25f,
            height: 0.80f,
            maxGroundSlopeDegrees: 50f,
            orientationMode: AgentOrientationMode.GroundOnly,
            attachmentMode: SurfaceAttachmentMode.GravityBound,
            maxStepHeight: 0.45f);

        /// <summary>
        /// Reference preset for a heavy brute (<c>Radius = 0.55</c>, <c>Height = 1.80</c>,
        /// <c>MaxGroundSlope = 30</c> deg, <c>MaxStepHeight = 0.35</c>, see ADR-005 section 3.1.3).
        /// </summary>
        public static readonly AgentProfile DefaultHeavyBrute = new AgentProfile(
            radius: 0.55f,
            height: 1.80f,
            maxGroundSlopeDegrees: 30f,
            orientationMode: AgentOrientationMode.GroundOnly,
            attachmentMode: SurfaceAttachmentMode.GravityBound,
            maxStepHeight: 0.35f);

        /// <summary>
        /// Reference preset for a wall/ceiling crawler (<c>Radius = 0.30</c>, <c>Height = 0.70</c>,
        /// <c>FullSurfaceWrap</c>, <c>FullSurfaceAdhesion</c>, <c>MaxStepHeight = 0.30</c>, see ADR-005 section 3.1.3).
        /// </summary>
        public static readonly AgentProfile DefaultWallCeilingCrawler = new AgentProfile(
            radius: 0.30f,
            height: 0.70f,
            maxGroundSlopeDegrees: 45f,
            orientationMode: AgentOrientationMode.FullSurfaceWrap,
            attachmentMode: SurfaceAttachmentMode.FullSurfaceAdhesion,
            maxStepHeight: 0.30f);

        /// <summary>
        /// Half-width of the agent body along the surface tangent in world units (<c>&gt; 0</c>).
        /// </summary>
        public float Radius { get; }

        /// <summary>
        /// Agent clearance height along the outward surface normal in world units (<c>&gt; 0</c>).
        /// </summary>
        public float Height { get; }

        /// <summary>
        /// Maximum walkable ground slope inclination in degrees (<c>[0, 89]</c>).
        /// </summary>
        public float MaxGroundSlopeDegrees { get; }

        /// <summary>
        /// Minimum wall inclination angle in degrees (<c>[0, 180]</c>, default <c>45</c>).
        /// </summary>
        public float MinWallAngleDegrees { get; }

        /// <summary>
        /// Maximum wall inclination angle in degrees (<c>[MinWallAngleDegrees, 180]</c>, default <c>135</c>).
        /// </summary>
        public float MaxWallAngleDegrees { get; }

        /// <summary>
        /// Minimum ceiling inclination angle in degrees (<c>[90, 180]</c>, default <c>135</c>, used in <see cref="AgentOrientationMode.Custom"/>).
        /// </summary>
        public float MinCeilingAngleDegrees { get; }

        /// <summary>
        /// High-level surface orientation capability mode.
        /// </summary>
        public AgentOrientationMode OrientationMode { get; }

        /// <summary>
        /// Corner adhesion mode governing valid transitions between adjacent spans.
        /// </summary>
        public SurfaceAttachmentMode AttachmentMode { get; }

        /// <summary>
        /// Indicates whether ground surfaces up to <see cref="MaxGroundSlopeDegrees"/> are walkable.
        /// </summary>
        public bool CanWalkGround { get; }

        /// <summary>
        /// Indicates whether wall surfaces within <c>[MinWallAngleDegrees, MaxWallAngleDegrees]</c> are climbable.
        /// </summary>
        public bool CanClimbWalls { get; }

        /// <summary>
        /// Indicates whether ceiling surfaces at or above <see cref="MinCeilingAngleDegrees"/> are traversable.
        /// </summary>
        public bool CanTraverseCeilings { get; }

        /// <summary>
        /// Maximum upward step height along anti-gravity in world units (<c>&gt;= 0</c>).
        /// </summary>
        public float MaxStepHeight { get; }

        /// <summary>
        /// Runtime 32-bit navigation area inclusion mask (does not invalidate baked graph topology).
        /// </summary>
        public int AreaMask { get; }

        /// <summary>
        /// Runtime area cost multiplier table (defaults to <see cref="AreaCostTable.Default"/>; does not invalidate baked graph topology).
        /// </summary>
        public AreaCostTable AreaCosts { get; }

        /// <summary>
        /// Runtime bitmask of off-mesh traversal capabilities evaluated per edge during A*
        /// (defaults to <see cref="TraversalCapabilities.All"/>; does not alter <see cref="ComputeBakeProfileHash"/>, see ADR-006).
        /// </summary>
        public uint TraversalCapabilityMask { get; }

        /// <summary>
        /// Initializes a validated <see cref="AgentProfile"/>.
        /// </summary>
        /// <param name="radius">Half-width in world units (&gt; 0).</param>
        /// <param name="height">Body height along the outward normal in world units (&gt; 0).</param>
        /// <param name="maxGroundSlopeDegrees">Maximum ground slope in degrees (<c>[0, 89]</c>).</param>
        /// <param name="orientationMode">Surface orientation capability mode.</param>
        /// <param name="attachmentMode">Corner attachment mode.</param>
        /// <param name="maxStepHeight">Maximum step-up height in world units (&gt;= 0).</param>
        /// <param name="minWallAngleDegrees">Minimum wall angle in degrees (<c>[0, 180]</c>).</param>
        /// <param name="maxWallAngleDegrees">Maximum wall angle in degrees (<c>[minWallAngleDegrees, 180]</c>).</param>
        /// <param name="minCeilingAngleDegrees">Minimum ceiling angle in degrees (<c>[90, 180]</c>).</param>
        /// <param name="canWalkGround">Ground capability flag (honored in <see cref="AgentOrientationMode.Custom"/>).</param>
        /// <param name="canClimbWalls">Wall capability flag (honored in <see cref="AgentOrientationMode.Custom"/>).</param>
        /// <param name="canTraverseCeilings">Ceiling capability flag (honored in <see cref="AgentOrientationMode.Custom"/>).</param>
        /// <param name="areaMask">32-bit runtime navigation area mask.</param>
        /// <param name="areaCosts">Optional runtime area cost table; <c>null</c> uses <see cref="AreaCostTable.Default"/>.</param>
        /// <param name="traversalCapabilityMask">Runtime bitmask of <see cref="TraversalCapabilities"/> flags.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when any dimension, slope, or angle bound is invalid.</exception>
        public AgentProfile(
            float radius,
            float height,
            float maxGroundSlopeDegrees = 45f,
            AgentOrientationMode orientationMode = AgentOrientationMode.GroundOnly,
            SurfaceAttachmentMode attachmentMode = SurfaceAttachmentMode.GravityBound,
            float maxStepHeight = 0.40f,
            float minWallAngleDegrees = 45f,
            float maxWallAngleDegrees = 135f,
            float minCeilingAngleDegrees = 135f,
            bool canWalkGround = true,
            bool canClimbWalls = false,
            bool canTraverseCeilings = false,
            int areaMask = AllAreasMask,
            AreaCostTable areaCosts = null,
            uint traversalCapabilityMask = (uint)TraversalCapabilities.All)
        {
            ValidateStrictlyPositive(radius, nameof(radius));
            ValidateStrictlyPositive(height, nameof(height));
            ValidateRange(maxGroundSlopeDegrees, 0f, MaxAllowedGroundSlopeDegrees, nameof(maxGroundSlopeDegrees));
            ValidateRange(minWallAngleDegrees, 0f, 180f, nameof(minWallAngleDegrees));
            ValidateRange(maxWallAngleDegrees, minWallAngleDegrees, 180f, nameof(maxWallAngleDegrees));
            ValidateRange(minCeilingAngleDegrees, 90f, 180f, nameof(minCeilingAngleDegrees));
            ValidateNonNegative(maxStepHeight, nameof(maxStepHeight));

            Radius = radius;
            Height = height;
            MaxGroundSlopeDegrees = maxGroundSlopeDegrees;
            MinWallAngleDegrees = minWallAngleDegrees;
            MaxWallAngleDegrees = maxWallAngleDegrees;
            MinCeilingAngleDegrees = minCeilingAngleDegrees;
            OrientationMode = orientationMode;
            AttachmentMode = attachmentMode;
            MaxStepHeight = maxStepHeight;
            AreaMask = areaMask;
            AreaCosts = areaCosts ?? AreaCostTable.Default;
            TraversalCapabilityMask = traversalCapabilityMask;

            switch (orientationMode)
            {
                case AgentOrientationMode.GroundOnly:
                    CanWalkGround = true;
                    CanClimbWalls = false;
                    CanTraverseCeilings = false;
                    break;

                case AgentOrientationMode.GroundAndWalls:
                    CanWalkGround = true;
                    CanClimbWalls = true;
                    CanTraverseCeilings = false;
                    break;

                case AgentOrientationMode.FullSurfaceWrap:
                    CanWalkGround = true;
                    CanClimbWalls = true;
                    CanTraverseCeilings = true;
                    break;

                default:
                    CanWalkGround = canWalkGround;
                    CanClimbWalls = canClimbWalls;
                    CanTraverseCeilings = canTraverseCeilings;
                    break;
            }
        }

        /// <summary>
        /// Evaluates whether this agent can stand on a surface with inclination <paramref name="angleDegrees"/>
        /// relative to gravity (<c>0</c> = flat floor, <c>90</c> = vertical wall, <c>180</c> = ceiling).
        /// </summary>
        /// <param name="angleDegrees">Surface inclination angle in degrees in <c>[0, 180]</c>.</param>
        /// <returns><c>true</c> if the surface inclination is permitted; otherwise <c>false</c>.</returns>
        public bool CanStandOnSurfaceAngle(float angleDegrees)
        {
            if (float.IsNaN(angleDegrees) || float.IsInfinity(angleDegrees)
                || angleDegrees < -AngleToleranceDegrees || angleDegrees > 180f + AngleToleranceDegrees)
            {
                return false;
            }

            if (OrientationMode == AgentOrientationMode.FullSurfaceWrap)
            {
                return true;
            }

            if (CanWalkGround && angleDegrees <= MaxGroundSlopeDegrees + AngleToleranceDegrees)
            {
                return true;
            }

            if (CanClimbWalls
                && angleDegrees >= MinWallAngleDegrees - AngleToleranceDegrees
                && angleDegrees <= MaxWallAngleDegrees + AngleToleranceDegrees)
            {
                return true;
            }

            if (CanTraverseCeilings && angleDegrees >= MinCeilingAngleDegrees - AngleToleranceDegrees)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> if <paramref name="areaId"/> is permitted by <see cref="AreaMask"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns><c>true</c> when the corresponding bit in <see cref="AreaMask"/> is set; otherwise <c>false</c>.</returns>
        public bool CanUseArea(byte areaId)
        {
            return areaId < AreaCostTable.AreaCount && ((AreaMask & (1 << areaId)) != 0);
        }

        /// <summary>
        /// Returns the runtime cost multiplier for <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns>Positive cost multiplier for <paramref name="areaId"/>.</returns>
        public float GetAreaCostMultiplier(byte areaId)
        {
            return (AreaCosts ?? AreaCostTable.Default).GetCostMultiplier(areaId);
        }

        /// <summary>
        /// Computes the minimum cost multiplier among all areas enabled in <paramref name="areaMask"/>.
        /// </summary>
        /// <param name="areaMask">32-bit navigation area mask.</param>
        /// <returns>Minimum cost multiplier across enabled areas.</returns>
        public float ComputeMinAreaCostMultiplier(int areaMask)
        {
            return (AreaCosts ?? AreaCostTable.Default).ComputeMinCostMultiplier(areaMask);
        }

        /// <summary>
        /// Returns a copy of this profile with updated runtime <see cref="AreaMask"/> and <see cref="AreaCosts"/>
        /// without altering its structural bake hash.
        /// </summary>
        /// <param name="areaMask">New 32-bit area mask.</param>
        /// <param name="areaCosts">Optional area cost table; <c>null</c> keeps current costs.</param>
        /// <returns>Copy of this profile with the specified runtime routing parameters.</returns>
        public AgentProfile WithRuntimeAreaSettings(int areaMask, AreaCostTable areaCosts = null)
        {
            return new AgentProfile(
                Radius,
                Height,
                MaxGroundSlopeDegrees,
                OrientationMode,
                AttachmentMode,
                MaxStepHeight,
                MinWallAngleDegrees,
                MaxWallAngleDegrees,
                MinCeilingAngleDegrees,
                CanWalkGround,
                CanClimbWalls,
                CanTraverseCeilings,
                areaMask,
                areaCosts ?? AreaCosts,
                TraversalCapabilityMask);
        }

        /// <summary>
        /// Returns a copy of this profile with updated runtime <see cref="TraversalCapabilityMask"/>
        /// without altering its structural bake hash.
        /// </summary>
        /// <param name="capabilities">Allowed off-mesh traversal capability flags.</param>
        /// <returns>Copy of this profile with the specified capability bitmask.</returns>
        public AgentProfile WithTraversalCapabilities(TraversalCapabilities capabilities)
        {
            return WithTraversalCapabilities((uint)capabilities);
        }

        /// <summary>
        /// Returns a copy of this profile with updated runtime <see cref="TraversalCapabilityMask"/>
        /// without altering its structural bake hash.
        /// </summary>
        /// <param name="capabilityMask">Raw 32-bit capability mask.</param>
        /// <returns>Copy of this profile with the specified capability bitmask.</returns>
        public AgentProfile WithTraversalCapabilities(uint capabilityMask)
        {
            return new AgentProfile(
                Radius,
                Height,
                MaxGroundSlopeDegrees,
                OrientationMode,
                AttachmentMode,
                MaxStepHeight,
                MinWallAngleDegrees,
                MaxWallAngleDegrees,
                MinCeilingAngleDegrees,
                CanWalkGround,
                CanClimbWalls,
                CanTraverseCeilings,
                AreaMask,
                AreaCosts,
                capabilityMask);
        }

        /// <summary>
        /// Returns <c>true</c> if this profile satisfies all bits in <paramref name="requiredCapabilityMask"/>.
        /// </summary>
        /// <param name="requiredCapabilityMask">Required capability bitmask of a graph edge.</param>
        /// <returns><c>true</c> if allowed; otherwise <c>false</c>.</returns>
        public bool HasCapabilities(uint requiredCapabilityMask)
        {
            return requiredCapabilityMask == 0u
                || (TraversalCapabilityMask & requiredCapabilityMask) == requiredCapabilityMask;
        }

        /// <summary>
        /// Computes the deterministic 128-bit hash of the structural bake parameters only
        /// (excluding runtime <see cref="AreaMask"/> and <see cref="AreaCosts"/>, see ADR-005 section 3.1.2).
        /// </summary>
        /// <returns>Deterministic 128-bit profile key used to select a baked <c>SurfaceGraph</c> variant.</returns>
        public BakeHash128 ComputeBakeProfileHash()
        {
            return BakeHashCalculator.ComputeAgentProfileHash(
                Radius,
                Height,
                MaxGroundSlopeDegrees,
                MinWallAngleDegrees,
                MaxWallAngleDegrees,
                MinCeilingAngleDegrees,
                (byte)OrientationMode,
                (byte)AttachmentMode,
                CanWalkGround,
                CanClimbWalls,
                CanTraverseCeilings,
                MaxStepHeight);
        }

        /// <inheritdoc />
        public bool Equals(AgentProfile other)
        {
            return Radius.Equals(other.Radius)
                && Height.Equals(other.Height)
                && MaxGroundSlopeDegrees.Equals(other.MaxGroundSlopeDegrees)
                && MinWallAngleDegrees.Equals(other.MinWallAngleDegrees)
                && MaxWallAngleDegrees.Equals(other.MaxWallAngleDegrees)
                && MinCeilingAngleDegrees.Equals(other.MinCeilingAngleDegrees)
                && OrientationMode == other.OrientationMode
                && AttachmentMode == other.AttachmentMode
                && CanWalkGround == other.CanWalkGround
                && CanClimbWalls == other.CanClimbWalls
                && CanTraverseCeilings == other.CanTraverseCeilings
                && MaxStepHeight.Equals(other.MaxStepHeight)
                && AreaMask == other.AreaMask
                && TraversalCapabilityMask == other.TraversalCapabilityMask
                && ReferenceEquals(AreaCosts ?? AreaCostTable.Default, other.AreaCosts ?? AreaCostTable.Default);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is AgentProfile other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(ComputeBakeProfileHash(), AreaMask, TraversalCapabilityMask);
        }

        /// <summary>
        /// Equality operator comparing all profile fields.
        /// </summary>
        public static bool operator ==(AgentProfile left, AgentProfile right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Inequality operator comparing all profile fields.
        /// </summary>
        public static bool operator !=(AgentProfile left, AgentProfile right)
        {
            return !left.Equals(right);
        }

        private static void ValidateStrictlyPositive(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite and strictly positive.");
            }
        }

        private static void ValidateNonNegative(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite and non-negative.");
            }
        }

        private static void ValidateRange(float value, float min, float max, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
            {
                throw new ArgumentOutOfRangeException(
                    paramName,
                    value,
                    "Value must be finite and within [" + min + ", " + max + "].");
            }
        }
    }
}
