# AGENTS.md

Правила для работы в этом репозитории. Их читает любой агент, не только Cursor. Дополняют `.cursor/rules/`.

## Именование асинхронных методов

Суффикс `Async` не используем. Метод, возвращающий `Task` или `Task<T>`, называется по действию без суффикса.

```csharp
// ❌ BAD
Task<Result> ProbeAsync(FrontolConnectionSettings connection, CancellationToken cancellationToken);

// ✅ GOOD
Task<Result> Probe(FrontolConnectionSettings connection, CancellationToken cancellationToken);
```

Асинхронность метода видна по типу возвращаемого значения, дублировать её в имени не нужно. Так написано большинство методов в репозитории.

Методы с суффиксом `Async`, которые уже есть в проекте, не переименовываем: это отдельная задача, а не побочная правка по ходу другой работы. Методы платформы и библиотек (`SendAsync`, `OpenAsync`, `ReadAsync`) сохраняют свои имена.

## Комментарии

Комментировать классы и интерфейсы (на русском). У методов, свойств и конструкторов не писать комментарии, которые повторяют имя или очевидны из сигнатуры.

```csharp
// ❌ BAD
/// <summary>
/// Создаёт HttpClient с адресом и авторизацией CouchDB.
/// </summary>
private Result<HttpClient> CreateAuthorizedClient(CouchDbConnection connection)

// ✅ GOOD
/// <summary>
/// Применяет настройки подключения к конфигурации ноды CouchDB.
/// </summary>
public class CouchDbConfigurationService : ICouchDbConfigurationService
{
    private Result<HttpClient> CreateAuthorizedClient(CouchDbConnection connection)
```

## Индексы CouchDB

Mango-запрос с `sort` CouchDB выполняет только по индексу, чьи поля совпадают с `sort` с начала и в одном направлении. Иначе `_find` отвечает `400 no_usable_index`. Индексы объявлены в `DatabaseIndexes`, запрос собирается рядом с репозиторием (`GisMtReceiptQuery`, `MangoSort`). Поля документа в индексе и в запросе пишутся с префиксом `data.`: в базе лежит `UniversalDocument`.

Сервис индексов создаёт индекс, только если такого имени ещё нет. Поля у существующего имени не меняются — для другого набора полей нужно новое имя. Уже созданный индекс попутно не переименовываем.

### Сортировка и отбор

Равенства отбора стоят в индексе и в `sort` перед полем сортировки. На каждое сочетание отборов — свой индекс, включая страницу без отбора: ей нужен индекс из одного поля сортировки. Само поле сортировки входит в селектор. Для даты и строки это `$gt: null`, для времени в секундах — граница диапазона (`$gte` / `$lte`). `$exists` индекс не использует.

```csharp
// ❌ BAD — sort только по времени, индекс начинается с ИНН: no_usable_index
selector["data.organisationInn"] = inn;
selector["data.createdAt"] = new Dictionary<string, object> { ["$gt"] = null! };
sort: data.createdAt desc
// индекс: data.organisationInn, data.createdAt

// ❌ BAD — $exists CouchDB по индексу не считает
selector["data.createdAt"] = new Dictionary<string, object> { ["$exists"] = true };

// ✅ GOOD — те же поля и то же направление, что у receipt-inn-created-at-idx
selector["data.organisationInn"] = inn;
selector["data.createdAt"] = new Dictionary<string, object> { ["$gt"] = null! };
sort: data.organisationInn desc, data.createdAt desc
// индекс: data.organisationInn, data.createdAt
```

### Что в индекс не входит

`$regex` в селекторе для `sort` не годится. Подстрока остаётся в запросе без сортировки, порядок наводится в памяти — так ищутся остатки и каталог GTIN.

```csharp
// ❌ BAD — подстрока вместе с sort
selector["data.gtin"] = new Dictionary<string, object> { ["$regex"] = code };
sort: data.gtin asc

// ✅ GOOD — запрос без sort, порядок после чтения
selector["data.gtin"] = new Dictionary<string, object> { ["$regex"] = code };
rows.OrderBy(row => row.Gtin)
```

Диапазон в одном запросе — только по последнему полю индекса. Два диапазона по разным полям CouchDB не считает: второй отбор делается в памяти. Так у очистки марок: в запрос уходит `data.infoLoadedAt`, срок годности проверяется после чтения.

Новый отбор со `sort` сопровождается индексом в `DatabaseIndexes` и тестом в `CouchDb.Tests`: поля `sort` совпадают с полями этого индекса. Образец — `GisMtMangoQueriesTests`.

## Коммиты

Коммит нельзя делать без разрешения владельца репозитория. Отдельная ветка такого разрешения не даёт: без него изменения остаются в рабочем дереве.

## Интерфейс Webix

### Источник правды в документации

Компоненты, их свойства и допустимые значения сверяются с документацией Webix через MCP-сервер `webix` (`https://docs.webix.com/mcp`, инструменты `mcp__webix__*`). Если сервер недоступен — по `docs.webix.com`, но не по памяти.

### Раскладка

Элемент с фиксированной шириной (`width`) в `rows` сжимает всю форму до этой ширины. Такой элемент ставят в `cols` и оставляют пустую колонку, чтобы строка заняла доступную ширину.

```javascript
// ❌ BAD
rows: [
    { view: "button", value: "Получить", width: 140 },
]

// ✅ GOOD
rows: [
    {
        cols: [
            { view: "button", value: "Получить", width: 140 },
            {},
        ],
    },
]
```

### Поля ввода

Строковое поле (`view: "text"`) делается с кнопкой очистки: `clear: true`.

### Текст в таблице

Webix рисует значение ячейки как разметку. В коде маркировки встречаются `&`, `<` и `>`. Колонка с таким текстом задаёт `template` и пропускает значение через `webix.template.escape`. Без шаблона ломается строка таблицы.

```javascript
// ❌ BAD
{ id: "cis", header: "КИ", fillspace: true }

// ✅ GOOD
{ id: "cis", header: "КИ", fillspace: true, template: (row) => webix.template.escape(row.cis ?? "") }
```

### Горячие клавиши

`Esc` закрывает текущее модальное окно, `Alt+Enter` выполняет его основное действие (ОК, Сохранить, Выбрать). Пока окно открыто, эти клавиши не должны срабатывать в окне под ним.

## Размер загружаемых файлов

У каждой загрузки файла свой предел в байтах. Общий потолок Kestrel, в том числе лимит дампа базы, предел конкретного действия не заменяет.

- Предел задаётся на действии и проверяется до чтения файла в память.
- Файл больше предела не сохраняется. Ответ — ошибка этого действия, не разбор содержимого.
- `RequestSizeLimit` считает весь запрос, вместе с полями multipart. Если из-за этого файл на самом пределе не доходит до действия, у запроса оставляют небольшой запас, а точный размер файла проверяют отдельно.
- Число предела своё у каждого файла: дамп базы — 100 МБ, шаблон настроек группы и архив подписи — 2 МБ.
