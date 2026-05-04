"""Tiny CLI smoke-test client for the scent-only demo server.

Examples:
  python scripts/smoke_client.py status
  python scripts/smoke_client.py diffuse odor4 3000
  python scripts/smoke_client.py stop odor4
  python scripts/smoke_client.py raw '{"action":"bogus"}'
"""
from __future__ import annotations

import argparse
import json
import socket
import sys


def send(host: str, port: int, payload: dict | str, timeout: float = 2.0) -> str:
    if isinstance(payload, dict):
        text = json.dumps(payload)
    else:
        text = payload
    with socket.create_connection((host, port), timeout=timeout) as s:
        s.sendall(text.encode("utf-8"))
        try:
            data = s.recv(4096)
        except socket.timeout:
            return ""
    return data.decode("utf-8", errors="ignore")


def pretty(resp: str) -> str:
    if not resp:
        return "(no response)"
    try:
        return json.dumps(json.loads(resp), indent=2, ensure_ascii=False)
    except json.JSONDecodeError:
        return resp


def cmd_status(args) -> int:
    resp = send(args.host, args.port, {"action": "get_status"})
    print(pretty(resp))
    return 0


def cmd_diffuse(args) -> int:
    dur = int(args.duration)
    if dur <= 0:
        print(f"duration must be > 0 (got {dur})", file=sys.stderr)
        return 2
    resp = send(args.host, args.port, {
        "action": "diffuse_smell",
        "smells": [args.smell],
        "duration": dur,
    })
    print(pretty(resp))
    return 0


def cmd_stop(args) -> int:
    resp = send(args.host, args.port, {
        "action": "stop_smell",
        "smells": [args.smell],
    })
    print(pretty(resp))
    return 0


def cmd_raw(args) -> int:
    resp = send(args.host, args.port, args.json_payload)
    print(pretty(resp))
    return 0


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description="Smoke-test client for the demo.")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--port", type=int, default=12345)
    sub = p.add_subparsers(dest="cmd", required=True)

    s = sub.add_parser("status", help="send get_status")
    s.set_defaults(func=cmd_status)

    d = sub.add_parser("diffuse", help="send diffuse_smell <smell> <duration_ms>")
    d.add_argument("smell")
    d.add_argument("duration", type=int)
    d.set_defaults(func=cmd_diffuse)

    st = sub.add_parser("stop", help="send stop_smell <smell>")
    st.add_argument("smell")
    st.set_defaults(func=cmd_stop)

    r = sub.add_parser("raw", help="send a raw JSON string")
    r.add_argument("json_payload")
    r.set_defaults(func=cmd_raw)

    return p


def main() -> int:
    args = build_parser().parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
