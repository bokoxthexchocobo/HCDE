# Chunk 1497 software fake-flat height transfers

Port commit `bbfe2461d11396ce5e5f457943fc9211c89aee1f`.

`RenderOpaquePass::FakeFlat` covers 201 previously uncredited lines in
`src/rendering/swrenderer/scene/r_opaque_pass.cpp`. The port validates
transferred planes, applies the underwater window latch, and resolves the
plane, texture, colormap, and lighting overrides for each viewing side.

Three focused tests cover window visibility and latching, above-ceiling
geometry with original lighting, and an invalid clipped fake-floor plane.
The caller supplies clip buffers and owns the underwater latch lifetime.
Live renderer integration remains unverified.

Coverage passed with 158 managed source lines. Strict re-audit of chunks
1496 and 1497 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
