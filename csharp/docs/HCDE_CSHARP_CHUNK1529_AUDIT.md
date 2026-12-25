# Chunk 1529 hardware draw-list plane sorting

The port covers 233 native lines in thirteen complete functions from `hw_drawlist.cpp`. It builds reusable sort chains, selects flat and wall pivots, and partitions flats, walls, and sprites around planes. Draw lists own their node pools, and node construction is restricted to the pool. CPU splits interpolate texture and lightmap coordinates, while the clip-plane path copies geometry for both sides. The renderer host rebuilds wall vertices.

Eight focused cases passed for node reuse, pivot selection, equal-plane ordering, wall and sprite splits on either side of the view height, and shader-side clipping. The port commit is `26c38c7fb57e09866a32c1dea869319788e36edb`. Coverage counted 273 managed source lines against a minimum of 117. Strict re-audit of chunks 1528 and 1529 reported zero hard failures and zero soft warnings. Recursive sorting and live renderer integration remain unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
