# Chunk 1460 sky matrices and draw submission

Port commit `e0c8b9a866e2cb56d55c35d5acaaf41e8824f850`.

Six complete functions in `src/common/rendering/hwrenderer/data/hw_skydome.cpp`
cover 188 native lines. The C# port samples and caches cap colors, sets
sky matrices, submits dome fan and strip ranges, and selects wrapped
or separate skybox faces.

Tests cover texture-height scaling, mirrored UVs, cap tinting, draw
order, skybox face selection, and vertical stretch. Missing bitmaps
use white caps. Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Cap-color sampling now rejects invalid bitmap dimensions or truncated
pixel data before indexing or caching. A regression test verifies that
a corrected bitmap can be read after the failed attempt. Port coverage,
strict re-audit, and all 14 solution test projects passed.
