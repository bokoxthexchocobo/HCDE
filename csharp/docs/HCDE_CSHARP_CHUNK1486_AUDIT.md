# Chunk 1486 software wall and silhouette projection

Port commit `ebb81d90aeee98bca00043fc98600473975669c2`.

Six complete functions in `src/rendering/swrenderer/line/r_wallsetup.cpp`
cover 252 native lines. The port rotates and clips wall endpoints, computes
pixel-center depth and texture fractions, projects horizontal and sloped
wall silhouettes, and applies ceiling and floor clip columns.

Five focused tests cover frustum edges, near culling, reverse-side texture
mapping, mirrors, and sloped silhouettes. Live software renderer
integration remains unverified.


Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit found that empty wall intervals skipped the native offscreen classification. Equal endpoints now retain the above or below result without touching the silhouette buffer.
