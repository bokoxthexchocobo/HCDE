# Chunk 1469 hardware level mesh surfaces

Port commit `9bb549c13482f474c83858f3b2e5de0a8d300103`.

Ten complete functions in `src/rendering/hwrenderer/doom_levelmesh.cpp`
cover 366 native lines. The C# port assembles walls, subsector floors
and ceilings, and 3D-floor surfaces. It emits the per-surface UV indices
and triangle indices while skipping degenerate triangles.

Tests cover wall winding, sky and texture visibility, shared 3D-floor
identity, flipped control planes, and degenerate triangles. Non-sky
surfaces use a deterministic false sky flag. Live renderer integration
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit aligned the wall-plane normalization and distance arithmetic with
the native float and double intermediate types. Height evaluation now multiplies
by the plane's negative reciprocal, matching native evaluation order.
