# DaData Clean cache (SQLite) — спецификация для TDD

Placement: this machine (local), the user named it.

## Цель

Сократить платные вызовы стандартизации DaData (`cleaner.dadata.ru`) при загрузке ЭТрН/ВетИС. Кэшировать только успешный HTTP-разбор (включая «пусто/неуверенно»). Ошибки сети/лимита не кэшировать. Хранилище — отдельный SQLite `dadata-clean.db` в проекте интеграции DaData (не CouchDB).

## Контекст (уже есть)

- Clean вызывается из `DadataSalePointResolver` → `DadataAddressService.Clean` → `IDadataAddressClient.Clean`.
- `DadataLookupCache` — только на один проход загрузки; без синонима следующий опрос снова бьёт API.
- Образец SQLite в репо: `src/Infrastructure/Sqlite` + `gismt-marks.db` через `Folders.CommonApplicationDataFolder`.
- Проект интеграции: `src/Infrastructure/Dadata/`.
- TDD обязательно: сначала падающий тест, потом минимальный код. Суффикс `Async` у своих методов не добавлять.
- Коммиты не делать без разрешения владельца.
- Отвечать и комментировать неочевидное на русском.

## Политика кэша

| Исход Clean | Put в SQLite |
|---|---|
| HTTP 200, qc=0 и house_fias_id | да (fias + канонический address) |
| HTTP 200, неуверенно / пустой дом → `DadataCleanOutcome.Empty` | да (пустой fias) |
| `Result.Failure` (сеть, лимит, прочее) | нет |
| Clean выключен настройками (без сети) | нет |

- Кэшируется разбор адреса, не факт «точку не нашли».
- Ключ: trim + схлопывание внутренних пробелов + сравнение без регистра.
- Сопоставление с точками после hit — как сейчас в `DadataSalePointResolver`.
- Дополнительно: если у организации нет открытых точек, по которым можно сопоставить (с ФИАС или без ФИАС), Clean не вызывать.

## Реализация по слоям

### Domain (`src/Core/Domain/Dadata/`)

Порт кэша, например:

```csharp
public interface IDadataCleanCache
{
    bool TryGet(string address, out DadataCleanCacheEntry entry);
    void Put(string address, DadataCleanCacheEntry entry);
}
```

`DadataCleanCacheEntry`: `FiasId`, `Address` (оба string; пустой FiasId = оплаченный неуверенный разбор).

Нормализацию ключа держать в одном месте (Domain или Application), чтобы SQLite и тесты совпадали.

### Application

1. `DadataAddressService.Clean`:
   - перед клиентом: `TryGet` → вернуть outcome без HTTP;
   - после успешного клиента (и Empty, и Confident): `Put`;
   - после Failure: не `Put`.
2. `DadataSalePointResolver.Resolve`:
   - если нет открытых точек для матча по ФИАС и по стандарту — вернуть `""` без Clean;
   - pass-cache (`DadataLookupCache`) оставить для Failure в одном проходе.
3. DI: порт резолвится из Infrastructure; в тестах Application — фейк в памяти.

### Infrastructure / Dadata (`src/Infrastructure/Dadata/`)

- Пакет `Microsoft.Data.Sqlite`.
- Ссылка на `Shared` (путь к файлу как у марок).
- `SqliteDadataCleanCache` + `Ensure` схемы:

```sql
PRAGMA journal_mode=WAL;
CREATE TABLE IF NOT EXISTS clean_cache (
  address_key TEXT PRIMARY KEY,
  fias_id TEXT NOT NULL,
  address TEXT NOT NULL,
  cached_at TEXT NOT NULL
);
```

- Файл: `Folders.CommonApplicationDataFolder(Manufacture, Name)` + `dadata-clean.db` (рядом с config, как `gismt-marks.db`).
- Регистрация singleton/scoped в `AddDadata()` вместе с текущим HttpClient.
- Ошибка чтения/записи кэша не должна ронять загрузку документов: при сбое SQLite — вести себя как miss (и логировать), Clean по возможности выполнить.

### Не делать

- Кэш Suggest / кнопку «Получить».
- CouchDB.
- Разбор HTTP-статуса баланс vs сеть (failure не кэшируем).
- Коммит / push.
- Markdown-доки сверх этой спеки, если не нужны для сборки.

## Порядок TDD

1. Написать/расширить тесты из перечня ниже — прогон, они падают.
2. Минимальный код до зелёного.
3. Рефакторинг при зелёных тестах.
4. Прогнать затронутые тестовые проекты (`Application.Tests`, новый/существующий проект тестов SQLite DaData).

## Перечень необходимых тестов

### A. Нормализация ключа (Domain или Application.Tests)

1. Краевые пробелы и разный регистр дают один ключ.
2. Несколько внутренних пробелов схлопываются в один (одинаковый ключ).
3. Разный смысл адресов («Ленина 1» vs «Ленина 2») — разные ключи.

### B. `DadataAddressService` + фейк-кэш (Application.Tests)

4. Hit кэша с ФИАС — клиент Clean не вызывается, outcome из кэша.
5. Hit кэша с пустым ФИАС (Empty) — клиент не вызывается, Confident=false.
6. Miss + успешный Confident — один вызов клиента, `Put` с fias и address.
7. Miss + успешный неуверенный (qc≠0) — один вызов, `Put` с пустым fias.
8. Miss + Failure клиента — клиент вызван, `Put` не вызывался.
9. Выключенный Clean / нет секрета — без клиента и без Put (как сейчас).

### C. `DadataSalePointResolver` / загрузка ЭТрН и ВетИС (Application.Tests)

10. Нет открытых точек организации — Clean не вызывается.
11. Есть точки, но только закрытые — Clean не вызывается.
12. Две загрузки одного адреса после успешного 200 (Confident или Empty) — один Clean (обновить/заменить тест `Load_две_загрузки_без_синонима_дают_два_вызова` в ЭТрН; аналог для ВетИС если есть).
13. Failure на первой загрузке, успех на второй — два вызова (failure не в SQLite).
14. Hit кэша с ФИАС и одна точка — uid и синоним как сейчас.
15. Hit с Empty — точка не подбирается, синоним не пишется.
16. Pass-cache: два документа одного прохода с одним адресом — один Clean (регрессия).

### D. SQLite-хранилище (новый `src/tests/Dadata.Tests` или рядом с Dadata)

17. Put + TryGet после нового открытия файла — данные на месте.
18. Put Empty (пустой fias) переживает переоткрытие.
19. Перезапись того же ключа обновляет fias/address.
20. Разные ключи не пересекаются.
21. Путь/схема: повторный `Ensure` идемпотентен (WAL + CREATE IF NOT EXISTS).

### E. Регрессии, которые должны остаться зелёными

- Существующие `DadataAddressServiceTests`, `DadataAddressReaderTests`.
- Сценарии ЭТрН/ВетИС: совпадение адреса без DaData; выключенный флаг; уверенный дом + одна точка; неуверенный без подбора по стандарту; ошибка стандартизации сохраняет накладную без точки.

## Критерий готовности

- Все тесты из перечня A–D написаны и зелёные.
- Затронутые проекты тестов проходят.
- В отчёте: список изменённых файлов, какие тесты добавлены/изменены, команды прогона и результат.
- Код без коммита.

## Файлы-ориентиры

- `src/Core/Application/Dadata/DadataAddressService.cs`
- `src/Core/Application/Dadata/DadataSalePointResolver.cs`
- `src/Core/Application/Dadata/DadataLookupCache.cs`
- `src/Infrastructure/Dadata/DadataAddressClient.cs`
- `src/Infrastructure/Dadata/DadataRegistration.cs`
- `src/Infrastructure/Sqlite/SqliteRegistration.cs` (образец пути)
- `src/tests/Application.Tests/DadataAddressServiceTests.cs`
- `src/tests/Application.Tests/EtrnIncomingLoadServiceTests.cs`
- `src/tests/Application.Tests/VetisIncomingLoadServiceTests.cs`
- `src/tests/Application.Tests/Fakes/DadataFakes.cs`
- `docs/superpowers/specs/2026-11-16-dadata-fias-design.md`
