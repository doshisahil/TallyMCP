#!/usr/bin/env bash
# End-to-end check of ${BIN_DIR:-publish/linux-x64}/TallyMCP against scripts/fake-tally.py (synthetic data):
# companies, ledgers (with '&' in a name), one voucher import, /healthz, and the error when Tally is down.
set -euo pipefail
cd "$(dirname "$0")/.."
free_port() { python3 -c 'import socket;s=socket.socket();s.bind(("127.0.0.1",0));print(s.getsockname()[1])'; }
tp=$(free_port); mp=$(free_port); work=$(mktemp -d)
cleanup() { kill ${fake:-} ${mcp:-} 2>/dev/null || true; rm -rf "$work"; }
trap cleanup EXIT
fail() { echo "FAIL: $*"; echo "--- TallyMCP log:"; tail -20 "$work/mcp.log"; exit 1; }

python3 scripts/fake-tally.py --port "$tp" --log "$work/imports.jsonl" & fake=$!
(cd "${BIN_DIR:-publish/linux-x64}" && exec ./TallyMCP --TallyMCP:Server:Host=127.0.0.1 --TallyMCP:Server:Port="$mp" \
   --TallyMCP:Tally:Host=127.0.0.1 --TallyMCP:Tally:Port="$tp" > "$work/mcp.log" 2>&1) & mcp=$!
for _ in $(seq 50); do curl -sf -o /dev/null "http://127.0.0.1:$mp/healthz" && break; sleep 0.2; done

call() {  # call <tool> <arguments-json>: prints the tool's text result
  curl -sf -X POST "http://127.0.0.1:$mp/" -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
    -d "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"$1\",\"arguments\":$2}}" |
    sed -n 's/^data: //p' | python3 -c '
import json, sys
r = json.load(sys.stdin)["result"]; t = r["content"][0]["text"]
try: t = json.dumps(json.loads(t), ensure_ascii=False)  # decode the tool text the way the importer does
except ValueError: pass
print(("ERROR " if r.get("isError") else "") + t)'
}

curl -sf "http://127.0.0.1:$mp/healthz" | grep -q '"reachable":true' || fail "healthz should report Tally reachable"
call fetch_company_list '{}' | grep -q 'Demo Traders Pvt Ltd' || fail "company list"
call fetch_ledger_list '{"companyName":"Demo Traders Pvt Ltd"}' | grep -q 'A & B Suppliers' || fail "ledger list with '&'"
out=$(call import_voucher '{"companyName":"Demo Traders Pvt Ltd","transactions":[{"Type":"Payment","Date":"05-11-2026","Narration":"Rent Nov","Amount":25000,"ToLedger":"Office Rent","FromAccount":"HDFC Bank A/c"}]}')
grep -q '"CREATED": "1"' <<<"$out" || fail "import result: $out"
grep -q '"date": "20261105"' "$work/imports.jsonl" || fail "fake Tally did not receive the voucher"

kill $fake; wait $fake 2>/dev/null || true; fake=
curl -sf "http://127.0.0.1:$mp/healthz" | grep -q '"reachable":false' || fail "healthz should report Tally unreachable"
call fetch_company_list '{}' | grep -q '^ERROR .*Tally is not reachable' || fail "clear error when Tally is down"
echo "e2e: TallyMCP OK (companies, ledgers, import, healthz, Tally-down error)"
