# C# Coding & Documentation Standards — Platform Navigation 2D

**Статус:** Обязательный стандарт для всех C#-исходников репозитория  
**Применяется к:** `Runtime/Core`, `Runtime/Unity`, `Editor`, `Tests`, `Benchmarks`, `Samples~` и демонстрационным скриптам в `NavMesh2D/Assets/`  
**Связанные документы:** [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md) (разд. 3, 4, 16), [AssemblyLayout.md](AssemblyLayout.md)

---

## 1. Цель и базовые принципы

Репозиторий `Platform Navigation 2D` — публичный production-oriented UPM-пакет для Unity 6 (`6000.3.x`) и инженерное портфолио. Код должен быть:

1. **Человекочитаемым с первого прохода** — ясные имена, предсказуемая структура файла, минимальная когнитивная нагрузка.
2. **Декомпозированным** — сложные алгоритмы, геометрия и orchestration разбиваются на небольшие именованные методы с одной ответственностью.
3. **Чистым в Unity Lifecycle** — `Update`/`FixedUpdate`/`LateUpdate` не содержат «сырой» бизнес-, физической или алгоритмической логики и не создают GC-аллокаций в steady-state.
4. **Самодокументированным на границах API** — публичные контракты покрыты XML-документацией (`/// <summary>`), а тело кода комментируется только там, где неочевиден инвариант или крайний случай.
5. **Строго разделённым по слоям** — чистое алгоритмическое ядро (`Core`) изолировано от `MonoBehaviour`/`Collider2D`/`UnityEditor`, а библиотека — от примеров (`Samples`).

**Язык кода и комментариев:** весь C#-код, идентификаторы, шапки файлов, XML-документация и комментарии в коде пишутся на **английском языке** (стандарт публичных UPM-пакетов, корректное отображение в IDE/IntelliSense и DocFX). Проектная документация в `docs/` ведётся на языке проекта.

---

## 2. Единая шапка файла (File Header)

Каждый `.cs`-файл в репозитории начинается с единого лаконичного заголовка из 3 строк (без рамок, дат редактирования, авторских баннеров и истории изменений — для этого есть `git log`):

```csharp
// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: <one concise sentence describing this file's responsibility>.
```

Для демонстрационного кода в `Samples` допускается уточнение блока в строке `Package`:

```csharp
// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Sample player platformer controller for the interactive navigation showcase.
```

### Хорошо / Плохо

```csharp
// GOOD
// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Normalizes raw 2D contours into deterministic outward-oriented spans.

using System;
```

```csharp
// BAD — громоздкий бойлерплейт, устаревающие даты, отсутствие сути
// ============================================================================
// File: ContourNormalizer.cs
// Author: Developer
// Created: 2026-12-16
// Last Modified: 2026-12-16
// History: Initial version
// ============================================================================
```

---

## 3. Стиль Unity C#, именование и структура файла

### 3.1. Форматирование и организация файлов
- **Отступы:** 4 пробела (табы запрещены).
- **Скобки:** стиль Allman (открывающая `{` на новой строке). Всегда использовать фигурные скобки для многострочных ветвей; для однострочного guard clause допускается блок со скобками или одна строка с переносом, но без смешивания стилей внутри метода.
- **Кодировка и переводы строк:** UTF-8 без BOM, окончания строк `LF`.
- **Длина строки:** целевая до 100 символов, жёсткий предел — 120 символов.
- **Один файл — один основной тип:** имя файла точно совпадает с именем типа (`DirectedSurfaceSpan.cs` → `DirectedSurfaceSpan`). Не складывать несколько несвязанных классов/структур в один файл.
- **Пространство имён и версия C#:** соответствует структуре папок относительно `rootNamespace` сборки (см. [AssemblyLayout.md](AssemblyLayout.md)). Использовать **классический блочный `namespace`** (`namespace PlatformNavigation2D.Core.Geometry { ... }` в стиле Allman). Unity `6000.3.10f1` компилирует сборки с `-langversion:9.0`, поэтому синтаксис C# 10+ (в частности, file-scoped `namespace Foo;` → `CS8773`, `global using`, `record struct`, `required`) **запрещён**.
- **Перегрузки коллекций в C# 9.0 (`ReadOnlySpan<T>` vs `IReadOnlyList<T>`):** запрещено объявлять в публичном API пару одноимённых перегрузок одинаковой арности `(ReadOnlySpan<T>, ...)` и `(IReadOnlyList<T>, ...)` без явного разрешения, так как передача массива `T[]` вызывает `CS0121` (см. [ADR-004](../adr/ADR-004-static-bake-and-extended-colliders.md)). Для новых API основной zero-GC метод принимает `ReadOnlySpan<T>`, а вариант для списков либо принимает конкретный `List<T>`, либо получает явный суффикс (`...FromList` / `...FromLists`).
- **Явные модификаторы доступа:** всегда указывать `public`, `internal`, `protected` или `private` явно для типов и всех их членов.
- **Использование `var`:** только когда тип однозначно виден в правой части (`var spans = new List<DirectedSurfaceSpan>(capacity);`). Для числовых типов, результатов методов и неочевидных выражений писать тип явно.
- **Директивы `using`:** в начале файла вне `namespace`, отсортированы группами (`System.*`, `UnityEngine.*` / `UnityEditor.*`, `PlatformNavigation2D.*`), без неиспользуемых импортов.

### 3.2. Конвенции именования

| Элемент | Конвенция | Пример |
|---|---|---|
| `namespace`, `class`, `struct`, `enum`, `delegate` | `PascalCase` | `ContourNormalizer`, `SurfaceOrientation` |
| `interface` | `IPascalCase` | `IMovementAdapter2D`, `IJumpReachabilityProvider` |
| Обобщённый параметр типа | `T` или `T<Role>` | `TNode`, `TContext` |
| `public`/`internal`/`protected` методы, свойства, события | `PascalCase` | `TryGetPath`, `OutwardNormal`, `PathCalculated` |
| `const` и `static readonly` | `PascalCase` | `DefaultMergeEpsilon`, `MaxSlopeDegrees` |
| `private` и `[SerializeField] private` поля экземпляра | `_camelCase` | `_agentProfile`, `_repathIntervalSeconds` |
| Локальные переменные и параметры методов | `camelCase` | `outwardNormal`, `worldMatrix`, `spanIndex` |
| Булевы члены и параметры | префикс `Is`/`Has`/`Can`/`Should`/`Allow`/`Use` | `IsHole`, `CanClimbWalls`, `AllowPartialPath` |
| Публичные Unity-компоненты и `ScriptableObject` | суффикс `2D` | `NavigationSurface2D`, `NavigationAgent2D` |

**Запрещено:**
- Нечитаемые сокращения (`mgr`, `calc`, `val`, `obj`, `tmp`, `dir2`, `cnt`). Допускаются только общепринятые математические/индексные имена в узком локальном контексте (`i`, `j`, `a`, `b`, `t`, `x`, `y`, `id`, `min`, `max`, `aabb`, `csr`).
- Венгерская нотация и устаревшие префиксы (`m_field`, `s_field`, `bIsReady`, `fSpeed`).
- Магические числа без именованной константы с единицами измерения (`0.0001f` → `MinEdgeLengthSquared`, `20f` → `DefaultMaxGroundSlopeDegrees`).

### 3.3. Порядок членов внутри типа

Внутри `class` или `struct` члены располагаются в фиксированном порядке:
1. Константы (`const`) и `static readonly` поля
2. Сериализуемые поля (`[SerializeField] private ...`) — только в Unity-типах
3. Приватные поля состояния (`private ...`)
4. События (`public event ...`)
5. Свойства (`public` → `internal` → `private`)
6. Конструкторы и Unity lifecycle callbacks (`Awake`, `OnEnable`, `Start`, `FixedUpdate`, `Update`, `LateUpdate`, `OnDisable`, `OnDestroy`, `OnValidate`)
7. Публичные методы API
8. `internal` / `protected` методы
9. Приватные вспомогательные методы (в порядке чтения сверху вниз)
10. Вложенные типы (только если тип строго локален для владельца)

---

## 4. Декомпозиция методов и поток управления

1. **Одна ответственность на метод.** Целевой размер метода — **до 25–40 строк**. Если метод выполняет несколько логических шагов (например, фильтрация → трансформация → слияние вершин → переориентация winding → построение spans), каждый шаг выносится в отдельный метод с говорящим глагольным именем.
2. **Неглубокая вложенность (максимум 2–3 уровня).** Используйте **guard clauses** (ранние `return` / `continue`), чтобы не городить «лесенку» из вложенных `if`.
3. **Чистые функции в `Core`.** Геометрические и алгоритмические преобразования не должны мутировать скрытое глобальное состояние; входные буферы и выходные коллекции передаются явно.
4. **Избегайте длинных списков параметров.** Более 4–5 параметров алгоритма объединяйте в `readonly struct` настроек (например, `ContourNormalizationOptions`).

### Хорошо / Плохо

```csharp
// BAD — монолитный метод, глубокая вложенность, магические числа, неясные фазы
public void BuildSpans(List<Vector2> raw, Matrix4x4 m, List<DirectedSurfaceSpan> dst)
{
    if (raw != null && raw.Count >= 3)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i < raw.Count; i++)
        {
            Vector2 p = m.MultiplyPoint3x4(raw[i]);
            if (pts.Count == 0 || (p - pts[pts.Count - 1]).sqrMagnitude > 0.000001f)
            {
                pts.Add(p);
            }
        }
        if (pts.Count >= 3)
        {
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Count];
                area += (a.x * b.y) - (b.x * a.y);
            }
            if (area < 0f)
            {
                pts.Reverse();
            }
            // ... ещё 60 строк слияния коллинеарных сегментов и генерации spans
        }
    }
}
```

```csharp
// GOOD — guard clauses, явные фазы алгоритма, повторно используемый буфер
public void BuildSpans(
    ReadOnlySpan<Vector2> localVertices,
    in ContourNormalizationOptions options,
    List<Vector2> scratchBuffer,
    List<DirectedSurfaceSpan> destination)
{
    if (localVertices.Length < MinClosedContourVertices)
    {
        return;
    }

    MergeCloseVertices(localVertices, options.VertexMergeEpsilon, scratchBuffer);
    if (scratchBuffer.Count < MinClosedContourVertices)
    {
        return;
    }

    EnsureConsistentWinding(scratchBuffer, options.IsHole);
    SimplifyCollinearSegments(scratchBuffer, options.MaxCollinearDeviation);
    AppendDirectedSpans(scratchBuffer, options.SourceId, options.AreaId, destination);
}
```

---

## 5. Чистота Unity Lifecycle (`Update` / `FixedUpdate` / `LateUpdate`) и Zero-GC

### 5.1. Запрет «сырой» логики в Lifecycle-колбэках
Методы `Update`, `FixedUpdate`, `LateUpdate`, `Awake`, `OnEnable`, `OnDisable` выступают **исключительно оркестраторами**:
- Запрещено писать в них циклы алгоритмов, физические расчёты, стейт-машину целиком, чтение и разбор ввода, поиск пути или разветвлённую геймплей-логику.
- Lifecycle-метод должен состоять из короткого набора вызовов именованных методов/сервисов (обычно 1–6 строк), из которого с первого взгляда понятен порядок шагов кадра.
- **Не определять пустые lifecycle-методы** (`void Start() { }`, `void Update() { }`). Компоненты, не требующие покадрового обновления (например, статический `NavigationSurface2D`), вообще не объявляют `Update`.

### 5.2. Zero-GC и производительность в Hot Path (разд. 16 плана)
В `Update`, `FixedUpdate`, `LateUpdate` и hot path поиска/обхода после прогрева (warmup) **запрещены**:
- аллокации ссылочных типов (`new List<T>`, `new T[]`, `new string`, замыкания/лямбды с захватом контекста);
- `System.Linq` (`Where`, `Select`, `OrderBy`, `ToList`);
- boxing value-типов (приведение `struct` к `object` или не-generic интерфейсу);
- `GetComponent` / `FindObjectOfType` / `FindObjectsByType` в покадровом цикле (кэшировать ссылки в `Awake`/`OnEnable`);
- reflection (`System.Reflection`, `MethodInfo.Invoke`, `Activator.CreateInstance`) в runtime hot path;
- строковые операции и форматирование для логов/имён в обычном кадре.

Используйте предварительно выделенные буферы (`List<T>.Clear()`), `Span<T>` / `ReadOnlySpan<T>`, `readonly struct`, пулы контекстов запросов (`PooledQueryContext`) и явный `for`-цикл.

### Хорошо / Плохо

```csharp
// BAD — сырая бизнес-логика, смешение ответственности и GC-аллокации прямо в Update
private void Update()
{
    if (_hasDestination)
    {
        _timer += Time.deltaTime;
        if (_timer >= 0.25f)
        {
            _timer = 0f;
            var path = _world.FindPath(transform.position, _destination).ToList();
            if (path.Count > 0)
            {
                _currentCorners = path;
                _cornerIndex = 0;
            }
        }
    }

    if (_currentCorners != null && _cornerIndex < _currentCorners.Count)
    {
        Vector2 delta = _currentCorners[_cornerIndex] - (Vector2)transform.position;
        if (delta.sqrMagnitude < 0.04f)
        {
            _cornerIndex++;
        }
        else
        {
            GetComponent<Rigidbody2D>().linearVelocity = delta.normalized * _moveSpeed;
        }
    }
}
```

```csharp
// GOOD — Update только оркестрирует шаги; кэшированные зависимости; zero-GC в steady-state
private void Update()
{
    if (!CanTickNavigation())
    {
        return;
    }

    float deltaTime = Time.deltaTime;
    ProcessScheduledRepath(deltaTime);
    StepTraversalExecution(deltaTime);
}
```

---

## 6. Комментарии в теле кода

Комментарий в теле метода отвечает на вопрос **«почему так сделано?»**, **«какой инвариант здесь обязателен?»** или **«какой крайний случай мы защищаем?»**, а не повторяет код словами.

### Когда комментарий обязателен
- Геометрические и математические инварианты (знак ориентированной площади shoelace, инверсия winding при отрицательном определителе матрицы отражённого `Transform`, направление наружной нормали `outwardNormal` для внешнего контура vs отверстия).
- Нетривиальные граничные случаи (вырожденные рёбра нулевой длины, почти коллинеарные сегменты, численная устойчивость `epsilon`, поведение при `Enter Play Mode Options` / disabled domain reload).
- Осознанные оптимизации производительности или обходы ограничений Unity API.
- Ссылки на принятые архитектурные решения: `// See ADR-001: ...`, `// See ADR-003: ...`.

### Когда комментарий запрещён
- Шумовые комментарии, пересказывающие очевидный код (`// Loop through all vertices`, `// Return false if invalid`).
- Закомментированный «на всякий случай» код — удалять без сожаления, история хранится в git.
- Безымянные `// TODO` / `// HACK`. Временная пометка допустима только со ссылкой на issue: `// TODO(#14): Support CompositeCollider2D holes.` и не должна оставаться в релизном коде после закрытия задачи.

### Хорошо / Плохо

```csharp
// BAD — шумовые комментарии без новой информации
// Check if determinant is negative
if (determinant < 0f)
{
    // Reverse the list of vertices
    vertices.Reverse();
}
```

```csharp
// GOOD — объясняет математический инвариант и ссылается на ADR
// A negative 2D transform determinant (odd number of negative scale axes) flips
// contour orientation. Reversing vertex order restores CCW winding so the right-hand
// edge normal still points into free space (see ADR-001).
if (determinant < 0f)
{
    vertices.Reverse();
}
```

---

## 7. XML-документация публичного API (`/// <summary>`)

XML-документация **обязательна** для всех `public` типов, конструкторов, методов, свойств, событий, констант и значений `enum`, доступных пользователям библиотеки из геймплейного или редакторского кода (`PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, `PlatformNavigation2D.Editor`).

### Обязательные правила
- Каждый публичный символ имеет `<summary>` — краткое, точное описание назначения (1–2 предложения).
- Каждый параметр публичного метода/конструктора описан в `<param name="...">` с указанием **единиц измерения** (world units, degrees, seconds) и **пространства координат** (local vs world), если это применимо.
- Возвращаемое значение описано в `<returns>`; для методов `Try*` явно указано условие возврата `true` и состояние `out`-параметра при `false`.
- Некритичные, но важные ограничения (аллокации, требования к нормализации векторов, допущения ADR, не-потокобезопасность) фиксируются в `<remarks>`.
- Явные исключения публичного API (`ArgumentException`, `ArgumentNullException`, `ArgumentOutOfRangeException`) перечисляются в `<exception cref="...">`.
- `private` и тривиальные `internal` члены XML-документацией не перегружаются. Для ключевых `internal` стыков между модулями допускается краткий `<summary>`.

### Хорошо / Плохо

```csharp
// BAD — формальная отписка, нет пространства координат, единиц и контракта выхода
/// <summary>
/// Gets angle.
/// </summary>
public static float GetSlopeAngle(Vector2 n, Vector2 g)
```

```csharp
// GOOD — ясный контракт, пространство координат, диапазон и ссылка на ADR
/// <summary>
/// Computes the surface inclination angle relative to gravity in degrees.
/// </summary>
/// <param name="outwardNormal">Unit outward surface normal in world space.</param>
/// <param name="gravityDirection">Non-zero gravity vector in world space (normalized internally).</param>
/// <returns>
/// Angle in degrees in the inclusive range <c>[0, 180]</c>, where <c>0</c> is flat ground,
/// <c>90</c> is a vertical wall, and <c>180</c> is an inverted ceiling.
/// </returns>
/// <remarks>
/// Implements the orientation convention defined in ADR-003. Full wrap-around locomotion
/// is represented by agent orientation modes rather than angles above 180 degrees.
/// </remarks>
public static float ComputeSurfaceAngleDegrees(Vector2 outwardNormal, Vector2 gravityDirection)
```

---

## 8. Архитектурные границы: слои библиотеки и изоляция Samples

Нарушение границ слоёв считается дефектом архитектуры, даже если код компилируется. Точный граф сборок и namespaces задаётся в [AssemblyLayout.md](AssemblyLayout.md).

### 8.1. Правила слоёв библиотеки (согласовано с разд. 3 и 16 плана)
- **`Runtime/Core` (`PlatformNavigation2D.Core`):**
  - Чистые структуры данных, геометрия, нормализация, граф поверхностей, поиск пути, сериализуемые данные.
  - **Запрещено:** `MonoBehaviour`, `ScriptableObject`, `GameObject`, `Component`, `Collider2D`, `Transform`, `Physics2D`, `SceneManager`, `UnityEditor`.
  - Допустимы базовые value-типы математики (`UnityEngine.Vector2`, `UnityEngine.Bounds`, `UnityEngine.Rect`, `UnityEngine.Matrix4x4`, `UnityEngine.Mathf` — см. `AssemblyLayout.md`), но вся логика должна быть полностью тестируема в EditMode **без создания сцены и `GameObject`**.
- **`Runtime/Unity` (`PlatformNavigation2D.Unity`):**
  - `MonoBehaviour`-компоненты (`NavigationSurface2D`, `NavigationAgent2D`, `NavigationLink2D`, `NavigationWorld2D`), `ScriptableObject`-конфигурации, чтение `Collider2D`/`Transform` и передача чистых данных в `Core`, адаптеры движения.
  - **Запрещено:** прямой импорт и логика `UnityEditor` (инспекторы, `Handles`, окна).
  - Независимость от контроллера: навигация выдаёт семантические действия/сегменты пути и условия завершения, а не вызывает напрямую `Rigidbody2D.AddForce` внутри ядра навигации.
- **`Editor` (`PlatformNavigation2D.Editor`):**
  - Компилируется строго под `Editor` (`includePlatforms: ["Editor"]`). Содержит Custom Inspectors, окна, Scene Gizmos, инструменты валидации и bake UI.
- **Внешние зависимости:** запрещено добавлять `Unity.Mathematics`, `Unity.Collections`, `Unity.Burst` и любые сторонние runtime-пакеты без утверждённого ADR.

### 8.2. Строгая граница Library vs Samples (`PlatformNavigation2D.Samples`)
Демонстрационный геймплейный модуль (**Example Showcase**: контроллер игрока, разнотипные NPC, лёгкий демо-AI, HUD) физически и логически отделён от библиотеки:

1. **Изолированный namespace и сборка:** весь демо-код живёт в `PlatformNavigation2D.Samples` (и подпространствах вроде `PlatformNavigation2D.Samples.AI`) в отдельной `.asmdef`.
2. **Односторонняя зависимость:** `PlatformNavigation2D.Samples` ссылается на `PlatformNavigation2D.Unity` (и при необходимости на `PlatformNavigation2D.Core`). Обратные ссылки (`Core`/`Unity`/`Editor` → `Samples`) **строго запрещены**.
3. **Только публичный API:** код примеров работает с пакетом точно так же, как внешний пользователь — никаких `InternalsVisibleTo` для `Samples` и никаких «специальных хаков» в библиотеке ради демо-сцены.
4. **Не создавать generic NPC AI в библиотеке:** лёгкий демо-AI (патруль, преследование игрока) допустим **только** внутри `PlatformNavigation2D.Samples.AI` для демонстрации работы навигации; в саму библиотеку полноценный NPC AI не добавляется до отдельного этапа M6 (разд. 1 и 16 плана).
5. **Тот же стандарт качества:** скрипты в `Samples` обязаны соблюдать все правила этого документа (шапка файла, чистый `Update`, декомпозиция, читаемость), так как пользователи и ревьюеры читают их в первую очередь.

---

## 9. Стандарты для тестов и бенчмарков (`Tests/`, `Benchmarks/`)

- **Именование тестов:** `<UnitOrFeature>_<Scenario>_<ExpectedOutcome>`, например:
  - `Normalize_MirroredNegativeScaleX_RestoresOutwardNormals`
  - `ComputeSurfaceAngleDegrees_InvertedCeiling_Returns180Degrees`
- **Структура теста:** явные блоки `Arrange` / `Act` / `Assert` (визуально разделённые пустой строкой; сами комментарии `// Arrange` допустимы только в объёмных тестах).
- **Детерминизм:** любые property-based и fuzz-тесты используют фиксированный `seed` и выводят его в сообщение об ошибке при падении.
- **Изоляция:** каждый тест, создающий `GameObject` или временные ассеты, обязан уничтожать их в `[TearDown]` / `[OneTimeTearDown]`.
- **Документация в тестах:** шапка файла обязательна; XML-doc на самих `[Test]`-методах не требуется, но обязательна на общих публичных helper/fixture-классах.
- **Бенчмарки:** обязательный warmup перед замером, фиксация median / p95 / p99 и GC bytes; результаты не выдаются за проверенные без фактического прогона в Unity.

---

## 10. Чек-лист перед сдачей (`crew commit`)

Перед коммитом и сдачей задачи автор C#-кода проверяет:
- [ ] В начале каждого нового `.cs`-файла есть единая 3-строчная шапка.
- [ ] Имя файла совпадает с именем основного типа; namespace соответствует `AssemblyLayout.md`.
- [ ] Все публичные типы, методы, свойства и события имеют осмысленную XML-документацию (`/// <summary>`, `<param>`, `<returns>`).
- [ ] Сложная логика разнесена по небольшим именованным методам с guard clauses; нет «магических чисел».
- [ ] В `Update`/`FixedUpdate`/`LateUpdate` нет «сырой» логики, пустых колбэков и GC-аллокаций в steady-state.
- [ ] Комментарии объясняют только неочевидные инварианты, геометрию и краевые случаи; шумовые комментарии удалены.
- [ ] Соблюдены границы слоёв (`Core` без `MonoBehaviour`/`Collider2D`/`UnityEditor`; `Library` не знает о `Samples`).
- [ ] Код скомпилирован в Unity 6 (`read_console` без ошибок и предупреждений), соответствующие EditMode/PlayMode тесты прогнаны и зелёные.
