# Chunk 1528 hardware dither tracing and corona state

The port covers 160 credited native lines in four complete functions from `hw_drawinfo.cpp`. It traces six rays per dither target, marks occluding wall tiers and planes in visible map sections, filters the view actor for corona traces, and restores the main viewpoint and depth state after the corona pass. The host supplies map traces and GPU state. The compile-disabled corona sprite drawing block receives no credit.

Six focused cases passed for two-sided and one-sided wall hits, plane facing and 3D-floor eligibility, perspective and orthographic trace origins, actor identity filtering, and HUD state restoration. The port commit is `d8c731b19a06e5247408996fd1d95a4806046552`. Coverage counted 194 managed source lines against a minimum of 80. Strict re-audit of chunks 1525 through 1528 reported zero hard failures and zero soft warnings. Chunk 1525's source tally includes the corona frame timestamp field added here. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
