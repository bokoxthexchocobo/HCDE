# Chunk 1531 hardware draw-list rendering

The port covers 156 credited native lines in eight complete functions from `hw_drawlist.cpp`. It groups opaque geometry by renderer-supplied texture keys and wall flags, dispatches typed wall, flat, and sprite draws, and traverses the translucent tree with inherited clip bounds. The managed scene uses these draw lists directly and reuses the sorted tree within a scene. Managed object construction and the existing list insertion cover the native allocation helpers without claiming additional native lines.

Five new focused cases and 26 related draw-list and scene cases passed. The port commit is `f4a087f4b6ab19785cf5e8bd32cade3231092443`. Coverage counted 165 managed source lines against a minimum of 78. Strict re-audit of chunks 1525 through 1531 reported zero hard failures and zero soft warnings. The renderer host still supplies GPU draw and state operations. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
