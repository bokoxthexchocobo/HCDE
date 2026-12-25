# Chunk 1488 recursive software line portals

Port commit `c19d09c8c331cd7d4aca8516ec32e6feb6f5d719`.

The complete `RenderPortal::RenderLinePortal` function in
`src/rendering/swrenderer/scene/r_portal.cpp` covers 198 native lines.
The port reflects mirror views, translates linked views and paths,
recurses over newly discovered child portals, and returns to the
parent viewpoint and masking identity. Recursion-limit fills work
in both indexed and BGRA targets.

The focused tests cover recursion limits, camera and path restoration,
nested draw order, and mirror state. The host supplies scene rasterization
and linked line transforms. Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit fixed a failure path that left the camera visibility bit changed when opaque line portal rendering threw. The incoming bit is now restored on failure, with regression coverage for a linked view crossing its destination line.
