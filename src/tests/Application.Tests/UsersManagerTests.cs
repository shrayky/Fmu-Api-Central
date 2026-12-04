using Application.Users.Services;
using CSharpFunctionalExtensions;
using Domain.Authentication;
using Domain.Authentication.Interfaces;
using Domain.Dto.Responces;
using Domain.Entitys;
using Domain.Entitys.Users.Dto;
using Domain.Entitys.Users.Interfaces;

namespace Application.Tests;

public class UsersManagerTests
{
    /// <summary>
    /// Список не возвращает пароли пользователей.
    /// </summary>
    [Fact]
    public async Task List_не_возвращает_пароли()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity
        {
            Id = "u1",
            Name = "admin",
            Password = "secret"
        };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.List(1, 50);

        var user = Assert.Single(result.Content);
        Assert.Equal("admin", user.Name);
        Assert.Equal(string.Empty, user.Password);
        Assert.True(user.IsLastUser);
    }

    /// <summary>
    /// Два пользователя не помечаются как последние.
    /// </summary>
    [Fact]
    public async Task List_не_помечает_если_пользователей_двое()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "a1", Password = "p" };
        repository.Store["u2"] = new UserEntity { Id = "u2", Name = "a2", Password = "p" };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.List(1, 50);

        Assert.All(result.Content, user => Assert.False(user.IsLastUser));
    }

    /// <summary>
    /// Создание отклоняется, если имя уже занято.
    /// </summary>
    [Fact]
    public async Task Create_отклоняет_дубликат_имени()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "admin", Password = "p" };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u2",
            Name = "admin",
            Password = "q"
        });

        Assert.True(result.IsFailure);
        Assert.Contains("уже существует", result.Error);
    }

    /// <summary>
    /// Создание без пароля отклоняется.
    /// </summary>
    [Fact]
    public async Task Create_требует_пароль()
    {
        var sut = new UsersManagerService(new FakeUserRepository(), new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u1",
            Name = "user",
            Password = ""
        });

        Assert.True(result.IsFailure);
        Assert.Contains("пароль", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Создание без имени отклоняется.
    /// </summary>
    [Fact]
    public async Task Create_требует_имя()
    {
        var sut = new UsersManagerService(new FakeUserRepository(), new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u1",
            Name = "  ",
            Password = "secret"
        });

        Assert.True(result.IsFailure);
        Assert.Contains("имя", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Создание сохраняет имя и пароль.
    /// </summary>
    [Fact]
    public async Task Create_сохраняет_пользователя()
    {
        var repository = new FakeUserRepository();
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u1",
            Name = " user ",
            Password = "secret"
        });

        Assert.True(result.IsSuccess);
        var saved = repository.Store["u1"];
        Assert.Equal("user", saved.Name);
        Assert.Equal("h:secret", saved.Password);
    }

    /// <summary>
    /// Пустой пароль при изменении оставляет прежний.
    /// </summary>
    [Fact]
    public async Task Update_пустой_пароль_не_меняет_существующий()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity
        {
            Id = "u1",
            Name = "admin",
            Password = "old"
        };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Update(new UserView
        {
            Id = "u1",
            Name = "admin",
            Password = ""
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("old", repository.Store["u1"].Password);
    }

    /// <summary>
    /// Нельзя удалить последнего пользователя.
    /// </summary>
    [Fact]
    public async Task Delete_последнего_пользователя_запрещён()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity
        {
            Id = "u1",
            Name = "admin",
            Password = "p"
        };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Delete("u1");

        Assert.True(result.IsFailure);
        Assert.Contains("последнего пользователя", result.Error);
    }

    /// <summary>
    /// Удаление разрешено, если пользователей больше одного.
    /// </summary>
    [Fact]
    public async Task Delete_не_последнего_разрешён()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "admin", Password = "p" };
        repository.Store["u2"] = new UserEntity { Id = "u2", Name = "user", Password = "p" };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Delete("u2");

        Assert.True(result.IsSuccess);
        Assert.False(repository.Store.ContainsKey("u2"));
    }

    /// <summary>
    /// Смена пароля не трогает имя.
    /// </summary>
    [Fact]
    public async Task ChangePassword_меняет_только_пароль()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity
        {
            Id = "u1",
            Name = "admin",
            Password = "old"
        };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.ChangePassword("u1", "secret1");

        Assert.True(result.IsSuccess);
        Assert.Equal("h:secret1", repository.Store["u1"].Password);
        Assert.Equal("admin", repository.Store["u1"].Name);
    }

    /// <summary>
    /// Новая учётка без роли становится пользователем.
    /// </summary>
    [Fact]
    public async Task Create_без_роли_сохраняет_пользователя()
    {
        var repository = new FakeUserRepository();
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u1",
            Name = "cashier",
            Password = "secret"
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(UserRole.User, repository.Store["u1"].Role);
    }

    /// <summary>
    /// Пустые таблицы видимости сохраняются пустыми: это «видеть все», а не «ничего».
    /// </summary>
    [Fact]
    public async Task Create_сохраняет_списки_видимости_без_пустых_строк()
    {
        var repository = new FakeUserRepository();
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Create(new UserView
        {
            Id = "u1",
            Name = "cashier",
            Password = "secret",
            OrganizationIds = [" org-1 ", ""],
            InstanceGroupIds = ["group-1", "group-1"]
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("org-1", Assert.Single(repository.Store["u1"].OrganizationIds));
        Assert.Equal("group-1", Assert.Single(repository.Store["u1"].InstanceGroupIds));

        var listed = await sut.List(1, 50);
        var user = Assert.Single(listed.Content);
        Assert.Equal("org-1", Assert.Single(user.OrganizationIds));
        Assert.Equal("group-1", Assert.Single(user.InstanceGroupIds));
    }

    /// <summary>
    /// Пустая роль в базе показывается как администратор.
    /// </summary>
    [Fact]
    public async Task List_пустую_роль_показывает_как_администратора()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "admin", Password = "p", Role = "" };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.List(1, 50);

        Assert.Equal(UserRole.Administrator, Assert.Single(result.Content).Role);
    }

    /// <summary>
    /// Последнего администратора нельзя понизить, пока нет другого.
    /// </summary>
    [Fact]
    public async Task Update_не_снимает_роль_последнего_администратора()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "admin", Password = "p", Role = UserRole.Administrator };
        repository.Store["u2"] = new UserEntity { Id = "u2", Name = "user", Password = "p", Role = UserRole.User };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Update(new UserView
        {
            Id = "u1",
            Name = "admin",
            Role = UserRole.User
        });

        Assert.True(result.IsFailure);
        Assert.Contains("последнего администратора", result.Error);
        Assert.Equal(UserRole.Administrator, repository.Store["u1"].Role);
    }

    /// <summary>
    /// Последнего администратора нельзя удалить, даже если есть другие пользователи.
    /// </summary>
    [Fact]
    public async Task Delete_последнего_администратора_запрещён()
    {
        var repository = new FakeUserRepository();
        repository.Store["u1"] = new UserEntity { Id = "u1", Name = "admin", Password = "p" };
        repository.Store["u2"] = new UserEntity { Id = "u2", Name = "user", Password = "p", Role = UserRole.User };
        var sut = new UsersManagerService(repository, new FakePasswordHasher());

        var result = await sut.Delete("u1");

        Assert.True(result.IsFailure);
        Assert.Contains("последнего администратора", result.Error);
        Assert.True(repository.Store.ContainsKey("u1"));
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public Dictionary<string, UserEntity> Store { get; } = new();

        public string DatabaseName() => "users";

        public Task<Result<UserEntity>> ByName(string login)
        {
            var user = Store.Values.FirstOrDefault(item => item.Name == login);
            return Task.FromResult(user is null
                ? Result.Failure<UserEntity>($"Не найден пользователь с именем {login}")
                : Result.Success(user));
        }

        public Task<Result<UserEntity>> GetById(string id)
        {
            if (!Store.TryGetValue(id, out var user))
                return Task.FromResult(Result.Failure<UserEntity>($"Не найден пользователь с id {id}"));

            return Task.FromResult(Result.Success(user));
        }

        public Task<Result> Create(UserEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> Update(UserEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> Delete(string id)
        {
            Store.Remove(id);
            return Task.FromResult(Result.Success());
        }

        public Task<PaginatedResponse<UserEntity>> List(int pageNumber, int pageSize)
        {
            var items = Store.Values.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new PaginatedResponse<UserEntity>
            {
                Content = items,
                TotalCount = Store.Count,
                CurrentPage = pageNumber,
                PageSize = pageSize
            });
        }

        public Task<List<UserEntity>> All() => Task.FromResult(Store.Values.ToList());
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => "h:" + password;
        public bool IsHashed(string stored) => stored.StartsWith("h:");
        public bool Verify(string password, string stored)
            => IsHashed(stored) ? stored == "h:" + password : stored == password;
    }
}
