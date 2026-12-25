# Chunk 1547 hardware wall lighting and submission

The port covers 217 credited native lines across two complete functions in `hw_walls.cpp`. It selects side or polyobject-section lights, culls candidates against the wall plane and extents, and uses the shared dynamic-light packer. Wall submission resolves translucency, fullbright, and decal eligibility, then queues a snapshot before clearing reusable state. The previous wall render model now supports that snapshot and reset. The host supplies indexed lights, buffers, decals, and queue storage. Live renderer integration remains unverified.

The focused run passed eight wall tests, including four new cases. The port commit is `9532c3b3dbcc34d532cb718421526d21d9d46faa`. Coverage counted 159 managed source lines against a minimum of 109. Strict re-audit of chunks 1546 and 1547 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
