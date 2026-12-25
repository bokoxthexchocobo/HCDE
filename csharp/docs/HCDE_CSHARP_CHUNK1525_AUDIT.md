# Chunk 1525 hardware draw-info lifecycle

The port covers 166 native lines in eight complete functions from `hw_drawinfo.cpp`. It manages draw-info pooling, the scene stack, root and portal uniforms, visibility buffers, map-section selection, and the camera's height-transfer area. Nested scenes inherit fullbright flags from the active parent at entry. The level and renderer host supply map lookups, global visibility, and allocator reset.

Four focused cases passed for Build and Doom lighting, scene nesting and reuse, and camera area and map-section selection. The port commit is `97ddc79f57d65aaacb385ac7359ccb7820fad013`. Coverage counted 280 managed lines against a minimum of 83. Strict re-audit of chunks 1524 and 1525 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
