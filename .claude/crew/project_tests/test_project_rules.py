"""Тесты проектных правил .claude/crew/project_rules.py и зон ролей."""
import importlib.util
import sys
import tempfile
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
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_texture", {"action": "modify", "path": "Samples/PlatformNavigation2D/Art/Hero.png"}),
            ["Assets/Samples/PlatformNavigation2D/Art/Hero.png"],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_texture", {"action": "get_info", "path": "Samples/PlatformNavigation2D/Art/Hero.png"}),
            [],
        )
        self.assertEqual(
            self.rules.mcp_write_paths("mcp__unityEditorMCP__manage_material", {"action": "create", "material_path": "Assets/Samples/PlatformNavigation2D/Art/Glow.mat"}),
            ["Assets/Samples/PlatformNavigation2D/Art/Glow.mat"],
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

    def test_large_image_read_blocked_for_24mb_media_guard(self):
        with tempfile.TemporaryDirectory() as td:
            big_png = Path(td) / "raw_generated.png"
            big_png.write_bytes(b"\x89PNG" + b"\x00" * (400 * 1024))
            small_jpg = Path(td) / "preview.jpg"
            small_jpg.write_bytes(b"\xff\xd8" + b"\x00" * (80 * 1024))
            big_cs = Path(td) / "Large.cs"
            big_cs.write_bytes(b"/" * (500 * 1024))

            class FakeReadCtx:
                def __init__(self, tool, path):
                    self.tool = tool
                    self.args = {"Path": str(path)}
                    self.root = ROOT
                    self.cwd = Path(td)

            err = self.rules.check(FakeReadCtx("read_file", big_png))
            self.assertIsNotNone(err)
            self.assertIn("24 MiB", err)
            self.assertIn("art_preview.py", err)

            self.assertIsNone(self.rules.check(FakeReadCtx("read_file", small_jpg)))
            self.assertIsNone(self.rules.check(FakeReadCtx("read_file", big_cs)))

            for ext in (".mp4", ".mov", ".webm", ".avi", ".mkv", ".wav", ".mp3", ".ogg", ".flac"):
                tiny_media = Path(td) / f"clip{ext}"
                tiny_media.write_bytes(b"0123456789")
                m_err = self.rules.check(FakeReadCtx("read_file", tiny_media))
                self.assertIsNotNone(m_err, f"Expected block for {ext}")
                self.assertIn("ffprobe", m_err)
                self.assertIn("24 MiB", m_err)
                m_err_claude = self.rules.check(FakeReadCtx("Read", tiny_media))
                self.assertIsNotNone(m_err_claude, f"Expected Read block for {ext}")

    def test_art_vs_unity_and_media_zone_ownership(self):
        cfg = crewlib.load_config(ROOT)
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D/Assets/Samples/PlatformNavigation2D/Art/Hero.png", cfg, ROOT),
            "art",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art/Hero.png", cfg, ROOT),
            "art",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "docs/art/STYLE.md", cfg, ROOT),
            "art",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D/Assets/Samples/PlatformNavigation2D/Prefabs/Player.prefab", cfg, ROOT),
            "unity",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D/Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity", cfg, ROOT),
            "unity",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D/Assets/MediaProduction/Runtime/ShowcaseDirector.cs", cfg, ROOT),
            "unity",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "MediaProduction/src/cli.ts", cfg, ROOT),
            "media",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "docs/media/overview.gif", cfg, ROOT),
            "media",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "docs/media-pipeline/Decisions.md", cfg, ROOT),
            "architect",
        )
        self.assertEqual(
            crewlib.zone_owner(ROOT / "NavMesh2D_Automated_Media_Production_Plan.md", cfg, ROOT),
            "architect",
        )

    def test_rules_call_style_is_ctx(self):
        self.assertEqual(crewlib.rules_call_style(self.rules.check), "ctx")


if __name__ == "__main__":
    unittest.main()
