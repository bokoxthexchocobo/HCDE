# Chunk 1471 hardware flat render submission

Port commit `d670d24cc25515c98035a8046098b029684498b1`.

Four complete functions in `src/rendering/hwrenderer/scene/hw_flats.cpp`
cover 154 native lines. The C# port prepares and queues flats, chooses their
draw pass and texture state, and applies 3D-floor lighting, color, and blend
settings. The port reuses chunk 1470 draw and lighting helpers.

Five focused tests cover render-pass precedence, texture
state restoration, skybox preparation, plane orientation and dither reset,
nonpersistent light uploads, and 3D-floor fog and colormap behavior. The
render host supplies the draw list, textures, render state, and light buffers.
Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up review preserves the prepared flat state for subsequent sector passes while queuing a separate snapshot. The queued flat carries stack and 3D-plane flags for render-list routing.
