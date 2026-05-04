# odor-machine-controller

End-to-end demo for driving a 6-channel odor (scent) machine from a Unity
client over TCP. Two components, one wire protocol:

```
┌────────────────────────┐   JSON / TCP    ┌─────────────────────────┐   serial   ┌──────────────┐
│  unity-client-demo     │ ──────────────► │  python-server          │ ─────────► │ odor machine │
│  (Unity, C#)           │ ◄────────────── │  (Python, pyserial)     │            │ (6 channels) │
└────────────────────────┘   {"result":…}  └─────────────────────────┘            └──────────────┘
```

The Unity client triggers a smell from the **Inspector** (no in-scene
clicking, no UI). The Python server validates the request, looks up the
hardware channel for each smell name, and sends a short framed command
over a serial COM port.

## Repo layout

```
odor-machine-controller/
├── python-server/         TCP server + serial driver (run this first)
├── unity-client-demo/     Unity scripts + Demo scene that talk to the server
└── README.md              You are here
```

Both subprojects are self-contained and have their own README:

- [`python-server/README.md`](python-server/README.md) — install, run,
  protocol reference, smoke client.
- [`unity-client-demo/README.md`](unity-client-demo/README.md) — scene
  setup, Inspector workflow, smell mapping, troubleshooting.

## What the demo does

1. Python server opens a serial port (default `COM5 @ 115200`) and listens
   on TCP `0.0.0.0:12345`.
2. Unity client connects to the server on Play. It auto-reconnects with
   a polling loop if the server is not yet up or the connection drops.
3. To fire an odor, you tick a checkbox on a `ClickableOdorTrigger`
   component in the Inspector. The client sends:

   ```json
   { "action": "diffuse_smell", "smells": ["odor4"], "duration": 5000 }
   ```

4. The server writes `4 1 5000\n` to the serial port and starts a
   background timer that automatically writes `4 0 0\n` after 5000 ms,
   unless `stop_smell` is received earlier.

The wire protocol is a small, stable JSON-over-TCP contract with three
actions: `diffuse_smell`, `stop_smell`, `get_status`. Any client that
respects those three actions can drive the server — Unity, the bundled
CLI smoke tester, or your own.

## Quick start

```powershell
# 1. Bring up the server (needs the serial device connected)
cd python-server
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
python server.py
# expected: TCP server listening on 0.0.0.0:12345
#           [SERIAL] opened COM5 @ 115200
```

```text
# 2. Open unity-client-demo/ in Unity 2021.3 LTS or newer.
#    Open Assets/Scenes/Demo.unity, press Play.
#    In the Hierarchy, select "Trigger Smell" and tick "Diffuse Now"
#    on the ClickableOdorTrigger component → odor fires for 5 seconds.
```

If you do not have Unity at hand, you can verify the server end-to-end
without it:

```powershell
cd python-server
python scripts/smoke_client.py diffuse odor4 5000
python scripts/smoke_client.py stop odor4
python scripts/smoke_client.py status
```

## Smell catalog

The Unity `SmellType` enum and the server's `AVAILABLE_ODORS` map are
deliberately kept thin. Current mapping:

| `SmellType` (Unity) | Server odor name | Hardware channel |
| ------------------- | ---------------- | ---------------- |
| `Strawberry`        | `odor4`          | 4                |
| `Lemon`             | `odor5`          | 5                |
| `Coffee`            | `odor6`          | 6                |

`odor1`, `odor2`, `odor3` are reachable from the server side
(smoke client, custom client) but have no Unity enum entry by default.
Add an entry in `SmellTasteManager.cs` if you need them from Unity.

## Requirements

| Component | Tool                  | Version                                                                                               |
| --------- | --------------------- | ----------------------------------------------------------------------------------------------------- |
| Server    | Python                | 3.10+                                                                                                 |
| Server    | `pyserial`            | pinned in `python-server/requirements.txt`                                                            |
| Server    | Hardware              | 6-channel odor machine on a USB/serial COM port                                                       |
| Client    | Unity                 | 2021.3 LTS or newer                                                                                   |
| Client    | Newtonsoft.Json (UPM) | `com.unity.nuget.newtonsoft-json` 3.2.1, already pinned in `unity-client-demo/Packages/manifest.json` |

The server runs cross-platform; the COM-port string just changes
(`COM5` on Windows, `/dev/ttyUSB0` on Linux, `/dev/tty.usbserial-…` on
macOS).

## Operational notes

- **Default serial port is `COM5`.** Override per run with
  `python server.py --serial-port COMx --baud 115200`.
- **Ctrl+C cleanly stops the server** — the accept loop wakes every 0.5 s
  to honor SIGINT on Windows, and the serial port is closed in `finally`.
- **Unity auto-reconnects** with a polling loop (default every 2 s)
  whenever the connection is not established and the user did not call
  `Disconnect()` manually.
- **Duration is always milliseconds** and must be `> 0`. The protocol
  rejects non-positive durations rather than interpreting them as
  "indefinite". Use `stop_smell` to cut a smell early.
- The serial wire format is `"<code> <state> <duration_ms>\n"`,
  state `1` = on, `0` = off. See `python-server/README.md` for details.

## Troubleshooting

| Symptom                                          | Likely cause / fix                                                                                                                 |
| ------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------- |
| Server exits with `failed to open serial port`   | Wrong COM port or the device is held by another program. Check `--serial-port`, close other terminals/IDEs that opened the port.   |
| Unity logs `connect failed` repeatedly           | Server is not running, wrong host/port, or firewall blocking `127.0.0.1:12345`. Auto-reconnect will recover once the server is up. |
| Unity logs `connected` but the machine is silent | Serial opened the wrong device, baud rate mismatch, or firmware does not understand the command. Check `[SERIAL] -> …` log lines.  |
| Unity Console shows `parse error: …`             | Server returned a malformed payload. Check the server-side stack trace.                                                            |
| `Unknown action`                                 | Client sent an action other than `diffuse_smell` / `stop_smell` / `get_status`. Only those three are supported.                    |

## Extending the demo

This repo is intentionally narrow: scent only, three actions, one
component. To add features, change them in this order:

1. **Server** — add a new branch in `server.py` that delegates to a
   controller method.
2. **Controller** — implement the new behavior in
   `api/smell_controller.py` (or a sibling controller) and emit the
   matching serial command.
3. **Client** — add a method in `TCPClientManager.cs` that sends the new
   JSON action, plus a thin wrapper in whichever component triggers it.

Keep the JSON contract additive: existing clients should keep working
when new actions are added.

## License

Internal demo. No license declared yet.
