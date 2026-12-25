# Chunk 1489 software player sprites

Port commit `d438b91c33b7673d6e22863773590c4529909e9b`.

Three complete functions in `src/rendering/swrenderer/things/r_playersprite.cpp`
cover 169 native lines. The port prepares player sprite layers using camera
lighting and interpolated weapon offsets, dispatches queued accelerated
sprites, and routes nonaccelerated sprites through masked columns.

Four focused tests cover sector and 3D-floor lighting, layer filtering,
deferred drawing, and masked software columns. The host supplies
layer projection and accelerated draw operations. Live integration
remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

The follow-up audit fixed deferred retries so a failed accelerated draw does
not replay previously submitted sprites. A regression test exercises the
failure and retry.
