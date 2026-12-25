# Chunk 1537 hardware flood geometry

The port covers 175 credited native lines in five complete functions from `hw_renderhacks.cpp`. It builds stencil and projected quads for unresolved wall gaps, uses the full linedef with sidedef orientation, and registers flood geometry against the resolved rear sector. The pass filters repaired entries, view-hidden gaps, transparent doors, sky textures, and validated portals before allocating vertices. It deduplicates each linedef separately for upper and lower gaps.

Five new focused cases and fourteen previous render-workaround cases passed. The port commit is `43ec25d629b63215adaa86b62385fba2b4e52910`. Coverage counted 124 managed source lines against a minimum of 88. Strict re-audit of chunks 1535 through 1537 reported zero hard failures and zero soft warnings. The surviving source tally for chunk 1535 includes the new line, sector, and subsector fields. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
