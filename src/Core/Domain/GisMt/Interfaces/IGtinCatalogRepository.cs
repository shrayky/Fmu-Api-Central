using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Общий каталог GTIN: какие коды уже сохранены и запись новых строк.
/// </summary>
public interface IGtinCatalogRepository
{
    /// <summary>
    /// Сохранённые коды из списка. Ошибка чтения — отказ: пустой успех значит, что таких кодов нет.
    /// </summary>
    Task<Result<List<string>>> Existing(IEnumerable<string> gtins);

    Task<bool> AddRange(IEnumerable<GtinCatalogEntity> entities);

    /// <summary>
    /// Строки каталога по кодам. Ошибка чтения — отказ: пустой успех значит, что таких кодов нет.
    /// </summary>
    Task<Result<List<GtinCatalogEntity>>> Find(IEnumerable<string> gtins);

    /// <summary>
    /// Страница каталога с отбором по GTIN и товарной группе, догрузка по skip/limit.
    /// Ошибка чтения — отказ: пустая страница значит, что строк нет.
    /// </summary>
    Task<Result<GisMtRowsPage<GtinCatalogEntity>>> Search(string gtin, string productGroup, int skip, int limit);
}
