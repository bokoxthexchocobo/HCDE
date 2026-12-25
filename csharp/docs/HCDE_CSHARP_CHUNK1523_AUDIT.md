# Chunk 1523 hardware BSP subsector rendering

The port covers 284 native lines in `HWDrawInfo::RenderParticles` and `HWDrawInfo::DoSubsector` in `hw_bsp.cpp`. It reuses the managed clipper projections, fake-flat resolution, line dispatch, and sprite collection. The host supplies drawing, queued work, vertex updates, and portal storage. Live renderer integration remains unverified.

The four focused tests cover particle source order and clipping, sector and section deduplication, worker job ordering, radar culling, dither targets, and seen portal boundaries.

The port commit is `eebf0d1f2ffdcb9c233a7cbc97e7c32df06fb177`. Coverage counted 238 managed source lines against a minimum of 142. Strict re-audit of chunks 1522 and 1523 passed with zero hard failures and zero soft warnings. Chunk 1522's surviving source tally includes the three actor flags added for dither selection. Its port commit and native credit remain the same.

The warnings-as-errors build passed. All 14 solution test projects passed against that build with zero failures after correcting the Windows Python alias.
