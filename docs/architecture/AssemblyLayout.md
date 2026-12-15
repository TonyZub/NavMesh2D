# Assembly Layout & Samples Isolation — Platform Navigation 2D

**Статус:** Утверждённый архитектурный контракт (M0 / Спринт 1)  
**Пакет UPM:** `com.platformnavigation2d` (`NavMesh2D/Packages/com.platformnavigation2d/`)  
**Корневой namespace библиотеки:** `PlatformNavigation2D`  
**Базовая версия Unity:** `6000.3.10f1` (`"unity": "6000.3"` в `package.json`)  
**Связанные документы:** [CodingStandards.md](CodingStandards.md), [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md), [ADR-001](../adr/ADR-001-coordinate-spaces.md)

---

## 1. Общие принципы и пакет UPM

1. **Embedded UPM Package:** пакет размещён в `NavMesh2D/Packages/com.platformnavigation2d/` и автоматически подхватывается Unity Package Manager без дополнительной записи в `"dependencies"` файла `NavMesh2D/Packages/manifest.json`.
   - Для внешних проектов, подключающих пакет по Git URL или локальному пути (`file:`), запуск пакетных тестов в Test Runner включается добавлением `"testables": ["com.platformnavigation2d"]` в `Packages/manifest.json` проекта-потребителя.
2. **Нулевые сторонние runtime-зависимости:** в `package.json` объявлен только встроенный модуль Unity `"com.unity.modules.physics2d": "1.0.0"`. Пакеты `Unity.Mathematics`, `Unity.Collections`, `Unity.Burst` и любые сторонние библиотеки запрещены до отдельного ADR, подкреплённого замерами профилировщика.
3. **Строго ациклический граф зависимостей (DAG):** каждая сборка имеет чёткую зону ответственности и единственную роль-владельца.

---

## 2. Граф зависимостей сборок

```text
                    ┌──────────────────────────────┐
                    │  PlatformNavigation2D.Core   │
                    │  (pure math, geometry, graph,│
                    │   search, serialization)     │
                    └──────────────▲───────────────┘
                                   │
           ┌───────────────────────┼───────────────────────┐
           │                       │                       │
┌──────────┴──────────┐            │                       │
│ PlatformNavigation2D│            │                       │
│       .Unity        │            │                       │
│ (Components, SO,    │◄───────────┼───────────┐           │
│  Collider2D Bridge) │            │           │           │
└────▲───────────▲────┘            │           │           │
     │           │                 │           │           │
     │     ┌─────┴─────────────────┴─────┐     │           │
     │     │ PlatformNavigation2D.Editor │     │           │
     │     │  (Editor only: Gizmos, UI,  │     │           │
     │     │   Inspectors, Validation)   │     │           │
     │     └──────────────▲──────────────┘     │           │
     │                    │                    │           │
     │     ┌──────────────┴──────────────┐     │           │
     │     │  PlatformNavigation2D.Tests │     │           │
     │     │          .EditMode          │     │           │
     │     │  (Editor + UNITY_INCLUDE_   │     │           │
     │     │   TESTS; Core+Unity+Editor) │     │           │
     │     └─────────────────────────────┘     │           │
     │                                         │           │
┌────┴─────────────────────────┐  ┌────────────┴───────────┴──────────┐
│ PlatformNavigation2D.Tests   │  │   PlatformNavigation2D.Samples    │
│          .PlayMode           │  │ (Isolated Interactive Showcase:   │
│  (UNITY_INCLUDE_TESTS;       │  │  Player, 4 NPC archetypes, demo   │
│   Core + Unity)              │  │  AI, HUD; public API ONLY)        │
└──────────────────────────────┘  └───────────────────────────────────┘
```

**Ключевые запреты графа:**
- `Core` ни от одной другой сборки пакета не зависит.
- `Unity` не зависит от `Editor` и `Samples`.
- `Editor` компилируется строго с `includePlatforms: ["Editor"]` и не попадает в player builds.
- Ни одна библиотечная или тестовая сборка (`Core`, `Unity`, `Editor`, `Tests.*`) **никогда** не ссылается на `PlatformNavigation2D.Samples`.

---

## 3. Сводная таблица `.asmdef`

| Assembly (`name`) | Путь к `.asmdef` | `rootNamespace` | `includePlatforms` | `references` | `autoReferenced` | Владелец |
|---|---|---|---|---|---|---|
| `PlatformNavigation2D.Core` | `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Core/PlatformNavigation2D.Core.asmdef` | `PlatformNavigation2D.Core` | `[]` | `[]` | `true` | `core` |
| `PlatformNavigation2D.Unity` | `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/PlatformNavigation2D.Unity.asmdef` | `PlatformNavigation2D.Unity` | `[]` | `["PlatformNavigation2D.Core"]` | `true` | `unity` |
| `PlatformNavigation2D.Editor` | `NavMesh2D/Packages/com.platformnavigation2d/Editor/PlatformNavigation2D.Editor.asmdef` | `PlatformNavigation2D.Editor` | `["Editor"]` | `["PlatformNavigation2D.Core", "PlatformNavigation2D.Unity"]` | `true` | `editor` |
| `PlatformNavigation2D.Tests.EditMode` | `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/PlatformNavigation2D.Tests.EditMode.asmdef` | `PlatformNavigation2D.Tests.EditMode` | `["Editor"]` | `["UnityEngine.TestRunner", "UnityEditor.TestRunner", "PlatformNavigation2D.Core", "PlatformNavigation2D.Unity", "PlatformNavigation2D.Editor"]` | `false` (`UNITY_INCLUDE_TESTS`) | `qa` |
| `PlatformNavigation2D.Tests.PlayMode` | `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/PlatformNavigation2D.Tests.PlayMode.asmdef` | `PlatformNavigation2D.Tests.PlayMode` | `[]` | `["UnityEngine.TestRunner", "UnityEditor.TestRunner", "PlatformNavigation2D.Core", "PlatformNavigation2D.Unity"]` | `false` (`UNITY_INCLUDE_TESTS`) | `qa` |
| `PlatformNavigation2D.Samples` | `NavMesh2D/Assets/Samples/PlatformNavigation2D/PlatformNavigation2D.Samples.asmdef` *(экспорт в `Samples~/InteractiveShowcase/`)* | `PlatformNavigation2D.Samples` | `[]` | `["PlatformNavigation2D.Core", "PlatformNavigation2D.Unity"]` *(+ опционально `Unity.InputSystem` при реализации ввода в #13)* | `true` | `unity` |

> **Примечание о Performance Tests (`Tests/Performance/`):** на этапе M0–M1 базовые бенчмарки размещаются в `Benchmarks/` и/или EditMode-сценариях замера без подключения дополнительных пакетов. Выделение отдельной `PlatformNavigation2D.Tests.Performance.asmdef` и подключение `com.unity.test-framework.performance` допускается только после отдельного ADR.

---

## 4. Точные спецификации `.asmdef` для ролей

### 4.1. `PlatformNavigation2D.Core` (роль `core`)
Файл: `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Core/PlatformNavigation2D.Core.asmdef`

```json
{
    "name": "PlatformNavigation2D.Core",
    "rootNamespace": "PlatformNavigation2D.Core",
    "references": [],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

**Подпапки и пространства имён `Core`:**
- `Runtime/Core/Geometry/` → `PlatformNavigation2D.Core.Geometry`
- `Runtime/Core/Graph/` → `PlatformNavigation2D.Core.Graph`
- `Runtime/Core/Search/` → `PlatformNavigation2D.Core.Search`
- `Runtime/Core/Profiles/` → `PlatformNavigation2D.Core.Profiles`
- `Runtime/Core/Traversal/` → `PlatformNavigation2D.Core.Traversal`
- `Runtime/Core/Serialization/` → `PlatformNavigation2D.Core.Serialization`

**Контракт `noEngineReferences: false` в `Core`:**
Флаг `noEngineReferences` оставлен `false` намеренно, чтобы не плодить дублирующие математические структуры и лишние конвертации на границе API. При этом действует строгий архитектурный инвариант (проверяемый ревью и тестами `qa`):
- **Разрешено из `UnityEngine`:** только чистые value-типы математики/геометрии (`Vector2`, `Vector2Int`, `Vector3` для матричного преобразования, `Rect`, `Bounds`, `Matrix4x4`, `Mathf`, `Quaternion`) и безопасные атрибуты сериализации (`[SerializeField]` при необходимости).
- **Строго запрещено в `Core`:** любые наследники `UnityEngine.Object` (`MonoBehaviour`, `ScriptableObject`, `GameObject`, `Component`, `Transform`, `Collider2D`, `BoxCollider2D`, `PolygonCollider2D`, `EdgeCollider2D`, `CompositeCollider2D`, `PlatformEffector2D`, `Rigidbody2D`), статические сервисы движка (`Physics2D`, `SceneManager`, `Time`, `Gizmos`, `Debug.Draw*`), `LayerMask` (использовать чистый `int` битовой маски) и всё пространство `UnityEditor`.

**`InternalsVisibleTo` (если требуется для тестирования внутренних деталей):**
Допускается в `Runtime/Core/AssemblyInfo.cs` открывать `internal` только для `PlatformNavigation2D.Tests.EditMode`, `PlatformNavigation2D.Tests.PlayMode`, а при необходимости внутренних диагностических хуков — для `PlatformNavigation2D.Unity` и `PlatformNavigation2D.Editor`. Открывать `InternalsVisibleTo` для `PlatformNavigation2D.Samples` **запрещено**.

---

### 4.2. `PlatformNavigation2D.Unity` (роль `unity`)
Файл: `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/PlatformNavigation2D.Unity.asmdef`

```json
{
    "name": "PlatformNavigation2D.Unity",
    "rootNamespace": "PlatformNavigation2D.Unity",
    "references": [
        "PlatformNavigation2D.Core"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

**Подпапки и пространства имён `Unity`:**
- `Runtime/Unity/Components/` → `PlatformNavigation2D.Unity.Components` (`NavigationSurface2D`, `NavigationAgent2D`, `NavigationLink2D`, `NavigationModifier2D`, `NavigationObstacle2D`)
- `Runtime/Unity/Adapters/` → `PlatformNavigation2D.Unity.Adapters` (`Collider2DSourceAdapter`, интерфейсы/адаптеры движения)
- `Runtime/Unity/World/` → `PlatformNavigation2D.Unity.World` (`NavigationWorld2D`, `ScriptableObject`-конфигурации и `NavigationBakeAsset2D`)

---

### 4.3. `PlatformNavigation2D.Editor` (роль `editor`)
Файл: `NavMesh2D/Packages/com.platformnavigation2d/Editor/PlatformNavigation2D.Editor.asmdef`

```json
{
    "name": "PlatformNavigation2D.Editor",
    "rootNamespace": "PlatformNavigation2D.Editor",
    "references": [
        "PlatformNavigation2D.Core",
        "PlatformNavigation2D.Unity"
    ],
    "includePlatforms": [
        "Editor"
    ],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

**Подпапки и пространства имён `Editor`:**
- `Editor/Debug/` → `PlatformNavigation2D.Editor.Debug` (Scene Gizmos, `Handles`-визуализация, фильтры шума)
- `Editor/Inspectors/` → `PlatformNavigation2D.Editor.Inspectors`
- `Editor/Windows/` → `PlatformNavigation2D.Editor.Windows`
- `Editor/Baking/` → `PlatformNavigation2D.Editor.Baking`

---

### 4.4. `PlatformNavigation2D.Tests.EditMode` (роль `qa`)
Файл: `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/PlatformNavigation2D.Tests.EditMode.asmdef`

```json
{
    "name": "PlatformNavigation2D.Tests.EditMode",
    "rootNamespace": "PlatformNavigation2D.Tests.EditMode",
    "references": [
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner",
        "PlatformNavigation2D.Core",
        "PlatformNavigation2D.Unity",
        "PlatformNavigation2D.Editor"
    ],
    "includePlatforms": [
        "Editor"
    ],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "nunit.framework.dll"
    ],
    "autoReferenced": false,
    "defineConstraints": [
        "UNITY_INCLUDE_TESTS"
    ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

---

### 4.5. `PlatformNavigation2D.Tests.PlayMode` (роль `qa`)
Файл: `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/PlatformNavigation2D.Tests.PlayMode.asmdef`

```json
{
    "name": "PlatformNavigation2D.Tests.PlayMode",
    "rootNamespace": "PlatformNavigation2D.Tests.PlayMode",
    "references": [
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner",
        "PlatformNavigation2D.Core",
        "PlatformNavigation2D.Unity"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "nunit.framework.dll"
    ],
    "autoReferenced": false,
    "defineConstraints": [
        "UNITY_INCLUDE_TESTS"
    ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

---

## 5. Изоляция блока Example / Interactive Showcase (`PlatformNavigation2D.Samples`)

### 5.1. Зачем нужна отдельная рабочая папка + экспорт в `Samples~/`
В Unity UPM каталоги с суффиксом `~` (`Packages/com.platformnavigation2d/Samples~/`) **игнорируются AssetDatabase и компилятором C#** внутри проекта разработки: они предназначены исключительно для импорта в `Assets/Samples/...` у конечного потребителя через Package Manager.

Поэтому для **Interactive Showcase** (управляемый игрок + 4 архетипа NPC + лёгкий демо-AI + HUD) принята двухступенчатая схема:
1. **Рабочая компилируемая копия в проекте разработки:** `NavMesh2D/Assets/Samples/PlatformNavigation2D/` (активна в Unity Editor, проверяется компиляцией и PlayMode).
2. **Упаковка в UPM-пакет (начиная с M3 / перед релизом M5):** содержимое синхронизируется в `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` и регистрируется в секции `"samples"` файла `package.json`:
   ```json
   "samples": [
     {
       "displayName": "Interactive Showcase",
       "description": "Playable 2D platformer demo featuring a player controller and four distinct navigation NPC archetypes (Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler).",
       "path": "Samples~/InteractiveShowcase"
     }
   ]
   ```
   > **Важно:** секция `"samples"` добавляется в `package.json` только после фактического создания `Samples~/InteractiveShowcase/`, чтобы Unity Package Manager не выдавал предупреждение о несуществующем пути на этапе M0–M2.

### 5.2. Спецификация `PlatformNavigation2D.Samples.asmdef` (роль `unity`)
Файл: `NavMesh2D/Assets/Samples/PlatformNavigation2D/PlatformNavigation2D.Samples.asmdef`

```json
{
    "name": "PlatformNavigation2D.Samples",
    "rootNamespace": "PlatformNavigation2D.Samples",
    "references": [
        "PlatformNavigation2D.Core",
        "PlatformNavigation2D.Unity"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

> При реализации управления игроком (задача #13) в `references` сборки **`PlatformNavigation2D.Samples.asmdef` и только в неё** допускается добавить `"Unity.InputSystem"`, так как `com.unity.inputsystem` уже установлен в рабочем проекте. Библиотечные сборки (`Core`, `Unity`, `Editor`) от `Unity.InputSystem` зависеть не должны.

### 5.3. Структура и пространства имён Showcase
- `Assets/Samples/PlatformNavigation2D/Scripts/Player/` → `PlatformNavigation2D.Samples.Player` (`SamplePlayerController2D`)
- `Assets/Samples/PlatformNavigation2D/Scripts/AI/` → `PlatformNavigation2D.Samples.AI` (лёгкий демо-AI для 4 архетипов NPC: Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler)
- `Assets/Samples/PlatformNavigation2D/Scripts/Adapters/` → `PlatformNavigation2D.Samples.Adapters` (примеры контроллеров движения, включая компенсацию гравитации для Wall/Ceiling Crawler)
- `Assets/Samples/PlatformNavigation2D/Scripts/UI/` → `PlatformNavigation2D.Samples.UI` (HUD-переключатели визуализации путей и состояний traversal)
- `Assets/Samples/PlatformNavigation2D/Scenes/` — интерактивная демо-сцена Showcase
- `Assets/Samples/PlatformNavigation2D/Prefabs/` — префабы игрока и NPC

### 5.4. Правила изоляции Library vs Samples
1. **Односторонняя зависимость:** только `PlatformNavigation2D.Samples` → `PlatformNavigation2D.Unity` / `PlatformNavigation2D.Core`.
2. **Никакого `InternalsVisibleTo`:** Showcase обращается к библиотеке строго через публичный API, выступая эталонным потребителем пакета.
3. **Никакого геймплейного/AI-кода в библиотеке:** контроллер игрока, логика преследования/патрулирования и физика прилипания к стенам/потолку (`Rigidbody2D` gravity override) живут исключительно в `PlatformNavigation2D.Samples` (а полноценный reusable NPC AI остаётся отдельной вехой M6).
4. **Эталонные сцены Спринта 1 (`Golden Scenes`)** располагаются отдельно от Showcase — в `NavMesh2D/Assets/Scenes/Golden/` (это регрессионные тестовые сцены для `NavigationSurface2D` и QA, не часть публичного UPM-примера).
