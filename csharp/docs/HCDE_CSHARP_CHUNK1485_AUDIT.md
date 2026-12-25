# Chunk 1485 software wall texture projection

Port commit `0d60f845d75e22f7dd95e366e4bbed34a5501852`.

Ten complete functions in `src/rendering/swrenderer/line/r_wallsetup.cpp`
cover 345 native lines. The port computes pegging, scaling and world-panning
offsets for upper, middle, lower, translucent and 3D-floor walls. It projects
texture coordinates and reciprocal depth into screen-space gradients.

Four focused tests cover perspective gradients, paired sky ceilings,
signed offsets, and 3D-floor texture scale and offset selection. The caller
supplies the scene inputs. Live software renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit restored double precision for the viewport center and inverse depth scale. Projected screen Y now rounds to float after applying those viewport values, as it does natively.
