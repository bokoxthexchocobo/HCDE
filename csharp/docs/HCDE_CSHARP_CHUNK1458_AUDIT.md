# Chunk 1458 interleaved stereo presentation

Port commit `2dc3e29eb669e663a7b45bf110a1eb4f8889177b`.

Five complete functions in `src/common/rendering/gl/gl_stereo3d.cpp`
cover 169 native lines. The C# port configures eye textures, filtering,
viewport, gamma and dithering uniforms, and scan-line parity for row,
column and checkerboard composition. Mode dispatch reuses the
existing stereo presenters.

Tests cover both gamma paths, odd and even parity, eye blit selection,
shader call order, and restoration after a draw failure. Live OpenGL
integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Interleaved setup rejects invalid render-buffer dimensions before
uploading uniforms. The regression test verifies that saved GL state
is restored and no uniform upload occurs. Mode dispatch also uses a
single mode sample. All 14 solution test projects passed.
