# Chunk 1551 hardware middle textures

The port covers 234 credited native lines in `HWWall::DoMidTexture` from `hw_walls.cpp`. It computes two-sided middle texture bounds, places fog sheets before textured walls, applies blend and portal flags, and submits visible texture areas through wall light-band splitting. The shared wall model now carries the portal offset and slicing flags. Live renderer integration remains unverified.

The focused run passed 14 wall tests, including five new middle-texture cases. The port commit is `b40e6e606f994bbca2877dd0f94aa358edfc573e`. Coverage counted 203 managed source lines against a minimum of 117.

Strict re-audit of chunks 1546 through 1551 reported zero hard failures and zero soft warnings. All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
