# Chunk 1473 hardware shadow-map capability and budgets

Port commit `ac127a67c998a085d6844f2d124999c726f18212`.

Five complete functions in `src/rendering/hwrenderer/hw_entrypoint.cpp`
cover 185 native lines. The managed port reuses MAPINFO shadow overrides and
the shared shadow-map settings, upload timing, and counters. It applies
hardware fallback limits and per-map caps, restores the prior profile after
leaving overridden maps, and adjusts the runtime light budget from the
previous upload time.

Four focused tests cover the quality tiers, profile restoration, unsupported
devices, cvar normalization, and adaptive-budget timing thresholds and resets.
The host supplies device capabilities, the profile callback, and upload
measurements. Live GPU integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit verified profile overrides run before hardware caps read the live settings, including when the profile callback rewrites shadow quality and the manual light limit. Added a regression test for that ordering.
