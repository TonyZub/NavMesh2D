// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Preallocated ring buffer tracking recent DynamicNavigationWorld topology changes (0 B GC).

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Fixed-capacity ring buffer of <see cref="WorldChangeRecord"/> entries supporting strictly zero-GC
    /// selective path invalidation (see ADR-007 section 3.4.3).
    /// </summary>
    public sealed class WorldChangeSet
    {
        /// <summary>
        /// Default maximum version delta guaranteed for selective invalidation before conservative replan.
        /// </summary>
        public const int DefaultVersionHistoryCapacity = 16;

        /// <summary>
        /// Default preallocated record ring capacity (multiple records may share a single flushed version).
        /// </summary>
        public const int DefaultRecordCapacity = 64;

        private readonly WorldChangeRecord[] _records;
        private int _writeCursor;
        private int _count;
        private int _evictedMaxVersion;
        private int _latestVersion;

        /// <summary>
        /// Maximum number of version increments retained for selective invalidation.
        /// </summary>
        public int VersionHistoryCapacity { get; }

        /// <summary>
        /// Physical ring-buffer capacity in <see cref="WorldChangeRecord"/> entries.
        /// </summary>
        public int RecordCapacity => _records.Length;

        /// <summary>
        /// Number of records currently stored in the ring buffer (<c>0..RecordCapacity</c>).
        /// </summary>
        public int Count => _count;

        /// <summary>
        /// Most recent topology version recorded in this change set.
        /// </summary>
        public int LatestVersion => _latestVersion;

        /// <summary>
        /// Initializes a new <see cref="WorldChangeSet"/> with preallocated storage.
        /// </summary>
        /// <param name="versionHistoryCapacity">Maximum version span for exact selective checks (&gt;= 1).</param>
        /// <param name="recordCapacity">Physical ring capacity in records (&gt;= <paramref name="versionHistoryCapacity"/>).</param>
        public WorldChangeSet(
            int versionHistoryCapacity = DefaultVersionHistoryCapacity,
            int recordCapacity = DefaultRecordCapacity)
        {
            if (versionHistoryCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(versionHistoryCapacity),
                    versionHistoryCapacity,
                    "Version history capacity must be at least 1.");
            }

            int safeRecordCapacity = recordCapacity < versionHistoryCapacity
                ? versionHistoryCapacity
                : recordCapacity;

            VersionHistoryCapacity = versionHistoryCapacity;
            _records = new WorldChangeRecord[safeRecordCapacity];
            _writeCursor = 0;
            _count = 0;
            _evictedMaxVersion = 0;
            _latestVersion = 0;
        }

        /// <summary>
        /// Appends a topology change record to the ring buffer without heap allocations (0 B GC).
        /// </summary>
        /// <param name="record">Change record stamped with the current world topology version.</param>
        public void RecordChange(in WorldChangeRecord record)
        {
            if (_count == _records.Length)
            {
                int evictedVersion = _records[_writeCursor].Version;
                if (evictedVersion > _evictedMaxVersion)
                {
                    _evictedMaxVersion = evictedVersion;
                }
            }
            else
            {
                _count++;
            }

            _records[_writeCursor] = record;
            _writeCursor = (_writeCursor + 1) % _records.Length;

            if (record.Version > _latestVersion)
            {
                _latestVersion = record.Version;
            }
        }

        /// <summary>
        /// Returns <c>true</c> if every topology change strictly newer than <paramref name="lastObservedVersion"/>
        /// up to <paramref name="currentWorldVersion"/> is still retained without overflow (0 B GC).
        /// </summary>
        /// <param name="lastObservedVersion">Topology version previously observed by an agent.</param>
        /// <param name="currentWorldVersion">Current world topology version.</param>
        /// <returns><c>true</c> when exact selective evaluation is possible; <c>false</c> when conservative replan is required.</returns>
        public bool HasCompleteHistorySince(int lastObservedVersion, int currentWorldVersion)
        {
            if (lastObservedVersion < 0 || lastObservedVersion > currentWorldVersion)
            {
                return false;
            }

            if (lastObservedVersion == currentWorldVersion)
            {
                return true;
            }

            if (currentWorldVersion - lastObservedVersion > VersionHistoryCapacity)
            {
                return false;
            }

            return lastObservedVersion >= _evictedMaxVersion;
        }

        /// <summary>
        /// Returns the chronological <paramref name="index"/>-th retained record (<c>0</c> = oldest, <c>Count - 1</c> = newest).
        /// </summary>
        /// <param name="index">Zero-based chronological index in <c>[0, Count)</c>.</param>
        /// <returns>The retained <see cref="WorldChangeRecord"/>.</returns>
        public WorldChangeRecord GetRecordChronological(int index)
        {
            if (index < 0 || index >= _count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "Index out of range.");
            }

            int oldestIndex = _count == _records.Length ? _writeCursor : 0;
            int slot = (oldestIndex + index) % _records.Length;
            return _records[slot];
        }

        /// <summary>
        /// Resets all stored records and version tracking without reallocating the backing array.
        /// </summary>
        /// <param name="initialVersion">Initial topology version baseline.</param>
        public void Clear(int initialVersion = 0)
        {
            _writeCursor = 0;
            _count = 0;
            _evictedMaxVersion = 0;
            _latestVersion = initialVersion;
        }
    }
}
