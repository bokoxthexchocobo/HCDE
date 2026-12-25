# Chunk 1530 hardware draw-list recursive sorting

The port covers 284 credited native lines in eight complete functions from `hw_drawlist.cpp`. It splits wall and sprite geometry at wall intersections, orders coplanar fog boundaries, sorts sprites by depth and compatibility index, and recursively assembles the draw tree. The wall split preserves the native use of texture U for lightmap U at the seam. The renderer host supplies vertex rebuilding and persistent-buffer capability.

Ten new focused cases and eight earlier draw-list cases passed. The port commit is `d1bcc384f5b2e2f69a2110cb1d454ec80cfb88cc`. Coverage counted 248 managed source lines against a minimum of 142. Strict re-audit of chunks 1529 and 1530 reported zero hard failures and zero soft warnings. Chunk 1529's surviving source count includes the geometry fields and sorted-state reset added here. Drawing the completed tree through the live renderer remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
