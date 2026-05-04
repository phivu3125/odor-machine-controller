"""SmellController: turn odor names + durations into serial commands.

Public surface:
  - activate_smells(selected_smells, durations)
  - deactivate_smells(selected_smells)
  - stop_smell(smell_type)
  - get_active_smells()
  - close()

Serial protocol: "<code> <state> <duration_ms>"  state: 1=on, 0=off
"""
from __future__ import annotations

import threading
import time
from typing import Iterable, List, Union

from config import AVAILABLE_ODORS


DurationT = Union[int, str, List[Union[int, str]]]


class SmellController:
    def __init__(self, serial_manager) -> None:
        self._serial = serial_manager
        self._active: set[str] = set()
        self._lock = threading.Lock()

    # --- public API ------------------------------------------------------

    def activate_smells(
        self,
        selected_smells: Iterable[str],
        durations: DurationT,
    ) -> dict:
        """Activate each smell for its duration (ms). Returns a result dict.

        durations may be:
          - int: same duration applied to every smell
          - str: typically "inf" -> stay on until deactivate_smells is called
          - list: one entry per smell (same length)
        """
        smells = list(selected_smells)
        dur_list = self._normalize_durations(durations, len(smells))

        skipped: list[str] = []
        for name, dur in zip(smells, dur_list):
            code = AVAILABLE_ODORS.get(name)
            if code is None:
                skipped.append(name)
                print(f"[SmellController] unknown smell '{name}' — skipped")
                continue

            cmd = f"{code} 1 {dur}"
            self._serial.send(cmd)
            with self._lock:
                self._active.add(name)

            # Auto-deactivate after `dur` ms unless indefinite.
            if self._is_finite(dur):
                threading.Thread(
                    target=self._auto_stop,
                    args=(name, code, int(dur)),
                    daemon=True,
                ).start()

        return {
            "status": "success",
            "message": f"Activated {[s for s in smells if s not in skipped]}",
            "active": sorted(self._active),
            "skipped": skipped,
        }

    def deactivate_smells(self, selected_smells: Iterable[str]) -> dict:
        skipped: list[str] = []
        stopped: list[str] = []
        for name in selected_smells:
            code = AVAILABLE_ODORS.get(name)
            if code is None:
                skipped.append(name)
                continue
            self._serial.send(f"{code} 0 0")
            with self._lock:
                self._active.discard(name)
            stopped.append(name)
        return {
            "status": "success",
            "message": f"Deactivated {stopped}",
            "active": sorted(self._active),
            "skipped": skipped,
        }

    def stop_smell(self, smell_type: str) -> dict:
        return self.deactivate_smells([smell_type])

    def get_active_smells(self) -> list[str]:
        with self._lock:
            return sorted(self._active)

    def close(self) -> None:
        # Best-effort: stop everything on shutdown.
        try:
            if self._active:
                self.deactivate_smells(list(self._active))
        finally:
            try:
                self._serial.close()
            except Exception:
                pass

    # --- internals -------------------------------------------------------

    @staticmethod
    def _is_finite(dur: Union[int, str]) -> bool:
        if isinstance(dur, str):
            return dur.strip().lower() not in {"inf", "0"}
        try:
            return int(dur) > 0
        except (TypeError, ValueError):
            return False

    @staticmethod
    def _normalize_durations(
        durations: DurationT, n: int
    ) -> list[Union[int, str]]:
        if isinstance(durations, list):
            if len(durations) != n:
                raise ValueError(
                    f"duration list length {len(durations)} != smell count {n}"
                )
            return list(durations)
        return [durations] * n

    def _auto_stop(self, name: str, code: int, duration_ms: int) -> None:
        time.sleep(duration_ms / 1000.0)
        with self._lock:
            if name not in self._active:
                return  # already stopped manually
        try:
            self._serial.send(f"{code} 0 0")
        except Exception as e:  # pragma: no cover - hw errors
            print(f"[SmellController] auto-stop send failed: {e}")
        with self._lock:
            self._active.discard(name)
