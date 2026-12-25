# Chunk 1481 software sprite styles

Port commit `83bfb0d1c2e6b6766a294ad8211db0fd16df3908`.

Four complete functions in `src/rendering/swrenderer/viewport/r_spritedrawer.cpp`
cover 249 native lines. The port selects sprite column drawers and prepares
their blend factors, precision, translation, and fixed-color inputs.
It handles shadow stencils and shaded camera lighting.

Three focused tests cover normal and translated draws, blend precision,
inverted fixed colors, shadow stencils, and shaded camera light selection.
The host supplies palette translation and lighting state.
Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit restored the native default column drawer. Newly created style arguments now start with the ordinary draw column before any style has been selected.
