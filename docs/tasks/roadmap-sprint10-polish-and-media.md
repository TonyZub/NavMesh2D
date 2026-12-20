# Дорожная карта Спринта 10 — Полишинг петли жука, перевозка юнитов подвижной платформой и обновление медиа `launch-001`

Предыдущая веха: [Спринт 9 — Automated Media Production Pipeline `P0 → P4`](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint9-media-p0.md).

## Цель Спринта 10 (по итогам просмотра `launch-001` пользователем)
1. **Точное совпадение нижней грани платформы жука (`Block_CrawlerCeilingLoop`) с артом:** устранить проход `NPC_WallCeilingCrawler` по воздуху под вырезом арки — либо точно повторить геометрию видимого спрайта полигональным коллайдером (если 360°-петля запекается непрерывно без клиппинга), либо собрать двусторонний отзеркаленный сверху и снизу каменный блок с точным совпадением `PolygonCollider2D` со всеми 4 гранями арта (`top`, `bottom`, `left`, `right`) и перезапечь `Showcase_BakeAsset.asset`.
2. **Перевозка стоящих и идущих юнитов на движущейся платформе (NPC + Игрок):**
   - В `NavigationAgent2D` (`Runtime/Unity/`): zero-GC привязка к опорному `DynamicIsland` (`_rideDynamicIslands = true`), переносящая агента вместе с движущейся/вращающейся платформой как во время ходьбы по палубе, так и в ожидании/остановке/`Unreachable` во время транзита между доками.
   - В `SampleMovingPlatform2D` + `SamplePlayerController2D`: кинематический `Rigidbody2D` с интерполяцией на платформе и учёт `platform.CurrentVelocity` у игрока в покое, беге и прыжке (без проскальзывания и без микродрожания) + синхронизация `Samples~`.
3. **Обновление всех затронутых видеоклипов, GIF и PNG релиза `launch-001`** (заодно с исправлением 3 мелких замечаний кадрирования из QA-отчёта `#67`) и регрессионные автотесты в `qa`.

---

## Очередь задач Спринта 10 (`#68–#70`) — 100% Завершено (`Done`)
- [x] **#68 `[unity]`** (`Done`, `1008e52`) — Исправить нижнюю геометрию/визуал `Block_CrawlerCeilingLoop` (11-вершинный фигурный `PolygonCollider2D` по своду арки + ребейк), реализовать перевозку NPC (`NavigationAgent2D`) и игрока (`SamplePlayerController2D` + `SampleMovingPlatform2D` + `SampleCharacterAnimator2D`) на движущейся платформе (+ зеркало `Samples~`), и переснять обновлённые `60 FPS 1080p` клипы и диагностические PNG в `NavMesh2D/Recordings/launch-001/`.
- [x] **#69 `[media]`** (`Done`, `868248c`) — Пересобрать `MediaProduction/output/launch-001/` (`NavMesh2D_LinkedIn_EN_Silent.mp4`, `captions.en.srt`, все 13 GIF/PNG с удлинённым `dynamic-door.gif` `5.4 с` и поездкой верхом в `moving-platform.gif` / `dynamic-platform.png`) из обновлённых захватов `#68`.
- [x] **#70 `[qa]`** (`Done`, `8a2816c`) — Автотесты совпадения нижней грани `Block_CrawlerCeilingLoop` с артом и перевозки игрока и NPC на движущейся платформе (`142/142` Unity 6 + `20/20` Vitest зелёные) + финальный технический и визуальный QA обновлённого релиза `launch-001` (`0 blocker / 0 major / 0 minor`, `humanApproval: pending`).
