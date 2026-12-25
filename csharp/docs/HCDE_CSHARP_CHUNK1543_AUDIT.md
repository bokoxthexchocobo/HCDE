# Chunk 1543 hardware weapon sprite lighting and style

The port covers 156 credited native lines across three complete functions in `hw_weapon.cpp`. It resolves fake-flat and 3D band lighting, applies fullbright with underwater tint, and prepares the weapon blend, alpha, shader override, and object color. When no 3D band matches, the port retains the fake-flat colormap to give that case a defined result. The host supplies fake-flat resolution, sector glow, and layer and inventory style hooks. Live renderer integration remains unverified.

The focused run passed 10 weapon sprite tests, including five new cases. The port commit is `7937702b5035f1061a10541a65ef35f6e1a7faee`. Coverage counted 156 managed source lines against a minimum of 78. Strict re-audit of chunks 1542 and 1543 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
