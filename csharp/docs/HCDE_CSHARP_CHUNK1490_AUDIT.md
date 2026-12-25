# Chunk 1490 software player-sprite projection

Port commit `1e49c47cd4beb03482847cbf5af5bbca8d4d3e50`.

`RenderPlayerSprites::RenderSprite` covers 267 previously uncredited native
lines in `src/rendering/swrenderer/things/r_playersprite.cpp`. The port
validates the sprite frame, interpolates layer offsets, projects and clips
the texture, resolves lighting and style, and selects the draw path.

Three focused tests cover projected geometry and accelerated lighting,
the inventory inversion fallback, and invalid-frame handling. The host
supplies the renderer services and submits draw records compatible with
chunk 1489. The masked software draw derives horizontal sampling from the
clipped edges and does not consume the native start fraction. Live renderer
integration remains unverified.

Port coverage passed with 186 managed source lines. Strict re-audit of
chunks 1489 and 1490 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
