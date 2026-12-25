# Chunk 1482 masked software sprite columns

Port commit `7515a038aa712e71b8f365669df24f105fdf0944`.

Three complete functions in `src/rendering/swrenderer/viewport/r_spritedrawer.cpp`
cover 250 native lines. The port projects masked sprites, clips their
transparent-column spans, and emits indexed and BGRA draw commands.
BGRA uses mip-level pixels while clipping against base-level spans.

Four focused tests cover indexed clipping, fixed-point bounds, flipped
projection, projected light offsets, and filtered BGRA mip draws.
The host supplies viewport, lighting, and rasterization operations.
Live software renderer integration remains unverified.


Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit confirmed the format-specific equal-clip behavior. A zero-height span dispatches a zero-count BGRA column while the indexed path skips it. Both cases now have regression coverage.
