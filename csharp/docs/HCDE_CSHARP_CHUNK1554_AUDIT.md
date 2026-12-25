# Chunk 1554 hardware bloom and menu blur

The port covers 227 credited native lines across six complete functions in `hw_postprocess.cpp`. It sizes and reuses render target descriptors, extracts bloom using camera exposure, computes normalized Gaussian weights, and schedules the downsample, blur, upsample, and composite passes. Bloom uses four levels and additive blending into the scene viewport. Menu blur uses three levels and replaces the screen viewport. The host executes the passes using the existing shaders. Live GPU integration remains unverified.

All four focused tests passed. The port commit is `99887b05e1752018e2d6dbd40ecf4a9e0016f2b9`. Coverage counted 185 managed source lines against a minimum of 114. Strict re-audit of chunks 1553 and 1554 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
