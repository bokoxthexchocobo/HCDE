# Chunk 1483 software draw segment walls and fog

Port commit `377f1305d8e5f6f1f876f879c8456831aed6cf6d`.

Seven complete functions in `src/rendering/swrenderer/line/r_renderdrawsegment.cpp`
cover 239 native lines. The port dispatches fog, translucent midtextures,
and individual 3D-floor walls. It computes pegged texture heights, clips
walls to projected and existing ranges, and selects the lighting sector
and alpha for wall draws.

Three focused tests cover wall heights, skybox clipping, invisible wall
rejection, and fog, wall, and decal order. The host supplies projection,
rasterization, and 3D-floor range traversal. Live integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit corrected front-only 3D-floor wall lighting. The native range swaps sectors before selecting its back sector, which resolves to the original front sector. The managed clip also carries the native traversal direction.
