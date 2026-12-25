# Chunk 1494 software wall-segment dispatch

Port commit `819861b4c4259c6329af3b38584a1b4d94048b2b`.

`SWRenderLine::RenderWallSegment` covers 165 previously uncredited native
lines in `src/rendering/swrenderer/line/r_line.cpp`. The port prepares one
wall at a time, records per-range sprite silhouettes, queues translucent
work with a backup clip, and dispatches plane marking, opaque textures,
decals and portals in native order.

Three focused tests cover clip timing, one-sided and portal silhouettes,
and the fake-floor plane-only pass. The host supplies scene state and draw
operations. The port reuses the managed translucent texture-coordinate
projector. Live renderer integration remains unverified.

Coverage passed with 168 managed source lines. Strict re-audit of chunks
1493 and 1494 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
