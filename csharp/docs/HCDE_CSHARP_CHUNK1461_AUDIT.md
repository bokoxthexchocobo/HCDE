# Chunk 1461 sky selection and portal submission

Port commit `1bed698981bf32f7826ec23155546c28f79d877d`.

Five complete functions in `src/rendering/hwrenderer/scene/hw_sky.cpp`
cover 179 native lines. The C# port selects sector and transferred
sky textures, handles double-sky and mist layers, and submits skybox,
stacked-sector, plane-mirror, and sky spans.

Tests cover invalid transfer fallback, shared double-sky textures,
recursion and view culling, plane mirrors, and deferred wall spans.
Live renderer and portal-manager integration remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.
