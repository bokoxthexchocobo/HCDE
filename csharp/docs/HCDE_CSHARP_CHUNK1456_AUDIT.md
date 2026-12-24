# Chunk 1456 canvas sizing and video initialization

Port commit `f7614a9f57ee9c2bff6b02c6847e7d54269b4d13`.

Eight complete functions in `src/common/rendering/v_video.cpp` cover
226 native lines. The C# port handles canvas allocation and pitch,
menu scale and output resize, startup dimensions, and framebuffer
initialization with renderer fallback.

Tests cover cleared canvas storage, headless and ultrawide sizing,
the Vulkan, OpenGL and software fallback sequence, and startup
failure. Live platform renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Resolution replacement now keeps the current framebuffer through failed
candidate initialization and disposes it only after a replacement
initializes. The regression test checks both transitions.
Port coverage, strict re-audit, and all 14 test projects passed.
