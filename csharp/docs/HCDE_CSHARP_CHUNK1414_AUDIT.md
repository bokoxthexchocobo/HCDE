# Chunk 1414: Cutscene screen-job lifecycle

Port commit: `2f89b61f056d4766729bfaa5def34fc5d32a67d6`.

## Credited scope

Sixteen complete functions in `src/common/cutscenes/screenjob.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| Job_Init | 54-65 | 12 |
| LookupFunction | 73-91 | 19 |
| CallCreateFunction | 99-106 | 8 |
| CreateRunner | 114-121 | 8 |
| AddGenericVideo | 129-134 | 6 |
| CutsceneDef::GetSound | 142-148 | 7 |
| CutsceneDef::Create | 150-160 | 11 |
| DeleteScreenJob | 168-172 | 5 |
| EndScreenJob | 174-188 | 15 |
| ScreenJobResponder | 197-228 | 32 |
| ScreenJobTick | 236-252 | 17 |
| ScreenJobDraw | 260-276 | 17 |
| ScreenJobValidate | 284-300 | 17 |
| StartCutscene(definition) | 308-333 | 26 |
| StartCutscene(string) | 335-340 | 6 |
| CanWipe | 363-375 | 13 |

Total: 219 native lines; managed module: 244 lines. All exact ranges passed
uncredited checks before tally insertion. Declarations, inter-function
comments, transition action, debug command, GC/VM/scale internals and media
decoder bodies are excluded.

## Behavior and boundaries

One controller represents the native global cutscene state. JobInit
registers one marker that reads the current runner when invoked, including
null after deletion, and resolves the class/type on each initialization.
The marker remains registered when a class lookup fails, matching native
ordering. Function lookup enforces static void create functions, then
CallCreateFunction checks one exact reference-type argument. Type tokens use
reference identity. Required class/function lookup and VM invocations are
real host operations; malformed qualified names and missing required values
surface managed errors instead of native invalid accesses.

Runner initialization retains object/bool/bool/int argument order and
defaults. Video setup retains object/string/sound/fps arguments. Sound names
fall back to resource IDs only for native invalid sound -1; zero remains
valid. Script definitions take priority over videos, and a case-insensitive
function name 'none' disables startup even when a video is supplied.

EndScreenJob detaches the completion before destroying the runner and
invoking the captured callback with false. Nested EndScreenJob calls cannot
invoke the same completion twice. DeleteScreenJob destroys before clearing
the current runner, preserving native sequencing.

Input processing intercepts console/screenshot key bindings before event
conversion and script dispatch. Other events are converted even without a
runner. Ticks advance independently of runner existence. Drawing samples
time before the runner check, then clears the screen and runs a frame when
available. Event/tick/draw/validation calls enter a required scale-override
scope even when their optional method is absent. Disposal restores it on
normal returns and throws. Validation resets frame time after a completed
VM call, including a false result. Wipe policy has no scale override and
returns true without a runner or optional method.

Startup stores completion, creates the runner, applies the write barrier,
creates content, validates it and forwards only the block-UI flag. Failed
validation destroys the runner and returns false. Exceptions during content,
validation or the system start callback destroy the runner and propagate.
A finally block implements this cleanup without broad catch/fallback logic.
As in native code, deletion does not clear a pending completion: it remains
available to a later EndScreenJob. Creation/init and barrier operations stay
before the protected content/start region, preserving their native order.

Typed VM arguments, optional methods, class/type resources, GC callbacks,
event conversion, renderer scale scopes, timers, binding/command callbacks,
sound lookup and system startup are explicit callee boundaries. Actual VM
execution, GC algorithms, native event ABI, scale-override internals, media
decoding and live client cutscene binding remain outside this slice.

## Validation scope

`native_screen_job1414.py` extracts all sixteen actual bodies. Typed C++
adapters provide class/function/prototype/type resources, VM argument/result
dispatch, GC and sound callbacks, input conversion and renderer scale RAII.
Each of the 22 cases runs in a fresh native process so Job_Init's static
marker state starts clean. Comparisons cover the full ordered trace and
result/state tuple: start/event/tick/wipe results, completions, ticks, scale
depth, current runner, pending completion and registered markers.

Cases cover script/video priority, named/fallback/zero sounds, disabled and
empty definitions, failed/missing validation, content/validation/start/event/
tick exceptions, absent optional methods, invalid signatures/type tokens,
missing class/function lookup, console/screenshot interception, ordinary
events, masked flags, optional startup callback, string startup, repeated
initialization and nested completion. The native exception cases establish
cleanup/scale-unwind ordering under the supplied callees.

Additional tests assert completion detachment and exact-once reentrancy,
live marker state across init failure/retry, signature/reference identity,
argument types/order, sound zero, script priority, scope restoration,
pending completion after failed startup and wipe fast paths. They also
check managed errors for unqualified names and missing required VM results.

These checks do not establish full VM/GC/backend behavior, arbitrary event
layouts, every script-driven state mutation, destructor failures or actual
video/audio playback and map transitions.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: nine passed, zero failed; all 22 extracted native cases
  match full call traces and lifecycle/error/reentrancy state.
- Port-commit coverage: native 219 / managed 244, minimum required 110.
- Strict chunks 1413-1414 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,438, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1414-build.log, conversion1414-targeted.log and
conversion1414-full-suite.log. Chunk 1413's follow-up audit and passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1415

Reviewed all sixteen credited native bodies against the managed lifecycle
and dispatch implementation. Regenerated all 22 native traces without a
content change; no new correctness findings were identified within the
documented host-adapter scope. Rechecked marker/class initialization order,
signature/type identity, VM argument kinds, sound fallback, completion
detachment, input fast paths, tick/time behavior, scale restoration,
validation and startup cleanup, pending completion and wipe defaults.

The six padding-scanner regressions pass. Strict chunk 1414 re-audit reports
zero hard failures and zero soft warnings; port-commit coverage remains
native 219 / managed 244. The fresh 14-project gate passes with zero failures
(audit1414-full-suite.log). Native VM/GC/backend internals, arbitrary script
mutations, media playback and live map transitions remain outside coverage.
