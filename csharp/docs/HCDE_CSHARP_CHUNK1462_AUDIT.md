# Chunk 1462 two-sided sky wall boundaries

Port commit `1506b551b23b98628b0f1daf473294f1f708001a`.

Two complete functions in `src/rendering/hwrenderer/scene/hw_sky.cpp`
cover 164 native lines. The C# port computes upper and lower spans
for closed sky boundaries, handles the one-unit door rule, and
filters redundant stacked portal boundaries. It passes the resulting
spans and their sky-wall flags to the existing plane submission path.

Focused tests cover open and closed sky seams, door and texture checks,
viewpoint culling, and stacked-sector groups. Live renderer and
portal-manager integration remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Upper and lower sky passes now accept and return the cumulative wall
sky flag. The regression test passes the upper result into the lower
pass and verifies that the lower span retains its own height
calculation. Coverage, strict re-audit, and all 14 test projects passed.
