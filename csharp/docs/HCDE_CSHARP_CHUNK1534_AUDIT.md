# Chunk 1534 hardware skybox, sector-stack, and plane-mirror portals

The port covers 233 credited native lines in fourteen complete functions from `hw_portal.cpp`. It positions and bounds the skybox viewpoint, marks and propagates sector-stack coverage, reflects the plane-mirror viewpoint, and draws indexed stencil surfaces and mirror edge strips. The BSP pass can consume the portal coverage flags to visit seen nodes and reopen their clip ranges. The renderer host supplies geometry lookup, GPU draws, and vertex allocation.

The focused run passed 23 portal and BSP cases, including five new plane-portal cases and a new BSP coverage case. The port commit is `e90923d5d9fd6e70f3d758cca1eae0774f62d0b0`. Coverage counted 391 managed source lines against a minimum of 117. Strict re-audit of chunks 1524 through 1534 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
