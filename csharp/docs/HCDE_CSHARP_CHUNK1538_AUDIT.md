# Chunk 1538 hardware subsector anchor repair

The port covers 211 credited native lines in seven complete functions from `hw_renderhacks.cpp`. It detects floor and ceiling anchors, follows connected subsectors, rejects conflicting anchors, and registers replacement planes. It uses the BSP processed flags and submits lower minisegs when the viewer is beneath the replacement floor. The managed traversal uses an explicit stack and preserves native miniseg order.

The focused run passed 34 render-workaround and BSP cases, including five new anchor and repair cases. The port commit is `f6c486054c80f5a73fdf989b6226c563b2c3301a`. Coverage counted 171 managed source lines against a minimum of 106. Strict re-audit of chunks 1523 through 1538 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
