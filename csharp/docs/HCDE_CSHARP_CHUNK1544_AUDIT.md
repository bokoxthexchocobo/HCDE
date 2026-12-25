# Chunk 1544 hardware weapon geometry and targeter submission

The port covers 183 credited native lines across two complete functions in `hw_weapon.cpp`. It projects weapon quads with texture mirroring, corner offsets, pivot rotation and scaling, and vertex interpolation. It also applies targeter visibility checks and submits eligible layers with the default fullbright draw state.

The earlier weapon bob slice now initializes the current and previous corner buffers with four corners. The host supplies frame and texture lookup, vertical adjustment, network timing, and vertex upload. Live renderer integration remains unverified.

The focused run passed 14 weapon sprite tests, including four new cases. The port commit is `19c67fa80612c8ffbd5410cda8ee4129675934d6`. Coverage counted 153 managed source lines against a minimum of 92. Strict re-audit of chunks 1542 through 1544 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
