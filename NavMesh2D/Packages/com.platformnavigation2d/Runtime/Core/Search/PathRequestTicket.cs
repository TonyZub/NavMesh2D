// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable generational handle identifying a queued PathRequestScheduler request.

using System;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Lightweight generational ticket returned by <see cref="PathRequestScheduler"/> when enqueuing
    /// a path request (see ADR-008 section 3.1.1).
    /// </summary>
    /// <remarks>
    /// A default-initialized ticket has <see cref="Generation"/> equal to <c>0</c> and <see cref="IsValid"/>
    /// equal to <c>false</c>. Every active ticket receives a non-zero generation that advances on
    /// completion or cancellation to prevent stale handle collisions.
    /// </remarks>
    public readonly struct PathRequestTicket : IEquatable<PathRequestTicket>
    {
        /// <summary>
        /// Sentinel invalid ticket (<c>default</c>).
        /// </summary>
        public static readonly PathRequestTicket Invalid = default;

        /// <summary>
        /// Zero-based internal slot index in the scheduler pool.
        /// </summary>
        public int SlotIndex { get; }

        /// <summary>
        /// Non-zero monotonic generation stamped when the ticket was allocated (<c>0</c> = invalid).
        /// </summary>
        public uint Generation { get; }

        /// <summary>
        /// Returns <c>true</c> if this ticket carries a non-zero generation and non-negative slot index.
        /// </summary>
        public bool IsValid => Generation != 0u && SlotIndex >= 0;

        /// <summary>
        /// Initializes a new <see cref="PathRequestTicket"/>.
        /// </summary>
        /// <param name="slotIndex">Pool slot index.</param>
        /// <param name="generation">Non-zero slot generation.</param>
        public PathRequestTicket(int slotIndex, uint generation)
        {
            SlotIndex = slotIndex;
            Generation = generation;
        }

        /// <inheritdoc />
        public bool Equals(PathRequestTicket other)
        {
            return SlotIndex == other.SlotIndex && Generation == other.Generation;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is PathRequestTicket other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(SlotIndex, Generation);
        }

        /// <summary>
        /// Equality operator comparing slot index and generation.
        /// </summary>
        public static bool operator ==(PathRequestTicket left, PathRequestTicket right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Inequality operator comparing slot index and generation.
        /// </summary>
        public static bool operator !=(PathRequestTicket left, PathRequestTicket right)
        {
            return !left.Equals(right);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return IsValid
                ? "PathRequestTicket(Slot=" + SlotIndex + ", Gen=" + Generation + ")"
                : "PathRequestTicket(Invalid)";
        }
    }
}
