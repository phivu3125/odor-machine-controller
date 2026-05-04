"""Scent-only demo server configuration."""

# Serial hardware defaults.
SERIAL_PORT = "COM5"
BAUD_RATE = 115200

# Odor name -> hardware channel code sent over serial.
# Protocol: "<code> <state> <duration_ms>"  (state: 1=on, 0=off)
AVAILABLE_ODORS: dict[str, int] = {
    "odor1": 1,
    "odor2": 2,
    "odor3": 3,
    "odor4": 4,
    "odor5": 5,
    "odor6": 6,
}

# TCP server defaults.
TCP_HOST = "0.0.0.0"
TCP_PORT = 12345
