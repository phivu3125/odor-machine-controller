"""Serial port adapter used by SmellController to send odor commands."""
from __future__ import annotations

import threading
from typing import Iterable, List, Optional

try:
    import serial  # type: ignore
except ImportError:  # pragma: no cover - demo fallback
    serial = None


class SerialPortManager:
    """Thin wrapper around pyserial for sending odor-control commands."""

    def __init__(self, port: str, baud_rate: int) -> None:
        self.port = port
        self.baud_rate = baud_rate
        self._ser: Optional["serial.Serial"] = None
        self._rx_lock = threading.Lock()
        self._rx_buffer: List[str] = []
        self._stop_flag = threading.Event()
        self._reader: Optional[threading.Thread] = None

    # --- lifecycle -------------------------------------------------------

    def open(self) -> None:
        if serial is None:
            raise RuntimeError(
                "pyserial is not installed; run `pip install pyserial`."
            )
        if self._ser is not None and self._ser.is_open:
            return
        self._ser = serial.Serial(self.port, self.baud_rate, timeout=0.1)
        self._stop_flag.clear()
        self._reader = threading.Thread(target=self._read_loop, daemon=True)
        self._reader.start()
        print(f"[SERIAL] opened {self.port} @ {self.baud_rate}")

    def close(self) -> None:
        self._stop_flag.set()
        if self._ser is not None and self._ser.is_open:
            try:
                self._ser.close()
            finally:
                print(f"[SERIAL] closed {self.port}")
        self._ser = None

    # --- I/O -------------------------------------------------------------

    def send(self, cmd: str) -> None:
        if self._ser is None or not self._ser.is_open:
            raise RuntimeError("Serial port not open. Call open() first.")
        payload = (cmd + "\n").encode("utf-8")
        self._ser.write(payload)
        print(f"[SERIAL] -> {cmd}")

    def send_many(self, cmds: Iterable[str]) -> None:
        for cmd in cmds:
            self.send(cmd)

    def get_received(self) -> List[str]:
        with self._rx_lock:
            out = list(self._rx_buffer)
            self._rx_buffer.clear()
        return out

    # --- internal --------------------------------------------------------

    def _read_loop(self) -> None:
        while not self._stop_flag.is_set() and self._ser is not None:
            try:
                line = self._ser.readline()
            except Exception:  # pragma: no cover - hardware errors
                break
            if not line:
                continue
            text = line.decode("utf-8", errors="ignore").strip()
            if text:
                with self._rx_lock:
                    self._rx_buffer.append(text)
