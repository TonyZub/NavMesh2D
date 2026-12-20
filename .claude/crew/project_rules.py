"""Проектные правила хука crew для Platform Navigation 2D (Unity MCP + 24 MiB inline media guard).

- Очистка консоли Unity (`read_console` с `action="clear"`) меняет состояние редактора — требует бронь `unity`.
- Вызовы `unityEditorMCP`, пишущие файлы (скрипты, ассеты, сцены, префабы, ScriptableObjects, текстуры/материалы),
  проверяются по зонам ролей.
- Защита от лимита 24 MiB inline media в `agy` (опыт MagicCards): `read_file` / `Read` блокируется для видео/аудио
  файлов любого размера (`.mp4`, `.mov`, `.webm`, `.avi`, `.mkv`, `.wav`, `.mp3`, `.ogg`, `.flac`) и для изображений
  тяжелее 350 КБ с подсказкой использовать `ffprobe` / уменьшенные JPEG-превью через `.claude/crew/tools/art_preview.py`.
"""
from pathlib import Path

_ASSET_WRITE_ACTIONS = {"import", "create", "modify", "delete", "duplicate", "move", "rename", "create_folder"}
_PREFAB_READ_ACTIONS = {"get_info", "get_hierarchy"}
_SCENE_WRITE_ACTIONS = {"create", "save"}
_SO_READ_ACTIONS = {"get", "read", "inspect"}
_GENERIC_READ_ACTIONS = {"get", "read", "inspect", "list", "info", "search", "get_info", "get_properties"}

IMAGE_READ_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga", ".tif", ".tiff", ".gif"}
MEDIA_BLOCKED_EXTS = {".mp4", ".mov", ".webm", ".avi", ".mkv", ".wav", ".mp3", ".ogg", ".flac"}
MAX_INLINE_IMAGE_BYTES = 350 * 1024  # 350 KB — protects against Antigravity 24 MiB session media budget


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


def _check_large_image_read(ctx) -> str | None:
    if ctx.tool not in ("read_file", "Read"):
        return None
    raw = ctx.args.get("Path") or ctx.args.get("file_path") or ctx.args.get("path")
    if not isinstance(raw, str) or not raw.strip():
        return None
    p = Path(raw.strip())
    if not p.is_absolute():
        base = getattr(ctx, "cwd", None) or getattr(ctx, "root", None) or Path(".")
        p = (Path(base) / p).resolve()
    suffix = p.suffix.casefold()
    if suffix in MEDIA_BLOCKED_EXTS:
        return (
            f"Чтение видео/аудио ({suffix}) через read_file запрещено независимо от размера: "
            f"в agy действует жёсткий лимит 24 MiB inline media на сессию (переполнение ломает даже /compact). "
            f"Проверяй метаданные и кадры через ffprobe, а для визуального просмотра извлекай уменьшенные "
            f"JPEG-кадры/контакт-листы (<= 350 КБ) через ffmpeg или python .claude/crew/tools/art_preview.py preview."
        )
    if suffix not in IMAGE_READ_EXTS:
        return None
    try:
        size = p.stat().st_size
    except OSError:
        return None
    if size <= MAX_INLINE_IMAGE_BYTES:
        return None
    size_kb = size / 1024.0
    limit_kb = MAX_INLINE_IMAGE_BYTES // 1024
    return (
        f"Изображение слишком большое для read_file ({size_kb:.0f} КБ > {limit_kb} КБ): "
        f"в agy действует жёсткий лимит 24 MiB inline media на сессию (переполнение ломает даже /compact). "
        f"Сделай уменьшенное JPEG-превью (<= 768 px, quality=75, ~70-120 КБ) командой: "
        f'python .claude/crew/tools/art_preview.py preview "{raw}" — и открой через read_file только превью.'
    )


def check(ctx):
    img_err = _check_large_image_read(ctx)
    if img_err:
        return img_err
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
    elif short == "manage_texture" and action not in _GENERIC_READ_ACTIONS:
        raws.append(args.get("path") or args.get("texture_path"))
    elif short == "manage_material" and action not in _GENERIC_READ_ACTIONS and action != "assign_material_to_renderer":
        raws.append(args.get("material_path") or args.get("path"))
    elif short == "manage_animation" and action not in _GENERIC_READ_ACTIONS:
        raws.append(args.get("clip_path") or args.get("controller_path") or args.get("path"))

    out = []
    for raw in raws:
        norm = _norm_unity_path(raw)
        if norm:
            out.append(norm)
    return out
