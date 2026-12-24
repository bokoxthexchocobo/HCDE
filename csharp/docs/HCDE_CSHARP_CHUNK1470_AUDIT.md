# Chunk 1470 hardware flat draw helpers

Port commit `7b659d2745de142d241c992eac85803d42f7d167`.

Seven complete functions in `src/rendering/hwrenderer/scene/hw_flats.cpp`
cover 201 native lines. The C# port uses the existing column-major matrix
implementation for texture transforms and builds rotated skybox vertices.
It filters and uploads section lighting and submits indexed subsectors,
alternate plane fans, and the three flood-plane stencil passes.

Focused tests cover the matrix no-op, canvas flip and transform order,
negative skybox angles, light filtering and index reuse, and flood-plane
state restoration. The host supplies render state, light upload, and
ordered map data. Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

The follow-up audit found that the shared matrix rotation left six
stack-allocated entries unwritten. The rotation now clears those entries
before multiplying, matching the native matrix's homogeneous coordinates.
