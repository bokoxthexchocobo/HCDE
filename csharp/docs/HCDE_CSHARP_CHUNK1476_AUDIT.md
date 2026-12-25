# Chunk 1476 software dynamic lighting colormaps

Port commit `9312e3dcc4a42cb396f9208a06b101e6afe7270c`.

Eight complete functions in `src/rendering/swrenderer/r_swcolormaps.cpp`
cover 157 native lines. The C# port caches dynamic colormaps, builds 32 shade
rows using the existing palette blender, and rebuilds the affected table
when its lighting settings change. Cache lookups publish complete tables
under a lock.

Three focused tests cover concurrent cache lookup, release, integer color
rounding, and rebuild behavior. The host supplies the base palette and
color matcher. Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit fixed normal shade rebuilds so they preserve any trailing BOOM tables. Only the first 32 shade rows are regenerated, matching the native write range.
