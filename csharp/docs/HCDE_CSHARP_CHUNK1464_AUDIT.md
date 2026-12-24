# Chunk 1464 clipper projection and BSP bounds

Port commit `635c8651a15e644d714eb5b5936db22155164a0d`.

Eight complete functions in `src/rendering/hwrenderer/scene/hw_clipper.cpp`
cover 183 native lines. The C# port converts view-relative yaw and pitch
to pseudoangles, projects orthographic views, and checks BSP bounds
through the existing angular clipper.

Tests cover angle wraparound, radar offsets, orthographic clamping,
both native pitch precision paths, and bounding-box visibility.
Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

A singular orthographic pitch projection now keeps the BSP bounding box
visible. Regression coverage exercises both a zero projection scale and
a zero pitch cosine. Coverage, strict re-audit, and all 14 projects passed.
The dedicated-server bootstrap test passed after an isolated retry and
a complete suite rerun.
