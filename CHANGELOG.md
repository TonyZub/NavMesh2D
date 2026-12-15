# Changelog

All notable changes to **Platform Navigation 2D** (`com.platformnavigation2d`) are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Planned
- Sprint 1 / P1: Assembly definition scaffolds (`Core`, `Unity`, `Editor`, `Tests.EditMode`, `Tests.PlayMode`, `Samples`) and smoke tests.
- Sprint 1 / P2–P3: `ContourNormalizer`, `DirectedSurfaceSpan`, `GeometryExtractor2D` (`BoxCollider2D`, `PolygonCollider2D`), `NavigationSurface2D`, 5 Golden Scenes, and Scene View Debug Gizmos.

## [0.1.0-preview.1] - 2026-12-16

### Added
- Created embedded UPM package manifest `NavMesh2D/Packages/com.platformnavigation2d/package.json` for Unity `6000.3` with zero third-party runtime dependencies (built-in `com.unity.modules.physics2d` only).
- Established mandatory C# coding and documentation standards in `docs/architecture/CodingStandards.md`.
- Defined assembly architecture, namespaces, dependency rules, and `PlatformNavigation2D.Samples` isolation in `docs/architecture/AssemblyLayout.md`.
- Recorded foundational Architecture Decision Records:
  - `ADR-001`: Coordinate spaces, transform normalization (including mirrored transforms), `Core`/`Collider2D` boundary, and `EdgeCollider2D`/`PlatformEffector2D` semantics.
  - `ADR-002`: `DirectedSurfaceSpan` data model, separation of geometry vertices and routing nodes, deterministic ordering, and graph invariants.
  - `ADR-003`: Surface angle convention `angle(N, -normalize(G))` in `0..180°`, agent orientation modes (replacing fictitious `360°` slopes), and global gravity in v1.
- Added project `README.md`, `CHANGELOG.md`, and updated `docs/PlatformNavigation2D_Development_Plan.md` with ratified package naming and the isolated Interactive Showcase block.
