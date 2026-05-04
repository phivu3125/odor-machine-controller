"""TCP server skeleton.

Accept connections, call a user-supplied handler with each decoded chunk,
send back the handler's response.

Framing: one JSON object per recv() — fine for the demo since the Unity client
sends one request per click.
"""
from __future__ import annotations

import socket
import threading
from typing import Callable


HandlerFn = Callable[[str, socket.socket], str]


class TCPServer:
    def __init__(self, handle: HandlerFn, host: str, port: int) -> None:
        self.handle = handle
        self.host = host
        self.port = port
        self._sock: socket.socket | None = None
        self._stop = threading.Event()

    def start(self) -> None:
        self._sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self._sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self._sock.bind((self.host, self.port))
        self._sock.listen(5)
        # Short accept() timeout so the loop wakes up regularly and can honor
        # Ctrl+C / self._stop on Windows (where blocking syscalls swallow SIGINT).
        self._sock.settimeout(0.5)
        print(f"TCP server listening on {self.host}:{self.port}")
        try:
            while not self._stop.is_set():
                try:
                    conn, addr = self._sock.accept()
                except socket.timeout:
                    continue
                except OSError:
                    break
                threading.Thread(
                    target=self._client_thread,
                    args=(conn, addr),
                    daemon=True,
                ).start()
        except KeyboardInterrupt:
            print("\n[TCP] keyboard interrupt; stopping accept loop")
        finally:
            self.stop()

    def stop(self) -> None:
        self._stop.set()
        if self._sock is not None:
            try:
                self._sock.close()
            finally:
                self._sock = None

    def _client_thread(self, conn: socket.socket, addr) -> None:
        print(f"[TCP] client {addr} connected")
        try:
            with conn:
                while not self._stop.is_set():
                    try:
                        data = conn.recv(4096)
                    except OSError:
                        break
                    if not data:
                        break
                    text = data.decode("utf-8", errors="ignore").strip()
                    if not text:
                        continue
                    try:
                        response = self.handle(text, conn)
                    except Exception as e:  # never crash the accept loop
                        print(f"[TCP] handler error: {e}")
                        response = '{"error": "handler exception"}'
                    if response:
                        try:
                            conn.sendall(response.encode("utf-8"))
                        except OSError:
                            break
        finally:
            print(f"[TCP] client {addr} disconnected")
