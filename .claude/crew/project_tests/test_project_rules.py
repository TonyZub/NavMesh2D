"""Тесты проектных правил .claude/crew/project_rules.py."""
import importlib.util
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / ".claude/crew/lib"))

import crewlib  # noqa: E402


def _load_rules():
    spec = importlib.util.spec_from_file_location("test_project_rules_mod", ROOT / ".claude/crew/project_rules.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


class ProjectRulesTest(unittest.TestCase):
    def setUp(self):
        self.rules = _load_rules()

    def test_mcp_write_paths_script_and_assets(self):
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__create_script", {"path": "Packages/com.platformnavigation2d/Runtime/Core/Span.cs"}),
            ["Packages/com.platformnavigation2d/Runtime/Core/Span.cs"],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_asset", {"action": "create", "path": "Materials/Test.mat"}),
            ["Assets/Materials/Test.mat"],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_asset", {"action": "search", "path": "Assets"}),
            [],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_script", {"action": "read", "path": "Assets/A.cs"}),
            [],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_prefabs", {"action": "get_info", "prefab_path": "Assets/P.prefab"}),
            [],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_prefabs", {"action": "modify_contents", "prefab_path": "Assets/P.prefab"}),
            ["Assets/P.prefab"],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_scene", {"action": "save", "path": "Assets/Scenes/Golden.unity"}),
            ["Assets/Scenes/Golden.unity"],
        )

    def test_read_console_clear_acquires_unity_lock(self):
        calls = []

        class FakeCtx:
            tool = "mcp__unityEditorMCP__read_console"
            args = {"action": "clear"}

            def acquire(self, *editors):
                calls.append(editors)
                return None

        self.assertIsNone(self.rules.check(FakeCtx()))
        self.assertEqual(calls, [("unity",)])

    def test_read_console_get_does_not_acquire_lock(self):
        calls = []

        class FakeCtx:
            tool = "mcp__unityEditorMCP__read_console"
            args = {"action": "get"}

            def acquire(self, *editors):
                calls.append(editors)
                return "busy"

        self.assertIsNone(self.rules.check(FakeCtx()))
        self.assertEqual(calls, [])

    def test_rules_call_style_is_ctx(self):
        self.assertEqual(crewlib.rules_call_style(self.rules.check), "ctx")


if __name__ == "__main__":
    unittest.main()
