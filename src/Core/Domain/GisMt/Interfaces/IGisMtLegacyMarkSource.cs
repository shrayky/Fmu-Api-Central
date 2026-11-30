using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Старые марки из базы CouchDB fmu-api-central-gismt-marks.
/// Пустой список — базы нет или в ней нет строк. Выключенная CouchDB — ошибка, перенос не закрывается.
/// </summary>
public interface IGisMtLegacyMarkSource
{
    Task<Result<List<GisMtMarkEntity>>> Read(CancellationToken cancellationToken);
}
