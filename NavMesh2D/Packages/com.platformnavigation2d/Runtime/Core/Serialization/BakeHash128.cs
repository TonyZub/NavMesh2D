// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a deterministic, culture-independent 128-bit bake hash value.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable deterministic 128-bit digest used to detect stale static bakes and verify
    /// baked payload integrity across Unity restarts and machines (see ADR-004).
    /// </summary>
    [Serializable]
    public struct BakeHash128 : IEquatable<BakeHash128>, IComparable<BakeHash128>
    {
        /// <summary>
        /// All-zero sentinel hash representing an uncomputed or empty digest.
        /// </summary>
        public static readonly BakeHash128 Empty = new BakeHash128(0UL, 0UL);

        private const string HexAlphabet = "0123456789abcdef";

        [SerializeField] private ulong _low;
        [SerializeField] private ulong _high;

        /// <summary>
        /// Lower 64 bits of the 128-bit digest.
        /// </summary>
        public ulong Low => _low;

        /// <summary>
        /// Upper 64 bits of the 128-bit digest.
        /// </summary>
        public ulong High => _high;

        /// <summary>
        /// Returns <c>true</c> when both <see cref="Low"/> and <see cref="High"/> are zero.
        /// </summary>
        public bool IsEmpty => _low == 0UL && _high == 0UL;

        /// <summary>
        /// Initializes a new <see cref="BakeHash128"/> from its lower and upper 64-bit halves.
        /// </summary>
        /// <param name="low">Lower 64 bits of the digest.</param>
        /// <param name="high">Upper 64 bits of the digest.</param>
        public BakeHash128(ulong low, ulong high)
        {
            _low = low;
            _high = high;
        }

        /// <summary>
        /// Formats this digest as a 32-character lowercase hexadecimal string (<c>High</c> followed by <c>Low</c>).
        /// </summary>
        /// <returns>Culture-independent 32-character lowercase hexadecimal string.</returns>
        public string ToHexString()
        {
            char[] buffer = new char[32];
            WriteHex(buffer, 0, _high);
            WriteHex(buffer, 16, _low);
            return new string(buffer);
        }

        /// <inheritdoc />
        public bool Equals(BakeHash128 other)
        {
            return _low == other._low && _high == other._high;
        }

        /// <inheritdoc />
        public int CompareTo(BakeHash128 other)
        {
            int highComparison = _high.CompareTo(other._high);
            return highComparison != 0 ? highComparison : _low.CompareTo(other._low);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is BakeHash128 other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(_low, _high);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return ToHexString();
        }

        /// <summary>
        /// Compares two 128-bit bake hashes for equality.
        /// </summary>
        public static bool operator ==(BakeHash128 left, BakeHash128 right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Compares two 128-bit bake hashes for inequality.
        /// </summary>
        public static bool operator !=(BakeHash128 left, BakeHash128 right)
        {
            return !left.Equals(right);
        }

        private static void WriteHex(char[] destination, int offset, ulong value)
        {
            for (int i = 15; i >= 0; i--)
            {
                destination[offset + i] = HexAlphabet[(int)(value & 0xFUL)];
                value >>= 4;
            }
        }
    }
}
