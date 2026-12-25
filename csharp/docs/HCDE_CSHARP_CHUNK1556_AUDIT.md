# Chunk 1556 hardware colormaps, tone mapping, and ambient occlusion

The port covers 301 credited native lines across seven complete functions in `hw_postprocess.cpp`. It schedules fixed colormap and flash passes, builds the palette tone-map lookup table with the shared precision matcher, and schedules depth linearization, SSAO, depth-aware blur, and scene-color composition. The shared pass descriptors now carry scene attachments, a third input, and texture data. Ambient noise uses a seeded Mersenne Twister with the libstdc++ canonical double conversion. Live GPU integration remains unverified.

The focused run passed 27 post-processing and palette tests, including four new cases. The port commit is `618f3f9e21f1dd5bf1c098510c64db323481b4d1`. Coverage counted 265 managed source lines against a minimum of 151. Strict re-audit of chunk 1395 and chunks 1554 through 1556 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
