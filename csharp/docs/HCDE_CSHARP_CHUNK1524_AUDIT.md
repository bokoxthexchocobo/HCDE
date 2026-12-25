# Chunk 1524 hardware BSP traversal and worker

The port covers 258 native lines in eight complete `hw_bsp.cpp` functions. It traverses the near child first, applies far-child clip tests and the seen-node exception, and runs the orthographic overlap pass when fog of war is disabled. The worker consumes wall, flat, sprite, particle, and portal jobs in order. The pass joins the worker before deferred dither sight checks.

The managed render queue connects the existing line and subsector dispatch slices. The fake-sector cache synchronizes access by the producer and worker. The surviving source counts for chunks 1466, 1521, and 1523 include these integration changes.

The port commit is `e95ee0a02b398b9b90d1e2cc1c6e4e9b585ef06e`. Coverage counted 295 managed source lines against a minimum of 129. Strict re-audit of chunks 1466 and 1521 through 1524 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors. Five traversal test cases cover seen BSP bounds, orthographic overlap, worker dispatch, and the post-join ordering of sight checks.
