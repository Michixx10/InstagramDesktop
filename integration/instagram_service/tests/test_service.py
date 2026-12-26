import json
import subprocess
import sys
from pathlib import Path

import httpx
import pytest
from fastapi.testclient import TestClient

from app.api.application import create_app
from app.main import bind_localhost

TOKEN = "t" * 64
AUTH = {"Authorization": f"Bearer {TOKEN}"}
SERVICE_DIR = Path(__file__).parents[1]


@pytest.fixture
def app():
    return create_app(TOKEN)


@pytest.fixture
def client(app):
    return TestClient(app, raise_server_exceptions=False)


def test_health(client):
    response = client.get("/api/health", headers=AUTH)
    assert (response.status_code, response.json()) == (200, {"status": "ok"})


@pytest.mark.parametrize("headers", [{}, {"Authorization": "Bearer wrong"}, {"Authorization": "Basic x"}])
@pytest.mark.parametrize("path", ["/api/health", "/api/capabilities"])
def test_requests_without_the_token_are_rejected(client, path, headers):
    response = client.get(path, headers=headers)
    assert response.status_code == 401
    assert response.json()["error"]["code"] == "unauthorized"


def test_nothing_is_reported_as_working_before_it_is_verified(client):
    features = client.get("/api/capabilities", headers=AUTH).json()["features"]
    assert len(features) == 13
    assert {f["status"] for f in features} == {"unsupported"}


def test_errors_share_one_shape_and_hide_details(app, client):
    @app.get("/validate")
    async def validate(limit: int):
        return limit

    @app.get("/crash")
    async def crash():
        raise RuntimeError("secret detail")

    missing = client.get("/api/nope", headers=AUTH)
    invalid = client.get("/validate?limit=private-value", headers=AUTH)
    crashed = client.get("/crash", headers=AUTH)

    assert (missing.status_code, missing.json()["error"]["code"]) == (404, "not_found")
    assert (invalid.status_code, invalid.json()["error"]["message"]) == (422, "Invalid request: query.limit")
    assert crashed.status_code == 500
    assert "secret detail" not in crashed.text


def test_binds_to_localhost_only():
    with bind_localhost() as sock:
        assert sock.getsockname()[0] == "127.0.0.1"


def start_service():
    return subprocess.Popen(
        [sys.executable, "-m", "app.main"],
        cwd=SERVICE_DIR,
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )


def test_process_serves_requests_then_exits_when_stdin_closes():
    process = start_service()
    try:
        process.stdin.write(TOKEN + "\n")
        process.stdin.flush()
        port = json.loads(process.stdout.readline())["port"]
        assert httpx.get(f"http://127.0.0.1:{port}/api/health", headers=AUTH).status_code == 200

        _, logs = process.communicate(timeout=10)  # closes stdin
        assert process.returncode == 0
        assert TOKEN not in logs
    finally:
        process.kill()


def test_process_refuses_to_start_without_a_token():
    process = start_service()
    _, logs = process.communicate("short\n", timeout=10)
    assert process.returncode == 2
    assert "short" not in logs
