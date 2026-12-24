# Chunk 1472 hardware sector flat traversal

Port commit `9cb5b4f1391a22aa8e9427741702f5c2acec4d90`.

The complete `HWFlat::ProcessSector` function in
`src/rendering/hwrenderer/scene/hw_flats.cpp` covers 247 native lines.
The port chooses visible base floors and ceilings, applies portal and reflection
alpha, tracks section render flags, and traverses 3D floors in opposite directions
for ceiling and floor passes. It sends selected planes through chunk 1471's
flat preparation and draw-list submission.

Four focused tests cover real versus front-sector lighting, orthographic visibility,
sky and hack flags, ordered 3D floors, fixed and fog colormaps, and coincident
translucent planes. The host resolves real sectors, portal alpha, and light-source
identity. Live renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

The follow-up audit verified that native plane and flood hacks pass a null section. The port now carries that null section through submission and skips section-only visibility flags, while regular indexed draws require a section.
