# ГИС МТ: очистка марок только вне оборота — план

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Очистка остатков удаляет только марки, вышедшие из оборота (проданные или со статусом не `INTRODUCED`). Просроченные, но ещё находящиеся в обороте марки не удаляются: именно их берёт акт списания, и после удаления списать их уже нельзя.

**Architecture:** Критерий «вышла из оборота» живёт в Domain отдельным классом `GisMtMarkRetention` и проверяется без SQLite; по нему же строится SQL-отбор в репозитории. Срок хранения (`markRetentionDays`, по умолчанию 365 дней) отсчитывается от `info_loaded_at` и применяется только к вышедшим из оборота. Просроченная марка в обороте удаляется не по сроку, а после смены статуса: её заберёт акт списания, Честный знак ответит `WRITTEN_OFF`/`RETIRED`, и следующий проход очистки её удалит.

**Tech Stack:** .NET 10, xUnit, SQLite, CouchDB.NET, Webix.

**Spec:** `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md`

## Problem

Сейчас очистка удаляет марки по условию «просрочена или продана»:

- `GisMtMarkEntity.IsExpired` — `ExpireDate < now` (`src/Core/Domain/GisMt/Entity/GisMtMarkEntity.cs:47`);
- `SqliteGisMtMarkRepository.GetExpiredForCleanup` — `sold = 1 OR (expire_date IS NOT NULL AND expire_date < @now)` (`src/Infrastructure/Sqlite/GisMt/SqliteGisMtMarkRepository.cs:581-598`);
- `GisMtDocumentsSyncService.Cleanup` — удаляет, если `mark.Sold || mark.IsExpired` (`src/Core/Application/GisMt/Services/GisMtDocumentsSyncService.cs:292`).

Просроченная непроданная марка в обороте — это ровно то, что отбирает автосписание (`ExpiredUnsold`: `status = 'INTRODUCED'`, `sold = 0`, `expire_date < @now`, `SqliteGisMtMarkRepository.cs:538-560`). Через 365 дней после загрузки очистка удаляет её раньше, чем её заберёт акт (например, автосписание выключено на организации), и марка навсегда выпадает из списания и из отчёта по просроченным.

Документация релиза 2-4 уже описывает правильное поведение: «марки, у которых статус не в обороте... будут удалены» (`D:\Wsl\mkdocs\docs\releases\fmu-api-central\2-4\index.md`, настройка «Срок хранения не валидных марок»). Меняем код под этот текст, а не наоборот.

## Global Constraints

- Живой True API, CouchDB и КриптоПро в тестах не вызываются.
- Суффикс `Async` у своих методов не добавлять.
- Try/catch только на границе прохода. Ошибка чтения очистки — отказ, пустой список — «удалять нечего».
- Коммит не создавать, пока владелец репозитория явно не попросит.
- «В обороте» — `status = 'INTRODUCED'` и `sold = 0` (как в `GisMtMarkFilter.IntroducedStatus` и `ExpiredUnsold`). Пустой статус считается «неизвестно, возможно в обороте»: такую марку не удаляем.
- Очистка по-прежнему вызывается только после успешного прохода УПД организации (`GisMtDocumentsSyncService.cs:101`), пачками по `CleanupBatch = 1000`, чужой ИНН в выборку не входит.
- Автосписание на марки не влияет: очистка не смотрит `autoWriteOff`.

---

### Task 1: Домен — признак «вышла из оборота»

**Files:**
- Create: `src/Core/Domain/GisMt/GisMtMarkRetention.cs`
- Test: `src/tests/Domain.Tests/GisMtMarkRetentionTests.cs` (новый файл)

**Interfaces:**
- Consumes: `GisMtMarkFilter.IntroducedStatus`
- Produces: `GisMtMarkRetention.OutOfCirculation(GisMtMarkEntity mark)` — истина, если `mark.Sold` или статус непустой и не `INTRODUCED` (без учёта регистра и пробелов по краям). Просроченность (`ExpireDate`) не учитывается: просроченная марка в обороте не выбыла.

- [x] **Step 1: Падающие тесты**

`OutOfCirculation`: `sold = true` при `INTRODUCED` — истина; `RETIRED` без `Sold` — истина; `WRITTEN_OFF` — истина; `INTRODUCED` без `Sold` (в том числе просроченная) — ложь; пустой статус без `Sold` — ложь; `INTRODUCED` с `Sold` — истина. Регистр статуса (`introduced`, ` Introduced `) не важен.

- [x] **Step 2: Прогон**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~GisMtMarkRetentionTests -v q`

Expected: FAIL, класса нет.

- [x] **Step 3: Реализация**

Комментарии классов и методов — по-русски, без пересказа имени. Критерий один, чтобы им пользовались и репозиторий, и сервис:

```csharp
/// <summary>
/// Хранение марок остатка: что можно удалять по сроку хранения.
/// </summary>
public static class GisMtMarkRetention
{
    /// <summary>
    /// Марка вышла из оборота: проданная или со статусом, отличным от INTRODUCED.
    /// Просроченная марка в обороте остаётся: её берёт акт списания.
    /// Пустой статус не считается выбытием — Честный знак его не подтвердил.
    /// </summary>
    public static bool OutOfCirculation(GisMtMarkEntity mark)
}
```

- [x] **Step 4: Зелёный прогон**

Та же команда. Expected: PASS.

---

### Task 2: Репозиторий — отбор на очистку без просроченных в обороте

**Files:**
- Modify: `src/Core/Domain/GisMt/Interfaces/IGisMtMarkRepository.cs` — `GetExpiredForCleanup` → `GetForCleanup(organisationInn, olderThanUtc, limit)`
- Modify: `src/Infrastructure/Sqlite/GisMt/SqliteGisMtMarkRepository.cs`
- Modify: `src/Core/Application/GisMt/Services/GisMtDocumentsSyncService.cs` — вызов и страж в цикле
- Modify: `src/tests/Application.Tests/GisMtFakes.cs` — подставка репозитория
- Test: `src/tests/Sqlite.Tests/SqliteGisMtMarkRepositoryTests.cs`
- Test: `src/tests/Application.Tests/GisMtDocumentsSyncTests.cs`

**Interfaces:**
- Consumes: `GisMtMarkRetention.OutOfCirculation` из Task 1
- Produces: `Task<Result<List<GisMtMarkEntity>>> GetForCleanup(string organisationInn, DateTime olderThanUtc, int limit)` — марки организации с `info_loaded_at < olderThanUtc`, у которых `sold = 1` или (`status <> ''` и `status <> 'INTRODUCED'`); порядок `info_loaded_at, id`; чужой ИНН не входит. Параметра `@now` в запросе больше нет.

- [x] **Step 1: Тесты репозитория**

Переписать `Очистка_берёт_старые_проданные_или_просроченные` в `Очистка_берёт_старые_вне_оборота` на одном наборе:

| Марка | Статус | Sold | Срок | Загрузка | Ожидание |
|---|---|---|---|---|---|
| sold | INTRODUCED | да | в будущем | старая | выбрана |
| retired | RETIRED | нет | в прошлом | старая | выбрана |
| expired-in-circulation | INTRODUCED | нет | в прошлом | старая | **не выбрана** |
| unknown | пусто | нет | в прошлом | старая | **не выбрана** |
| fresh-in-circulation | INTRODUCED | нет | в будущем | старая | **не выбрана** |
| recent | INTRODUCED | да | в будущем | свежая | не выбрана (срок хранения) |
| foreign | RETIRED | да | в прошлом | старая, чужой ИНН | не выбрана |

Отдельный тест на пустой статус не нужен: строка `unknown` в таблице.

- [x] **Step 2: Тест сервиса**

В `GisMtDocumentsSyncTests` подставка очистки возвращает две марки: просроченную `INTRODUCED` без `Sold` и проданную. `Delete` вызывается только для проданной. Второй тест: подставка вернула только просроченную `INTRODUCED` — `Delete` не вызывается ни разу, проход успешен.

- [x] **Step 3: Прогон**

Run: `dotnet test src/tests/Sqlite.Tests/Sqlite.Tests.csproj --filter FullyQualifiedName~SqliteGisMtMarkRepositoryTests -v q`

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtDocumentsSyncTests -v q`

Expected: FAIL.

- [x] **Step 4: Реализация**

SQL:

```sql
SELECT {Columns}
FROM marks
WHERE organisation_inn = @inn
  AND info_loaded_at < @older
  AND (
    sold = 1
    OR (status <> '' AND status <> 'INTRODUCED' COLLATE NOCASE)
  )
ORDER BY info_loaded_at, id
LIMIT @limit
```

В `GisMtDocumentsSyncService.Cleanup` заменить `if (!mark.Sold && !mark.IsExpired) continue;` на `if (!GisMtMarkRetention.OutOfCirculation(mark)) continue;`. Строка «Не удалось удалить марку» и пачки остаются как есть. В подставке `GisMtFakes` переименовать метод, `CleanupError`/`CleanupReads` не менять.

- [x] **Step 5: Зелёный прогон**

Обе команды из Step 3 и дополнительно `dotnet test src/tests/Application.Tests/Application.Tests.csproj -v q`. Expected: PASS. Проверить, что других вызовов `GetExpiredForCleanup` не осталось: `rg "GetExpiredForCleanup"` пустой.

---

### Task 3: Документация поведения

**Files:**
- Modify: `src/Core/Domain/GisMt/Interfaces/IGisMtMarkRepository.cs` — XML-комментарий `GetForCleanup`
- Modify: `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md` — раздел с очисткой (строка про `GetExpiredForCleanup`)
- Modify: `D:\Wsl\mkdocs\docs\releases\fmu-api-central\2-4\index.md` — настройка «Срок хранения не валидных марок (дней)» в настройках организации ГИС МТ

**Interfaces:**
- Produces: текст «Марки организации старше срока, вышедшие из оборота: проданные или со статусом не `INTRODUCED`. Просроченные в обороте не удаляются: их берёт акт списания».

- [x] **Step 1: Комментарий интерфейса**

`IGisMtMarkRepository.GetForCleanup`: комментарий класса/метода — по-русски, без повтора имени; явно сказать, почему просроченные в обороте не удаляются.

- [x] **Step 2: Спека**

Строку 139 спеки (`GetExpiredForCleanup` старше `markRetentionDays`) заменить на `GetForCleanup` и условие «только вышедшие из оборота». Отметить, что просроченная марка в обороте остаётся до списания.

- [x] **Step 3: Release notes 2-4**

В пункте «**Срок хранения не валидных марок (дней)**» уточнить: удаляются проданные и вышедшие из оборота марки; просроченные, но ещё находящиеся в обороте, не удаляются — они попадают в акт списания. Формулировку пользователя не переписывать, только дополнить одним предложением.

---

## Self-review

- Просроченная марка в обороте больше не удаляется — Task 1 (критерий) и Task 2 (SQL и страж в сервисе).
- Проданные и выбывшие удаляются по сроку хранения, как и раньше, — Task 2, таблица тестов.
- Пустой статус не трактуется как выбытие — Task 1, строка `unknown`.
- Ошибка чтения очистки остаётся отказом, а не «нечего удалять» — существующий тест `Ошибка_чтения_очистки_не_пустой_список` не трогаем.
- Размер базы: если автосписание выключено, просроченные марки теперь накапливаются до включения списания — это ожидаемая цена, в Task 3 одной строкой в спеке.
- Коммит не создаётся без разрешения владельца репозитория.
