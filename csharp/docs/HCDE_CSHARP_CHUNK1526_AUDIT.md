# Chunk 1526 hardware viewpoint and scene setup

The port covers 162 native lines in eight complete functions from `hw_drawinfo.cpp`. It selects fullbright flags and special colormaps, computes frustum ranges, uploads the view and normal matrices, finds portal sources by identity, allocates decals for each pass, and collects scene geometry before unmapping buffers. The host supplies the renderer calls and allocation. If collection fails, the managed code releases each successfully mapped buffer and closes the timing interval.

Nine focused cases passed for colormap precedence, vision flags, frustum limits, mirror transforms, portal lookup, decal routing, scene ordering, and partial mapping failure. The port commit is `8141e3f73f4af6946ef03abb39832268e3a451a5`. Coverage counted 256 managed source lines against a minimum of 81. Strict re-audit of chunks 1525 and 1526 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
