# Chunk 1550 hardware wall texture coordinates

The port covers 263 credited native lines across four complete functions in `hw_walls.cpp`. It computes wall texture and lightmap UVs, clips inverted wall edges, applies pegging and texture clamping, and routes prepared surfaces to mirror portals, light-band splitting, or regular wall submission. The shared wall model now carries the lightmap index. Live renderer integration remains unverified.

The focused run passed 13 wall tests, including five new texture cases. The port commit is `0b8c61e880e93bd09abe3af6564e24eafdba7ab9`. Coverage counted 196 managed source lines against a minimum of 132. Strict re-audit of chunks 1546 through 1550 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
