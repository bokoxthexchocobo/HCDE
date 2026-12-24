# Chunk 1465 wall decal clipping and vertices

Port commit `aad472debb848a140ed8a99bf007dad70fe85b45`.

Two complete functions in `src/rendering/hwrenderer/scene/hw_decal.cpp`
cover 249 native lines. The C# port computes the decal's wall-relative
position, clips its quad and UVs, prepares lighting data, and uploads
vertices in renderer axis order. A batch computes the wall normal once.

Tests cover clipping, texture flips, model-sector pegging, mirror
and fullbright metadata, and skipped decals. A zero-height clipped
edge derives its UV from the original decal height. Live rendering
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Decal placement now rejects non-finite dimensions and positions before
vertex upload. Regression coverage exercises infinite scale and a NaN
position. Port coverage, strict re-audit, and all 14 test projects passed.
