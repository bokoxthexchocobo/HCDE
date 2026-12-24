# Chunk 1466 hardware fake-flat sectors

Port commit `3bdfefaa051b96541ca2adf15d6d5125b893198e`.

Three complete functions in `src/rendering/hwrenderer/scene/hw_fakeflat.cpp`
cover 227 native lines. The C# port constructs fake sector surfaces for
height transfers, handles overlapping back sectors, and manages
temporary sector reuse. Managed snapshots replace the native arena.

Focused tests cover above- and below-water geometry and lighting,
clipped fake floors, pipeline height sources, and cache reset.
Live hardware renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Fake-flat color transfers now snapshot the control sector's special
colors. Regression coverage verifies that a cached sector retains its
colors and picks up changes after the cache clears. Port coverage,
strict re-audit, and all 14 projects passed.
