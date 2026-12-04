using System.Text.Json;
using Application.Organization.Services;
using Domain.Authentication;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Configuration;
using Domain.Dto.Responces;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.Interfaces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Dto;
using Domain.Entitys.Organization.Interfaces;
using Domain.Etrn;
using Domain.GisMt;
using Domain.GisMt.Models;
using Domain.TrueApiIntegration;
using Domain.TrueApiIntegration.Interfaces;

namespace Application.Tests;

public class OrganizationManagerServiceTests
{
    /// <summary>
    /// Список отдаёт маску, сущность в репозитории не меняется.
    /// </summary>
    [Fact]
    public async Task List_маскирует_пароль_TrueApi()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Enable = true,
                Password = "true-api-secret",
                DigitalSignature = "thumbprint"
            }
        };
        var sut = CreateSut(repository);

        var result = await sut.List(1, 50);

        var view = Assert.Single(result.Content);
        Assert.Equal(SecretMask.Placeholder, view.TrueApiIntegrationSettings.Password);
        Assert.Equal("true-api-secret", repository.Store["o1"].TrueApiIntegrationSettings.Password);
        Assert.Equal("thumbprint", view.TrueApiIntegrationSettings.DigitalSignature);
    }

    /// <summary>
    /// Заполненный список организаций оставляет в странице только выбранные.
    /// </summary>
    [Fact]
    public async Task List_прячет_организации_вне_списка()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["a"] = new OrganizationEntity { Id = "a", Name = "А" };
        repository.Store["b"] = new OrganizationEntity { Id = "b", Name = "Б" };
        var sut = CreateSut(repository, visibility: new FixedVisibility(VisibilityScope.From(["a"], [])));

        var result = await sut.List(1, 50);

        Assert.Equal("a", Assert.Single(result.Content).Id);
        Assert.Equal(1, result.TotalCount);
    }

    /// <summary>
    /// Список отдаёт маску пароля и API-ключа Ветис, в документе оба значения остаются.
    /// </summary>
    [Fact]
    public async Task List_маскирует_пароль_Ветис()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings
            {
                Enable = true,
                BasicPassword = "vetis-secret",
                ApiKey = "key"
            }
        };
        var sut = CreateSut(repository);

        var result = await sut.List(1, 50);

        var view = Assert.Single(result.Content);
        var vetis = view.VetisSettings;
        Assert.NotNull(vetis);
        Assert.Equal(SecretMask.Placeholder, vetis.BasicPassword);
        Assert.Equal(SecretMask.Placeholder, vetis.ApiKey);
        Assert.True(vetis.Enable);
        Assert.Equal("vetis-secret", repository.Store["o1"].VetisSettings.BasicPassword);
        Assert.Equal("key", repository.Store["o1"].VetisSettings.ApiKey);
    }

    /// <summary>
    /// Маска и пустой пароль Ветис не затирают сохранённый. Новый API-ключ записывается.
    /// </summary>
    [Fact]
    public async Task Update_не_затирает_пароль_Ветис()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings { BasicPassword = "vetis-secret", ApiKey = "old" }
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings(),
            VetisSettings = new OrganizationVetisSettings
            {
                BasicPassword = SecretMask.Placeholder,
                ApiKey = "new-key"
            }
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("vetis-secret", repository.Store["o1"].VetisSettings.BasicPassword);
        Assert.Equal("new-key", repository.Store["o1"].VetisSettings.ApiKey);
    }

    /// <summary>
    /// Сохранение без вкладки Ветис не присылает vetisSettings. Пустой объект из разбора не должен стирать реквизиты.
    /// </summary>
    [Fact]
    public async Task Update_без_ветис_в_json_не_стирает_сохранённое()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings
            {
                Enable = true,
                ApiKey = "key",
                BasicLogin = "user",
                BasicPassword = "vetis-secret",
                IssuerId = "issuer",
                InitiatorLogin = "operator",
                IncomingFrom = "2026-01-01",
                Enterprises =
                [
                    new OrganizationEnterprise
                    {
                        Guid = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                        Name = "Склад",
                        Participates = true
                    }
                ]
            }
        };
        var sut = CreateSut(repository);
        var json = """{"id":"o1","name":"Новое имя","inn":"1234567890","trueApiIntegrationSettings":{"enable":false}}""";
        var data = JsonSerializer.Deserialize<OrganizationView>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var result = await sut.Update(data!);

        Assert.True(result.IsSuccess);
        Assert.Equal("Новое имя", repository.Store["o1"].Name);
        var saved = repository.Store["o1"].VetisSettings;
        Assert.True(saved.Enable);
        Assert.Equal("key", saved.ApiKey);
        Assert.Equal("user", saved.BasicLogin);
        Assert.Equal("vetis-secret", saved.BasicPassword);
        Assert.Equal("issuer", saved.IssuerId);
        Assert.Equal("operator", saved.InitiatorLogin);
        Assert.Equal("2026-01-01", saved.IncomingFrom);
        Assert.Equal("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", Assert.Single(saved.Enterprises).Guid);
    }

    [Fact]
    public async Task Update_не_пишет_организацию_с_нулевой_задержкой_автогашения()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings { AutoQuenchDelayHours = 2 }
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings { AutoQuench = true, AutoQuenchDelayHours = 0 }
        });

        Assert.True(result.IsFailure);
        Assert.Contains("больше нуля", result.Error);
        Assert.False(repository.Store["o1"].VetisSettings.AutoQuench);
        Assert.Equal(2, repository.Store["o1"].VetisSettings.AutoQuenchDelayHours);
    }

    [Fact]
    public async Task Update_сохраняет_автогашение_организации()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890"
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings
            {
                AutoQuench = true,
                AutoQuenchDelayHours = 6,
                AutoQuenchFrom = "08:15",
                AutoQuenchTo = "16:45"
            }
        });

        Assert.True(result.IsSuccess);
        Assert.True(repository.Store["o1"].VetisSettings.AutoQuench);
        Assert.Equal(6, repository.Store["o1"].VetisSettings.AutoQuenchDelayHours);
        Assert.Equal("08:15", repository.Store["o1"].VetisSettings.AutoQuenchFrom);
        Assert.Equal("16:45", repository.Store["o1"].VetisSettings.AutoQuenchTo);
        var listed = (await sut.List(1, 50)).Content.Single().VetisSettings!;
        Assert.True(listed.AutoQuench);
        Assert.Equal(6, listed.AutoQuenchDelayHours);
        Assert.Equal("08:15", listed.AutoQuenchFrom);
        Assert.Equal("16:45", listed.AutoQuenchTo);
    }

    [Fact]
    public async Task Update_не_пишет_организацию_с_перевёрнутым_окном_автогашения()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings { AutoQuenchFrom = "09:00", AutoQuenchTo = "17:00" }
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            VetisSettings = new OrganizationVetisSettings
            {
                AutoQuench = true,
                AutoQuenchDelayHours = 2,
                AutoQuenchFrom = "18:00",
                AutoQuenchTo = "09:00"
            }
        });

        Assert.True(result.IsFailure);
        Assert.Contains("Рабочий день", result.Error);
        Assert.False(repository.Store["o1"].VetisSettings.AutoQuench);
        Assert.Equal("09:00", repository.Store["o1"].VetisSettings.AutoQuenchFrom);
        Assert.Equal("17:00", repository.Store["o1"].VetisSettings.AutoQuenchTo);
    }

    /// <summary>
    /// Срок x-api-key хранится в документе организации и виден в списке.
    /// </summary>
    [Fact]
    public async Task List_отдаёт_срок_x_api_key()
    {
        var until = new DateTime(2026, 10, 14, 18, 0, 0, DateTimeKind.Local);
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            XApiKeyExpiresAt = until
        };
        var sut = CreateSut(repository);

        var result = await sut.List(1, 50);

        var view = Assert.Single(result.Content);
        Assert.Equal(until, view.XApiKeyExpiresAt);
    }

    /// <summary>
    /// Удаление организации снимает её из списков групп.
    /// </summary>
    [Fact]
    public async Task Delete_убирает_организацию_из_групп()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var groups = new FakeGroupRepository();
        groups.Store["g1"] = new InstanceGroupEntity
        {
            Id = "g1",
            Name = "Группа",
            OrganizationIds = ["o1", "o2"]
        };
        var sut = CreateSut(repository, groups);

        var result = await sut.Delete("o1");

        Assert.True(result.IsSuccess);
        Assert.False(repository.Store.ContainsKey("o1"));
        Assert.Equal(["o2"], groups.Store["g1"].OrganizationIds);
    }

    /// <summary>
    /// POST с маской не затирает пароль True API.
    /// </summary>
    [Fact]
    public async Task Update_не_затирает_пароль_если_маска()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Enable = true,
                Password = "true-api-secret"
            }
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Enable = true,
                Password = SecretMask.Placeholder
            }
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("true-api-secret", repository.Store["o1"].TrueApiIntegrationSettings.Password);
    }

    /// <summary>
    /// Явная новая строка перезаписывает пароль True API.
    /// </summary>
    [Fact]
    public async Task Update_принимает_новый_пароль()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Password = "true-api-secret"
            }
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Password = "new-true-api"
            }
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("new-true-api", repository.Store["o1"].TrueApiIntegrationSettings.Password);
    }

    /// <summary>
    /// Срок кэша берётся из сессии Честного знака, а не из фиксированных 8 часов.
    /// </summary>
    [Fact]
    public async Task Token_сохраняет_uuid_и_срок_сессии()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "7700000000",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings
            {
                Enable = true,
                Password = "pwd",
                DigitalSignature = "serial"
            }
        };
        var liveUntil = new DateTime(2026, 10, 10, 7, 0, 0, DateTimeKind.Local);
        var state = new RecordingApplicationState();
        var sut = new OrganizationManagerService(
            repository,
            new SessionTrueApiAuthService(new TrueApiSession("123e4567-e89b-12d3-a456-426655440000", liveUntil)),
            state,
            new FakeGroupRepository(),
            new FakeEtrnSync(),
            new FakeSalePointUsage());

        var result = await sut.Token("7700000000");

        Assert.True(result.IsSuccess);
        Assert.Equal("123e4567-e89b-12d3-a456-426655440000", result.Value.Token);
        Assert.Equal(liveUntil, result.Value.Expired);
        Assert.Equal("123e4567-e89b-12d3-a456-426655440000", state.SavedToken);
        Assert.Equal(liveUntil, state.SavedUntil);
    }

    /// <summary>
    /// Пустой uid выдаёт сервер, поля обрезаются, пустой синоним не сохраняется.
    /// </summary>
    [Fact]
    public async Task Update_сохраняет_торговые_точки_и_выдаёт_uid()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints =
            [
                new SalePoint
                {
                    Name = " Склад ",
                    Address = " Москва, Ленина, 1 ",
                    FiasId = " fias-1 ",
                    Aliases =
                    [
                        new SalePointAlias { Address = " Мск, Ленинский 1 " },
                        new SalePointAlias { Address = "   " }
                    ]
                }
            ]
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        var point = Assert.Single(repository.Store["o1"].SalePoints);
        Assert.Equal("Склад", point.Name);
        Assert.Equal("Москва, Ленина, 1", point.Address);
        Assert.Equal("fias-1", point.FiasId);
        Assert.False(point.Closed);
        Assert.Equal(36, point.Uid.Length);
        var alias = Assert.Single(point.Aliases);
        Assert.Equal("Мск, Ленинский 1", alias.Address);
        Assert.Equal(36, alias.Uid.Length);
    }

    /// <summary>
    /// Сохранение без вкладки не присылает salePoints. Пустой список из разбора не должен стирать справочник.
    /// </summary>
    [Fact]
    public async Task Update_без_salePoints_в_json_не_стирает_справочник()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = [new SalePoint { Uid = "p1", Name = "Склад", Address = "Москва, Ленина, 1" }]
        };
        var sut = CreateSut(repository);
        var view = JsonSerializer.Deserialize<OrganizationView>(
            """{"id":"o1","name":"Орг","inn":"1234567890"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var result = await sut.Update(view);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        Assert.Equal("p1", Assert.Single(repository.Store["o1"].SalePoints).Uid);
    }

    [Fact]
    public async Task Update_не_принимает_совпавший_адрес_открытых_точек()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints =
            [
                new SalePoint { Name = "Склад", Address = "Москва, Ленина, 1" },
                new SalePoint { Name = "Магазин", Address = " москва, ленина, 1 " }
            ]
        });

        Assert.True(result.IsFailure);
        Assert.Contains("уже указан у открытой точки", result.Error);
        Assert.Empty(repository.Store["o1"].SalePoints);
    }

    [Fact]
    public async Task Update_разрешает_совпадение_с_закрытой_точкой()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints =
            [
                new SalePoint { Name = "Старый", Address = "Москва, Ленина, 1", Closed = true },
                new SalePoint { Name = "Новый", Address = "Москва, Ленина, 1" }
            ]
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        Assert.Equal(2, repository.Store["o1"].SalePoints.Count);
    }

    [Fact]
    public async Task Update_не_сохраняет_точку_без_названия()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = [new SalePoint { Name = "  ", Address = "Москва, Ленина, 1" }]
        });

        Assert.True(result.IsFailure);
        Assert.Equal("Укажите название торговой точки", result.Error);
    }

    [Fact]
    public async Task List_отдаёт_закрытую_точку_с_признаком()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = [new SalePoint { Uid = "p1", Name = "Старый", Address = "Москва, Ленина, 1", Closed = true }]
        };
        var sut = CreateSut(repository);

        var listed = await sut.List(1, 50);

        var point = Assert.Single(Assert.Single(listed.Content).SalePoints!);
        Assert.True(point.Closed);
        Assert.Equal("p1", point.Uid);
    }

    /// <summary>
    /// Синоним сохраняется и возвращается в карточке: по нему подбирается точка у поставщика.
    /// </summary>
    [Fact]
    public async Task Update_возвращает_синоним_точки_в_карточке()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var saved = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints =
            [
                new SalePoint
                {
                    Name = "Склад",
                    Address = "Москва, Ленина, 1",
                    Aliases = [new SalePointAlias { Address = "Мск, Ленинский 1" }]
                }
            ]
        });
        var listed = await sut.List(1, 50);

        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error : "");
        var point = Assert.Single(Assert.Single(listed.Content).SalePoints!);
        Assert.Equal("Мск, Ленинский 1", Assert.Single(point.Aliases).Address);
    }

    [Fact]
    public async Task Update_не_удаляет_точку_с_документами()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = [new SalePoint { Uid = "p1", Name = "Склад", Address = "Москва, Ленина, 1" }]
        };
        var usage = new FakeSalePointUsage();
        usage.Used.Add(("o1", "p1"));
        var sut = CreateSut(repository, usage: usage);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = []
        });

        Assert.True(result.IsFailure);
        Assert.Contains("используют входящие документы", result.Error);
        Assert.Single(repository.Store["o1"].SalePoints);
    }

    [Fact]
    public async Task Update_удаляет_неиспользованную_точку()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = [new SalePoint { Uid = "p1", Name = "Склад", Address = "Москва, Ленина, 1" }]
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            SalePoints = []
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        Assert.Empty(repository.Store["o1"].SalePoints);
    }

    private sealed class FakeSalePointUsage : ISalePointUsage
    {
        public HashSet<(string OrganizationId, string Uid)> Used { get; } = [];

        public Task<Result<bool>> UsedAsync(string organizationId, string salePointUid) =>
            Task.FromResult(Result.Success(Used.Contains((organizationId, salePointUid))));
    }

    private sealed class FakeOrganizationRepository : IOrganizationRepository
    {
        public Dictionary<string, OrganizationEntity> Store { get; } = new();

        public Task<Result> Create(OrganizationEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> Update(OrganizationEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<OrganizationEntity>> GetById(string id)
        {
            if (!Store.TryGetValue(id, out var entity))
                return Task.FromResult(Result.Failure<OrganizationEntity>($"Не найдена организация с id {id}"));

            return Task.FromResult(Result.Success(entity));
        }

        public Task<Result<OrganizationEntity>> GetByInn(string inn)
        {
            var entity = Store.Values.FirstOrDefault(item => item.Inn == inn);
            return Task.FromResult(entity is null
                ? Result.Failure<OrganizationEntity>($"Не найдена организация с ИНН {inn}")
                : Result.Success(entity));
        }

        public Task<Result> Delete(string id)
        {
            Store.Remove(id);
            return Task.FromResult(Result.Success());
        }

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize)
        {
            var items = Store.Values.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new PaginatedResponse<OrganizationEntity>
            {
                Content = items,
                TotalCount = Store.Count,
                CurrentPage = pageNumber,
                PageSize = pageSize
            });
        }

        public Task<List<OrganizationEntity>> All() => Task.FromResult(Store.Values.ToList());
    }

    [Fact]
    public async Task Update_сохраняет_подключения_ЭТрН()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection { Id = "c1", Type = EtrnOperatorType.Saby, Name = "СБИС", Enable = true }
            ]
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        var connection = Assert.Single(repository.Store["o1"].EtrnConnections);
        Assert.Equal("c1", connection.Id);
        Assert.Equal(EtrnOperatorType.Saby, connection.Type);
        Assert.True(connection.Enable);
        Assert.Equal(EtrnConnection.DefaultIncomingFrom, connection.IncomingFrom);
    }

    [Fact]
    public async Task Update_сохраняет_идентификатор_ЭДО_только_у_Saby()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection { Id = "saby", Type = EtrnOperatorType.Saby, Name = "СБИС", EdoId = " 2BE-ours " },
                new EtrnConnection { Id = "ofd", Type = EtrnOperatorType.Ofd, Name = "Платформа ЭТрН", EdoId = "2BE-ours" }
            ]
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        var stored = repository.Store["o1"].EtrnConnections;
        Assert.Equal("2BE-ours", stored.Single(item => item.Id == "saby").EdoId);
        Assert.Equal("", stored.Single(item => item.Id == "ofd").EdoId);
    }

    [Fact]
    public async Task Update_смена_даты_начала_сбрасывает_пару_опроса()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection
                {
                    Id = "c1",
                    Type = EtrnOperatorType.Saby,
                    Name = "СБИС",
                    Enable = true,
                    IncomingFrom = "2026-09-01"
                }
            ]
        };
        var sync = new FakeEtrnSync();
        sync.Store["c1"] = new EtrnSyncState
        {
            Id = EtrnSyncState.BuildId("c1"),
            OrganizationId = "o1",
            ConnectionId = "c1",
            EventId = "e1",
            DocumentId = "d1",
            EventAt = "11.10.2026 12.00.00"
        };
        var sut = CreateSut(repository, sync: sync);

        var same = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection
                {
                    Id = "c1",
                    Type = EtrnOperatorType.Saby,
                    Name = "СБИС",
                    Enable = true,
                    IncomingFrom = "2026-09-01"
                }
            ]
        });

        Assert.True(same.IsSuccess, same.IsFailure ? same.Error : "");
        Assert.Equal("e1", sync.Store["c1"].EventId);
        Assert.Equal("d1", sync.Store["c1"].DocumentId);

        var moved = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection
                {
                    Id = "c1",
                    Type = EtrnOperatorType.Saby,
                    Name = "СБИС",
                    Enable = true,
                    IncomingFrom = "2026-10-01"
                }
            ]
        });

        Assert.True(moved.IsSuccess, moved.IsFailure ? moved.Error : "");
        Assert.Equal("2026-10-01", repository.Store["o1"].EtrnConnections[0].IncomingFrom);
        Assert.Equal("", sync.Store["c1"].EventId);
        Assert.Equal("", sync.Store["c1"].DocumentId);
        Assert.Equal("", sync.Store["c1"].EventAt);
    }

    [Fact]
    public async Task Update_без_поля_подключений_не_стирает_ЭТрН()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection { Id = "c1", Type = EtrnOperatorType.Saby, Name = "СБИС", Enable = true }
            ]
        };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Новое имя",
            Inn = "1234567890"
        });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error : "");
        Assert.Single(repository.Store["o1"].EtrnConnections);
    }

    /// <summary>
    /// Секреты старой авторизации Платформы ЭТрН не пишутся и не восстанавливаются: токен идёт по сертификату.
    /// </summary>
    [Fact]
    public async Task Update_стирает_старые_секреты_площадки()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection
                {
                    Id = "ofd-1",
                    Type = EtrnOperatorType.Ofd,
                    Name = "Платформа ЭТрН",
                    Enable = true,
                    SubscriberId = "2775225",
                    ApiKey = "ofd-secret",
                    ClientId = "old-client",
                    ClientSecret = "client-secret",
                    KeycloakUrl = "https://old.example",
                    Realm = "old-realm"
                },
                new EtrnConnection
                {
                    Id = "saby-1",
                    Type = EtrnOperatorType.Saby,
                    Name = "СБИС",
                    Enable = true,
                    ApiKey = "saby-must-stay"
                }
            ]
        };
        var sut = CreateSut(repository);

        var saved = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            EtrnConnections =
            [
                new EtrnConnection
                {
                    Id = "ofd-1",
                    Type = EtrnOperatorType.Ofd,
                    Name = "Площадка Север",
                    Enable = true,
                    SubscriberId = " 2775225 ",
                    ApiKey = "new-secret",
                    ClientId = " new-client ",
                    ClientSecret = "new-client-secret",
                    KeycloakUrl = "https://new.example",
                    Realm = "new-realm",
                    ApiUrl = " https://api.example/ "
                },
                new EtrnConnection
                {
                    Id = "fresh",
                    Type = EtrnOperatorType.Ofd,
                    Name = "Второе",
                    Enable = false,
                    ApiKey = "",
                    ClientSecret = "не должно сохраниться"
                }
            ]
        });

        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error : "");
        var stored = repository.Store["o1"].EtrnConnections ?? [];
        var kept = Assert.Single(stored, item => item.Id == "ofd-1");
        Assert.Equal("", kept.ApiKey);
        Assert.Equal("2775225", kept.SubscriberId);
        Assert.Equal("new-client", kept.ClientId);
        Assert.Equal("", kept.ClientSecret);
        Assert.Equal("", kept.KeycloakUrl);
        Assert.Equal("", kept.Realm);
        Assert.Equal("https://api.example", kept.ApiUrl);
        var fresh = Assert.Single(stored, item => item.Id == "fresh");
        Assert.Equal("", fresh.ApiKey);
        Assert.Equal("", fresh.ClientSecret);

        var listed = await sut.List(1, 50);
        var viewConnections = Assert.Single(listed.Content).EtrnConnections;
        Assert.NotNull(viewConnections);
        var view = Assert.Single(viewConnections, item => item.Id == "ofd-1");
        Assert.Equal("", view.ApiKey);
        Assert.Equal("", view.ClientSecret);
        Assert.Equal("new-client", view.ClientId);
        Assert.Equal("", view.KeycloakUrl);
        Assert.Equal("", view.Realm);
    }

    /// <summary>
    /// Группа из True API приходит без русского имени — во view подставляется название из справочника.
    /// Уже заполненное имя не заменяется, сохранённая группа не меняется.
    /// </summary>
    [Fact]
    public async Task List_подставляет_русское_имя_группы_из_справочника()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            GisMtProductGroups =
            [
                new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "" },
                new GisMtConnectedProductGroup { Code = 12, Name = "water", GroupName = "Вода из источника" }
            ]
        };
        var sut = CreateSut(repository);

        var view = Assert.Single((await sut.List(1, 50)).Content);

        Assert.Equal("Молочная продукция", view.GisMtProductGroups[0].GroupName);
        Assert.Equal("Вода из источника", view.GisMtProductGroups[1].GroupName);
        Assert.Equal("", repository.Store["o1"].GisMtProductGroups[0].GroupName);
    }

    /// <summary>
    /// Нули и неразобранное время из формы приводятся к умолчаниям до записи и возвращаются во view.
    /// </summary>
    [Fact]
    public async Task Update_нормализует_настройки_ГИС_МТ()
    {
        var repository = new FakeOrganizationRepository();
        repository.Store["o1"] = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var sut = CreateSut(repository);

        var result = await sut.Update(new OrganizationView
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings(),
            GisMtSettings = new OrganizationGisMtSettings
            {
                AutoWriteOff = true,
                LoadDocuments = false,
                DocumentsPollIntervalMinutes = 0,
                DocumentsSyncDays = 0,
                MarkRetentionDays = 0,
                WriteOffTime = "25:99",
                StockLoadTime = "01:30"
            }
        });

        Assert.True(result.IsSuccess);

        var stored = repository.Store["o1"].GisMtSettings;
        Assert.True(stored.AutoWriteOff);
        Assert.False(stored.LoadDocuments);
        Assert.Equal(10, stored.DocumentsPollIntervalMinutes);
        Assert.Equal(1, stored.DocumentsSyncDays);
        Assert.Equal(365, stored.MarkRetentionDays);
        Assert.Equal("05:00", stored.WriteOffTime);
        Assert.Equal("01:30", stored.StockLoadTime);

        var view = Assert.Single((await sut.List(1, 50)).Content);
        Assert.Equal(10, view.GisMtSettings.DocumentsPollIntervalMinutes);
        Assert.Equal("01:30", view.GisMtSettings.StockLoadTime);
        Assert.False(view.GisMtSettings.LoadDocuments);
    }

    private static OrganizationManagerService CreateSut(
        FakeOrganizationRepository repository,
        FakeGroupRepository? groups = null,
        FakeEtrnSync? sync = null,
        FakeSalePointUsage? usage = null,
        ICurrentVisibility? visibility = null)
        => new(
            repository,
            new FakeTrueApiAuthService(),
            new FakeApplicationState(),
            groups ?? new FakeGroupRepository(),
            sync ?? new FakeEtrnSync(),
            usage ?? new FakeSalePointUsage(),
            visibility);

    private sealed class FakeGroupRepository : IInstanceGroupRepository
    {
        public Dictionary<string, InstanceGroupEntity> Store { get; } = new();

        public Task<Result> Create(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result<InstanceGroupEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<InstanceGroupEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<InstanceGroupEntity>> All() => Task.FromResult(Store.Values.ToList());

        public Task<List<InstanceGroupEntity>> ByListId(List<string> ids) => throw new NotImplementedException();

        public Task<Result> ClearSettingsSchemaLink(string settingsSchemaId)
            => throw new NotImplementedException();

        public Task<Result> ClearOrganizationLink(string organizationId)
        {
            foreach (var group in Store.Values)
                group.OrganizationIds.RemoveAll(id => id == organizationId);

            return Task.FromResult(Result.Success());
        }

        public Task<Result> SaveCheckerSettings(string groupId, byte[] content)
            => throw new NotImplementedException();

        public Task<Result> DeleteCheckerSettings(string groupId)
            => throw new NotImplementedException();

        public Task<Result<CheckerSettingsRead>> ReadCheckerSettings(string groupId)
            => throw new NotImplementedException();

        public Task<Result<bool>> HasCheckerSettings(string groupId)
            => throw new NotImplementedException();
    }

    private sealed class FakeEtrnSync : IEtrnSyncStateRepository
    {
        public Dictionary<string, EtrnSyncState> Store { get; } = new();

        public Task<Result<EtrnSyncState?>> Find(string connectionId)
        {
            Store.TryGetValue(connectionId, out var state);
            return Task.FromResult(Result.Success(state));
        }

        public Task<Result> Save(EtrnSyncState state)
        {
            Store[state.ConnectionId] = state;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FakeTrueApiAuthService : ITrueApiAuthService
    {
        public Task<Result<TrueApiSession>> GenerateToken(string inn, string password, string signatureNumber)
            => Task.FromResult(Result.Failure<TrueApiSession>("не используется в тесте"));

        public Task<Result<TrueApiSession>> GenerateXApiKey(string inn, string password, string signatureNumber)
            => Task.FromResult(Result.Failure<TrueApiSession>("не используется в тесте"));
    }

    private sealed class SessionTrueApiAuthService : ITrueApiAuthService
    {
        private readonly TrueApiSession _session;

        public SessionTrueApiAuthService(TrueApiSession session) => _session = session;

        public Task<Result<TrueApiSession>> GenerateToken(string inn, string password, string signatureNumber)
            => Task.FromResult(Result.Success(_session));

        public Task<Result<TrueApiSession>> GenerateXApiKey(string inn, string password, string signatureNumber)
            => Task.FromResult(Result.Failure<TrueApiSession>("не используется в тесте"));
    }

    private sealed class RecordingApplicationState : IApplicationState
    {
        public string SavedToken { get; private set; } = string.Empty;
        public DateTime SavedUntil { get; private set; }

        public void DbStateUpdate(bool isOnline) { }
        public bool DbState() => true;
        public void UpdateNeedRestart(bool need) { }
        public bool NeedRestart() => false;

        public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil)
        {
            SavedToken = token;
            SavedUntil = lifeUntil;
        }

        public TrueApiToken TrueApiToken(string inn) => new();
        public IReadOnlyList<TrueApiToken> TrueApiTokens() => [];
        public void UpdateXApiKey(string inn, string key, DateTime lifeUntil) { }
        public TrueApiToken XApiKey(string inn) => new();
        public IReadOnlyList<TrueApiToken> XApiKeys() => [];
        public void PostponeXApiKey(string inn, DateTime nextAttempt) { }
        public DateTime? XApiKeyPostponedUntil(string inn) => null;
        public void ClearXApiKeyPostpone(string inn) { }
        public void MarkGisMtPushPending() { }
        public bool GisMtPushPending() => false;
        public void ClearGisMtPushPending() { }
    }

    private sealed class FakeApplicationState : IApplicationState
    {
        public void DbStateUpdate(bool isOnline) { }
        public bool DbState() => true;
        public void UpdateNeedRestart(bool need) { }
        public bool NeedRestart() => false;
        public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil) { }
        public TrueApiToken TrueApiToken(string inn) => new();
        public IReadOnlyList<TrueApiToken> TrueApiTokens() => [];
        public void UpdateXApiKey(string inn, string key, DateTime lifeUntil) { }
        public TrueApiToken XApiKey(string inn) => new();
        public IReadOnlyList<TrueApiToken> XApiKeys() => [];
        public void PostponeXApiKey(string inn, DateTime nextAttempt) { }
        public DateTime? XApiKeyPostponedUntil(string inn) => null;
        public void ClearXApiKeyPostpone(string inn) { }
        public void MarkGisMtPushPending() { }
        public bool GisMtPushPending() => false;
        public void ClearGisMtPushPending() { }
    }
}
