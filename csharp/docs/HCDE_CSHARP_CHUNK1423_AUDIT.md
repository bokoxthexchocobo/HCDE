# Chunk 1423 reverb definitions and environment lifecycle

Port commit `a2c49642a45ab06dd2129949cee8a6c318cb8823`.

Five functions in `src/common/audio/sound/s_environment.cpp` account for
178 native lines and 159 managed lines.

| Function | Native lines |
| --- | --- |
| S_FindEnvironment by name | 494–510 |
| S_FindEnvironment by ID | 512–521 |
| S_AddEnvironment | 523–550 |
| S_ReadReverbDef | 552–652 |
| S_UnloadReverbDef | 654–675 |

The parser clamps numeric fields, requires a valid Environment field and
inherits omitted values from the selected preset. Explicit Boolean values
override inherited flags. Environment nodes own independent property copies
and retain native unsigned 16-bit IDs. The sorted list protects builtin
entries, links replacements before releasing old custom entries, and restores
Off when custom definitions are unloaded.

The generated field table, 33 presets and 26 inheritance defaults support
the port and are excluded from LOC credit. The native oracle uses a token
scanner adapter and covers parsing, lookup, list state and release order.
Live renderer integration is outside the verified scope.

All 26 native fixture cases match. Eight focused tests and all 14 solution
test projects passed with zero failures. The solution build passed with
zero warnings and errors. Strict re-audit reported zero hard failures and
zero soft warnings. Port coverage passed at 178 native and 159 managed lines.

## Follow-up audit

Reviewed the five native functions against managed lookup, insertion, parsing
and unload behavior. No new findings in the tested scope. All 26 native
fixtures regenerated without changes. Coverage passed at 178 native and 159
managed lines. Strict audit reported zero hard failures and zero soft warnings.

The matrix generator test failed on the first full run and passed on its own.
The full retry passed all 14 projects with zero failures.
