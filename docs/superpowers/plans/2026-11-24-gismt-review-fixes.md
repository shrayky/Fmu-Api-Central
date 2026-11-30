# ГИС МТ: размер акта и ошибки ревью — план

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Акт списания берёт размер из общих настроек ГИС МТ (по умолчанию 10 000 строк), повторная загрузка остатков не снимает пометку «списана», а проход с ошибкой не закрывает день и не выпускает тот же код вторым актом.

**Architecture:** Правило размера и правило `Sold` живут в Domain и проверяются без SQLite. Репозиторий марок при `ON CONFLICT` не затирает уже стоящую пометку, пока True API отдаёт `INTRODUCED`. Воркер отмечает день остатков и списания только после пустой ошибки. Хранилище остатков и каталога остаётся файлом `gismt-marks.db`: два отбора по дате CouchDB в одном `_find` не делает. Старые марки из `fmu-api-central-gismt-marks` переносятся один раз, уже стоящий `Sold` не снимается.

**Tech Stack:** .NET 10, xUnit, SQLite, CouchDB.NET, Webix.

**Spec:** `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md`

## Global Constraints

- Живой True API, CouchDB и КриптоПро в тестах не вызываются.
- Суффикс `Async` у своих методов не добавлять.
- Try/catch только на границе прохода. Пустой список и ошибка чтения — разные результаты: ошибка чтения не выглядит как «нечего списывать».
- Коммит не создавать, пока владелец репозитория явно не попросит.
- Размер акта: `ServerSettings.GisMtReceiptLines`, JSON `gisMtReceiptLines`, по умолчанию 10000. Меньше 1 считается 10000.
- Пометка `Sold = true` снимается только `ChangeState(id, false)` после ошибки отправки. Повторный `INTRODUCED` из остатков её не снимает. `RETIRED`, `WRITTEN_OFF` и `markWithdraw` по-прежнему ставят `Sold = true`.
- Вкладка «ГИС МТ», `loadDocuments`, ручные `POST` документов и остатков, текст «Ожидает токен True API» и пауза первого круга уже записаны в спеку. Этот план их не откатывает.

---

### Task 1: Размер акта в общих настройках

**Files:**
- Modify: `src/Core/Domain/Configuration/Options/ServerSettings.cs`
- Modify: `src/Core/Domain/GisMt/GisMtReceipt.cs`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/gisMtTab.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/loadedSettings.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/serverSettings/saveSettings.js`
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs` — читать `ReceiptLines()` и передавать в `Take`
- Test: `src/tests/Domain.Tests/ServerSettingsGisMtIntervalTests.cs`
- Test: `src/tests/Domain.Tests/GisMtReceiptRulesTests.cs`

**Interfaces:**
- Consumes: `GisMtReceiptRules.Take`
- Produces: `ServerSettings.GisMtReceiptLines`, `ServerSettings.ReceiptLines()` → 10000, если значение меньше 1. `Take(marks, reservedCises, utcNow, maxLines)` режет акты по `maxLines`, не по константе 500.

- [ ] **Step 1: Падающие тесты**

`GisMtReceiptLines = 0` даёт `ReceiptLines() == 10000`. `GisMtReceiptLines = 2` даёт 2.

`Take` на трёх просроченных марках одной группы с `maxLines: 2` возвращает два акта: 2 строки и 1. Вызов с `maxLines: 10000` кладёт все три в один акт.

- [ ] **Step 2: Прогон**

Run: `dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --filter FullyQualifiedName~ServerSettingsGisMtIntervalTests|FullyQualifiedName~GisMtReceiptRulesTests -v q`

Expected: FAIL, нет `ReceiptLines` или `Take` не принимает четвёртый аргумент.

- [ ] **Step 3: Реализация**

Константу `MaxLines = 500` удалить. На вкладке «ГИС МТ» число «Строк марок в одном акте списания», пустое значение на экране — 10000. Сохранение пишет поле в `serverSettings` и не затирает интервал групп и сроки журнала. `GisMtWriteOffService` берёт лимит из текущих `ServerSettings`, не из константы 1000: пачка чтения остатков равна этому лимиту, нарезка актов — тоже.

- [ ] **Step 4: Зелёный прогон**

Та же команда. Expected: PASS.

---

### Task 2: Повтор остатков не снимает Sold

**Files:**
- Modify: `src/Infrastructure/Sqlite/GisMt/SqliteGisMtMarkRepository.cs` — `Upsert`
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs` — `Send`
- Test: `src/tests/Sqlite.Tests` — новый тест репозитория на временном файле
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Consumes: `ChangeState(sgtin, sold)`
- Produces: при конфликте `sold = CASE WHEN marks.sold = 1 AND excluded.status = 'INTRODUCED' COLLATE NOCASE AND excluded.sold = 0 THEN 1 ELSE excluded.sold END`. Остальные поля по-прежнему берутся из новой загрузки. Если любой `ChangeState` перед `CreateReceipt` вернул ошибку, акт переводится в `error`, уже поставленные пометки снимаются, документ в Честный знак не уходит.

- [ ] **Step 1: Тест репозитория**

Сохранить марку `Sold = true`, статус `INTRODUCED`. Второй `SaveRange` той же марки со статусом `INTRODUCED` и `Sold = false`. Прочитанная марка остаётся `Sold = true`. Третий `SaveRange` со статусом `RETIRED` ставит `Sold = true` (уже стоит). Новый код со статусом `INTRODUCED` и `Sold = false` сохраняется как непроданный.

- [ ] **Step 2: Тест отправки**

Подставка `ChangeState` на втором коде возвращает ошибку. `CreateReceipt` не вызывается. Акт в статусе `error`. У первого кода подставка получила `true`, затем `false`.

- [ ] **Step 3: Прогон, реализация, зелёный прогон**

Run: `dotnet test src/tests/Sqlite.Tests/Sqlite.Tests.csproj --filter FullyQualifiedName~Sold -- -v q`

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtWriteOffServiceTests -v q`

---

### Task 3: Резерв кодов читается целиком

**Files:**
- Modify: `src/Infrastructure/CouchDb/Repositories/GisMtReceiptRepository.cs` — `Query`
- Modify: `src/Core/Domain/GisMt/Interfaces/IGisMtReceiptRepository.cs` — `ActiveCises` возвращает `Result<List<string>>`
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Produces: `ActiveCises` обходит `_find` с `limit: 100` и `bookmark`, пока страница короче лимита. Ошибка CouchDB или выключенная база — `Result.Failure`. `Run` при этой ошибке не вызывает `Take` и не создаёт акты.

- [ ] **Step 1: Тест**

Подставка `ActiveCises` возвращает отказ «CouchDB недоступна». `Save` акта не вызывается, отчёт — ошибка этого текста.

Вторая подставка отдаёт 30 кодов. Ни один из них не попадает в новый акт, даже если марки просрочены.

- [ ] **Step 2: Прогон, реализация, зелёный прогон**

`Query` больше не подставляет пустой список при неуспехе. `Drafts` при ошибке тоже возвращает пустой успех сейчас: перевести на `Result` и в интерфейсе не глотать ошибку. Вызовов `Drafts` в отправке нет, править только если тест или контроллер его читает.

---

### Task 4: Списание дочитывает марки и старые черновики

**Files:**
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- Modify: `src/Core/Domain/GisMt/Interfaces/IGisMtMarkRepository.cs` — `ExpiredUnsold` → `Result<List<GisMtMarkEntity>>`
- Modify: `src/Infrastructure/Sqlite/GisMt/SqliteGisMtMarkRepository.cs`
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Consumes: `ReceiptLines()` из Task 1, `ActiveCises` из Task 3
- Produces: `Run` читает `ExpiredUnsold` пачками размера `ReceiptLines()`, пока пачка полная. Ошибка чтения — отказ всего прохода, день воркер не закроет (Task 5). При `SendWriteOff` в этом же проходе отправляются все черновики организации, не только что созданные. Нет токена до `BeginSend`: акт не остаётся `draft`. Если он уже сохранён этим проходом — `Fail` и сохранение статуса `error`, пометки нет, код свободен для следующего дня.

- [ ] **Step 1: Тесты**

1. Две полные пачки и короткая третья: `ExpiredUnsold` вызван трижды, в акты попали все марки.
2. В репозитории уже лежит `draft` вчерашнего дня, новых просроченных нет, `SendWriteOff` включён, токен есть. `CreateReceipt` вызывается для этого черновика.
3. `SendWriteOff` включён, токена нет. После прохода акта в статусе `draft` нет.
4. `ExpiredUnsold` вернул отказ. `Save` не вызывается, `Run` — `Result.Failure`.

- [ ] **Step 2: Прогон, реализация, зелёный прогон**

Исключение SQLite в `ExpiredUnsold` больше не превращается в пустой список. Оно возвращает `Result.Failure` с текстом «Не удалось отобрать марки для списания».

---

### Task 5: День остатков и списания закрывается только при успехе

**Files:**
- Modify: `src/Infrastructure/TrueApiIntegration/Workers/GisMtDirectWorker.cs` — `Step`
- Test: `src/tests/Application.Tests/GisMtScheduleTests.cs` или тест воркера, если его можно собрать без хоста. Иначе вынести решение «отмечать ли запуск» в `GisMtSchedule.Stamp(error)` и тестировать его.

**Interfaces:**
- Produces: `GisMtSchedule.Stamp(error)` — истина только когда ошибка пустая или из пробелов. `Step` вызывает `markRun` только при `Stamp == true`. Строка фоновой задачи и `GisMtLastStatus` пишутся и при ошибке.

- [ ] **Step 1: Тест**

Пустая ошибка — отмечать. `"нет открытых товарных групп"` — не отмечать. Пробелы — отмечать.

- [ ] **Step 2: Воркер**

`markRun` перенести под это условие для всех четырёх видов. Иначе сбой остатков в 01:00 закрывает сутки, и повтор сегодня не будет.

- [ ] **Step 3: Прогон**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtScheduleTests -v q`

---

### Task 6: Ошибка группы останавливает УПД, очистка по ИНН

**Files:**
- Modify: `src/Core/Application/GisMt/Services/GisMtDocumentsSyncService.cs`
- Modify: `src/Infrastructure/Sqlite/GisMt/SqliteGisMtMarkRepository.cs` — `GetExpiredForCleanup`
- Test: `src/tests/Application.Tests/GisMtDocumentsSyncTests.cs`

**Interfaces:**
- Produces: первая ошибка `doc/list` или `doc/info` группы прекращает цикл групп. Уже записанные документы этого прохода остаются. Очистка вызывается только если ошибок групп не было. `GetExpiredForCleanup(inn, olderThanUtc, limit)` фильтрует `organisation_inn` в SQL. `Cleanup` повторяет пачки, пока размер пачки равен лимиту.

- [ ] **Step 1: Тест**

Две группы. Список первой возвращает ошибку. Клиент второй группы не вызывается, `Save` документа второй группы не вызывается.

Очистка: в пачке есть чужой ИНН и свой. Удаляется только свой. Метод репозитория в тесте вызывается с ИНН организации.

- [ ] **Step 2: Прогон, реализация, зелёный прогон**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter FullyQualifiedName~GisMtDocumentsSyncTests -v q`

---

### Task 7: Одна страница документов и фильтр статуса акта

**Files:**
- Modify: `src/Presentation/WebApi/Controllers/GisMtController.cs`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtDocumentsTab.js`
- Test: `src/tests/WebApp.Tests/gisMtService.test.mjs` или отдельный тест сборки страницы, если смешивание вынесено из контроллера в `GisMtDocumentPage.Merge`

**Interfaces:**
- Produces: `GisMtDocumentPage.Merge(upd, receipts, page, pageSize)` берёт из обоих списков строки не старше границы предыдущей страницы и возвращает `pageSize` самых новых. Для первой страницы границы нет. Статус акта в JSON — код `draft` / `sending` / `sent` / `error` плюс поле `statusLabel` с русской подписью. Фильтр в CouchDB актов сравнивается с кодом. Экран показывает подпись, в запрос статуса акта кладёт код. Значения фильтра: пусто (все), коды статусов акта и строка статуса УПД как введена.

- [ ] **Step 1: Тест**

60 УПД новее 10 актов. Страница 1 — 50 УПД. Страница 2 содержит оставшиеся 10 УПД и 10 актов, не повтор первых 50. Фильтр `draft` не ищет русское «Черновик».

- [ ] **Step 2: Прогон, реализация, зелёный прогон**

Курсор страницы — дата и номер последней показанной строки, query `before` и `beforeNumber`. Номер страницы без курсора не используется: он и приводил к отбрасыванию второй половины.

---

### Task 8: Журнал групп, подписи и тела ответа

**Files:**
- Modify: `src/Core/Application/GisMt/Services/GisMtProductGroupsRefreshService.cs`
- Modify: `src/Core/Application/GisMt/Services/GisMtWriteOffService.cs`
- Modify: `src/Infrastructure/TrueApiIntegration/Services/GisMtTrueApiClient.cs` — отказ HTTP уже содержит тело; прокинуть его в `Result.Failure` без обрезки до 300, обрезка остаётся в `GisMtReceiptRules.Fail` для поля акта
- Test: `src/tests/Application.Tests/GisMtProductGroupsRefreshTests.cs`
- Test: `src/tests/Application.Tests/GisMtWriteOffServiceTests.cs`

**Interfaces:**
- Consumes: `IGisMtRequestRepository.Add`
- Produces: `Refresh` пишет запись метода `participants` с телом ответа. Отказ подписи пишет метод `lk/documents/create`, `requestBody` — JSON акта, `responseBody` пустой, `error` — текст подписи. Отказ HTTP пишет в `responseBody` тело ответа Честного знака, не только укороченный текст поля `Error` акта.

- [ ] **Step 1: Тесты**

Успешный `Participants` добавляет одну запись журнала с непустым телом ответа. `Sign` вернул ошибку — одна запись, `CreateReceipt` не вызван, в `requestBody` есть `LK_RECEIPT`. `CreateReceipt` вернул отказ с телом `{"error":"x"}` — это тело лежит в `responseBody`.

- [ ] **Step 2: Прогон, реализация, зелёный прогон**

---

### Task 9: Старые марки CouchDB переносятся в SQLite один раз

**Files:**
- Modify: `docs/superpowers/specs/2026-11-18-gismt-direct-true-api-design.md` — раздел «Базы»: марки и каталог GTIN — файл `gismt-marks.db` рядом с `config.json`. CouchDB хранит документы УПД, акты и журнал. База `fmu-api-central-gismt-marks` после переноса не пишется.
- Create: `src/Infrastructure/Sqlite/GisMt/GisMtMarksImport.cs`
- Test: `src/tests/Sqlite.Tests` на временном файле и подставленном источнике строк

**Interfaces:**
- Consumes: чтение `fmu-api-central-gismt-marks` постранично, если база есть и CouchDB включена
- Produces: `GisMtMarksImport.Copy(rows, sqlite)`. Вставка правилом Task 2: уже стоящий `Sold = true` при статусе `INTRODUCED` не снимается. Повторный запуск не плодит вторую копию: тот же `id`. Признак «перенос выполнен» — запись в том же файле SQLite, таблица `import`, ключ `gismt-marks`. Пустая база CouchDB тоже считается выполненным переносом, чтобы каждый старт не ходил в CouchDB.

- [ ] **Step 1: Тест**

Строка CouchDB с `sold: true` и статусом `INTRODUCED` после копирования остаётся проданной. Повторный `Copy` тех же строк не меняет число записей. Второй прогон, когда в SQLite марка уже `Sold = true`, а источник принёс `Sold = false` и `INTRODUCED`, оставляет `true`.

- [ ] **Step 2: Вызов**

Один раз при старте `GisMtDirectWorker` до первого круга, после паузы токенов. Ошибка переноса пишется в лог и не запускает списание в этом процессе, пока перенос не отмечен выполненным: иначе старая пометка потеряна, а новый акт уже уйдёт.

- [ ] **Step 3: Прогон**

Run: `dotnet test src/tests/Sqlite.Tests/Sqlite.Tests.csproj -v q`

---

## Self-review

- Размер акта 10 000 — Task 1, спека уже описывает поле.
- Повторный `INTRODUCED` не снимает `Sold`, отправка не идёт без пометки — Task 2.
- Резерв длиннее 25 и ошибка CouchDB не пускает новые акты — Task 3.
- Все просроченные и старые черновики, черновик без токена не блокирует код навсегда — Task 4.
- День не закрывается ошибкой, пустой список SQLite при исключении — отказ — Task 4 и 5.
- Ошибка одной группы и очистка чужого ИНН — Task 6.
- Страница документов и фильтр «Черновик» — Task 7.
- Журнал `participants`, подписи и тела ответа — Task 8.
- Старые марки CouchDB — Task 9. Возврат остатков в CouchDB в план не входит: отбор просроченных и «в обороте» — два условия по разным полям, `_find` так не фильтрует.
- Постановка на кран, `PACKING` и повтор статуса `error` по-прежнему вне плана.

Дальше эти правки лежат отдельно: `docs/superpowers/plans/2026-11-25-gismt-sold-after-send.md`. Задач 10 и 11 в этом файле больше нет.
