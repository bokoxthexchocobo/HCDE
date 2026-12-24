# Chunk 1457 stereo frame presentation

Port commit `165f25f382ce4c1ac2330449168d7beae9d23bab`.

Six complete functions in `src/common/rendering/gl/gl_stereo3d.cpp`
cover 163 native lines. The C# port handles stereo menu filtering,
anaglyph color masks, side-by-side and top-bottom viewports, and
quad-buffer capability checks and presentation.

Tests cover odd-sized viewports, color-mask restoration, quad-buffer
fallback, and draw-buffer restoration. Live OpenGL integration and
interleaved presentation remain outside the verified scope.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Letterbox presentation restores the original output bounds if clearing
the borders fails. Successful clears keep the native zero-top reset.
The regression test verifies that failed clears leave the bounds intact.
