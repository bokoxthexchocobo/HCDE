# Chunk 1562 OpenGL framebuffer frame operations

The port covers 228 credited native lines across twenty-four complete functions in `gl_framebuffer.cpp`. It handles material precaching, lightmap uploads, screen and save targets, shadow-map updates, and stereo and post-processing dispatch. Screenshot readback samples the letterboxed image at pixel centers, reverses GL row order, and preserves the HDR gamma flag. Wipe captures copy the current pipeline image. Existing framebuffer and post-processing ports supply the target bindings and eye state. Live GPU integration remains unverified.

The focused run passed 12 framebuffer and post-processing tests, including four new frame cases. The port commit is `002f95c5d4e390233364efd56542d892eb725117`. Coverage counted 312 managed source lines against a minimum of 114. Strict re-audit of chunks 1560 through 1562 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
