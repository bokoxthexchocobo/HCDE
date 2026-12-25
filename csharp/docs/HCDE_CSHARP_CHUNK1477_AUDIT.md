# Chunk 1477 software colormap loading and installation

Port commit `4158d282659ff4e0e1d715c7e79724fbbd61be9a`.

Five complete functions in `src/rendering/swrenderer/r_swcolormaps.cpp`
cover 175 native lines. The port loads or generates the default shades,
remaps BOOM rows, detects colors that survive all light levels, and
initializes or releases normal, fullbright, and special colormaps.
A truncated default lookup fails before replacing the active table.

Three focused tests cover fixed-light detection, remapping, independent
fullbright storage, lifecycle behavior, and fallback generation.
The host supplies the resource lookup. Live software renderer integration
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit restored the native BOOM lump length check before opening the lump. The remap regression now verifies that undersized BOOM lumps are skipped without reading their contents.
