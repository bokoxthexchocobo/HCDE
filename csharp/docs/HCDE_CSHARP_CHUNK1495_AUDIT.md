# Chunk 1495 software wall setup and plane marking

Port commit `1d37bd4f57fde39313b196eea9ca3b7a990e8b55`.

Four functions in `src/rendering/swrenderer/line/r_line.cpp` cover 202 native
lines. The port projects front and back wall edges, classifies plane and portal
marking, updates automap visibility, and applies the shared-sky clipping rule
after texture selection.

Three focused tests cover shared-sky upper-edge suppression, horizon columns
and automap suppression, and plane marking for clipped middle textures and
mirrors. The host supplies texture selection and automap updates. Live
renderer integration remains unverified.

Coverage passed with 162 managed source lines. Strict re-audit of chunks
1494 and 1495 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
