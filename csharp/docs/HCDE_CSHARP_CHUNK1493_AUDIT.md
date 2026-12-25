# Chunk 1493 software wall-line visibility

Port commit `c597b4239166bc64ad708ccd3593bf1d20a12c1c`.

Six functions in `src/rendering/swrenderer/line/r_line.cpp` cover 210 native
lines. The port projects wall endpoints, culls lines outside the portal view,
samples front and back sector planes, and classifies portal lines, closed
doors, and invisible trigger lines for segment clipping.

Four focused cases cover automap visibility checks, door and sky classification,
fake-back clipping with portal rejection, and portal identity in plane merging.
The host supplies the portal clipper, fake-flat resolution, and the segment
clipper. Live renderer integration remains unverified.

Coverage passed with 156 managed source lines. Strict re-audit of chunks
1492 and 1493 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
