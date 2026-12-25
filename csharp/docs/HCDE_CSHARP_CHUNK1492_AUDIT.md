# Chunk 1492 software voxel coverage buffers

Port commit `b4f8a218c25283bf5e2f9abed2acb8e3f57f4b30`.

Seven complete functions in `src/rendering/swrenderer/things/r_voxel.cpp`
cover 185 native lines. The port manages the coverage and optional color
buffers, merges adjacent and overlapping column spans, and reuses released
span slots. It tracks the actual color allocation height so a spans-only
resize followed by a color pass cannot reuse an undersized buffer.

Three focused tests cover column isolation and span merging, storage growth
and reuse, and offscreen buffer lifecycle. Live voxel rasterizer integration
remains unverified.

Coverage passed with 129 managed source lines. Strict re-audit of chunks
1491 and 1492 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
