using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.Dto.Responces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Models;

namespace Application.Tests;

public class GisMtLastStatusWriterTests
{
    /// <summary>
    /// Круг идёт минутами: статус пишется в карточку, прочитанную заново, чтобы не затереть
    /// сохранённое с экрана. Выключенное на экране автосписание не должно снова стать включённым.
    /// </summary>
    [Fact]
    public async Task Статус_пишется_в_свежую_карточку()
    {
        var screen = Organization(autoWriteOff: true);
        var repository = new FakeOrganizationRepository(screen);
        var sut = new GisMtLastStatusWriter(repository);
        var status = new GisMtLastStatus { Code = 0, Description = "нет открытых групп", At = DateTime.UtcNow };

        var result = await sut.Write(screen.Id, status);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, repository.Reads);
        Assert.Same(screen, repository.Saved);
        Assert.True(repository.Saved!.GisMtSettings!.AutoWriteOff);
        Assert.Equal("нет открытых групп", repository.Saved.GisMtLastStatus!.Description);
        Assert.Equal(0, repository.Saved.GisMtLastStatus.Code);
    }

    /// <summary>
    /// Ошибка чтения карточки — отказ, статус не пишется.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_не_пишет_статус()
    {
        var repository = new FakeOrganizationRepository(Organization(autoWriteOff: true))
        {
            ReadError = "CouchDB недоступна"
        };
        var sut = new GisMtLastStatusWriter(repository);

        var result = await sut.Write("o1", new GisMtLastStatus());

        Assert.True(result.IsFailure);
        Assert.Equal("CouchDB недоступна", result.Error);
        Assert.Null(repository.Saved);
    }

    /// <summary>
    /// Ошибка сохранения возвращается наружу: воркер пишет её в лог.
    /// </summary>
    [Fact]
    public async Task Ошибка_сохранения_возвращает_отказ()
    {
        var repository = new FakeOrganizationRepository(Organization(autoWriteOff: false))
        {
            UpdateResult = Result.Failure("нет связи")
        };
        var sut = new GisMtLastStatusWriter(repository);

        var result = await sut.Write("o1", new GisMtLastStatus());

        Assert.True(result.IsFailure);
        Assert.Equal("нет связи", result.Error);
    }

    private static OrganizationEntity Organization(bool autoWriteOff) => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtSettings = new OrganizationGisMtSettings { AutoWriteOff = autoWriteOff }
    };

    private sealed class FakeOrganizationRepository(OrganizationEntity card) : IOrganizationRepository
    {
        public int Reads { get; private set; }

        public string? ReadError { get; set; }

        public Result? UpdateResult { get; set; }

        public OrganizationEntity? Saved { get; private set; }

        public Task<Result<OrganizationEntity>> GetById(string id)
        {
            Reads++;
            return Task.FromResult(string.IsNullOrEmpty(ReadError)
                ? Result.Success(card)
                : Result.Failure<OrganizationEntity>(ReadError));
        }

        public Task<Result> Update(OrganizationEntity entity)
        {
            if (UpdateResult is { IsFailure: true } failure)
                return Task.FromResult(failure);

            Saved = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetByInn(string inn) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize) =>
            throw new NotImplementedException();

        public Task<List<OrganizationEntity>> All() => Task.FromResult(new List<OrganizationEntity> { card });
    }
}
