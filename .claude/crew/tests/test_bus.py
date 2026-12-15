"""Тесты шины сообщений между ролями (lib/bus.py) и stdio MCP-сервера (bin/crew-mcp)."""
import json
import os
import subprocess
import sys
import threading
import time
import unittest

from _util import CREW_DIR, drop_root, make_root

import bus

MCP = CREW_DIR / "bin/crew-mcp"


class BusTest(unittest.TestCase):
    def setUp(self):
        self.root = make_root()

    def tearDown(self):
        drop_root(self.root)

    def test_send_peek_and_consume_in_order(self):
        self.assertEqual(bus.unread_count(self.root, "backend"), 0)
        m1 = bus.send(self.root, "manager", "backend", "[TASK] #1 first")
        m2 = bus.send(self.root, "frontend", "backend", "[ASK] second")
        self.assertEqual(bus.unread_count(self.root, "backend"), 2)

        peeked = bus.read_inbox(self.root, "backend", consume=False)
        self.assertEqual([m["text"] for m in peeked], ["[TASK] #1 first", "[ASK] second"])
        self.assertEqual([m["from"] for m in peeked], ["manager", "frontend"])
        self.assertEqual(bus.unread_count(self.root, "backend"), 2)

        popped = bus.read_inbox(self.root, "backend", consume=True)
        self.assertEqual([m["id"] for m in popped], [m1["id"], m2["id"]])
        self.assertEqual(bus.unread_count(self.root, "backend"), 0)
        self.assertEqual(bus.read_inbox(self.root, "backend"), [])

    def test_wait_wakes_when_message_arrives(self):
        def delayed():
            time.sleep(0.15)
            bus.send(self.root, "manager", "backend", "[TASK] wake up")

        t = threading.Thread(target=delayed)
        t.start()
        msgs = bus.wait_for_messages(self.root, "backend", timeout=3.0, poll=0.05)
        t.join()
        self.assertEqual(len(msgs), 1)
        self.assertEqual(msgs[0]["text"], "[TASK] wake up")
        self.assertEqual(bus.unread_count(self.root, "backend"), 0)

    def test_wait_timeout_returns_empty(self):
        self.assertEqual(bus.wait_for_messages(self.root, "backend", timeout=0.1, poll=0.03), [])

    def test_concurrent_consumers_never_duplicate_message(self):
        for i in range(10):
            bus.send(self.root, "manager", "backend", f"msg-{i}")
        got = [[], []]

        def worker(idx):
            while True:
                batch = bus.read_inbox(self.root, "backend", consume=True)
                if not batch:
                    break
                got[idx].extend(m["text"] for m in batch)

        t1 = threading.Thread(target=worker, args=(0,))
        t2 = threading.Thread(target=worker, args=(1,))
        t1.start()
        t2.start()
        t1.join()
        t2.join()
        combined = got[0] + got[1]
        self.assertEqual(len(combined), 10)
        self.assertEqual(set(combined), {f"msg-{i}" for i in range(10)})

    def test_mcp_server_list_send_read(self):
        env = dict(os.environ, CREW_ROOT=str(self.root), CREW_ROLE="manager")
        requests = [
            {"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2024-11-05"}},
            {"jsonrpc": "2.0", "method": "notifications/initialized"},
            {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
            {"jsonrpc": "2.0", "id": 3, "method": "tools/call",
             "params": {"name": "list_roles", "arguments": {}}},
            {"jsonrpc": "2.0", "id": 4, "method": "tools/call",
             "params": {"name": "send_message", "arguments": {"to": "backend", "message": "[TASK] #5 hi"}}},
            {"jsonrpc": "2.0", "id": 5, "method": "tools/call",
             "params": {"name": "send_message", "arguments": {"to": "ghost", "message": "oops"}}},
        ]
        r = subprocess.run(
            [sys.executable, str(MCP)],
            input="\n".join(json.dumps(x) for x in requests) + "\n",
            env=env, capture_output=True, text=True, timeout=15,
        )
        self.assertEqual(r.returncode, 0, r.stderr)
        resps = {obj["id"]: obj for obj in (json.loads(line) for line in r.stdout.splitlines() if line.strip())}
        tools = {t["name"] for t in resps[2]["result"]["tools"]}
        self.assertEqual(tools, {"list_roles", "send_message", "read_inbox"})
        self.assertIn("backend", resps[3]["result"]["content"][0]["text"])
        self.assertFalse(resps[4]["result"].get("isError"))
        self.assertTrue(resps[5]["result"].get("isError"))

        # backend читает через MCP
        env_b = dict(os.environ, CREW_ROOT=str(self.root), CREW_ROLE="backend")
        r2 = subprocess.run(
            [sys.executable, str(MCP)],
            input=json.dumps({"jsonrpc": "2.0", "id": 1, "method": "tools/call",
                              "params": {"name": "read_inbox", "arguments": {}}}) + "\n",
            env=env_b, capture_output=True, text=True, timeout=15,
        )
        self.assertEqual(r2.returncode, 0, r2.stderr)
        text = json.loads(r2.stdout.strip())["result"]["content"][0]["text"]
        self.assertIn("[TASK] #5 hi", text)
        self.assertIn("manager", text)
        self.assertEqual(bus.unread_count(self.root, "backend"), 0)


if __name__ == "__main__":
    unittest.main()
