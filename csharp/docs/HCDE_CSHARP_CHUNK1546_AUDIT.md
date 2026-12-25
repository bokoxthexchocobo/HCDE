# Chunk 1546 hardware wall rendering

The port covers 280 credited native lines across nine complete functions in `hw_walls.cpp`. It draws walls with shared dither flags, glow and tint gradients, and per-band color and fog. It handles translucent materials, fog boundaries, mirror decals, and persistent vertex allocation. The host supplies backend state, vertex buffers, texture resources, and light upload. Live renderer integration remains unverified.

The focused run passed 10 wall and dither tests, including four new cases. The port commit is `897c7f1fb86004005ebc0681ca38ce34b556fe0e`. Coverage counted 309 managed source lines against a minimum of 140. Strict re-audit of chunks 1545 and 1546 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
