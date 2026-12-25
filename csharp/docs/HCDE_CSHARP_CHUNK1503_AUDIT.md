# Chunk 1503 paletted software sky columns

Port commit `743787d0799e7a874fdea43853539ad5037c531d`.
Build correction `9bf7dd291` stores cursor spans in explicit fields.

Two functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
274 previously uncredited native lines. The port wraps the fixed-point
texture position, composites transparent front pixels over a clamped back
column, and uses separate palette quantization for solid caps and fades.
A stationary column holds its sample and fade weight.

Four tests cover sampling, layer selection, fade bands, and stationary
fade sampling. The caller supplies the framebuffer and color tables.
Live renderer integration remains unverified.

Coverage passed with 147 managed source lines at the corrected head.
Strict re-audit of chunks 1502 and 1503 reported zero hard failures and
zero soft warnings.
All 14 solution test projects passed with zero failures.
