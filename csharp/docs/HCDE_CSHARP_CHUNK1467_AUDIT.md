# Chunk 1467 indexed sector plane vertices

Port commit `f69d772666cd5fac3a4aaf6e087f853dda6d7a44`.

Six complete functions in `src/rendering/hwrenderer/hw_vertexbuilder.cpp`
cover 167 native lines. The C# port builds indexed floor and ceiling
vertices, preserves lightmap UVs with separate subsector fans, and
records index ranges for height transfers and attached 3D floors.

Tests cover rebased indices, the transparent-door floor offset,
lightmap selection, and attached-plane index ranges. Live renderer
upload and frame updates remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Shared sector topology now rejects out-of-range indices before adding
that sector's vertices or rebased indices. Regression coverage checks
negative and too-large indices against a populated buffer. Port
coverage, strict re-audit, and all 14 test projects passed.
