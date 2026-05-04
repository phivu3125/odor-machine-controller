"""Scent-only demo server entrypoint.

Handles exactly three JSON actions:
  - diffuse_smell   { "smells": [...], "duration": <ms> }
  - stop_smell      { "smells": [...] }
  - get_status

Protocol: raw TCP, one JSON object per client message; responses wrapped in
`{"result": {...}}`.

Usage:
  python server.py
  python server.py --host 0.0.0.0 --port 12345
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

# Allow `python server.py` from the python-server/ directory without
# installing anything.
sys.path.insert(0, str(Path(__file__).resolve().parent))

from api.smell_controller import SmellController
from comm.serial_manager import SerialPortManager
from comm.tcp_handler import TCPServer
import config


def make_handler(smell_ctrl: SmellController):
    def handle(raw: str, _conn) -> str:
        try:
            data = json.loads(raw)
        except json.JSONDecodeError as e:
            return json.dumps({"error": f"invalid JSON: {e.msg}"})

        action = data.get("action")

        if action == "diffuse_smell":
            smells = data.get("smells", [])
            duration = data.get("duration", 0)
            if not isinstance(smells, list) or not smells:
                return json.dumps({"error": "missing or empty 'smells' list"})
            try:
                result = smell_ctrl.activate_smells(smells, duration)
            except Exception as e:
                return json.dumps({"error": f"diffuse failed: {e}"})
            return json.dumps({"result": result})

        if action == "stop_smell":
            smells = data.get("smells", [])
            if not isinstance(smells, list) or not smells:
                return json.dumps({"error": "missing or empty 'smells' list"})
            try:
                result = smell_ctrl.deactivate_smells(smells)
            except Exception as e:
                return json.dumps({"error": f"stop failed: {e}"})
            return json.dumps({"result": result})

        if action == "get_status":
            return json.dumps({
                "result": {
                    "status": "active",
                    "available_smells": list(config.AVAILABLE_ODORS.keys()),
                    "active_smells": smell_ctrl.get_active_smells(),
                }
            })

        return json.dumps({"error": "Unknown action"})

    return handle


def main() -> int:
    parser = argparse.ArgumentParser(description="Scent-only demo server")
    parser.add_argument(
        "--host", default=config.TCP_HOST, help="TCP bind host."
    )
    parser.add_argument(
        "--port", type=int, default=config.TCP_PORT, help="TCP bind port."
    )
    parser.add_argument(
        "--serial-port", default=config.SERIAL_PORT,
        help=f"Serial device (default: {config.SERIAL_PORT})."
    )
    parser.add_argument(
        "--baud", type=int, default=config.BAUD_RATE,
        help=f"Serial baud rate (default: {config.BAUD_RATE})."
    )
    args = parser.parse_args()

    print(f"[server] host={args.host}  port={args.port}  "
          f"serial={args.serial_port}@{args.baud}")
    serial_adapter = SerialPortManager(port=args.serial_port,
                                       baud_rate=args.baud)
    try:
        serial_adapter.open()
    except Exception as e:
        print(f"[server] failed to open serial port {args.serial_port}: {e}",
              file=sys.stderr)
        return 2

    smell_ctrl = SmellController(serial_adapter)
    server = TCPServer(make_handler(smell_ctrl), args.host, args.port)

    try:
        server.start()
    except KeyboardInterrupt:
        print("\n[server] interrupted; shutting down")
    finally:
        smell_ctrl.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
