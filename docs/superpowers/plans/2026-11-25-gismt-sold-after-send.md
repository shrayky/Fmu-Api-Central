# ГИС МТ: пометка после отправки и чтение каталога

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Марка помечается списанной только после успешного ответа Честного знака. Сбой чтения каталога GTIN не выглядит как пустой каталог.

**Architecture:** Пока акт отправляется, код удерживает статус `sending`, не поле `Sold`. `Sold = true` пишется одним шагом с переводом акта в `sent`, когда `lk/documents/create` уже вернул идентификатор. Остановка службы и отказ HTTP оставляют `Sold = false` и акт `error`. Каталог при ошибке SQLite возвращает отказ, и `product/info` в этом проходе не вызывается.

**Tech Stack:** .NET 10, xUnit, SQLite.

**Spec:** `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md`

Предыдущий план `docs/superpowers/plans/2026-11-24-gismt-review-fixes.md` этими двумя задачами больше не занимается.

## Global Constraints

- Проведение здесь — ответ `lk/documents/create` с идентификатором документа. Ожидание статуса обработки документа в Честном знаке (`CHECKED_OK` и аналоги) в этот план не входит.
- Живой True API, CouchDB и КриптоПро в тестах не вызываются.
- Суффикс `Async` у своих методов не добавлять.
- Try/catch только на границе прохода.
- Коммит не создавать, пока владелец репозитория явно не попросит.
- Отмена — это остановка процесса (`stoppingToken` воркера), не ошибка Честного знака и не кнопка на экране. Ошибка HTTP уже идёт в `Revert`.
- Штамп дня лежит в памяти воркера и при остановке процесса исчезает. Отдельно чинить «день закрылся при отмене» и «воркер будет крутиться без паузы» не нужно: повтор идёт раз в минуту, непустая ошибка штамп не ставит.

## Не делаем

- Не менять выход `Run` при выключенном автосписании.
- Не менять `Result.Success` с текстом ошибки у `ActiveCises` и `Drafts`: день из-за этого текста и так не закрывается.
- Не добавлять в `FillCatalog` отдельную проверку Bearer-токена. Токен организации там уже читается перед `product/info`.
- Не ждать, пока Честный знак проведёт документ. Пометка ставится по идентификатору из `lk/documents/create`.

---

### Task 1: Sold только после успешного ответа

**Files:**
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- Modify: `src/Infrastructure/TrueApiIntegration/Workers/GisMtDirectWorker.cs`
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Consumes: `GisMtReceiptRules.BeginSend`, `Complete`, `Fail`, `IGisMtMarkRepository.ChangeState`, `IGisMtTrueApiClient.CreateReceipt`
- Produces: `ChangeState(sgtin, true)` вызывается только после успешного `CreateReceipt` и успешного сохранения акта со статусом `sent` и заполненным `GisMtDocumentId`. До этого вызова `Sold` не меняется.

Порядок отправки одного акта:

1. Статус `sending`, сохранить акт. `Sold` не трогать.
2. Подпись и `CreateReceipt`.
3. Успех: записать `sent` и `GisMtDocumentId`. Только после успешного `Save` поставить `Sold = true`. Если это `Save` не удалось — отказ прохода, `Sold` не ставить: идентификатор уже на акте, следующий старт допишет пометку и второй раз не отправит.
4. Отказ HTTP: `Revert` в `error`. `ChangeState(true)` не вызывался.
5. `OperationCanceledException` из подписи или `CreateReceipt`: тот же `Revert`, затем исключение наружу. Воркер день не штампует. Акт не остаётся `sending`.

Перед первым кругом воркера, после переноса старых марок:

- `sending` и непустой `GisMtDocumentId` — сохранить `sent`, поставить `Sold = true`. Повторный POST не делать.
- `sending` и пустой `GisMtDocumentId` — сохранить `error` с текстом, что отправка прервана остановкой процесса. `Sold` не ставить. Код снова можно взять в следующий день, потому что акта `sending` больше нет.

- [x] **Step 1: Падающие тесты**

Успешный `CreateReceipt`: `ChangeState(true)` один раз и только после сохранения `sent`. Отказ клиента: `ChangeState(true)` нет, акт `error`. Отмена токена во время `CreateReceipt`: акт `error`, `ChangeState(true)` нет, наружу `OperationCanceledException`.

Отдельный тест дописывания: акт `sending` с `GisMtDocumentId` становится `sent` и `Sold = true` без вызова клиента. Акт `sending` без идентификатора становится `error`, `Sold` остаётся `false`.

- [x] **Step 2: Прогон**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtWriteOffServiceTests -v q`

Expected: FAIL, пометка ставится до ответа клиента либо висящий `sending` не закрывается.

- [x] **Step 3: Реализация и зелёный прогон**

Та же команда. Expected: PASS.

На экране остатков марка остаётся «в обороте», пока акт не `sent`. После успеха она проданная. Второй `LK_RECEIPT` возможен только если процесс убит в щели между ответом Честного знака и записью идентификатора на акт. Следующий старт такой акт не дописывает: идентификатора нет, акт становится `error`, и код может уйти ещё раз. Эту щель план не закрывает.

---

### Task 2: Сбой чтения каталога не пустой список

**Files:**
- Modify: `src/Infrastructure/Sqlite/GisMt/SqliteGtinCatalogRepository.cs`
- Modify: `src/Core/Domain/GisMt/Interfaces/IGtinCatalogRepository.cs`
- Modify: `src/Core/Application/GisMt/Services/GisMtStockLoadService.cs`
- Test: `src/tests/Sqlite.Tests`
- Test: `src/tests/Application.Tests/GisMtStockLoadTests.cs`

**Interfaces:**
- Consumes: `IGtinCatalogRepository.Existing`, `Find`
- Produces: оба метода возвращают `Result`. Исключение SQLite — `Result.Failure` с текстом про каталог GTIN и файл `gismt-marks.db`. Успешное чтение без строк — `Result.Success` с пустым списком. `FillCatalog` при отказе `Existing` добавляет ошибку в отчёт и не вызывает `product/info`.

- [x] **Step 1: Падающий тест репозитория**

Чтение, которое бросает исключение, даёт отказ. Чтение пустой таблицы даёт пустой успех, не отказ.

- [x] **Step 2: Прогон**

Run: `dotnet test src/tests/Sqlite.Tests/Sqlite.Tests.csproj --filter FullyQualifiedName~GtinCatalog -v q`

Expected: FAIL, методы ещё возвращают пустой список из `catch`.

- [x] **Step 3: Тест загрузки остатков**

`Existing` вернул отказ. `ProductInfo` не вызывается. В ошибке отчёта есть текст отказа. Успешные марки этого прохода, уже записанные до каталога, остаются.

- [x] **Step 4: Реализация и зелёный прогон**

Run: `dotnet test src/tests/Sqlite.Tests/Sqlite.Tests.csproj -v q`

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtStockLoadTests -v q`

Expected: PASS.

Вызовы `Find` на экране остатков при отказе не подменяют названия пустотой молча: ошибка доходит до API так же, как ошибка страницы остатков. Пустой успех по-прежнему означает «этих GTIN в каталоге нет».
