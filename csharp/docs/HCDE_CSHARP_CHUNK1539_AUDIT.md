# Chunk 1539 hardware sprite and model drawing

The port covers 237 credited native lines from `HWSprite::DrawSprite` in `hw_sprites.cpp`. It handles additive and subtractive blends, shadow fog attenuation, sprite tint and dynamic light, 3D light-band clipping, model probes and animation, and render-state cleanup. The host supplies GPU drawing, sprite vertex generation, engine light queries, and model rendering.

Five new sprite tests and four existing decal tests passed. The port commit is `011c1e2d3bd4ac510fabcc4def3ad09597060d56`. Coverage counted 308 managed source lines against a minimum of 119. Strict re-audit of chunks 1465, 1538, and 1539 reported zero hard failures and zero soft warnings. Live renderer integration remains unverified.

All 14 solution test projects passed with zero test failures and zero build errors.
