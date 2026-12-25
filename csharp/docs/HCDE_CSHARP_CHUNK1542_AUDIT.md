# Chunk 1542 hardware weapon sprite positioning and bobbing

The port covers 153 credited native lines across five complete functions in `hw_weapon.cpp`. It resolves texture and state fullbright flags, computes main weapon offsets with separate global and per-layer interpolation fractions, and applies flat or spatial bobbing to each layer. The host supplies layer lookup, texture metadata, network fraction adjustment, player bob interpolation, and script pivot lookup. Live renderer integration remains unverified.

All five focused tests passed. The port commit is `f9ab6ef0ad317aee072f6f42d8e6ea6bcec32098`. Coverage counted 142 managed source lines against a minimum of 77. Strict re-audit of chunks 1541 and 1542 reported zero hard failures and zero soft warnings after the test class declaration was aligned with the audit tool's discovery rules.

All 14 solution test projects passed with zero test failures and zero build errors, including 20,746 Playsim tests and 11 MigrationMatrix tests.
