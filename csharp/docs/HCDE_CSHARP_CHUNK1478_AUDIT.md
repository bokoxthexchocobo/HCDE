# Chunk 1478 software scene dispatch

Port commit `590d5553ec59c0c6c497b524c1ed00bd207177f2`.

Seven complete functions in `src/rendering/swrenderer/scene/r_scene.cpp`
cover 185 native lines. The port sets up screen and canvas rendering,
clears and copies render buffers, handles actor visibility and view
restoration, and partitions the view for the scene workers.

Three focused tests cover BGRA row strides, slice boundaries, single-worker
operation, timeout propagation, and canvas restoration. The host supplies
the actual worker pool, scene drawing, and viewport operations.
Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit found that native screen copy compares buffer addresses. The managed path now skips copying when both views start at the same address, even when their lengths differ.
