# unity-client-demo

Unity client for the scent-only `python-server`. Three scripts, one
example scene (`Assets/Scenes/Demo.unity`). The client triggers an odor
from the **Inspector** — tick a checkbox on a `ClickableOdorTrigger`
component and it sends `diffuse_smell` / `stop_smell` over TCP using an
inspector-set duration. No 3D colliders, no UI, no clicking in the Game
view.

## Files

```
unity-client-demo/Assets/
├── Scenes/
│   └── Demo.unity                 # ready-to-play example scene
└── Scripts/
    ├── TCPClientManager.cs        # singleton TCP socket + JSON I/O + auto-reconnect
    ├── SmellManager.cs            # SmellType enum + odor name mapping (singleton)
    └── ClickableOdorTrigger.cs    # Inspector-tick Diffuse / Stop checkboxes
```

## Requirements

- Unity 2021.3 LTS or newer
- `Newtonsoft.Json` package (`com.unity.nuget.newtonsoft-json`, version
  `3.2.1`). Already pinned in `Packages/manifest.json`, so Unity fetches
  it automatically the first time the project is opened. If you copy
  the scripts into a different Unity project, add the same line to that
  project's `Packages/manifest.json` or install it from
  Package Manager → `+` → `Add package by name`.

## Quick start (using the included Demo scene)

1. Open `unity-client-demo/` in Unity.
2. Open `Assets/Scenes/Demo.unity`.
3. Make sure `python-server` is running. (If it is not, the Unity client
   will keep retrying every 2 seconds — no need to restart Play.)
4. Press **Play**. The Console should show:
   ```
   [TCPClient] connected to 127.0.0.1:12345
   ```
5. In the Hierarchy, select **`Trigger Smell`**. In the Inspector, tick
   **`Diffuse Now`** on the `ClickableOdorTrigger` component — the
   checkbox auto-resets and the server fires the mapped odor channel for
   `Duration Ms` milliseconds.
6. Tick **`Stop Now`** to cut the current odor early.

The Demo scene already contains three GameObjects:

| GameObject           | Component(s)           | Purpose                                                           |
| -------------------- | ---------------------- | ----------------------------------------------------------------- |
| `TCP Client Manager` | `TCPClientManager`     | Singleton socket. Configure `Server IP` / `Server Port` here.     |
| `Smell Manager`      | `SmellManager`         | Translates `SmellType` → server odor name (singleton).            |
| `Trigger Smell`      | `ClickableOdorTrigger` | Inspector tick triggers; preconfigured to `Strawberry / 5000 ms`. |

Duplicate `Trigger Smell` and change `Smell Type` on each copy to add
more triggers.

## Manual scene setup (if you are starting from scratch)

If you copy the scripts into another project instead of using the
provided scene:

1. **TCP client** — Empty GameObject `TCPClient` → `Add Component` →
   `TCPClientManager`. Set `Server IP` (`127.0.0.1` for local server) and
   `Server Port` (`12345`). Leave `Connect On Start` and `Auto Reconnect`
   checked.
2. **Smell manager** — Empty GameObject `SmellManager` → `Add Component`
   → `SmellManager`. No fields to configure. (This component is a
   singleton; only one instance per scene.)
3. **Trigger** — Empty GameObject `OdorTrigger` → `Add Component` →
   `ClickableOdorTrigger`. Set `Smell Type` and `Duration Ms`. No
   collider needed; the trigger is fired from the Inspector.
4. Press **Play** and tick `Diffuse Now` / `Stop Now` from the
   Inspector.

## Smell mapping

`SmellManager` maps the `SmellType` enum to the server's odor names via
the static `SmellTypeNames.NameFor(...)` lookup. The enum is
intentionally trimmed to the smells the demo hardware supports:

| `SmellType`  | Server name |
| ------------ | ----------- |
| `Strawberry` | `odor4`     |
| `Lemon`      | `odor5`     |
| `Coffee`     | `odor6`     |

`SmellType.None` is also defined as a safe default and maps to the empty
string (no command is sent). Numeric enum values are pinned explicitly
in code so existing scenes keep their assigned smell across edits to the
enum — do **not** renumber `SmellType` casually.

## Auto-reconnect

`TCPClientManager` polls a reconnect every `Reconnect Interval Seconds`
(default `2 s`) whenever:

- the socket is not connected, **and**
- the user did not call `Disconnect()` manually, **and**
- `Auto Reconnect` is enabled.

Result: you can launch Unity before the Python server, or kill and
restart the server while Unity is in Play mode, and the client will
recover on its own. Each reconnect cycle logs:

```
[TCPClient] connect failed: ...  (retry in 2.0s)
...
[TCPClient] connected to 127.0.0.1:12345
```

`OnDisconnected` is fired exactly once per drop, and `OnConnected`
fires on every successful connect.

## Protocol

Identical to `python-server/README.md`. The client only uses three
actions:

- `diffuse_smell` — `{ "smells": [...], "duration": <ms> }`
- `stop_smell` — `{ "smells": [...] }`
- `get_status` — `{ }`

All responses are JSON wrapped in `{"result": {...}}`; errors are
`{"error": "..."}`. See `python-server/README.md` for full examples.

`TCPClientManager.ReceiveLoop` uses brace-count framing so multiple
JSON objects concatenated in one TCP packet are parsed safely. Each
parsed object is dispatched to the Unity main thread as
`OnServerMessage(JObject)`.

## What this demo deliberately does NOT include

- An on-screen UI (duration inputs, buttons, canvas)
- Cup tracking / ArUco marker streaming
- A subscribe-style real-time channel
- Liquid color, visual fruit, user-study form commands
- Taste machine, vision system, or video controls
- A VR rig or hand tracking

If you need any of these, extend the scripts in `Assets/Scripts/`
(add actions in `TCPClientManager` and matching handlers in the Python
server). Keep the JSON contract additive so older clients keep working.

## Quick verification

With `python server.py` running (serial device connected):

1. Enter Play mode in Unity.
2. Console shows `[TCPClient] connected to 127.0.0.1:12345`.
3. Select `Trigger Smell` in the Hierarchy and tick `Diffuse Now` on the
   `ClickableOdorTrigger` component.
4. Server logs `[SERIAL] -> 4 1 5000`. The odor machine fires the mapped
   channel for 5 seconds, then stops automatically.

If step 2 does not happen, check that `python server.py` is running and
that `Server IP` / `Server Port` match the host. The retry log lines
will tell you if the client is reaching the server at all.
