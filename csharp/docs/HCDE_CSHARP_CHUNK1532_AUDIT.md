# Chunk 1532 hardware portal scheduling and stencil

The port covers 304 credited native lines in seven complete functions from `hw_portal.cpp`. It schedules portal frames, selects the first sky portal, caches stencil primitives and floor and ceiling caps, restores depth and stencil, and applies temporary mirror view offsets. The managed portal implements the scene renderer's portal interface. The host supplies GPU operations and frame dispatch.

Six focused cases passed for frame nesting, sky selection and fog restoration, stencil and cap reuse, mirror and camera state restoration, and depth restoration without stencil. The port commit is `f71ebdb61650a1c711e6b5e797f7ae330fb6162f`. Coverage counted 401 managed source lines against a minimum of 152. Strict re-audit of chunks 1531 and 1532 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
