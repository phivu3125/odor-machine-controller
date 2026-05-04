# python-server (scent-only demo)

Minimal TCP server that drives a 6-channel odor machine over a serial
COM port. The scope is deliberately narrow: **smell only** — no vision,
no taste, no user-study panel. Three actions in, one serial line out.

```
TCP client ──► server.py ──► SmellController ──► SerialPortManager ──► odor machine
   JSON                          (validate)         (pyserial)          (6 channels)
```

## Layout

```
python-server/
├── config.py                  # odor map + TCP/serial defaults
├── server.py                  # CLI entrypoint (TCP + handler glue)
├── requirements.txt           # pyserial
├── api/
│   └── smell_controller.py    # activate / deactivate logic + auto-stop timer
├── comm/
│   ├── serial_manager.py      # pyserial adapter (open / send / read loop)
│   └── tcp_handler.py         # accept loop + thread-per-client TCP server
└── scripts/
    └── smoke_client.py        # CLI smoke tester (no Unity required)
```

## Requirements

- Python 3.10+
- `pip install -r requirements.txt` (installs `pyserial`)
- A 6-channel odor machine connected on a serial COM port

## Run

```powershell
# from python-server/
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt

python server.py
# override host / port / serial device
python server.py --host 0.0.0.0 --port 12345 --serial-port COM5 --baud 115200
```

Defaults come from `config.py` (`COM5`, `115200`, `0.0.0.0:12345`).
Successful boot logs both lines:

```
[server] host=0.0.0.0  port=12345  serial=COM5@115200
[SERIAL] opened COM5 @ 115200
TCP server listening on 0.0.0.0:12345
```

If the serial port cannot be opened, the server prints the error and
exits with code `2` — fix the port or the cable, then restart.

### Stopping the server

Press **Ctrl+C**. The accept loop wakes every 0.5 s, so SIGINT is
honored within half a second on every platform (including Windows).
Shutdown order:

```
[TCP] keyboard interrupt; stopping accept loop
[server] interrupted; shutting down
[SERIAL] closed COM5
```

The active smells (if any) are turned off before the serial port is
released.

## Odor mapping

From `config.py`:

| Name  | Code |
| ----- | ---- |
| odor1 | 1    |
| odor2 | 2    |
| odor3 | 3    |
| odor4 | 4    |
| odor5 | 5    |
| odor6 | 6    |

Serial wire format: `"<code> <state> <duration_ms>\n"`.
State `1` = on, `0` = off. Stop is sent as `<code> 0 0`.

## Protocol

Raw TCP on port `12345`. One JSON object per request; the server replies
with one JSON object on the same connection (the connection is kept
open). Successful responses are wrapped in `{"result": {...}}`. Errors
return `{"error": "..."}`. The receiver supports concatenated JSON in
one packet via brace-count framing.

### Action: `diffuse_smell`

Request:

```json
{ "action": "diffuse_smell", "smells": ["odor4"], "duration": 5000 }
```

`duration` is in milliseconds and must be a positive integer. The server
emits one serial command per smell and starts a background timer per
smell that auto-stops it after `duration` ms unless a matching
`stop_smell` arrives first. Unknown smell names are reported in
`skipped`; known names are activated.

Response:

```json
{
  "result": {
    "status": "success",
    "message": "Activated ['odor4']",
    "active": ["odor4"],
    "skipped": []
  }
}
```

Validation errors return:

```json
{ "error": "missing or empty 'smells' list" }
```

### Action: `stop_smell`

Request:

```json
{ "action": "stop_smell", "smells": ["odor4"] }
```

Response:

```json
{
  "result": {
    "status": "success",
    "message": "Deactivated ['odor4']",
    "active": [],
    "skipped": []
  }
}
```

### Action: `get_status`

Request:

```json
{ "action": "get_status" }
```

Response:

```json
{
  "result": {
    "status": "active",
    "available_smells": ["odor1", "odor2", "odor3", "odor4", "odor5", "odor6"],
    "active_smells": []
  }
}
```

### Unknown action

```json
{ "error": "Unknown action" }
```

## Smoke client

`scripts/smoke_client.py` is a minimal CLI tester. It opens a fresh TCP
connection per call, so it is also useful to verify the server in
isolation from Unity.

```powershell
python scripts/smoke_client.py status
python scripts/smoke_client.py diffuse odor4 5000
python scripts/smoke_client.py stop odor4
python scripts/smoke_client.py raw '{"action":"get_status"}'
```

`diffuse` rejects `duration <= 0` locally with exit code `2` before
sending anything over the wire.

## Notes

- `duration <= 0` is **rejected**, not treated as "indefinite". Use
  `stop_smell` to turn odors off.
- The protocol is a small, stable JSON-over-TCP contract. Any client
  (Unity, CLI, web) can drive the server as long as it respects the
  three actions.
- The serial reader thread keeps received lines in an internal buffer
  for diagnostics. The current protocol does not require ack parsing,
  so the buffer is not surfaced to the protocol layer.
- The server does not send any "boot" or handshake command after opening
  the serial port. If your hardware expects an init sequence, add it in
  `SerialPortManager.open()`.
