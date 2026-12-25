# Chunk 1555 hardware camera post-processing

The port covers 211 credited native lines across seven complete functions in `hw_postprocess.cpp`. It computes lens distortion and chromatic coefficients, selects FXAA shader presets and versions, and downsamples scene luminance for camera exposure. Exposure replaces the camera texture on the first frame after a resize and blends subsequent frames into the same texture used by bloom. The shared pass descriptors now support next-target output, shader versions, alpha blending, and R32f textures. Live GPU integration remains unverified.

The focused run passed eight post-processing tests, including four new camera cases. The port commit is `b8c13ad22bd18af8dc25a136c0c7f220afc0cb53`. Coverage counted 155 managed source lines against a minimum of 106. Strict re-audit of chunks 1554 and 1555 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
