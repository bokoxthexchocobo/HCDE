# Chunk 1515 paletted tilted spans

Port commit `3eeaab8eba83ad3698b7c3ce34003ecde67f243f`.

Two functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
221 active native lines. The port draws perspective-correct 16-pixel
blocks, preserves the native one-pixel tail sampling rule, interpolates
plane colormap rows, and dispatches tilted dynamic lighting. The tally
excludes the disabled reference sampler and commented block sizes.

Four focused tests cover full and partial blocks, the one-pixel tail,
visibility capping, and dynamic light dispatch. Live renderer integration
remains unverified.

Coverage passed with 123 managed source lines. Strict re-audit of chunks
1514 and 1515 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
