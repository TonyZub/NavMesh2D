"""Файловая шина сообщений между ролями (`.claude/crew/state/bus/<роль>/`).

Работает одинаково для сессий Antigravity (`agy`), Claude Code и гибридных команд:
- `send` атомарно кладёт сообщение в очередь адресата;
- `read_inbox` читает (и забирает) накопившиеся сообщения;
- `wait_for_messages` ждёт прихода сообщения — в `agy` фоновая команда `crew wait` реактивно будит спящую роль.
"""
import json
import os
import time
import uuid
from pathlib import Path


def _bus_dir(root: Path, role: str) -> Path:
    return root / ".claude/crew/state/bus" / role


def _retry(fn, attempts: int = 20):
    for k in range(attempts):
        try:
            return fn()
        except PermissionError:
            if k == attempts - 1:
                raise
            time.sleep(0.05)


def send(root: Path, sender: str, recipient: str, text: str) -> dict:
    """Атомарно положить сообщение в очередь `recipient`."""
    d = _bus_dir(root, recipient)
    d.mkdir(parents=True, exist_ok=True)
    ts_ns = time.time_ns()
    msg_id = f"{ts_ns:020d}-{os.getpid()}-{uuid.uuid4().hex[:6]}"
    msg = {"id": msg_id, "from": sender, "to": recipient, "text": text, "ts": ts_ns / 1e9}
    target = d / f"{msg_id}.json"
    tmp = d / f".{msg_id}.tmp"
    tmp.write_text(json.dumps(msg, ensure_ascii=False) + "\n", encoding="utf-8")
    _retry(lambda: os.replace(tmp, target))
    return msg


def unread_count(root: Path, role: str) -> int:
    d = _bus_dir(root, role)
    if not d.is_dir():
        return 0
    return sum(1 for p in d.iterdir() if p.suffix == ".json" and not p.name.startswith("."))


def read_inbox(root: Path, role: str, consume: bool = True) -> list[dict]:
    """Прочитать сообщения роли по порядку; при consume=True — атомарно забрать через rename (исключает дубль)."""
    d = _bus_dir(root, role)
    if not d.is_dir():
        return []
    files = sorted(p for p in d.iterdir() if p.suffix == ".json" and not p.name.startswith("."))
    out: list[dict] = []
    for p in files:
        target = p
        if consume:
            claimed = d / f".claim-{os.getpid()}-{uuid.uuid4().hex[:6]}-{p.name}"
            try:
                _retry(lambda p=p, c=claimed: os.rename(p, c))
            except FileNotFoundError:
                continue  # уже забрал параллельный читатель (crew wait / Stop hook)
            except OSError:
                continue
            target = claimed
        try:
            data = json.loads(target.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            data = None
        if consume:
            try:
                _retry(lambda t=target: t.unlink(missing_ok=True))
            except OSError:
                pass
        if isinstance(data, dict) and isinstance(data.get("text"), str):
            out.append(data)
    return out


def wait_for_messages(root: Path, role: str, timeout: float | None = None, poll: float = 0.25) -> list[dict]:
    """Дождаться хотя бы одного сообщения для `role` (или timeout секунд), забрать и вернуть список."""
    deadline = None if timeout is None or timeout <= 0 else time.monotonic() + timeout
    while True:
        msgs = read_inbox(root, role, consume=True)
        if msgs:
            return msgs
        if deadline is not None and time.monotonic() >= deadline:
            return []
        step = poll if deadline is None else min(poll, max(0.01, deadline - time.monotonic()))
        time.sleep(step)


def format_messages(msgs: list[dict]) -> str:
    parts = []
    for m in msgs:
        hhmm = time.strftime("%H:%M:%S", time.localtime(m.get("ts") or time.time()))
        parts.append(f"[{hhmm}] from `{m.get('from', '?')}`:\n{m.get('text', '')}")
    return "\n---\n".join(parts)
