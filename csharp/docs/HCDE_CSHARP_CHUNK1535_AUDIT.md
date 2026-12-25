# Chunk 1535 hardware render workaround collection

The port covers 201 credited native lines in seven complete functions from `hw_renderhacks.cpp`. It tracks the adjoining heights for missing upper and lower textures, applies transparent-door and 3D-floor exclusions, and builds dynamic-light and vertex data for extra planes. It dispatches floor, ceiling, and flood work through the renderer host and exposes the prepared geometry in the managed flat renderer's list format.

Five new focused cases and four draw-info cases passed. The port commit is `b9fc54faeb1b3e8c90463dced944be83d08d9adf`. Coverage counted 170 managed source lines against a minimum of 101. Strict re-audit of chunks 1525 through 1535 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
