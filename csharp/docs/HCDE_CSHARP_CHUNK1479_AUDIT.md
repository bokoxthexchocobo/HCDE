# Chunk 1479 software texture pixels and spans

Port commit `8137d421c38792f2d2ca1ae8cee906e4ed023f31`.

Eight complete functions in `src/rendering/swrenderer/textures/r_swtexture.cpp`
cover 232 native lines. The port probes texture dimensions, loads indexed and
BGRA pixels in column order, and publishes per-update pixel views with
transparent-column spans.

Three focused tests cover physical-size rounding, transposed pixel data,
format-specific transparency, span reuse, and update caching. The host
supplies the texture source, palette conversion, and BGRA mipmap generation.
Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit added size checks before caching indexed or BGRA pixels. Truncated source data now fails explicitly and can be retried without reusing the failed buffer.
