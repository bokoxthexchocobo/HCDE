# Chunk 1452 game announcer and ANCRINFO

Port commit `9cfeb537103a8da67bb2c8897c9959881a55d14a`.

Eleven complete functions in `src/bbannouncer.cpp` cover 274 native
lines. The managed port loads ANCRINFO definitions in order, applies
the voice cooldown, and selects Bloodbath and Skulltag announcements.
It keeps obituary display independent of the local voice audience.

Focused tests cover event fallback, parser recovery, the five-tick
cooldown, announcer random consumption, and local and remote kill
scenarios. Live game event and audio bindings remain unverified.

Port coverage passed and strict re-audit reported zero hard failures and zero soft warnings. The build completed with zero warnings and all 14 solution test projects passed.
