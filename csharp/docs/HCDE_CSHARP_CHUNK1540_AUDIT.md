# Chunk 1540 hardware sprite vertices and submission

The port covers 248 credited native lines in four complete functions from `hw_sprites.cpp`. It computes sprite offsets, billboard and flat-sprite transforms, and strip vertices with texture coordinates. Sprite submission selects the managed draw list, uploads eligible model lights, and supports eager and persistent-buffer vertex generation. The draw path can generate vertices from the split draw-list item.

The focused run passed 21 sprite and draw-list cases, including six new vertex and submission cases. The port commit is `c1b17d633ca9f3623dff7cca9028be62ee26d148`. Coverage counted 266 managed source lines against a minimum of 124. Strict re-audit of chunks 1530 through 1540 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
