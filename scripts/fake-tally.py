#!/usr/bin/env python3
"""Fake Tally XML gateway for tests and demos (synthetic data only).

Answers the three requests TallyMCP sends (List of Companies, List of Ledgers, voucher Import)
the way Tally's HTTP gateway does, and appends every imported voucher to --log as one JSON line.

  python3 scripts/fake-tally.py --port 9000 [--log /tmp/fake-tally-imports.jsonl]
"""
from __future__ import annotations

import argparse
import json
import xml.etree.ElementTree as ET
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

COMPANIES = ["Demo Traders Pvt Ltd", "Sample Exports LLP"]
LEDGERS = [
    ("HDFC Bank A/c", "Bank Accounts"),
    ("Office Rent", "Indirect Expenses"),
    ("Electricity Charges", "Indirect Expenses"),
    ("Sales A/c", "Sales Accounts"),
    ("Suspense A/c", "Suspense A/c"),
    ("A & B Suppliers", "Sundry Creditors"),  # '&' exercises TallyMCP's XML sanitizer
]


def companies_xml() -> str:
    rows = "".join(f'<COMPANY NAME="{n}"><NAME>{n}</NAME></COMPANY>' for n in COMPANIES)
    return f"<ENVELOPE><HEADER><STATUS>1</STATUS></HEADER><BODY><DATA><COLLECTION>{rows}</COLLECTION></DATA></BODY></ENVELOPE>"


def ledgers_xml() -> str:
    # Tally does not escape '&' in names; TallyMCP sanitizes it.
    rows = "".join(f'<LEDGER NAME="{n}"><PARENT>{p}</PARENT></LEDGER>' for n, p in LEDGERS)
    return f"<ENVELOPE><HEADER><STATUS>1</STATUS></HEADER><BODY><DATA><COLLECTION>{rows}</COLLECTION></DATA></BODY></ENVELOPE>"


def import_xml(created: int, errors: int) -> str:
    return (
        "<ENVELOPE><HEADER><VERSION>1</VERSION><STATUS>1</STATUS></HEADER><BODY><DATA>"
        f"<IMPORTRESULT><CREATED>{created}</CREATED><ALTERED>0</ALTERED><DELETED>0</DELETED>"
        f"<LASTVCHID>0</LASTVCHID><LASTMID>0</LASTMID><COMBINED>0</COMBINED><IGNORED>0</IGNORED>"
        f"<ERRORS>{errors}</ERRORS><CANCELLED>0</CANCELLED></IMPORTRESULT>"
        "</DATA></BODY></ENVELOPE>"
    )


class Handler(BaseHTTPRequestHandler):
    log_path: str | None = None

    def do_GET(self) -> None:  # Tally answers GET / with a banner
        self._send("<RESPONSE>TallyPrime Server is Running</RESPONSE>")

    def do_POST(self) -> None:
        body = self.rfile.read(int(self.headers.get("Content-Length", 0))).decode("utf-8", "replace")
        try:
            root = ET.fromstring(body)
        except ET.ParseError:
            self._send("<ENVELOPE><HEADER><STATUS>0</STATUS></HEADER><BODY><DATA><LINEERROR>Bad XML</LINEERROR></DATA></BODY></ENVELOPE>")
            return
        request = root.findtext("HEADER/TALLYREQUEST")
        rid = root.findtext("HEADER/ID")
        if request == "Export" and rid == "List of Companies":
            self._send(companies_xml())
        elif request == "Export" and rid == "List of Ledgers":
            self._send(ledgers_xml())
        elif request == "Import":
            company = root.findtext(".//SVCURRENTCOMPANY") or ""
            known = {n for n, _ in LEDGERS}
            created = errors = 0
            for v in root.iter("VOUCHER"):
                names = [e.findtext("LEDGERNAME") for e in v.iter("ALLLEDGERENTRIES.LIST")]
                ok = company in COMPANIES and names and all(n in known for n in names)
                created += ok
                errors += not ok
                if self.log_path:
                    with open(self.log_path, "a") as f:
                        f.write(json.dumps({
                            "company": company, "ok": bool(ok), "date": v.findtext("DATE"),
                            "type": v.findtext("VOUCHERTYPENAME"), "narration": v.findtext("NARRATION"),
                            "ledgers": names,
                        }) + "\n")
            self._send(import_xml(created, errors))
        else:
            self._send("<ENVELOPE><HEADER><STATUS>0</STATUS></HEADER></ENVELOPE>")

    def _send(self, xml: str) -> None:
        data = xml.encode()
        self.send_response(200)
        self.send_header("Content-Type", "text/xml; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, fmt: str, *args) -> None:  # quiet
        pass


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=9000)
    ap.add_argument("--log")
    a = ap.parse_args()
    Handler.log_path = a.log
    ThreadingHTTPServer((a.host, a.port), Handler).serve_forever()


if __name__ == "__main__":
    main()
