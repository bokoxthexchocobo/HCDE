# Chunk 1518 truecolor fills, fog, and tilted lights

Port commit `4270020f212da2aaa6c14e31e585af268b9169ae`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_rgba.cpp` cover
156 previously uncredited native lines. The port draws lit solid spans,
applies simple and colored fog shading in place, and accumulates
material-modulated light for tilted planes.

Five focused tests cover inclusive span bounds, simple and complex fog,
dynamic light saturation, and point-light facing. The caller supplies
framebuffer, shade constants, and light geometry. Live renderer integration
remains unverified.

Coverage passed with 103 managed source lines. Strict re-audit of chunks
1517 and 1518 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
