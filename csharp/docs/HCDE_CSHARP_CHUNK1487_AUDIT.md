# Chunk 1487 software portal dispatch

Port commit `835a623aa38c585b4aea03a3325e0dce0fdb758d`.

Five complete functions in `src/rendering/swrenderer/scene/r_portal.cpp`
cover 198 native lines. The port sets up sky and linked plane portals,
draws masked portal passes in reverse order, restores the main viewpoint,
and manages the initial line portal queue.

Three focused tests cover view restoration, portal clip sentinels,
opaque fallback, and line queue snapshots. The host supplies rasterization,
portal-plane queues, and individual line portal rendering.
Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit fixed an error path that left the active portal marked as inside a skybox after opaque rendering failed. Regression coverage checks the marker, view, and portal list stacks are restored.
