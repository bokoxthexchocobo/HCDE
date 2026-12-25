# Chunk 1549 hardware wall light-band splitting

The port covers 183 credited native lines across three complete functions in `hw_walls.cpp`. It uses hardware clipping for crossing planes when available and otherwise splits the geometry at the intersection. It preserves wall fractions and interpolates texture and lightmap coordinates across the new edges. A collapsed vertical edge uses the upper UV to keep the shared corner finite. Shared wall coordinates now carry the split flags and both UV sets into wall submission. Live renderer integration remains unverified.

The focused run passed 12 wall tests, including four new cases. The port commit is `aa1df12fb24ef51eb83ab8ab3f82aeb877a6ce86`. Coverage counted 170 managed source lines against a minimum of 92. Strict re-audit of chunks 1546 through 1549 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
