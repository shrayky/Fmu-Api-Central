# Прямая интеграция с ГИС МТ — план

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Central сам загружает УПД и остатки из True API, списывает просроченные марки и показывает это в разделе «ГИС МТ», без приложения `fmu-api-gis-mt`.

**Architecture:** Настройки на `OrganizationEntity`. Правила черновика и каталога GTIN — в Domain. HTTP и три цикла — в `TrueApiIntegration`. Базы CouchDB — рядом с уже существующими документами и марками. Экраны повторяют Ветис: вкладки, журнал запросов, текст фоновых задач.

**Tech Stack:** .NET 10, xUnit, CouchDB.NET, Webix, CSharpFunctionalExtensions.

**Spec:** `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md`

## Global Constraints

- Живой True API, CouchDB и КриптоПро в тестах не вызываются. HTTP — `HttpMessageHandler`, репозитории — память.
- Сертификат и пароль берутся из `TrueApiIntegrationSettings` организации.
- Суффикс `Async` у своих методов не добавлять.
- Комментарии к классам на русском. Комментарий к методу — только если без него неочевидно почему.
- Try/catch только на границе прохода организации и на границе цикла воркера.
- Вложенных try/catch нет.
- Коммит не создавать, пока владелец репозитория явно не попросит.
- Имена баз: `fmu-api-central-gtin`, `fmu-api-central-gismt-receipts`, `fmu-api-central-gismt-requests`. Документы и марки остаются `fmu-api-central-gismt-documents` и `fmu-api-central-gismt-marks`.
- Акт: одна группа, не больше 500 кодов, `LK_RECEIPT`, причина `EXPIRATION`.
- Пометка `Sold` ставится при переходе в `sending` и снимается при `error`. Черновик `Sold` не меняет.
- В каталог пишется только отсутствующий GTIN.
- Время расписания — локальное время процесса. Успешная запись журнала живёт сутки, запись с ошибкой — семь суток.
- Интервал товарных групп — `ServerSettings.ProductGroupsIntervalMinutes`, по умолчанию 60. Меньше 1 считается 60. УПД и остатки `/participants` не вызывают.

## File structure

- `src/Core/Domain/GisMt/OrganizationGisMtSettings.cs` — настройки организации
- `src/Core/Domain/GisMt/GisMtReceipt.cs` — акт, статусы, подбор строк, переходы
- `src/Core/Domain/GisMt/GtinCatalog.cs` — строка каталога и правило «только новая»
- `src/Core/Domain/GisMt/GisMtRequestLog.cs` — запись журнала и срок хранения
- `src/Core/Domain/Entitys/Organization/OrganizationEntity.cs` — свойство настроек
- `src/Infrastructure/CouchDb/DatabaseScheme/DatabaseNames.cs` — три имени
- `src/Infrastructure/CouchDb/Repositories/GtinCatalogRepository.cs`
- `src/Infrastructure/CouchDb/Repositories/GisMtReceiptRepository.cs`
- `src/Infrastructure/CouchDb/Repositories/GisMtRequestRepository.cs`
- `src/Infrastructure/TrueApiIntegration/Services/GisMtTrueApiClient.cs` — HTTP
- `src/Core/Application/GisMt/Services/GisMtProductGroupsRefreshService.cs`
- `src/Core/Application/GisMt/Services/GisMtDocumentsSyncService.cs`
- `src/Core/Application/GisMt/Services/GisMtStockLoadService.cs`
- `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- `src/Infrastructure/TrueApiIntegration/Workers/GisMtDirectWorker.cs` — три цикла
- `src/Presentation/WebApi/Controllers/GisMtController.cs`
- `src/Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/` — пять вкладок
- Удалить после Task 15: `src/Infrastructure/GisMt/`, `GisMtExchangeService`, `gisMtSettingsView.js`, поле `Parameters.GisMtSettings`

---

### Task 1: Настройки организации

**Files:**
- Create: `src/Core/Domain/GisMt/OrganizationGisMtSettings.cs`
- Modify: `src/Core/Domain/Entitys/Organization/OrganizationEntity.cs`
- Test: `src/tests/Domain.Tests/OrganizationGisMtSettingsTests.cs`

**Interfaces:**
- Consumes: нет
- Produces: `OrganizationGisMtSettings` (`AutoWriteOff`, `SendWriteOff`, `WriteOffTime`, `StockLoadTime`, `DocumentsPollIntervalMinutes`, `DocumentsSyncDays`, `MarkRetentionDays`, `Normalize()`), свойство `OrganizationEntity.GisMtSettings`

- [x] **Step 1: Падающий тест**

```csharp
[Fact]
public void Пустые_числа_и_время_становятся_значениями_по_умолчанию()
{
    var settings = new OrganizationGisMtSettings
    {
        DocumentsPollIntervalMinutes = 0,
        DocumentsSyncDays = 0,
        MarkRetentionDays = 0,
        WriteOffTime = "",
        StockLoadTime = "25:99"
    };

    settings.Normalize();

    Assert.Equal(10, settings.DocumentsPollIntervalMinutes);
    Assert.Equal(1, settings.DocumentsSyncDays);
    Assert.Equal(365, settings.MarkRetentionDays);
    Assert.Equal("05:00", settings.WriteOffTime);
    Assert.Equal("01:00", settings.StockLoadTime);
    Assert.False(settings.AutoWriteOff);
    Assert.False(settings.SendWriteOff);
}
```

- [x] **Step 2: Прогон**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~OrganizationGisMtSettingsTests -v q`

Expected: FAIL, тип `OrganizationGisMtSettings` не найден.

- [x] **Step 3: Реализация**

`Normalize` оставляет строку времени, только если `TimeOnly.TryParseExact` с форматом `HH:mm` успешен. JSON-имена: `autoWriteOff`, `sendWriteOff`, `writeOffTime`, `stockLoadTime`, `documentsPollIntervalMinutes`, `documentsSyncDays`, `markRetentionDays`. На `OrganizationEntity` свойство не null.

- [x] **Step 4: Прогон зелёный**

Та же команда. Expected: PASS.

---

### Task 2: Правила акта списания

**Files:**
- Create: `src/Core/Domain/GisMt/GisMtReceipt.cs`
- Test: `src/tests/Domain.Tests/GisMtReceiptRulesTests.cs`

**Interfaces:**
- Consumes: `GisMtMarkEntity` (`Cis`, `SGtin`, `Gtin`, `Status`, `Sold`, `ExpireDate`, `ProductGroup`, `ProductGroupId`)
- Produces:
  - `GisMtReceiptStatus` (`Draft`, `Sending`, `Sent`, `Error`, `Label`)
  - `GisMtReceiptLine` (`Cis`, `SGtin`, `Gtin`)
  - `GisMtReceiptEntity`
  - `GisMtReceiptRules.Take(marks, reservedCises, utcNow)` → список актов, не больше 500 строк, одна группа на акт
  - `GisMtReceiptRules.BeginSend(receipt)` → те же sGTIN, статус `sending`
  - `GisMtReceiptRules.Fail(receipt, error)` → статус `error`
  - `GisMtReceiptRules.Complete(receipt, gisMtDocumentId)` → статус `sent`

- [x] **Step 1: Падающие тесты**

Проверить четыре поведения:

1. Просроченная `INTRODUCED` с `Sold == false` попадает в акт. Непросроченная, проданная, статус не `INTRODUCED` и код из `reservedCises` — нет.
2. 501 марка одной группы даёт два акта: 500 и 1. Две группы дают два акта.
3. `BeginSend` ставит `sending` и возвращает sGTIN строк. `Fail` ставит `error` и обрезает текст до 300 символов. `Complete` ставит `sent` и `GisMtDocumentId`.
4. `Label`: «Черновик», «Отправляется», «Отправлен», «Ошибка».

Марка для теста: `ExpireDate` на час раньше `utcNow`, `Status = "INTRODUCED"`, `Sold = false`, `ProductGroup = "milk"`, `ProductGroupId = 8`.

- [x] **Step 2: Прогон**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~GisMtReceiptRulesTests -v q`

Expected: FAIL, тип не найден.

- [x] **Step 3: Реализация**

`Take` группирует по `ProductGroup`, режет по 500, `Kind = "LK_RECEIPT"`, `Reason = "EXPIRATION"`, статус черновика. Пустой `Cis` в строку не попадает. `Id` акта — `Guid` без дефисов. `Fail` не меняет состав строк.

- [x] **Step 4: Прогон зелёный**

Та же команда. Expected: PASS.

---

### Task 3: Каталог GTIN

**Files:**
- Create: `src/Core/Domain/GisMt/GtinCatalog.cs`
- Test: `src/tests/Domain.Tests/GtinCatalogTests.cs`

**Interfaces:**
- Consumes: нет
- Produces: `GtinCatalogEntity` (`Id` = GTIN, `Gtin`, `Name`, `ProductGroup`, `ProductGroupId`), `GtinCatalog.Missing(knownGtins, incoming)` → только GTIN, которых нет в `knownGtins`. Пустой GTIN отбрасывается. Повтор во `incoming` берётся один раз, первое непустое имя.

- [x] **Step 1: Тест**

`known = { "0461" }`, `incoming` содержит `0461` с другим именем, пустой GTIN и два раза `0462`. Результат — одна строка `0462`.

- [x] **Step 2: Прогон, падение**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~GtinCatalogTests -v q`

- [x] **Step 3: Реализация и зелёный прогон**

Та же команда. Expected: PASS.

---

### Task 4: Журнал запросов

**Files:**
- Create: `src/Core/Domain/GisMt/GisMtRequestLog.cs`
- Test: `src/tests/Domain.Tests/GisMtRequestLogTests.cs`

**Interfaces:**
- Consumes: нет
- Produces: `GisMtRequestEntity` (поля как у `EtrnRequestEntity` без `Operator`), `GisMtRequestRetention.Expired(entity, utcNow)` — успех старше суток, ошибка старше семи суток. Ровно сутки и ровно семь суток не просрочены.

- [x] **Step 1: Тест границ суток и семи суток**

- [x] **Step 2: Прогон, падение, реализация, зелёный прогон**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~GisMtRequestLogTests -v q`

---

### Task 5: Базы CouchDB

**Files:**
- Modify: `src/Infrastructure/CouchDb/DatabaseScheme/DatabaseNames.cs`
- Modify: регистрацию коллекций там, где уже создаются `GisMtDocuments` и `GisMtMarks` (`Context`, `EnsureDatabases`, индексы mango)
- Create: три репозитория и интерфейсы в `src/Core/Domain/GisMt/Interfaces/`
- Test: `src/tests/CouchDb.Tests` — имена входят в `All()` и `ExcludedFromExport()`; индексы есть на `data.gtin`, `data.organisationInn`, `data.status`, `data.createdAt`

**Interfaces:**
- Consumes: сущности Task 2–4
- Produces:
  - `IGtinCatalogRepository.Existing(gtins)`, `AddRange`
  - `IGisMtReceiptRepository.Save`, `ActiveCises(inn)` — коды актов `draft` и `sending`, `Drafts(inn)`, `Search(inn, status, page, pageSize)`
  - `IGisMtRequestRepository.Add`, `Search`, `DeleteExpired(utcNow)`

- [x] **Step 1: Тест списка имён баз**

`DatabaseNames.All()` содержит три новые константы. `ExcludedFromExport()` содержит их же.

- [x] **Step 2: Прогон, падение, константы и репозитории, зелёный прогон**

Run: `dotnet test src/tests/CouchDb.Tests/CouchDb.Tests.csproj --filter FullyQualifiedName~DatabaseNamesTests -v q`

Репозитории повторяют `GisMtMarkRepository`: `UniversalDocument<T>`, mango. Живой CouchDB в тесте не поднимать, если соседние тесты этого проекта его не поднимают. Иначе проверить только `DatabaseNames`.

---

### Task 6: Сохранение настроек и русское имя группы

**Files:**
- Modify: `src/Core/Application/Organization/Services/OrganizationManagerService.cs` (`CopyGroups`, `ForClient`, запись `GisMtSettings`)
- Modify: `src/Core/Domain/Entitys/Organization/Dto/OrganizationView.cs`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/organization/organizationMarkingTab.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/organization/organizationElementView.js` — поля настроек
- Test: `src/tests/Application.Tests` на `CopyGroups`; `src/tests/WebApp.Tests` на таблицу групп

**Interfaces:**
- Consumes: `OrganizationGisMtSettings.Normalize`, `TrueApiProductGroupCatalog.Resolve`
- Produces: во view у группы с пустым `GroupName` и `Name = "milk"` поле `GroupName` = «Молочная продукция». Колонки таблицы: код и название. Поля `name` в колонках нет.

- [x] **Step 1: Тест `CopyGroups`**

Группа `{ Code = 8, Name = "milk", GroupName = "" }` после копирования имеет `GroupName` «Молочная продукция». Уже заполненное русское имя не заменяется.

- [x] **Step 2: Прогон, падение, правка `CopyGroups`, зелёный прогон**

- [x] **Step 3: Тест WebApp**

`organizationMarkingTab.js`: в колонках нет `id: "name"`. Заголовок колонки `groupName` — «Название».

Run: `node --test src/tests/WebApp.Tests/organizationMarkingTab.test.mjs` — файл теста создать рядом с существующими, подключив разбор исходника так же, как `organizationElementView.test.js`.

- [x] **Step 4: Поля на карточке**

Группа полей под маркировкой: два чекбокса и два `datepicker` `type: "time"`, `format: "%H:%i"`, плюс три числовых поля. Сохранение кладёт их в `gisMtSettings` тела организации и вызывает `Normalize` на сервере до записи. Пароль True API по-прежнему не затирается пустой маской.

---

### Task 7: HTTP-клиент True API

**Files:**
- Create: `src/Infrastructure/TrueApiIntegration/Services/GisMtTrueApiClient.cs`
- Create: `src/Core/Domain/GisMt/Interfaces/IGisMtTrueApiClient.cs`
- Test: `src/tests/Application.Tests/GisMtTrueApiClientTests.cs` (проект, который уже ссылается на инфраструктуру; если такой ссылки нет — тест в новом `src/tests/TrueApiIntegration.Tests`)

**Interfaces:**
- Consumes: нет
- Produces: `IGisMtTrueApiClient`
  - `Participants(token, inn)` → список имён групп
  - `DocumentList(token, productGroup, receiverInn, dateFrom, dateTo, documentTypes)`
  - `DocumentInfo(token, documentId, productGroup)`
  - `CisesInfo(token, cises)` — пачка до 1000
  - `CisesSearch(token, productGroup, status)` — статус вызывающего кода `INTRODUCED`
  - `ProductInfo(token, gtins)`
  - `CreateReceipt(token, productGroup, productDocument, signature)` → id документа

Пути и базовый URL скопировать из fmu-api:

- `GisMtParticipantsClient` — `/api/v3/true-api/participants`
- `GisMtDocumentsClient` — список и `doc/info`
- `GisMtCisesClient` — `/api/v3/true-api/cises/info`, `/api/v4/true-api/cises/search`, `/api/v4/true-api/product/info`
- `GisMtLkDocumentsClient` — `lk/documents/create`

- [x] **Step 1: Тест обработчиком**

Подменить `HttpMessageHandler`. `Participants` на JSON с `productGroups: ["milk"]` возвращает `"milk"`. Ответ 500 возвращает `Result.Failure` с телом ответа, без исключения наружу. `CisesInfo` из 1001 кода делает два POST.

- [x] **Step 2: Прогон, падение, клиент, зелёный прогон**

Каждый метод пишет вызов не сам: журнал добавляет Application в Task 9–11, чтобы клиент оставался тонким.

---

### Task 8: Обновление товарных групп

**Files:**
- Create: `src/Core/Application/GisMt/Services/GisMtProductGroupsRefreshService.cs`
- Modify: `src/Presentation/WebApi/Controllers/OrganizationController.cs` — `POST {id}/gismt/product-groups` вызывает сервис, а не `GisMtExchangeService.ManualOperation`
- Test: `src/tests/Application.Tests/GisMtProductGroupsRefreshTests.cs`

**Interfaces:**
- Consumes: `IGisMtTrueApiClient.Participants`, `TrueApiProductGroupCatalog.Resolve`, токен из `IApplicationState.TrueApiToken`
- Produces: `Refresh(organization, cancellationToken)` → `Result`. Пишет `GisMtProductGroups` и сохраняет организацию. Сам по таймеру не запускается: это делают цикл Task 12 и ручной `POST`.

- [x] **Step 1: Тест**

Ответ участника `["milk","unknown-group"]`. В организации две группы: у `milk` русское «Молочная продукция», у неизвестной `GroupName` равен `Name`. Нет токена — `Result.Failure`, список групп организации не меняется.

- [x] **Step 2: Прогон, реализация, зелёный прогон**

---

### Task 9: Загрузка УПД

**Files:**
- Create: `src/Core/Application/GisMt/Services/GisMtDocumentsSyncService.cs`
- Modify: `IGisMtDocumentRepository`, `IGisMtMarkRepository` — только если не хватает `Exists(number)` и выборки для экрана
- Test: `src/tests/Application.Tests/GisMtDocumentsSyncTests.cs`

**Interfaces:**
- Consumes: клиент Task 7, уже сохранённый `GisMtProductGroups`, `OrganizationGisMtSettings.DocumentsSyncDays`, `MarkRetentionDays`
- Produces: `Sync(organization, utcNow, cancellationToken)` → `Result<GisMtSyncReport>` (`DocumentsLoaded`, `MarksSaved`, `Error`)

Поведение копирует `D:\Csharp\FMU-API\src\Core\FmuApiApplication\GisMt\GisMtDocumentsSyncService.cs`:

1. Пустой `GisMtProductGroups` — `Result.Failure` с текстом «нет открытых товарных групп». `Participants` не вызывается.
2. Типы `UNIVERSAL_TRANSFER_DOCUMENT`, `UNIVERSAL_TRANSFER_DOCUMENT_FIX`, `UNIVERSAL_CORRECTION_DOCUMENT`, `UNIVERSAL_CORRECTION_DOCUMENT_FIX`.
3. Существующий номер пропускается.
4. `doc/info`, затем `cises/info` по 1000. `SourceDocumentId` = номер, `Id` марки = `SGtin`.
5. Очистка `GetExpiredForCleanup` + `Delete` пачками по 1000 для марок старше `markRetentionDays`.

- [x] **Step 1: Тест**

Репозиторий уже содержит номер `A`. Список True API возвращает `A` и `B`. Сохраняется только `B`. Вызов `cises/info` для `A` не делается. 1001 КИ документа `B` дают два вызова `cises/info`.

- [x] **Step 2: Прогон, реализация, зелёный прогон**

Каждый HTTP-вызов добавляет `GisMtRequestEntity`.

---

### Task 10: Остатки и каталог

**Files:**
- Create: `src/Core/Application/GisMt/Services/GisMtStockLoadService.cs`
- Test: `src/tests/Application.Tests/GisMtStockLoadTests.cs`

**Interfaces:**
- Consumes: `CisesSearch`, `ProductInfo`, `GtinCatalog.Missing`, `IGtinCatalogRepository`
- Produces: `Load(organization, cancellationToken)` → `Result<GisMtSyncReport>`

Алгоритм — `D:\Csharp\FMU-API\src\Core\FmuApiApplication\GisMt\GisMtStockLoadService.cs`: `cises/search` со статусом `INTRODUCED` по каждой уже сохранённой группе, `SaveRange`, `SourceDocumentId = "stock"`. Пустой список групп — `Result.Failure` «нет открытых товарных групп», `Participants` не вызывается. Документ в базе УПД не создаётся. GTIN, уже лежащий в каталоге, в `product/info` не запрашивается.

- [x] **Step 1: Тест**

Поиск возвращает марки с GTIN `0461` и `0462`. Каталог уже знает `0461`. `ProductInfo` запрашивается только с `0462`, и только эта строка добавляется.

- [x] **Step 2: Прогон, реализация, зелёный прогон**

---

### Task 11: Черновик и отправка

**Files:**
- Create: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Consumes: `GisMtReceiptRules`, `IGisMtMarkRepository`, `IGisMtReceiptRepository.ActiveCises`, `ChangeState`, подпись через уже существующий `DigitalSignatureService`
- Produces: `Run(organization, utcNow, cancellationToken)` → `Result<GisMtSyncReport>`

- [x] **Step 1: Тесты**

1. `AutoWriteOff == false` — репозиторий актов не получает `Save`.
2. `AutoWriteOff == true`, `SendWriteOff == false` — один черновик, `ChangeState` не вызывается.
3. Оба флага включены, `CreateReceipt` успешен — у марок `Sold == true`, статус акта `sent`, `GisMtDocumentId` заполнен.
4. `CreateReceipt` вернул ошибку — статус `error`, `Sold` снова `false`.
5. Код, который `ActiveCises` уже вернул, во второй черновик не входит.

Подпись в тесте — подставка, возвращающая фиксированную строку `"sign"`.

- [x] **Step 2: Прогон, реализация, зелёный прогон**

Тело `LK_RECEIPT` собрать по `D:\Csharp\FMU-API\src\Core\FmuApiApplication\GisMt\Journal\GisMtLkReceiptBody.cs` для причины `EXPIRATION`. Отбор марок из CouchDB: просроченные, `Sold == false`, `Status == INTRODUCED`, ИНН организации. Пагинацию поиска расширить фильтром, не вычитывая всю базу в один список, если mango-индекс `data.organisationInn` уже есть; иначе выборка страницами по 1000 до конца.

---

### Task 12: Фоновые циклы

**Files:**
- Create: `src/Infrastructure/TrueApiIntegration/Workers/GisMtDirectWorker.cs`
- Create: `src/Core/Application/GisMt/Services/GisMtJobStatus.cs` — снимок в памяти, как статус задач Ветис
- Modify: `src/Core/Domain/Configuration/Options/ServerSettings.cs` — `ProductGroupsIntervalMinutes`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/serverTab.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/loadedSettings.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/saveSettings.js`
- Test: `src/tests/Application.Tests/GisMtScheduleTests.cs`
- Test: `src/tests/Domain.Tests/ServerSettingsGisMtIntervalTests.cs`

**Interfaces:**
- Consumes: сервисы Task 8–11, `OrganizationGisMtSettings`, `ServerSettings.GroupsInterval()`
- Produces: `GisMtSchedule.Due(time, lastRunLocalDate, nowLocal)` — истина, если сегодня ещё не было запуска и `nowLocal.TimeOfDay >= time`. `GisMtSchedule.IntervalDue(lastRunUtc, intervalMinutes, utcNow)` — истина, если прошлого запуска не было или с него прошло не меньше `intervalMinutes`. `GisMtJobStatus.Report(inn, kind, error)` — последняя строка на организацию и вид (`productGroups`, `documents`, `stock`, `writeOff`). `ServerSettings.GroupsInterval()` — 60, если `ProductGroupsIntervalMinutes < 1`.

- [x] **Step 1: Тест расписания**

Вчерашний запуск при наступлении `01:00` сегодня — пора. Запуск сегодня в `01:05` при проверке в `02:00` — не пора. Время `00:30` при пороге `01:00` — не пора.

`IntervalDue`: прошлого запуска нет — пора. Прошло 60 минут при интервале 60 — пора. Прошло 59 — не пора. `ProductGroupsIntervalMinutes = 0` даёт `GroupsInterval() == 60`.

- [x] **Step 2: Воркер**

Один `BackgroundService`. Первый круг через 30 секунд, дальше раз в минуту. На каждой организации с включённым True API четыре независимые строки статуса:

- товарные группы по `IntervalDue` и `GroupsInterval()`;
- УПД, если с прошлого запуска прошло `documentsPollIntervalMinutes`;
- остатки и списание по `GisMtSchedule.Due`.

Ручной `POST {id}/gismt/product-groups` вызывает `Refresh` сразу и пишет ту же строку `productGroups`. После каждого вида писать `GisMtLastStatus`: успех — код 200 и пустое описание, ошибка — код 0 и текст. Раз в круг вызывать `IGisMtRequestRepository.DeleteExpired`. Try/catch на организацию и на вид цикла. Отмена по `CancellationToken`.

- [x] **Step 3: Поле на вкладке «Настройки сервера»**

В `serverTab.js` блок с подписью «ГИС МТ» и числом «Интервал обновления товарных групп (минуты)». `loadedSettings` читает `serverSettings.productGroupsIntervalMinutes`, пустое значение показывает 60. `saveSettings` пишет его в `serverSettings` вместе с портом и адресом, остальные поля сервера не затирает. `Number` из `utils/ui.js`, как у порта API.

Регистрация в `TrueApiIntegrationRegistration` рядом с `TrueApiTokenLoaderWorker`.

---

### Task 13: API раздела

**Files:**
- Create: `src/Presentation/WebApi/Controllers/GisMtController.cs`
- Modify: сборку конфигурации, которую читает меню (`vetisSettings.enable`) — добавить `gisMtWorkspace.enable`

**Interfaces:**
- Consumes: репозитории и `GisMtJobStatus`
- Produces: `api/gis-mt`, только пользователь Central, как `api/etrn`
  - `GET documents?organizationInn&status&page` — одна страница из УПД и актов. Поле `kind`: `upd` или `receipt`. Статус УПД — как в Честном знаке, статус акта — `GisMtReceiptStatus.Label`
  - `GET marks?organizationInn&productGroup&expired&introduced&page` — `expired` и `introduced`: `yes`, `no`, `all`. Страница 50. Название из каталога, иначе сам GTIN.
  - `GET catalog?page`
  - `GET requests?organizationInn&page`
  - `GET requests/{id}` — тела
  - `GET jobs`

`gisMtWorkspace.enable` — истина, если есть организация с `TrueApiIntegrationSettings.Enable`.

- [x] **Step 1: Тест отбора остатков**

В памяти три марки: просроченная в обороте, непросроченная в обороте, просроченная со статусом `RETIRED`. Фильтр `expired=yes` и `introduced=yes` возвращает одну. Имя подставляется из каталога.

- [x] **Step 2: Контроллер и зелёный прогон**

---

### Task 14: Раздел WebApp

**Files:**
- Create: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtView.js` и вкладки `documents`, `marks`, `catalog`, `requests`, `jobs`
- Create: `src/Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js`
- Create: `src/Presentation/WebApp/WebApp/wwwroot/js/services/GisMtMenuService.js` по образцу `VetisMenuService.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/views/index.js` — маршрут `gisMtSettings` открывает `createGisMtView`, не форму адреса
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/config/menu.js` — пункт остаётся id `gisMtSettings`, подпись «ГИС МТ», `requiresGisMt: true`
- Delete после переключения маршрута: `gisMtSettingsView.js`
- Test: `src/tests/WebApp.Tests/gisMtMenu.test.mjs`

**Interfaces:**
- Consumes: `api/gis-mt`
- Produces: вкладки как в спецификации. Фильтры документов — организация и статус. Фильтры остатков — организация, группа, просрочен, в обороте. Задачи опрашиваются раз в 3000 мс через `pollingManager` и снимаются в `onDestruct`.

Поля ввода `view: "text"` с `clear: true`. Кнопка фиксированной ширины стоит в `cols` с пустой колонкой. `Esc` закрывает карточку запроса, `Alt+Enter` не нужен: у карточки нет основного действия, только закрытие.

- [x] **Step 1: Тест меню**

При `gisMtWorkspace.enable === false` пункта нет. При `true` пункт есть и его id — `gisMtSettings`.

- [ ] **Step 2: Вкладки и сервис**

Сверить свойства `tabview`, `datatable`, `datepicker` с документацией Webix через MCP `webix`, не по памяти.

---

### Task 15: Удаление обмена с fmu-api-gis-mt

**Files:**
- Delete: `src/Infrastructure/GisMt/`
- Delete: `src/Core/Application/GisMt/Services/GisMtExchangeService.cs` и интерфейс `IGisMtExchangeService`
- Delete: DTO пакета, которые больше никто не читает: `GisMtConfigurationPacket`, `GisMtRemoteSettings`, `GisMtTokenItem`, `GisMtStatusResponse`, `GisMtManualOperationRequest`, `GisMtManualOperationKind`
- Modify: `Parameters`, `PortableSettings`, `ConfigurationApplicationService` — убрать `gisMtSettings`
- Modify: регистрацию HostApp / WebApi — убрать проект `GisMtExchange` из ссылок и solution
- Оставить: `GisMtDocumentEntity`, `GisMtMarkEntity`, их репозитории, `GisMtLastStatus`, `GisMtConnectedProductGroup`

- [x] **Step 1: Поиск ссылок**

Run: `rg -n "IGisMtClient|GisMtExchange|gisMtSettings|FmuApiGisMt" src`

Каждая оставшаяся ссылка либо удалена, либо переведена на сервисы Task 8–12. `OrganizationController` больше не ставит ручные операции во внешний сервис.

- [x] **Step 2: Сборка и тесты**

Run: `dotnet test src/src.sln -v q`

Expected: PASS, 0 ошибок сборки.

---

## Self-review

- Спека покрыта: настройки организации — Task 1 и 6; интервал групп на сервере и четвёртый цикл — Task 12; акт и пометка — Task 2 и 11; каталог — Task 3 и 10; журнал — Task 4, 9–11, 13; УПД — Task 9; остатки — Task 10; группы по-русски и participants — Task 6 и 8; экраны — Task 13 и 14; удаление приложения — Task 15; колонка статуса — Task 12.
- Постановка на кран, `PACKING`, повтор `error` и репликация в задачи не входят.
- Имена `GisMtReceiptRules.Take`, `BeginSend`, `Fail`, `Complete`, `GtinCatalog.Missing`, `GisMtSchedule.Due` совпадают от Task 2 до Task 12.
