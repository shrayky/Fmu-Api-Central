# Настройки группы в пакете fmu-api-check

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** В пакет инстанса рядом с `fmu-api-check.exe` класть `config.json` (адрес и токен) и `settings.json` группы, а на первом запуске FMU-API подставлять `settings.json` как настройки по умолчанию.

**Architecture:** Текст файла не хранится в полях группы. Это вложение CouchDB `settings.json` на документе группы. Карточка показывает только статус. `CheckerDistributionService` дописывает байты вложения в отдаваемый zip и не трогает шаблон на диске. FMU-API читает `settings.json` рядом с процессом только пока в ProgramData ещё нет своего `config.json`.

**Tech Stack:** .NET 10, xUnit, CouchDB.NET 4.1.0, Webix, `SettingsExchange` в FMU-API.

## Global Constraints

- Оба файла лежат в каталоге `fmu-api-check.exe` внутри zip. Установщик не меняется.
- `config.json` — только `serverAddress` и `token` текущего инстанса.
- `settings.json` — байты вложения группы, без дописывания адреса и токена.
- Нет группы, группа не найдена или вложения нет — в пакете только `config.json`, скачивание успешно.
- Вложение есть, прочитать не удалось — пакет не отдаётся, ошибка `Не удалось прочитать настройки группы`.
- Пустой файл, массив и не-JSON — `Файл настроек должен быть JSON-объектом`, вложение не пишется.
- Нет группы при загрузке и снятии — `Группа не найдена`.
- Повторное снятие вложения не ошибка.
- Сохранение имени, схемы, организаций и канала вложение не трогает.
- На карточке «Группа инстансов», вкладка «Основная», сразу под «Схема настроек»: без файла кнопка «Загрузить настройки»; с файлом статус «Настройки загружены», кнопки «Заменить» и «Убрать». Содержимое файла не показывается. У новой группы кнопок нет, пока карточку не сохранили.
- `POST /api/instanceGroup/{id}/checker-settings`, поле формы `file`. `DELETE /api/instanceGroup/{id}/checker-settings`.
- Первый обмен с Central и схема настроек не меняются. Схема по-прежнему уходит только по «Выгрузить настройки».
- FMU-API импортирует только `settings.json` и только если `%ProgramData%\Automation\FMU-API\config.json` ещё нет. Битый файл пишется в лог, служба стартует с настройками по умолчанию. `config.json` рядом с exe в настройки не переносится.

Задачи 1–5 собираются и тестируются в `d:\Csharp\FMU-API-Central` без правок FMU-API. Задача 6 — в `d:\Csharp\FMU-API`.

---

### Task 1: Загрузка и снятие файла группы

**Files:**
- Create: `src/Core/Domain/Entitys/InstanceGroup/CheckerSettingsAttachment.cs`
- Create: `src/Core/Application/InstanceGroup/Services/CheckerSettingsFile.cs`
- Modify: `src/Core/Domain/Entitys/InstanceGroup/InstanceGroupEntity.cs`
- Modify: `src/Core/Domain/Entitys/InstanceGroup/Dto/InstanceGroupView.cs`
- Modify: `src/Core/Domain/Entitys/Interfaces/IInstanceGroupRepository.cs`
- Modify: `src/Core/Domain/Entitys/InstanceGroup/Interfaces/IInstanceGroupManagerService.cs`
- Modify: `src/Core/Application/InstanceGroup/Services/InstanceGroupManagerService.cs`
- Modify: `src/tests/Application.Tests/InstanceGroupManagerServiceTests.cs`
- Modify: `src/tests/Application.Tests/AlertsConstuctorTests.cs`
- Modify: `src/tests/Application.Tests/OrganizationManagerServiceTests.cs`
- Modify: `src/tests/Application.Tests/InstanceManagerServiceTests.cs`
- Modify: `src/tests/Application.Tests/AlertTemplateRunServiceTests.cs`
- Test: `src/tests/Application.Tests/CheckerSettingsFileTests.cs`

**Interfaces:**
- Consumes: нет
- Produces:
  - `CheckerSettingsAttachment.Name` = `"settings.json"`
  - `CheckerSettingsAttachment.InvalidJsonMessage` = `"Файл настроек должен быть JSON-объектом"`
  - `CheckerSettingsAttachment.GroupNotFoundMessage` = `"Группа не найдена"`
  - `CheckerSettingsAttachment.ReadFailedMessage` = `"Не удалось прочитать настройки группы"`
  - `readonly record struct CheckerSettingsRead(bool Exists, byte[] Content)`
  - `IInstanceGroupRepository.SaveCheckerSettings(string groupId, byte[] content)` → `Task<Result>`
  - `IInstanceGroupRepository.DeleteCheckerSettings(string groupId)` → `Task<Result>`
  - `IInstanceGroupRepository.ReadCheckerSettings(string groupId)` → `Task<Result<CheckerSettingsRead>>`
  - `InstanceGroupEntity.HasCheckerSettings` — `[JsonIgnore]`, в документ CouchDB не пишется
  - `InstanceGroupView.HasCheckerSettings`, JSON-имя `hasCheckerSettings`
  - `IInstanceGroupManagerService.SaveCheckerSettings(string groupId, byte[] content)` → `Task<Result>`
  - `IInstanceGroupManagerService.DeleteCheckerSettings(string groupId)` → `Task<Result>`
  - `CheckerSettingsFile.IsJsonObject(byte[] content)` → `bool`

- [ ] **Step 1: Write the failing test**

`src/tests/Application.Tests/CheckerSettingsFileTests.cs`:

```csharp
using Application.InstanceGroup.Services;

namespace Application.Tests;

public class CheckerSettingsFileTests
{
    [Fact]
    public void Объект_подходит()
    {
        Assert.True(CheckerSettingsFile.IsJsonObject("{\"a\":1}"u8.ToArray()));
    }

    [Fact]
    public void Пустой_массив_и_битый_json_не_подходят()
    {
        Assert.False(CheckerSettingsFile.IsJsonObject([]));
        Assert.False(CheckerSettingsFile.IsJsonObject("[]"u8.ToArray()));
        Assert.False(CheckerSettingsFile.IsJsonObject("{"u8.ToArray()));
    }
}
```

В `InstanceGroupManagerServiceTests` добавить факты:

```csharp
[Fact]
public async Task SaveCheckerSettings_пишет_объект()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа" };
    var sut = CreateSut(repo);
    var body = """{"serverConfig":{"apiIpPort":2599}}"""u8.ToArray();

    var result = await sut.SaveCheckerSettings("g1", body);

    Assert.True(result.IsSuccess);
    var read = await repo.ReadCheckerSettings("g1");
    Assert.True(read.Value.Exists);
    Assert.Equal(body, read.Value.Content);
}

[Fact]
public async Task SaveCheckerSettings_битый_файл_не_пишет()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа" };
    var sut = CreateSut(repo);

    var result = await sut.SaveCheckerSettings("g1", "{"u8.ToArray());

    Assert.True(result.IsFailure);
    Assert.Equal("Файл настроек должен быть JSON-объектом", result.Error);
    Assert.False((await repo.ReadCheckerSettings("g1")).Value.Exists);
}

[Fact]
public async Task SaveCheckerSettings_нет_группы()
{
    var sut = CreateSut(new FakeGroupRepository());

    var result = await sut.SaveCheckerSettings("missing", """{"a":1}"""u8.ToArray());

    Assert.True(result.IsFailure);
    Assert.Equal("Группа не найдена", result.Error);
}

[Fact]
public async Task Create_не_стирает_файл_настроек()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа" };
    var sut = CreateSut(repo);
    var body = """{"a":1}"""u8.ToArray();
    Assert.True((await sut.SaveCheckerSettings("g1", body)).IsSuccess);

    var saved = await sut.Create(new InstanceGroupView { Id = "g1", Name = "Новое имя" });

    Assert.True(saved.IsSuccess);
    Assert.Equal("Новое имя", repo.Store["g1"].Name);
    Assert.Equal(body, (await repo.ReadCheckerSettings("g1")).Value.Content);
}

[Fact]
public async Task SaveCheckerSettings_замена_перезаписывает_байты()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа" };
    var sut = CreateSut(repo);
    await sut.SaveCheckerSettings("g1", """{"a":1}"""u8.ToArray());
    var next = """{"a":2}"""u8.ToArray();

    Assert.True((await sut.SaveCheckerSettings("g1", next)).IsSuccess);
    Assert.Equal(next, (await repo.ReadCheckerSettings("g1")).Value.Content);
}

[Fact]
public async Task DeleteCheckerSettings_снимает_и_повтор_не_ошибка()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа" };
    var sut = CreateSut(repo);
    await sut.SaveCheckerSettings("g1", """{"a":1}"""u8.ToArray());

    Assert.True((await sut.DeleteCheckerSettings("g1")).IsSuccess);
    Assert.False((await repo.ReadCheckerSettings("g1")).Value.Exists);
    Assert.True((await sut.DeleteCheckerSettings("g1")).IsSuccess);
}

[Fact]
public async Task DeleteCheckerSettings_нет_группы()
{
    var result = await CreateSut(new FakeGroupRepository()).DeleteCheckerSettings("missing");

    Assert.True(result.IsFailure);
    Assert.Equal("Группа не найдена", result.Error);
}

[Fact]
public async Task List_отдаёт_признак_файла()
{
    var repo = new FakeGroupRepository();
    repo.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Группа", HasCheckerSettings = true };
    var sut = CreateSut(repo, parameters: new ListParameters());

    var page = await sut.List(1, 10);

    Assert.True(page.Content.Single().HasCheckerSettings);
}
```

`CreateSut` получает необязательный `IParametersService? parameters = null` и передаёт его вместо `new UnusedParametersService()`. `UnusedInstanceRepository.All` возвращает `Result.Success(new List<InstanceEntity>())`.

`FakeGroupRepository` хранит `Dictionary<string, byte[]> Files` отдельно от `Store`. `List` возвращает `Store.Values`. Методы файла:

```csharp
public Task<Result> SaveCheckerSettings(string groupId, byte[] content)
{
    Files[groupId] = content.ToArray();
    return Task.FromResult(Result.Success());
}

public Task<Result> DeleteCheckerSettings(string groupId)
{
    Files.Remove(groupId);
    return Task.FromResult(Result.Success());
}

public Task<Result<CheckerSettingsRead>> ReadCheckerSettings(string groupId)
{
    if (!Files.TryGetValue(groupId, out var content))
        return Task.FromResult(Result.Success(new CheckerSettingsRead(false, [])));

    return Task.FromResult(Result.Success(new CheckerSettingsRead(true, content)));
}
```

В остальные четыре `FakeGroupRepository` добавить те же три метода, каждый `throw new NotImplementedException()`.

`ListParameters`:

```csharp
private sealed class ListParameters : IParametersService
{
    public Task<Parameters> Current() => Task.FromResult(new Parameters());
    public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter "FullyQualifiedName~CheckerSettingsFileTests|FullyQualifiedName~InstanceGroupManagerServiceTests.SaveCheckerSettings_пишет_объект"`

Expected: FAIL, `CheckerSettingsFile` и `SaveCheckerSettings` не найдены.

- [ ] **Step 3: Write minimal implementation**

`src/Core/Domain/Entitys/InstanceGroup/CheckerSettingsAttachment.cs`:

```csharp
namespace Domain.Entitys.InstanceGroup;

public static class CheckerSettingsAttachment
{
    public const string Name = "settings.json";
    public const string InvalidJsonMessage = "Файл настроек должен быть JSON-объектом";
    public const string GroupNotFoundMessage = "Группа не найдена";
    public const string ReadFailedMessage = "Не удалось прочитать настройки группы";
}

public readonly record struct CheckerSettingsRead(bool Exists, byte[] Content);
```

`src/Core/Application/InstanceGroup/Services/CheckerSettingsFile.cs`:

```csharp
using System.Text.Json.Nodes;

namespace Application.InstanceGroup.Services;

public static class CheckerSettingsFile
{
    public static bool IsJsonObject(byte[] content)
    {
        if (content == null || content.Length == 0)
            return false;

        try
        {
            return JsonNode.Parse(content) is JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
```

На `InstanceGroupEntity` добавить:

```csharp
[System.Text.Json.Serialization.JsonIgnore]
public bool HasCheckerSettings { get; set; }
```

На `InstanceGroupView` добавить:

```csharp
[JsonPropertyName("hasCheckerSettings")]
public bool HasCheckerSettings { get; set; }
```

В `IInstanceGroupRepository` три метода из блока Interfaces. В `IInstanceGroupManagerService`:

```csharp
Task<Result> SaveCheckerSettings(string groupId, byte[] content);
Task<Result> DeleteCheckerSettings(string groupId);
```

В `InstanceGroupManagerService`:

```csharp
public async Task<Result> SaveCheckerSettings(string groupId, byte[] content)
{
    if (string.IsNullOrWhiteSpace(groupId))
        return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

    var exist = await _repository.GetById(groupId);
    if (exist.IsFailure)
        return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

    if (!CheckerSettingsFile.IsJsonObject(content))
        return Result.Failure(CheckerSettingsAttachment.InvalidJsonMessage);

    return await _repository.SaveCheckerSettings(groupId, content);
}

public async Task<Result> DeleteCheckerSettings(string groupId)
{
    if (string.IsNullOrWhiteSpace(groupId))
        return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

    var exist = await _repository.GetById(groupId);
    if (exist.IsFailure)
        return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

    return await _repository.DeleteCheckerSettings(groupId);
}
```

В `ToView` добавить `HasCheckerSettings = entity.HasCheckerSettings`. `Apply` это поле и вложение не трогает.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter "FullyQualifiedName~CheckerSettingsFileTests|FullyQualifiedName~InstanceGroupManagerServiceTests"`

Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add src/Core/Domain/Entitys/InstanceGroup/CheckerSettingsAttachment.cs src/Core/Domain/Entitys/InstanceGroup/InstanceGroupEntity.cs src/Core/Domain/Entitys/InstanceGroup/Dto/InstanceGroupView.cs src/Core/Domain/Entitys/Interfaces/IInstanceGroupRepository.cs src/Core/Domain/Entitys/InstanceGroup/Interfaces/IInstanceGroupManagerService.cs src/Core/Application/InstanceGroup/Services/CheckerSettingsFile.cs src/Core/Application/InstanceGroup/Services/InstanceGroupManagerService.cs src/tests/Application.Tests/CheckerSettingsFileTests.cs src/tests/Application.Tests/InstanceGroupManagerServiceTests.cs src/tests/Application.Tests/AlertsConstuctorTests.cs src/tests/Application.Tests/OrganizationManagerServiceTests.cs src/tests/Application.Tests/InstanceManagerServiceTests.cs src/tests/Application.Tests/AlertTemplateRunServiceTests.cs
git commit -m "new: загрузка settings.json на группу инстансов"
```

---

### Task 2: settings.json в пакете

**Files:**
- Modify: `src/Core/Application/Instance/Services/CheckerDistributionService.cs`
- Modify: `src/tests/Application.Tests/CheckerDistributionServiceTests.cs`
- Test: `src/tests/Application.Tests/CheckerDistributionServiceTests.cs`

**Interfaces:**
- Consumes: `IInstanceGroupRepository.ReadCheckerSettings`, `CheckerSettingsAttachment.ReadFailedMessage`, `CheckerSettingsRead`
- Produces: zip-вход `fmu-api-check/{версия}/settings.json` байтами вложения, если `CheckerSettingsRead.Exists`

- [ ] **Step 1: Write the failing test**

В `CheckerDistributionServiceTests` добавить факты. `CreateSut` получает `FakeGroupSettings? groups = null` и передаёт его пятым аргументом конструктора, перед логгером.

```csharp
[Fact]
public async Task Build_кладёт_settings_json_рядом_с_exe()
{
    var dir = Directory.CreateTempSubdirectory();
    try
    {
        var template = Path.Combine(dir.FullName, "update.zip");
        var package = ZipWithFullPackage();
        await File.WriteAllBytesAsync(template, package);
        var body = """{"serverConfig":{"apiIpPort":2599}}"""u8.ToArray();
        var groups = new FakeGroupSettings();
        groups.Files["g1"] = body;
        var sut = CreateSut(WithAddress(), dir.FullName, new FakeUpdates(), new FakeInstances { GroupId = "g1" }, groups);

        var result = await sut.Build("inst-token-1");

        Assert.True(result.IsSuccess);
        using var zip = new ZipArchive(result.Value.Content, ZipArchiveMode.Read);
        var settings = zip.GetEntry("fmu-api-check/12.1/settings.json");
        Assert.NotNull(settings);
        await using var stream = settings.Open();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        Assert.Equal(body, memory.ToArray());
        var config = zip.GetEntry("fmu-api-check/12.1/config.json");
        Assert.NotNull(config);
        await using var configStream = config.Open();
        var json = await JsonSerializer.DeserializeAsync<JsonElement>(configStream);
        Assert.Equal("https://central.example:2579", json.GetProperty("serverAddress").GetString());
        Assert.Equal("inst-token-1", json.GetProperty("token").GetString());
        Assert.Equal(package, await File.ReadAllBytesAsync(template));
    }
    finally
    {
        dir.Delete(true);
    }
}

[Fact]
public async Task Build_без_группы_и_без_файла_не_кладёт_settings_json()
{
    var dir = Directory.CreateTempSubdirectory();
    try
    {
        await File.WriteAllBytesAsync(Path.Combine(dir.FullName, "update.zip"), ZipWithFullPackage());
        var sut = CreateSut(WithAddress(), dir.FullName, new FakeUpdates(), new FakeInstances { GroupId = "g1" });

        var result = await sut.Build("inst-token-1");

        Assert.True(result.IsSuccess);
        using var zip = new ZipArchive(result.Value.Content, ZipArchiveMode.Read);
        Assert.Null(zip.GetEntry("fmu-api-check/12.1/settings.json"));
        Assert.NotNull(zip.GetEntry("fmu-api-check/12.1/config.json"));
    }
    finally
    {
        dir.Delete(true);
    }
}

[Fact]
public async Task Build_ошибка_чтения_файла_группы_не_отдаёт_пакет()
{
    var dir = Directory.CreateTempSubdirectory();
    try
    {
        await File.WriteAllBytesAsync(Path.Combine(dir.FullName, "update.zip"), ZipWithFullPackage());
        var groups = new FakeGroupSettings { FailRead = true };
        var sut = CreateSut(WithAddress(), dir.FullName, new FakeUpdates(), new FakeInstances { GroupId = "g1" }, groups);

        var result = await sut.Build("inst-token-1");

        Assert.True(result.IsFailure);
        Assert.Equal("Не удалось прочитать настройки группы", result.Error);
    }
    finally
    {
        dir.Delete(true);
    }
}
```

`FakeInstances` получает `public string GroupId { get; init; } = string.Empty` и кладёт его в `new InstanceEntity { Id = token, GroupId = GroupId }`.

```csharp
private sealed class FakeGroupSettings : IInstanceGroupRepository
{
    public Dictionary<string, byte[]> Files { get; } = new();
    public bool FailRead { get; init; }

    public Task<Result<CheckerSettingsRead>> ReadCheckerSettings(string groupId)
    {
        if (FailRead)
            return Task.FromResult(Result.Failure<CheckerSettingsRead>("чтение"));

        if (!Files.TryGetValue(groupId, out var content))
            return Task.FromResult(Result.Success(new CheckerSettingsRead(false, [])));

        return Task.FromResult(Result.Success(new CheckerSettingsRead(true, content)));
    }

    public Task<Result> Create(InstanceGroupEntity entity) => throw new NotSupportedException();
    public Task<Result> Update(InstanceGroupEntity entity) => throw new NotSupportedException();
    public Task<Result<InstanceGroupEntity>> GetById(string id) => throw new NotSupportedException();
    public Task<Result> Delete(string id) => throw new NotSupportedException();
    public Task<PaginatedResponse<InstanceGroupEntity>> List(int pageNumber, int pageSize) => throw new NotSupportedException();
    public Task<List<InstanceGroupEntity>> All() => throw new NotSupportedException();
    public Task<List<InstanceGroupEntity>> ByListId(List<string> ids) => throw new NotSupportedException();
    public Task<Result> ClearSettingsSchemaLink(string settingsSchemaId) => throw new NotSupportedException();
    public Task<Result> ClearOrganizationLink(string organizationId) => throw new NotSupportedException();
    public Task<Result> SaveCheckerSettings(string groupId, byte[] content) => throw new NotSupportedException();
    public Task<Result> DeleteCheckerSettings(string groupId) => throw new NotSupportedException();
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter "FullyQualifiedName~CheckerDistributionServiceTests.Build_кладёт_settings_json_рядом_с_exe"`

Expected: FAIL, конструктор не принимает репозиторий групп.

- [ ] **Step 3: Write minimal implementation**

В конструктор `CheckerDistributionService` добавить `IInstanceGroupRepository groups` перед логгером, поле `_groups`. После успешного поиска инстанса и до `BuildGate`:

```csharp
CheckerSettingsRead bundled = new(false, []);
if (!string.IsNullOrEmpty(instance.Value.GroupId))
{
    var read = await _groups.ReadCheckerSettings(instance.Value.GroupId);
    if (read.IsFailure)
        return Result.Failure<CheckerDistributionDownload>(CheckerSettingsAttachment.ReadFailedMessage);

    bundled = read.Value;
}
```

Внутри `ZipArchive`, после записи `config.json` и до закрытия архива:

```csharp
if (bundled.Exists)
{
    var settingsName = ZipDirectoryPrefix(exeEntry.FullName) + CheckerSettingsAttachment.Name;
    foreach (var existing in zip.Entries.Where(item =>
                 item.FullName.Replace('\\', '/').Equals(settingsName, StringComparison.OrdinalIgnoreCase)).ToList())
    {
        existing.Delete();
    }

    var settingsEntry = zip.CreateEntry(settingsName);
    await using var settingsStream = settingsEntry.Open();
    await settingsStream.WriteAsync(bundled.Content);
}
```

Группа без вложения и пустой `GroupId` этот блок пропускают. Шаблон на диске по-прежнему только читается.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter "FullyQualifiedName~CheckerDistributionServiceTests"`

Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add src/Core/Application/Instance/Services/CheckerDistributionService.cs src/tests/Application.Tests/CheckerDistributionServiceTests.cs
git commit -m "new: settings.json группы в пакете fmu-api-check"
```

---

### Task 3: Вложение CouchDB

**Files:**
- Modify: `src/Infrastructure/CouchDb/Repositories/InstanceGroupsRepository.cs`

**Interfaces:**
- Consumes: `CheckerSettingsAttachment.Name`, `CheckerSettingsRead`, `IInstanceGroupRepository.SaveCheckerSettings`, `DeleteCheckerSettings`, `ReadCheckerSettings`
- Produces: вложение `settings.json` на документе `fmu-api-central-instance-group`. `List` выставляет `HasCheckerSettings` по имени вложения. `Update` документа группы вложение не удаляет.

- [ ] **Step 1: Write the failing test**

Отдельного теста CouchDB нет: в `CouchDb.Tests` нет живой базы, контракт уже покрыт фейком в Task 1. Проверка этой задачи — сборка репозитория и прежние тесты Application.

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet build src/Infrastructure/CouchDb/CouchDb.csproj`

Expected: FAIL, `InstanceGroupsRepository` не реализует три новых метода.

- [ ] **Step 3: Write minimal implementation**

В конструктор добавить `IHttpClientFactory` из `services`. Имя файла во временном каталоге обязательно `settings.json`: CouchDB.NET называет вложение по имени файла.

```csharp
public async Task<Result> SaveCheckerSettings(string groupId, byte[] content)
{
    if (!_appState.DbState())
        return Result.Failure(DatabaseUnavailable);

    var directory = Directory.CreateTempSubdirectory("checker-settings");
    var path = Path.Combine(directory.FullName, CheckerSettingsAttachment.Name);
    try
    {
        await File.WriteAllBytesAsync(path, content);
        var response = await _database.ReadItemAsync(groupId);
        if (response == null)
            return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

        await _database.UpsertAttachmentAsync(groupId, response.Rev, path, "application/json");
        return Result.Success();
    }
    finally
    {
        directory.Delete(true);
    }
}

public async Task<Result> DeleteCheckerSettings(string groupId)
{
    if (!_appState.DbState())
        return Result.Failure(DatabaseUnavailable);

    var response = await _database.ReadItemAsync(groupId);
    if (response == null)
        return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

    if (response.Attachments?.Any(item =>
            string.Equals(item.Name, CheckerSettingsAttachment.Name, StringComparison.OrdinalIgnoreCase)) != true)
        return Result.Success();

    await _database.DeleteAttachmentAsync(groupId, response.Rev, CheckerSettingsAttachment.Name);
    return Result.Success();
}

public async Task<Result<CheckerSettingsRead>> ReadCheckerSettings(string groupId)
{
    if (!_appState.DbState())
        return Result.Failure<CheckerSettingsRead>(DatabaseUnavailable);

    var response = await _database.ReadItemAsync(groupId);
    if (response == null)
        return Result.Success(new CheckerSettingsRead(false, []));

    if (response.Attachments?.Any(item =>
            string.Equals(item.Name, CheckerSettingsAttachment.Name, StringComparison.OrdinalIgnoreCase)) != true)
        return Result.Success(new CheckerSettingsRead(false, []));

    var settings = await _parameters.Current();
    var uri = $"{settings.DatabaseConnection.NetAddress.TrimEnd('/')}/{DatabaseNames.InstanceGroup}/{Uri.EscapeDataString(groupId)}/{Uri.EscapeDataString(CheckerSettingsAttachment.Name)}";
    var client = _httpClientFactory.CreateClient(SoftwareUpdateFilesRepository.AttachmentHttpClientName);
    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
    var token = Convert.ToBase64String(Encoding.ASCII.GetBytes(
        $"{settings.DatabaseConnection.UserName}:{settings.DatabaseConnection.Password}"));
    request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
    var http = await client.SendAsync(request);
    if (!http.IsSuccessStatusCode)
        return Result.Failure<CheckerSettingsRead>(CheckerSettingsAttachment.ReadFailedMessage);

    return Result.Success(new CheckerSettingsRead(true, await http.Content.ReadAsByteArrayAsync()));
}
```

В `List` после чтения страницы для каждой записи выставить `HasCheckerSettings` тем же условием по `ReadItemAsync` и `Attachments`. `Create`/`Update` оставить на `SaveDocumentAsync`: удаление вложения оттуда не вызывать.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet build src/Infrastructure/CouchDb/CouchDb.csproj` и `dotnet test src/tests/Application.Tests/Application.Tests.csproj --filter "FullyQualifiedName~CheckerSettingsFileTests|FullyQualifiedName~InstanceGroupManagerServiceTests|FullyQualifiedName~CheckerDistributionServiceTests"`

Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add src/Infrastructure/CouchDb/Repositories/InstanceGroupsRepository.cs
git commit -m "new: вложение settings.json у группы инстансов"
```

---

### Task 4: API загрузки

**Files:**
- Modify: `src/Presentation/WebApi/Controllers/InstanceGroupController.cs`

**Interfaces:**
- Consumes: `IInstanceGroupManagerService.SaveCheckerSettings`, `DeleteCheckerSettings`, сообщения `CheckerSettingsAttachment`
- Produces: `POST /api/instanceGroup/{id}/checker-settings` (поле `file`), `DELETE /api/instanceGroup/{id}/checker-settings`

- [ ] **Step 1: Write the failing test**

Контроллер без своего тестового проекта. Контракт сервиса уже зелёный. Сборка WebApi падает, пока методов контроллера нет только если на них есть вызов. Здесь шаг проверки — сборка после добавления методов. Отдельный красный тест не добавлять.

- [ ] **Step 2: Run test to verify it fails**

Пропустить. Методы новые, старые тесты их не вызывают.

- [ ] **Step 3: Write minimal implementation**

```csharp
[HttpPost("{id}/checker-settings")]
public async Task<IActionResult> UploadCheckerSettings(string id, IFormFile? file)
{
    if (file == null || file.Length == 0)
        return BadRequest(CheckerSettingsAttachment.InvalidJsonMessage);

    using var memory = new MemoryStream();
    await file.CopyToAsync(memory);
    var result = await _manager.SaveCheckerSettings(id, memory.ToArray());
    return result.IsSuccess ? Ok() : BadRequest(result.Error);
}

[HttpDelete("{id}/checker-settings")]
public async Task<IActionResult> DeleteCheckerSettings(string id)
{
    var result = await _manager.DeleteCheckerSettings(id);
    return result.IsSuccess ? Ok() : BadRequest(result.Error);
}
```

В файл контроллера добавить `using Domain.Entitys.InstanceGroup;`. Имя параметра `file` совпадает с полем формы.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet build src/Presentation/WebApi/WebApi.csproj`

Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add src/Presentation/WebApi/Controllers/InstanceGroupController.cs
git commit -m "new: API файла настроек группы"
```

---

### Task 5: Кнопки на карточке группы

**Files:**
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/services/instanceGroupService.js`
- Modify: `src/Presentation/WebApp/WebApp/wwwroot/js/modules/instanceGroup/instanceGroupElementView.js`

**Interfaces:**
- Consumes: `POST` и `DELETE` из Task 4, `hasCheckerSettings` из списка групп
- Produces: блок под полем «Схема настроек» на вкладке «Основная»

- [ ] **Step 1: Write the failing test**

JS-тестов в проекте нет. Проверка — сценарий в браузере в Step 4.

- [ ] **Step 2: Run test to verify it fails**

Пропустить.

- [ ] **Step 3: Write minimal implementation**

В `instanceGroupService.js`:

```javascript
async uploadCheckerSettings(groupId, file) {
    const formData = new FormData();
    formData.append("file", file);
    const data = await this.authService.makeAuthenticatedRequest(
        `${this.apiEndpoint}/${encodeURIComponent(groupId)}/checker-settings`,
        { method: "POST", body: formData }
    );
    if (!data.result)
        throw new Error(data.error);
}

async deleteCheckerSettings(groupId) {
    const data = await this.authService.makeAuthenticatedRequest(
        `${this.apiEndpoint}/${encodeURIComponent(groupId)}/checker-settings`,
        { method: "DELETE" }
    );
    if (!data.result)
        throw new Error(data.error);
}
```

Заголовок `Content-Type` у `FormData` не ставить: его выставляет браузер.

В `instanceGroupElementView.js` запомнить `this._saved = !!editedData.id` до подстановки `newUuid()`. Если `this._saved`, в `elements` вкладки «Основная» после `richselect` схемы добавить блок:

- файла нет: кнопка «Загрузить настройки»
- файл есть (`editedData.hasCheckerSettings`): шаблон «Настройки загружены», кнопки «Заменить» и «Убрать»

Скрытый `input type="file" accept=".json,application/json"`. Выбор файла вызывает `uploadCheckerSettings(this.elementId, file)`, затем показывает статус и прячет «Загрузить настройки». «Убрать» вызывает `deleteCheckerSettings` и возвращает одну кнопку загрузки. Ошибка показывается через `webix.message` с текстом ответа. «Сохранить» по-прежнему шлёт только имя, схему, организации и канал.

- [ ] **Step 4: Run test to verify it passes**

В браузере открыть карточку существующей группы «Царский стол»:

1. Под «Схема настроек» одна кнопка «Загрузить настройки».
2. Загрузить JSON-объект выгрузки FMU-API. Появляется «Настройки загружены», «Заменить» и «Убрать». Текста файла на карточке нет.
3. «Сохранить» имя. Снова открыть группу: статус на месте.
4. «Убрать». Остаётся «Загрузить настройки».
5. Загрузить `[]`. Сообщение «Файл настроек должен быть JSON-объектом», статус не появляется.
6. Новая группа до первого сохранения этих кнопок не показывает.
7. У инстанса этой группы «Скачать файл»: в zip рядом с `fmu-api-check.exe` есть `config.json` с адресом и токеном и `settings.json` с загруженным объектом. После «Убрать» в новом zip `settings.json` нет.

- [ ] **Step 5: Commit**

```bash
git add src/Presentation/WebApp/WebApp/wwwroot/js/services/instanceGroupService.js src/Presentation/WebApp/WebApp/wwwroot/js/modules/instanceGroup/instanceGroupElementView.js
git commit -m "new: статус настроек на карточке группы"
```

---

### Task 6: Первый запуск FMU-API

**Files:**
- Create: `d:\Csharp\FMU-API\src\Infrastructure\ApllicationConfigurationService\BundledSettingsImporter.cs`
- Modify: `d:\Csharp\FMU-API\src\Infrastructure\ApllicationConfigurationService\SimpleParametersService.cs`
- Modify: `d:\Csharp\FMU-API\src\tests\FmuApiApplication.Tests\FmuApiApplication.Tests.csproj`
- Test: `d:\Csharp\FMU-API\src\tests\FmuApiApplication.Tests\BundledSettingsImporterTests.cs`

**Interfaces:**
- Consumes: `SettingsExchange.TryApply`
- Produces:
  - `BundledSettingsImporter.FileName` = `"settings.json"`
  - `BundledSettingsImporter.NeedsBundledImport(bool programDataConfigExists)` → `bool`
  - `BundledSettingsImporter.TryImport(Parameters settings, string executableDirectory, string programDataConfigPath, out string? error)` → `bool` (`true`, если настройки изменены)

- [ ] **Step 1: Write the failing test**

В тестовый проект добавить ссылку на `..\..\Infrastructure\ApllicationConfigurationService\ApplicationConfigurationService.csproj`.

`BundledSettingsImporterTests.cs`:

```csharp
using ApplicationConfigurationService;
using FmuApiDomain.Configuration;

namespace FmuApiApplication.Tests;

public class BundledSettingsImporterTests
{
    [Fact]
    public void Первый_запуск_берёт_settings_json()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), """
                { "serverConfig": { "apiIpPort": 2599 } }
                """);
            File.WriteAllText(Path.Combine(dir.FullName, "config.json"), """
                { "serverConfig": { "apiIpPort": 1111 } }
                """);
            var settings = new Parameters();

            var changed = BundledSettingsImporter.TryImport(
                settings, dir.FullName, Path.Combine(dir.FullName, "program-data", "config.json"), out var error);

            Assert.True(changed);
            Assert.Null(error);
            Assert.Equal(2599, settings.ServerConfig.ApiIpPort);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void Нет_файла_ничего_не_меняет()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new Parameters();

            var changed = BundledSettingsImporter.TryImport(
                settings, dir.FullName, Path.Combine(dir.FullName, "program-data", "config.json"), out var error);

            Assert.False(changed);
            Assert.Null(error);
            Assert.Equal(2578, settings.ServerConfig.ApiIpPort);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void Битый_json_не_меняет_настройки()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), "{");
            var settings = new Parameters();

            var changed = BundledSettingsImporter.TryImport(
                settings, dir.FullName, Path.Combine(dir.FullName, "program-data", "config.json"), out var error);

            Assert.False(changed);
            Assert.False(string.IsNullOrWhiteSpace(error));
            Assert.Equal(2578, settings.ServerConfig.ApiIpPort);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void Уже_есть_config_в_ProgramData_импорт_не_нужен()
    {
        Assert.False(BundledSettingsImporter.NeedsBundledImport(true));
        Assert.True(BundledSettingsImporter.NeedsBundledImport(false));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run из `d:\Csharp\FMU-API`: `dotnet test src/tests/FmuApiApplication.Tests/FmuApiApplication.Tests.csproj --filter FullyQualifiedName~BundledSettingsImporterTests`

Expected: FAIL, тип `BundledSettingsImporter` не найден.

- [ ] **Step 3: Write minimal implementation**

`BundledSettingsImporter.cs`:

```csharp
using FmuApiDomain.Configuration;

namespace ApplicationConfigurationService;

public static class BundledSettingsImporter
{
    public const string FileName = "settings.json";

    public static bool NeedsBundledImport(bool programDataConfigExists) => !programDataConfigExists;

    public static bool TryImport(
        Parameters settings,
        string executableDirectory,
        string programDataConfigPath,
        out string? error)
    {
        error = null;
        var path = Path.Combine(executableDirectory, FileName);
        if (!File.Exists(path))
            return false;

        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(programDataConfigPath), StringComparison.OrdinalIgnoreCase))
            return false;

        var json = File.ReadAllText(path);
        if (!SettingsExchange.TryApply(settings, json, out var changed, out error))
            return false;

        return changed;
    }
}
```

В первом тесте после проверки порта добавить `Assert.True(File.Exists(Path.Combine(dir.FullName, "settings.json")))`.

`SimpleParametersService.InitializeConfiguration`:

```csharp
if (!BundledSettingsImporter.NeedsBundledImport(File.Exists(_configPath)))
{
    LoadConfiguration();
    return;
}

var settings = DefaultConfiguration();
TryImportBundledSettings(settings);
```

`TryImportBundledSettings` берёт каталог `Environment.ProcessPath`, как сейчас `ResolveBundledSettingsPath`, и вызывает `BundledSettingsImporter.TryImport(settings, directory, _configPath, out var error)`. `false` и `error == null` — выйти. `error != null` — лог `Не удалось импортировать настройки из settings.json: {Error}` и выйти. Успех — лог `Настройки импортированы из settings.json` и `SaveConfiguration(settings, true)`. Исключение — лог `Ошибка импорта settings.json рядом с приложением`. Метод `config.json` рядом с exe не открывает. `SidecarConnectionImporter` не менять. `ResolveBundledSettingsPath` удалить: его заменяет `BundledSettingsImporter`.

- [ ] **Step 4: Run test to verify it passes**

Run из `d:\Csharp\FMU-API`: `dotnet test src/tests/FmuApiApplication.Tests/FmuApiApplication.Tests.csproj --filter FullyQualifiedName~BundledSettingsImporterTests`

Expected: PASS

- [ ] **Step 5: Commit**

В репозитории `d:\Csharp\FMU-API`:

```bash
git add src/Infrastructure/ApllicationConfigurationService/BundledSettingsImporter.cs src/Infrastructure/ApllicationConfigurationService/SimpleParametersService.cs src/tests/FmuApiApplication.Tests/BundledSettingsImporterTests.cs src/tests/FmuApiApplication.Tests/FmuApiApplication.Tests.csproj
git commit -m "new: первый запуск берёт settings.json рядом с exe"
```
