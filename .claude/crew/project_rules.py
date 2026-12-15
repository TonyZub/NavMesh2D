"""Проектные правила хука crew для Platform Navigation 2D (Unity MCP).

- Очистка консоли Unity (`read_console` с `action="clear"`) меняет состояние редактора — требует бронь `unity`.
- Вызовы `unityEditorMCP`, пишущие файлы (скрипты, ассеты, сцены, префабы, ScriptableObjects), проверяются по зонам ролей.
"""

_ASSET_WRITE_ACTIONS = {"import", "create", "modify", "delete", "duplicate", "move", "rename", "create_folder"}
_PREFAB_READ_ACTIONS = {"get_info", "get_hierarchy"}
_SCENE_WRITE_ACTIONS = {"create", "save"}
_SO_READ_ACTIONS = {"get", "read", "inspect"}


def _norm_unity_path(raw: str) -> str | None:
    if not isinstance(raw, str) or not raw.strip():
        return None
    p = raw.strip().replace("\\", "/").lstrip("/")
    if p.startswith(("Assets/", "Packages/", "ProjectSettings/")):
        return p
    if p in ("Assets", "Packages", "ProjectSettings"):
        return p
    # В unityEditorMCP относительные пути без префикса относятся к Assets/
    return f"Assets/{p}"


def check(ctx):
    if ctx.tool == "mcp__unityEditorMCP__read_console":
        action = str(ctx.args.get("action") or "").casefold()
        if action == "clear" or ctx.args.get("clear"):
            return ctx.acquire("unity")
    return None


def mcp_write_paths(tool: str, args: dict) -> list[str]:
    if not tool.startswith("mcp__unityEditorMCP__"):
        return []
    short = tool.split("__", 2)[2]
    action = str(args.get("action") or "").casefold()
    raws: list[str] = []

    if short in ("create_script", "delete_script", "apply_text_edits", "script_apply_edits"):
        raws.append(args.get("path"))
    elif short == "manage_script" and action != "read":
        raws.append(args.get("path"))
    elif short == "manage_asset" and action in _ASSET_WRITE_ACTIONS:
        raws.append(args.get("path"))
        raws.append(args.get("destination"))
    elif short == "manage_prefabs" and action not in _PREFAB_READ_ACTIONS:
        raws.append(args.get("prefab_path"))
    elif short == "manage_scene" and action in _SCENE_WRITE_ACTIONS:
        raws.append(args.get("path") or args.get("scene_path"))
    elif short == "manage_scriptable_object" and action not in _SO_READ_ACTIONS:
        raws.append(args.get("path") or args.get("asset_path"))

    out = []
    for raw in raws:
        norm = _norm_unity_path(raw)
        if norm:
            out.append(norm)
    return out
