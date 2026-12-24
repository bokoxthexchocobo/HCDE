# Chunk 1459 sky geometry and vertex buffers

Port commit `a845803641e3fbe4123a93b963bbd831e7bb42b4`.

Seven complete functions in `src/common/rendering/hwrenderer/data/hw_skydome.cpp`
cover 223 native lines. The C# port builds fog geometry, both sky dome
styles, and skybox faces, then uploads the packed static vertices.

Tests cover primitive offsets, hemisphere winding and UVs, skybox
face order, packed layout, and buffer disposal. Dome vertices use
deterministic default lightmap fields. Live rendering remains
unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Renderers can now retrieve the uploaded vertex buffer while its
geometry owner is alive. A regression test verifies that access
returns the uploaded instance and fails after disposal. Port coverage,
strict re-audit, and all 14 solution test projects passed.
