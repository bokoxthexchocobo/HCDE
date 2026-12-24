# Chunk 1453 gameplay random streams

Port commit `4671cbfc08fbb9ebec4f196a6bb8c2025602f347`.

Eight complete functions in `src/common/engine/m_random.cpp` cover 186
native lines. The C# registry reuses the existing gameplay random
generator, separates client and game streams, and preserves native CRC
ordering. Saves carry named game streams using two 32-bit state words.
Ordered rollback also captures unnamed game streams.

Tests cover native seed vectors, JSON save round trips, state reset for
new streams, and rollback order. The caller supplies the name CRC.
Live engine save and rewind bindings remain unverified.

Port coverage passed. Strict re-audit reported zero hard failures and zero soft warnings. The build completed with zero warnings and all 14 solution test projects passed.

## Follow-up audit

Save loading preserves the current seed when rngseed is absent and
reseeds the registry when rngs is absent. A partial state array replaces
only the words it supplies. Regression coverage loads both forms.
Port coverage, strict re-audit, and all 14 solution test projects passed.
