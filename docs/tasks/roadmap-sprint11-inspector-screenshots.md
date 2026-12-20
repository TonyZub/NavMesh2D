# Дорожная карта Спринта 11 — Оффскрин-захват реальных инспекторов Unity 6 и карточки `editor.png` / `inspectors.png` для `README.md` (Вариант А)

Предыдущая веха: [Спринт 10 — Полишинг петли жука, перевозка юнитов подвижной платформой и обновление медиа `launch-001`](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint10-polish-and-media.md).

## Цель Спринта 11
Добавить в комплект медиа-витрины для `README.md` реальные интерфейсы настройки пакета в Unity 6 (без вставки мелкого UI в 58-секундный ролик для LinkedIn):
1. **Оффскрин-захват реальных инспекторов и окна `Navigation 2D` в Unity 6 (`GUIView.GrabPixels` в `RenderTexture`, 100% без `ReadScreenPixel` рабочего стола ОС):**
   - `window-navigation2d.png` (`Window → AI → Navigation 2D`, вкладка `Surfaces & Baking`)
   - `inspector-surface.png` (`NavigationSurface2DEditor`: статус `Up to date`, `Bake / Clear / Validate`, 4 варианта графа)
   - `inspector-agent-type.png` (`NavigationAgentType2D`: `Agent_WallCeilingCrawler` с `FullSurfaceWrap`)
   - `inspector-agent.png` (`NavigationAgent2DEditor`: профиль, адаптер, репас, `Ride Dynamic Islands`)
   - `inspector-link.png` (`NavigationLink2DEditor`: `Traversal Kind: Jump`, `Bidirectional`, якоря)
2. **Две `1920×1080` витринные карточки в Remotion (`Still`):**
   - **Обновлённый `readme/editor.png` (`EditorWorkflowStill`)** — запечённая сцена с цветным графом слева + реальные панели окна `Navigation 2D` и `NavigationSurface2D` Inspector справа;
   - **Новый `readme/inspectors.png` (`InspectorShowcaseStill`)** — 3-колоночная карточка настроек `NavigationAgentType2D`, `NavigationAgent2D` и `NavigationLink2D` в крупном читаемом масштабе + обновление `README_media_snippet.md` в пределах бюджета `<= 20 MiB`.

---

## Очередь задач Спринта 11 (`#71–#72`) — 100% Завершено (`Done`)
- [x] **#71 `[unity]`** (`Done`, `6f063e0`) — Отрендерить 5 реальных IMGUI-инспекторов и окно `Navigation 2D` из `InteractiveShowcase.unity` оффскрин через `GUIView.GrabPixels` в `NavMesh2D/Recordings/launch-001/inspectors/` + unit-тест в `MediaCaptureSpecsTests.cs` (`143/143` тестов Unity 6 зелёные).
- [x] **#72 `[media]`** (`Done`, `d776243`) — Инжектить `inspectors/*.png`, собрать `1920×1080` Remotion `Still`-композиции `editor.png` и `inspectors.png`, обновить `README_media_snippet.md`, `qa` и `publish-readme --dry-run` (`14` файлов `18.06 MiB <= 20 MiB`, `22/22` Vitest зелёные).