# Chunk 1434 OpenAL stream creation and refill lifecycle

Port commit `c2a6cef09d0c2bdf6be5d672167d25325c563b6f`.

Eight complete functions in `src/common/audio/sound/oalsound.cpp` account
for 156 native lines. The 278-line managed host adapts existing music
stream requests to the chunk 1433 playback controller. It borrows sources
from the shared renderer pool, configures OpenAL defaults, allocates and
reclaims buffers, and uses a background worker to refill registered streams.

The host publishes initialized streams and starts its worker on the first
successful creation. It waits for the worker to exit before releasing its
remaining streams. Three recording-backend tests cover effect eviction,
frame alignment, initialization rollback, and worker shutdown. Live OpenAL
device integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Reviewed source borrowing, initialization rollback, callback dispatch, and
worker shutdown against the native stream lifecycle. Cleanup previously
returned a source to the free pool before checking whether OpenAL reset it.
The fix reports reset errors and keeps the affected source out of the free
pool. Buffer deletion is still attempted and any error is reported.
A recording-backend regression test covers the failed reset.
