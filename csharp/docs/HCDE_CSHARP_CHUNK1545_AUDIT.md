# Chunk 1545 hardware player weapon preparation and drawing

The port covers 271 credited native lines across five complete functions in `hw_weapon.cpp`. It prepares weapon quads or HUD models, applies layer bob overrides and dynamic lighting, and submits each item in the appropriate draw pass. Targeter quads join the same queue through a callback added to the previous geometry slice. The host supplies VM overrides, model lookup, dynamic lights, and backend draw state. Live renderer integration remains unverified.

The focused run passed 17 weapon sprite tests, including three new cases. The port commit is `b33315585d169d4860ff4a173325c333b08fe709`. Coverage counted 247 managed source lines against a minimum of 136. Strict re-audit of chunks 1542 through 1545 reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
