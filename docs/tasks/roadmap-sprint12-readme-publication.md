# Дорожная карта Спринта 12 — Публикация утверждённой медиа-витрины в `docs/media/` и `README.md`

Предыдущая веха: [Спринт 11 — Оффскрин-захват реальных инспекторов Unity 6 и карточки `editor.png` / `inspectors.png`](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint11-inspector-screenshots.md).

## Цель Спринта 12
После ручной проверки всех артефактов пользователем и загрузки 58-секундного `1080p` ролика на YouTube (`https://www.youtube.com/watch?v=K8b09WHN63s`):
1. Зафиксировать явное одобрение человека (`approve --run launch-001 --reviewer "TonyZub"`), обновить сниппет YouTube-ссылкой и опубликовать 9 медиафайлов (`6` GIF + `3` `1080p` PNG, `~14.5 MiB <= 20 MiB`) в `docs/media/`.
2. Органично встроить визуальную витрину (`overview.gif` + YouTube-ссылка, `profiles.gif`, `crawler.gif`, `traversal.gif`, `dynamic-door.gif`, `moving-platform.gif`, `editor.png`, `inspectors.png`, `benchmark.png`) в корневой `README.md` с проверкой всех ссылок.

---

## Очередь задач Спринта 12 (`#73–#74`) — 100% Завершено (`Done`)
- [x] **#73 `[media]`** (`Done`, `0f4d242`) — Обновить `buildReadmeMediaSnippet()` YouTube-ссылкой (`https://www.youtube.com/watch?v=K8b09WHN63s`), выполнить `approve` (`TonyZub`) и `publish-readme --apply` для 9 файлов в `docs/media/` (`14.47 MiB <= 20 MiB`).
- [x] **#74 `[architect]`** (`Done`, `fe32a1b`) — Встроить утверждённую медиа-витрину `docs/media/*` и YouTube-ссылку в `README.md`, актуализировать структуру репозитория и проверить все 33 локальные ссылки (`0` битых ссылок).