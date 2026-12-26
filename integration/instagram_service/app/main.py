"""Entry point. The desktop app starts this process and talks to it like this:

1. The app writes a random session token as the first line on stdin.
2. The service binds a free port on 127.0.0.1 and prints {"port": N} on stdout.
3. When stdin closes, because the app exited or crashed, the service shuts down.

Logs go to stderr, which the app copies into its own log file.
"""

import json
import logging
import os
import socket
import sys
import threading

import uvicorn

from app.api.application import create_app

MIN_TOKEN_LENGTH = 32
logger = logging.getLogger("instagram_service")


def bind_localhost() -> socket.socket:
    sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    # Stops another local process from binding the same port and receiving our requests.
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
    sock.bind(("127.0.0.1", 0))
    sock.listen()
    return sock


def main() -> int:
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s: %(message)s")

    token = sys.stdin.readline().strip()
    if len(token) < MIN_TOKEN_LENGTH:
        logger.error("No session token on stdin. The desktop app must start this service.")
        return 2

    sock = bind_localhost()
    server = uvicorn.Server(
        uvicorn.Config(
            create_app(token), log_config=None, access_log=False, timeout_graceful_shutdown=3
        )
    )

    def stop_when_app_exits() -> None:
        while os.read(0, 1024):
            pass
        server.should_exit = True

    threading.Thread(target=stop_when_app_exits, daemon=True).start()
    print(json.dumps({"port": sock.getsockname()[1]}), flush=True)
    server.run(sockets=[sock])
    return 0


if __name__ == "__main__":
    sys.exit(main())
