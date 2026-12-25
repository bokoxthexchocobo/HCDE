# Chunk 1557 hardware post-processing pipeline

The port covers 326 credited native lines across twelve complete functions in `hw_postprocess.cpp`. It constructs the presenter dither texture, schedules shadow-map rendering, and binds custom shader textures, aligned uniforms, and double-buffered frame history. Custom shader instances read VM shader state so scripted uniform changes reach the next pass. Both main post-processing passes now run in native order through the managed pipeline. The host supplies texture lookup, frame copies, and GPU execution. Live GPU integration remains unverified.

The focused run passed 16 post-processing tests, including four new pipeline cases. The port commit is `8c793abc0fe5821354a8820f2adff72bf5846c3c`. Coverage counted 274 managed source lines against a minimum of 163. Strict re-audit of chunks 1554 through 1557 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
