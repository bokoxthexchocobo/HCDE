#!/bin/bash
# Usage: check_port_coverage.sh <chunkNum> [portSha]
# Exits 1 if per-VM-file managed additions in port commit < 50% of chunk nativeLoc.
set -euo pipefail
NUM="$1"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
# Native Python on Git Bash needs a Windows path inside its inline scripts.
if command -v cygpath >/dev/null 2>&1; then
  REPO="$(cygpath -m "$REPO")"
fi
SHA="${2:-$(git -C "$REPO" rev-parse HEAD)}"
RETIRED=$(python3 -c "
import json, sys
from pathlib import Path
num=sys.argv[1]
chunk=json.loads((Path('$REPO/csharp/tools')/f'chunk{num}.json').read_text())
if isinstance(chunk,list): chunk=chunk[0]
print('1' if chunk.get('retired') else '0')
" "$NUM")
if [ "$RETIRED" = "1" ]; then
  echo "check_port_coverage: chunk $NUM retired — skip native/managed floors"
  exit 0
fi
NL=$(python3 -c "
import json, sys
from pathlib import Path
num=sys.argv[1]
chunk=json.loads((Path('$REPO/csharp/tools')/f'chunk{num}.json').read_text())
if isinstance(chunk,list): chunk=chunk[0]
print(sum(int(r['end'])-int(r['start'])+1 for r in chunk['nativeRanges']))
" "$NUM")
ML=$(python3 -c "
import json, sys
from pathlib import Path
sys.path.insert(0, '$REPO/csharp/tools')
from chunk_port_managed import managed_loc_surviving_at_head, managed_loc_commit_additions_sum
num=int(sys.argv[1])
sha=sys.argv[2]
chunk=json.loads((Path('$REPO/csharp/tools')/f'chunk{num}.json').read_text())
if isinstance(chunk,list): chunk=chunk[0]
surv=managed_loc_surviving_at_head(chunk, num)
legacy=managed_loc_commit_additions_sum(chunk, sha, num)
if legacy > surv:
  raise SystemExit(f'managed_loc_commit_inflation: commit additions {legacy} > surviving HEAD {surv}')
print(surv)
" "$NUM" "$SHA")
EOF_TAIL=$(python3 -c "
import json, sys
from pathlib import Path
chunk=json.loads((Path('$REPO/csharp/tools')/f'chunk{sys.argv[1]}.json').read_text())
if isinstance(chunk,list): chunk=chunk[0]
print('1' if chunk.get('auditFileEofTailException') else '0')
" "$NUM")
if [ "$NL" -lt 150 ] && [ "$EOF_TAIL" != "1" ]; then
  echo "nativeLoc_below_floor: chunk $NUM native=$NL (minimum 150 for active chunk definitions)"
  exit 1
fi
OVERSIZE=$(python3 -c "
import json, sys
from pathlib import Path
chunk=json.loads((Path('$REPO/csharp/tools')/f'chunk{sys.argv[1]}.json').read_text())
if isinstance(chunk,list): chunk=chunk[0]
print('1' if chunk.get('auditSingleFunctionOversizeException') else '0')
" "$NUM")
if [ "$NL" -gt 400 ] && [ "$OVERSIZE" != "1" ]; then
  echo "nativeLoc_above_ceiling: chunk $NUM native=$NL (maximum 400 for active chunk definitions)"
  exit 1
fi
MIN=$(( (NL + 1) / 2 ))
echo "chunk $NUM native=$NL managed_src_head=$ML need>=$MIN"
if [ "$ML" -lt "$MIN" ]; then
  echo "thin_managed_coverage: abort before push"
  exit 1
fi
