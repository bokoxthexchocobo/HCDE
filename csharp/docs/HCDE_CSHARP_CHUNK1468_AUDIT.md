# Chunk 1468 sector topology and vertex buffer updates

Port commit `69bd41fad00656ed993901182d48e90c00efb880`.

Ten complete functions in `src/rendering/hwrenderer/hw_vertexbuilder.cpp`
cover 177 native lines. The C# port assembles per-sector topology,
uploads static vertices and indices, and updates changed plane heights
for the active pipeline, including height transfers and 3D floor models.

Tests cover section offsets, delegated hole triangulation, reserved
vertices, same-model floor indices, and per-pipeline updates. The host
supplies hole triangulation and buffer uploads. Live GPU integration
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Topology assembly now rejects conflicting coordinates for a shared map
vertex ID. Regression coverage verifies the failure across subsectors.
Port coverage, strict re-audit, and all 14 test projects passed.
