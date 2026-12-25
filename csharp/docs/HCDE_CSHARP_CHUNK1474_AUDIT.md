# Chunk 1474 hardware viewpoint and shadow-light collection

Port commit `b527d1dec7b64e17334a69bd07a872aa39cadf54`.

Three complete functions in `src/rendering/hwrenderer/hw_entrypoint.cpp`
cover 202 native lines. The C# port scores lights in portal-relative
coordinates, applies the budget and quality gates, uploads world-space
light rows, and clears unused rows. The viewpoint path selects shadow
updates and dispatches each eye's scene and postprocessing.

Focused tests exercise stable light ranking, row clearing, stereo
projections, and offscreen main-view rendering. The render host supplies
the scene and device operations. Live GPU integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit moved the scene viewpoint read to the stereo shift, after scene setup, so the shift uses the scene's current position and yaw. The stereo regression now exercises a position adjustment during scene setup.
