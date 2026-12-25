# Chunk 1522 hardware BSP subsector dispatch

Port commit `714a3443015bbf6682eb4653aa8c2b3de0a70a53`.

Seven functions in `src/rendering/hwrenderer/scene/hw_bsp.cpp` cover 181
previously uncredited native lines. The port rebuilds dirty polyobject BSPs,
traverses near-first, dispatches ordinary and portal-boundary lines, and
filters ordinary and portal actors before submitting sprites and shadows.

Five focused tests cover polyobject traversal, minisegs, portal-boundary
selection, and actor visibility. The host supplies polyobject rebuilding
and sprite drawing. Live renderer integration remains unverified.

Coverage passed with 174 managed source lines. Strict re-audit of chunks
1521 and 1522 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
