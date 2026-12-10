using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;
using Domain.GisMt.Models;
using Domain.GisMt;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Хранение марок остатка ГИС МТ.
/// </summary>
public interface IGisMtMarkRepository
{
    /// <summary>
    /// Возвращает марку остатка по sGTIN (id документа).
    /// Нет строки — пустой успех. Ошибка чтения — отказ, это не «марка не найдена».
    /// </summary>
    Task<Result<GisMtMarkEntity?>> Get(string id);

    /// <summary>
    /// Сохраняет одну марку остатка.
    /// </summary>
    Task<bool> Save(GisMtMarkEntity entity);

    /// <summary>
    /// Сохраняет пакет марок остатка.
    /// </summary>
    Task<bool> SaveRange(IEnumerable<GisMtMarkEntity> entities);

    /// <summary>
    /// Меняет признак продажи марки остатка по sGTIN.
    /// </summary>
    Task<Result<GisMtMarkEntity>> ChangeState(string sGtin, bool sold);

    /// <summary>
    /// Списанные марки организации, у которых локальный статус всё ещё INTRODUCED.
    /// Чужой ИНН не входит. Ошибка чтения — отказ: пустой список значит, что таких марок нет.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> SoldIntroduced(string organisationInn);

    /// <summary>
    /// Пишет статус, срок и время загрузки после сверки списанной марки.
    /// Пометку снимает, только если строка ещё списана и сверка это разрешила.
    /// Возвращает, сколько пометок снято.
    /// </summary>
    Task<Result<int>> RefreshSold(IEnumerable<GisMtSoldRefresh> rows);

    /// <summary>
    /// Непроданные марки группы со статусом INTRODUCED.
    /// Поиск остатков их не приносит, когда Честный знак уже сменил статус, и локальная строка иначе не обновляется.
    /// Чужой ИНН и чужая группа не входят. Ошибка чтения — отказ.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> UnsoldIntroduced(string organisationInn, string productGroup);

    /// <summary>
    /// Пишет статус, срок и время загрузки непроданной марки. Пометку «списана» не меняет.
    /// Возвращает, сколько статусов перестало быть INTRODUCED.
    /// </summary>
    Task<Result<int>> RefreshStatus(IEnumerable<GisMtSoldRefresh> rows);

    /// <summary>
    /// Сроки годности марок по кодам идентификации: акт хранит только коды, а строка без срока
    /// осталась от акта, сохранённого до появления поля. Кода нет в остатках или срок не заполнен —
    /// в словаре его нет. Ошибка чтения — отказ: пустой словарь значит, что таких марок нет.
    /// </summary>
    Task<Result<Dictionary<string, DateTime>>> Expiries(IEnumerable<string> cises);

    /// <summary>
    /// Коды из списка, которые ещё в обороте и не списаны. Остальные строки акта отправлять нельзя:
    /// Честный знак отклонит документ целиком. Ошибка чтения — отказ: пустой набор значит, что марок нет.
    /// </summary>
    Task<Result<HashSet<string>>> AvailableCises(IEnumerable<string> cises);

    /// <summary>
    /// Просроченные непроданные марки в обороте для отчёта. Пустые ИНН и группа не сужают выборку.
    /// Название берётся из каталога; пустое имя каталога не заменяется на GTIN.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> ExpiredReport(string organisationInn, string productGroup, DateTime utcNow);

    /// <summary>
    /// Итоги просрочки по группам. Пустые ИНН и группа не сужают выборку.
    /// Считается запросом: полный список марок для краткого отчёта не читается.
    /// </summary>
    Task<Result<List<GisMtExpiredTotal>>> ExpiredTotals(string organisationInn, string productGroup, DateTime utcNow);

    /// <summary>
    /// Страница марок одной организации и одной группы. Без обоих отборов страница не строится:
    /// иначе в окно снова попала бы вся просрочка.
    /// </summary>
    Task<Result<GisMtExpiredSlice>> ExpiredReportPage(
        string organisationInn,
        string productGroup,
        int skip,
        int limit,
        DateTime utcNow);

    /// <summary>
    /// Все просроченные марки одной группы для файла. Окно из этих строк таблицу не собирает.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> ExpiredReportGroup(string organisationInn, string productGroup, DateTime utcNow);

    /// <summary>
    /// Просроченные непроданные марки организации в обороте.
    /// Следующая пачка начинается после предыдущей строки, иначе повтор вернул бы те же марки.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> ExpiredUnsold(
        string organisationInn,
        DateTime utcNow,
        int limit,
        DateTime? afterExpire = null,
        string? afterId = null);

    /// <summary>
    /// Марки организации старше срока, вышедшие из оборота: проданные или со статусом не INTRODUCED.
    /// Просроченные в обороте не удаляются: их берёт акт списания. Чужой ИНН в выборку не входит.
    /// Ошибка чтения — отказ: пустой список значит, что удалять нечего.
    /// </summary>
    Task<Result<List<GisMtMarkEntity>>> GetForCleanup(string organisationInn, DateTime olderThanUtc, int limit);

    /// <summary>
    /// Удаляет марку остатка по идентификатору.
    /// </summary>
    Task<bool> Delete(string id);

    /// <summary>
    /// Поиск марок остатка с пагинацией и опциональным отбором по товарной группе.
    /// </summary>
    Task<Result<GisMtMarkSearchResult>> Search(string searchTerm, int page, int pageSize, string? productGroup = null);

    /// <summary>
    /// Страница остатков. Пустая закладка — с начала списка; ответная продолжает выборку по дате загрузки и id.
    /// Ошибка чтения — отказ: пустая страница значит, что строк нет.
    /// Непустой organisationInns сужает выборку этими ИНН: пустой organisationInn иначе читает все фирмы.
    /// </summary>
    Task<Result<GisMtRowsPage<GisMtMarkEntity>>> List(
        string organisationInn,
        string productGroup,
        string search,
        string? bookmark,
        int limit,
        string? expired,
        string? introduced,
        DateTime utcNow,
        IReadOnlyCollection<string>? organisationInns = null);
}
