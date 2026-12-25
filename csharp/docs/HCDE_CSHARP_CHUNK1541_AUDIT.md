# Chunk 1541 hardware sprite clipping and particles

The port covers 313 credited native lines across three complete functions in `hw_sprites.cpp`. It splits sprites at sector light bands, adjusts floor and ceiling clipping, and prepares particle geometry, lighting, and draw-list submission. The host supplies texture animation, sector resolution, and nonparticle visual thinker adjustment. Live renderer integration remains unverified.

The focused run passed 17 sprite tests, including six new cases. The port commit is `a5bf06ace0b38f8c7a1f41a91bfebc74146a3163`. Coverage counted 260 managed source lines against a minimum of 157. Strict re-audit of chunks 1540 and 1541 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
