# Chunk 1527 hardware scene rendering

The port covers 231 native lines in nine complete functions from `hw_drawinfo.cpp`. It sequences sky, opaque and masked geometry, ambient occlusion, portals, translucent geometry, and HUD passes. Portal rendering uses the managed draw-info pool and restores the outer viewpoint and stencil on exit. The renderer host supplies GPU state, draw lists, portal drawing, and dither tracing. The native corona call is disabled and was outside this chunk's credit.

Four focused tests passed for scene order and render state, portal failure cleanup, ambient occlusion budgeting across sibling portals, viewport and HUD passes, and sector-stack coverage. The port commit is `b9bb58eea8fb4386a80112245045fff69b281f24`. Coverage counted 319 managed source lines against a minimum of 116. Strict re-audit of chunks 1526 and 1527 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
