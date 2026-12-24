# Chunk 1455 burn wipe and effect selection

Port commit `27d9671cc3469ba44f81a7104173d83ca5f59c1f`.

Six complete functions in `src/common/2d/wipe.cpp` cover 154 native
lines. The C# port selects the wipe effect, spreads heat across the
burn mask, updates the renderer through the host, and disposes the
mask before the screen textures.

Tests check horizontal wrapping, phase retention, the heat threshold,
the time limit, renderer call order, and resource disposal. Live
renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.
