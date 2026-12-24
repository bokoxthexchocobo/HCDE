# Chunk 1443 Doom spatial sound origins

Port commit `3bb4e481e06f41ad0ce18cd34c5f7d8d237de577`.

Six complete functions in `src/sound/s_doomsound.cpp` cover 198 native
lines. The 146-line managed port computes perceived origins and velocities
for actor, detached, sector, and polyobject sounds. Its geometry backend
supplies portal displacements, boundaries, and sector height planes.

Four focused tests cover the coordinate conversion, listener height,
sector and polyobject boundaries, compatibility behavior, and invalid
actor positions or velocities. Live map geometry and renderer integration
remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.
