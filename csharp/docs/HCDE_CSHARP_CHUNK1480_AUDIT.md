# Chunk 1480 software BGRA mipmap generation

Port commit `d1f031446ce4ef3c252be934958858fc02e33194`.

Four complete functions in `src/rendering/swrenderer/textures/r_swtexture.cpp`
cover 159 native lines. The port transposes BGRA bitmaps, allocates space for
the mip chain, downsamples in linear space, and sharpens with a wrapped 3x3
filter. It preserves the original base pixels and uses floating-point values
between levels.

Three focused tests cover odd dimensions, alpha filtering, level sizing,
and the default software texture path. Live software renderer integration
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit checked the four native functions and added a nonuniform 4-by-4 BGRA fixture. The fixture verifies both filtered levels, both axes of the wrapped kernel, and independent color and alpha channels.
