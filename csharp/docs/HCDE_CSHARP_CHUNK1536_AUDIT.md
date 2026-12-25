# Chunk 1536 hardware missing-texture repair

The port covers 280 credited native lines in five complete functions from `hw_renderhacks.cpp`. It validates subsector boundaries, checks neighboring plane heights and texture validity, and registers repaired holes or fake bridge planes. It marks completed hole repairs while retaining bridge entries for the later flood pass. The shared traversal uses an explicit stack while preserving native visit order and subsector completion order.

Nine new focused cases and five collection cases passed, including a 12,000-subsector cycle. The port commit is `338103b906b8cfdad26578029c2d4fa9837ee272`. Coverage counted 153 managed source lines against a minimum of 140. Strict re-audit of chunks 1525 through 1536 reported zero hard failures and zero soft warnings. Chunk 1535's surviving source count includes the new subsector and segment state. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
