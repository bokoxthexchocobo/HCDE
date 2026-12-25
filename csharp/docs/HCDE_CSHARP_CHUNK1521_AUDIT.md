# Chunk 1521 hardware BSP line processing

Port commit `dca760d3ef1fae1a5866f8cb4be2b16916635cf8`.

Two functions in `src/rendering/hwrenderer/scene/hw_bsp.cpp` cover 161
previously uncredited native lines. The port culls back-facing and portal
segments, updates main and radar occlusion, dispatches visible walls, and
unclips subsectors. The tally excludes the debug breakpoint block.

Four focused tests cover wall occlusion and unclipping, empty same-sector
lines, radar-only clipping, and dithered wall deduplication. The host
supplies wall processing, texture lookup, and fake-flat resolution. Live
renderer integration remains unverified.

Coverage passed with 165 managed source lines. Strict re-audit of chunks
1520 and 1521 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
