# Chunk 1533 hardware line portals and mirrors

The port covers 188 credited native lines in eight complete functions from `hw_portal.cpp`. It clips portal apertures and line geometry, reflects hardware viewpoints, translates linked viewpoints and view paths, marks destination map sections, and dispatches attached actors. The port reuses managed portal translation, clippers, and viewpoint setup. The renderer host supplies map-section lookups for polyobject boundaries, camera state, and attached actor drawing.

Six new focused cases and six earlier stencil cases passed. The port commit is `2abd2022f19e4c56eae83d1bb341f84eae2fd142`. Coverage counted 239 managed source lines against a minimum of 94. Strict re-audit of chunks 1525 through 1533 reported zero hard failures and zero soft warnings. The surviving tallies for chunks 1525 and 1532 include the added view-path and mirror state. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
