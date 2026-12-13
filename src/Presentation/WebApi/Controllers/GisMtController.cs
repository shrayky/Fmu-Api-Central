using System.Text;
using Application.GisMt.Services;
using Application.Organization.Services;
using CSharpFunctionalExtensions;
using Domain.Authentication;
using Domain.Entitys.Organization.Interfaces;
using Domain.Entitys.SettingsSchema;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.GisMt;

namespace WebApi.Controllers;

/// <summary>
/// Раздел «ГИС МТ»: документы, остатки, каталог GTIN, журнал запросов и фоновые задачи.
/// </summary>
[ApiController]
[Route("/api/gis-mt")]
[Authorize]
public class GisMtController(
    IGisMtDocumentRepository documents,
    IGisMtReceiptRepository receipts,
    IGisMtMarkRepository marks,
    IGtinCatalogRepository catalog,
    IGisMtRequestRepository requests,
    IOrganizationRepository organizations,
    GisMtFilterService filters,
    GisMtWriteOffService writeOff,
    GisMtJobStatus jobs,
    VisibleOrganizations visible) : ControllerBase
{
    private const int PageSize = 50;

    /// <summary>
    /// Список организаций и товарных групп для отборов раздела. Отдельный ответ от каталога организаций:
    /// отбор показывает все фирмы, доступные учётке, а каталог режется размером страницы.
    /// </summary>
    [HttpGet("filters")]
    public async Task<IActionResult> Filters() => Ok(await filters.Filters());

    /// <summary>
    /// Одна страница документов: входящие УПД и акты списания вместе.
    /// </summary>
    [HttpGet("documents")]
    public async Task<IActionResult> Documents(
        [FromQuery] string? organizationInn,
        [FromQuery] string? status,
        [FromQuery] DateTime? before,
        [FromQuery] string? beforeNumber)
    {
        var inn = organizationInn ?? string.Empty;
        var filter = status ?? string.Empty;
        var window = await visible.Inns(inn);
        if (window.None)
            return EmptyRows<GisMtDocumentLine>();

        // Отбор «ожидают статус» относится только к актам: окончательный статус УПД отсекать нечего.
        var awaiting = string.Equals(filter, GisMtDocumentListFilter.AwaitingGisMt, StringComparison.Ordinal);
        var documentsResult = awaiting
            ? Result.Success(new List<GisMtDocumentEntity>())
            : await SearchMany(window, inn, value => documents.Search(value, filter, before, PageSize));
        var receiptsResult = awaiting
            ? await SearchMany(window, inn, value => receipts.SearchAwaitingGisMt(value, before, PageSize))
            : await SearchMany(window, inn, value => receipts.Search(value, filter, before, PageSize));
        var page = GisMtDocumentPage.Open(
            Lines(documentsResult, document => new GisMtDocumentLine
            {
                Kind = "upd",
                Id = document.Id,
                Number = document.Number,
                Date = document.DocDate,
                LoadedAt = document.LoadedAt,
                Status = document.Status,
                StatusLabel = document.Status,
                MarksCount = document.MarksCount,
                OrganisationInn = document.OrganisationInn,
                ProductGroup = document.ProductGroup
            }),
            Lines(receiptsResult, receipt => new GisMtDocumentLine
            {
                Kind = "receipt",
                Id = receipt.Id,
                Number = receipt.Id,
                Date = receipt.UpdatedAt ?? receipt.CreatedAt,
                LoadedAt = receipt.CreatedAt,
                Status = receipt.Status,
                StatusLabel = GisMtReceiptStatus.Label(receipt.Status),
                GisMtStatus = receipt.GisMtStatus,
                GisMtStatusLabel = GisMtCrptStatus.Label(receipt.GisMtStatus),
                MarksCount = receipt.Lines.Count,
                OrganisationInn = receipt.OrganisationInn,
                ProductGroup = receipt.ProductGroup
            }),
            before,
            beforeNumber,
            PageSize);

        if (page.IsFailure)
            return BadRequest(page.Error);

        return Ok(new GisMtRowsPage<GisMtDocumentLine>
        {
            Rows = page.Value,
            HasMore = page.Value.Count == PageSize
        });
    }

    private static Result<IEnumerable<GisMtDocumentLine>> Lines<T>(
        Result<List<T>> result,
        Func<T, GisMtDocumentLine> map) =>
        result.IsFailure
            ? Result.Failure<IEnumerable<GisMtDocumentLine>>(result.Error)
            : Result.Success<IEnumerable<GisMtDocumentLine>>(result.Value.Select(map));

    /// <summary>
    /// Карточка входящего документа: поля и сохранённый ответ doc/info.
    /// </summary>
    [HttpGet("documents/{number}")]
    public async Task<IActionResult> DocumentCard(string number)
    {
        var loaded = await documents.Get(number);
        var error = GisMtDocumentCard.ReadError(loaded);
        if (error is not null)
            return BadRequest(error);

        if (GisMtDocumentCard.IsMissing(loaded))
            return NotFound();

        var document = loaded.Value!;
        if (!await visible.AllowsInn(document.OrganisationInn))
            return NotFound();
        var parties = GisMtDocumentParties.Parse(document.Body);

        return Ok(new
        {
            document.Id,
            document.Number,
            document.DocDate,
            document.Type,
            document.Status,
            document.SenderInn,
            document.ReceiverInn,
            document.ProductGroup,
            ProductGroupName = TrueApiProductGroupCatalog.TitleByName(document.ProductGroup),
            document.OrganisationInn,
            document.MarksCount,
            document.LoadedAt,
            SellerName = parties.SellerName,
            SellerInn = parties.SellerInn,
            SellerKpp = parties.SellerKpp,
            DeliveryAddress = parties.DeliveryAddress,
            document.Body,
            Products = GisMtDocumentProducts.Parse(document.Body)
        });
    }

    /// <summary>
    /// Акт списания: статус, документ ГИС МТ и коды строк.
    /// </summary>
    [HttpGet("receipts/{id}")]
    public async Task<IActionResult> ReceiptCard(string id)
    {
        var loaded = await receipts.Get(id);
        if (loaded.IsFailure)
            return BadRequest(loaded.Error);

        var receipt = loaded.Value;
        if (receipt is null || !await visible.AllowsInn(receipt.OrganisationInn))
            return NotFound();

        var card = await ReceiptCardView(receipt);
        return card.IsFailure ? BadRequest(card.Error) : Ok(card.Value);
    }

    /// <summary>
    /// Отправляет черновик акта сразу, не дожидаясь расписания. В ответе карточка с новым статусом:
    /// отправлен или ошибка с текстом отказа, который проход записал в акт.
    /// </summary>
    [HttpPost("receipts/{id}/send")]
    public async Task<IActionResult> SendReceipt(string id, CancellationToken cancellationToken)
    {
        var loaded = await receipts.Get(id);
        if (loaded.IsFailure)
            return BadRequest(loaded.Error);

        var receipt = loaded.Value;
        if (receipt is null || !await visible.AllowsInn(receipt.OrganisationInn))
            return NotFound();

        if (GisMtReceiptRules.CanSend(receipt))
        {
            var organization = await organizations.GetByInn(receipt.OrganisationInn);
            if (organization.IsFailure)
                return BadRequest(organization.Error);

            // Отказ уже записан в акт полями статуса и ошибки: карточка покажет их.
            await writeOff.SendDraft(organization.Value, receipt, DateTime.UtcNow, cancellationToken);
        }

        var card = await ReceiptCardView(receipt);
        return card.IsFailure ? BadRequest(card.Error) : Ok(card.Value);
    }

    /// <summary>
    /// Проверяет статус отправленного акта в ГИС МТ немедленно, не дожидаясь фонового прохода.
    /// Отказ в обработке возвращает марки в остаток; ответ — карточка с новым статусом.
    /// </summary>
    [HttpPost("receipts/{id}/status")]
    public async Task<IActionResult> CheckReceiptStatus(string id, CancellationToken cancellationToken)
    {
        var loaded = await receipts.Get(id);
        if (loaded.IsFailure)
            return BadRequest(loaded.Error);

        var receipt = loaded.Value;
        if (receipt is null || !await visible.AllowsInn(receipt.OrganisationInn))
            return NotFound();

        if (receipt.Status != GisMtReceiptStatus.Sent || string.IsNullOrEmpty(receipt.GisMtDocumentId))
            return BadRequest("У акта нет отправленного документа ГИС МТ");

        var organization = await organizations.GetByInn(receipt.OrganisationInn);
        if (organization.IsFailure)
            return BadRequest(organization.Error);

        var checkedNow = await writeOff.CheckStatus(
            organization.Value,
            receipt,
            DateTime.UtcNow,
            force: true,
            cancellationToken);

        if (checkedNow.IsFailure)
            return BadRequest(checkedNow.Error);

        var card = await ReceiptCardView(receipt);
        return card.IsFailure ? BadRequest(card.Error) : Ok(card.Value);
    }

    /// <summary>
    /// Дописывает акт, который Честный знак уже принял: статус «отправлен» и пометка «списана».
    /// Повторной отправки нет — документ создан, второй на те же коды отправлять нельзя.
    /// </summary>
    [HttpPost("receipts/{id}/finish")]
    public async Task<IActionResult> FinishReceipt(string id)
    {
        var loaded = await receipts.Get(id);
        if (loaded.IsFailure)
            return BadRequest(loaded.Error);

        var receipt = loaded.Value;
        if (receipt is null || !await visible.AllowsInn(receipt.OrganisationInn))
            return NotFound();

        var finished = await writeOff.Finish(receipt);
        if (finished.IsFailure)
            return BadRequest(finished.Error);

        var card = await ReceiptCardView(receipt);
        return card.IsFailure ? BadRequest(card.Error) : Ok(card.Value);
    }

    /// <summary>
    /// Возвращает акт с ошибкой в черновик: повторная отправка — осознанное решение человека,
    /// потому что при прерванной отправке документ в Честном знаке мог уже создаться.
    /// </summary>
    [HttpPost("receipts/{id}/return")]
    public async Task<IActionResult> ReturnReceipt(string id)
    {
        var loaded = await receipts.Get(id);
        if (loaded.IsFailure)
            return BadRequest(loaded.Error);

        var receipt = loaded.Value;
        if (receipt is null || !await visible.AllowsInn(receipt.OrganisationInn))
            return NotFound();

        var returned = await writeOff.ReturnToDraft(receipt);
        if (returned.IsFailure)
            return BadRequest(returned.Error);

        var card = await ReceiptCardView(receipt);
        return card.IsFailure ? BadRequest(card.Error) : Ok(card.Value);
    }

    /// <summary>
    /// Карточка акта: название и срок годности строк берутся из каталога и остатков —
    /// в акте хранятся только коды.
    /// </summary>
    private async Task<Result<GisMtReceiptCard>> ReceiptCardView(GisMtReceiptEntity receipt)
    {
        var names = await ReceiptLineNames(receipt.Lines);
        if (names.IsFailure)
            return Result.Failure<GisMtReceiptCard>(names.Error);

        var expiries = await ReceiptLineExpiries(receipt.Lines);
        if (expiries.IsFailure)
            return Result.Failure<GisMtReceiptCard>(expiries.Error);

        return Result.Success(new GisMtReceiptCard
        {
            Id = receipt.Id,
            OrganisationInn = receipt.OrganisationInn,
            ProductGroup = receipt.ProductGroup,
            Status = receipt.Status,
            StatusLabel = GisMtReceiptStatus.Label(receipt.Status),
            GisMtDocumentId = receipt.GisMtDocumentId,
            GisMtStatus = receipt.GisMtStatus,
            GisMtStatusLabel = GisMtCrptStatus.Label(receipt.GisMtStatus),
            GisMtStatusText = receipt.GisMtStatusText,
            GisMtStatusCheckedAt = receipt.GisMtStatusCheckedAt,
            Error = receipt.Error,
            CreatedAt = receipt.CreatedAt,
            UpdatedAt = receipt.UpdatedAt,
            Lines = receipt.Lines
                .Select(line => new GisMtReceiptLineCard
                {
                    Name = names.Value.TryGetValue(line.Gtin ?? string.Empty, out var name) ? name : line.Gtin ?? string.Empty,
                    Cis = line.Cis,
                    ExpireDate = line.ExpireDate ?? ExpireDateOf(expiries.Value, line.Cis)
                })
                .ToList()
        });
    }

    /// <summary>
    /// Названия строк акта: в акте хранятся только коды, название приходит из каталога GTIN по коду товара.
    /// Кода нет в каталоге — в колонке остаётся сам GTIN, как в списке остатков.
    /// </summary>
    private async Task<Result<Dictionary<string, string>>> ReceiptLineNames(IEnumerable<GisMtReceiptLine> lines)
    {
        var gtins = lines
            .Select(line => line.Gtin ?? string.Empty)
            .Where(gtin => !string.IsNullOrWhiteSpace(gtin))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (gtins.Count == 0)
            return Result.Success(new Dictionary<string, string>(StringComparer.Ordinal));

        var found = await catalog.Find(gtins);
        if (found.IsFailure)
            return Result.Failure<Dictionary<string, string>>(found.Error);

        return Result.Success(found.Value
            .Where(row => !string.IsNullOrWhiteSpace(row.Name))
            .GroupBy(row => row.Gtin, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Name.Trim(), StringComparer.Ordinal));
    }

    /// <summary>
    /// Сроки строк акта: у нового акта срок уже в строке, у акта без поля он читается из остатков.
    /// Кода в остатках нет — срока в колонке нет: акт старше срока хранения марок.
    /// </summary>
    private async Task<Result<Dictionary<string, DateTime>>> ReceiptLineExpiries(IEnumerable<GisMtReceiptLine> lines)
    {
        var missing = lines
            .Where(line => line.ExpireDate is null && !string.IsNullOrWhiteSpace(line.Cis))
            .Select(line => line.Cis.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (missing.Count == 0)
            return Result.Success(new Dictionary<string, DateTime>(StringComparer.Ordinal));

        return await marks.Expiries(missing);
    }

    private static DateTime? ExpireDateOf(IReadOnlyDictionary<string, DateTime> expiries, string cis) =>
        expiries.TryGetValue(cis ?? string.Empty, out var date) ? date : null;

    /// <summary>
    /// Отчёт просрочки по отборам организации и товарной группы. Поиск и флаги вкладки сюда не входят:
    /// иначе «Просрочен = Нет» опустошил бы отчёт. kind=marks — страница одной группы, иначе итоги.
    /// </summary>
    [HttpGet("reports/expired")]
    public async Task<IActionResult> ExpiredReport(
        [FromQuery] string? organizationInn,
        [FromQuery] string? productGroup,
        [FromQuery] string? kind,
        [FromQuery] int skip = 0,
        [FromQuery] int limit = PageSize)
    {
        var inn = organizationInn ?? string.Empty;
        var group = productGroup ?? string.Empty;
        var moment = DateTime.UtcNow;
        var reportWindow = await visible.Inns(inn);
        if (reportWindow.None)
            return string.Equals(kind, "marks", StringComparison.OrdinalIgnoreCase)
                ? Ok(new GisMtExpiredMarkPage { Rows = [], Total = 0, Skip = Math.Max(0, skip) })
                : Ok(Array.Empty<GisMtExpiredTotal>());

        if (string.Equals(kind, "marks", StringComparison.OrdinalIgnoreCase))
        {
            var pageInn = reportWindow.Unrestricted ? inn : reportWindow.Ids[0];
            var page = await marks.ExpiredReportPage(pageInn, group, skip, limit, moment);
            if (page.IsFailure)
                return BadRequest(page.Error);

            var rows = GisMtExpiredReport.Lines(page.Value.Rows);
            return Ok(new GisMtExpiredMarkPage
            {
                Rows = rows,
                Total = page.Value.Total,
                Skip = Math.Max(0, skip),
                HasMore = Math.Max(0, skip) + rows.Count < page.Value.Total
            });
        }

        if (reportWindow.Unrestricted || reportWindow.Ids.Count == 1)
        {
            var totalsInn = reportWindow.Unrestricted ? inn : reportWindow.Ids[0];
            var totals = await marks.ExpiredTotals(totalsInn, group, moment);
            return totals.IsSuccess ? Ok(totals.Value) : BadRequest(totals.Error);
        }

        var combined = new List<GisMtExpiredTotal>();
        foreach (var reportInn in reportWindow.Ids)
        {
            var part = await marks.ExpiredTotals(reportInn, group, moment);
            if (part.IsFailure)
                return BadRequest(part.Error);
            combined.AddRange(part.Value);
        }

        return Ok(combined);
    }

    /// <summary>
    /// Файл полного отчёта по одной открытой группе. Браузер файл только сохраняет и таблицу из него не строит.
    /// </summary>
    [HttpGet("reports/expired/file")]
    public async Task<IActionResult> ExpiredReportFile(
        [FromQuery] string? format,
        [FromQuery] string? organizationInn,
        [FromQuery] string? productGroup,
        [FromQuery] string? organizationName,
        [FromQuery] string? groupName,
        [FromQuery] string? formedAt,
        CancellationToken cancellationToken)
    {
        var fileInn = organizationInn ?? string.Empty;
        var fileWindow = await visible.Inns(fileInn);
        if (fileWindow.None)
            return NotFound();

        var rows = fileWindow.Unrestricted || fileWindow.Ids.Count == 1
            ? await marks.ExpiredReportGroup(
                fileWindow.Unrestricted ? fileInn : fileWindow.Ids[0],
                productGroup ?? string.Empty,
                DateTime.UtcNow)
            : await ExpiredRows(fileWindow.Ids, productGroup ?? string.Empty);

        if (rows.IsFailure)
            return BadRequest(rows.Error);

        cancellationToken.ThrowIfCancellationRequested();
        var lines = GisMtExpiredReport.Lines(rows.Value);
        var title = "Марки с истекшим сроком годности (полный)";
        var organization = Clip(string.IsNullOrWhiteSpace(organizationName) ? organizationInn : organizationName);
        var group = Clip(string.IsNullOrWhiteSpace(groupName) ? productGroup : groupName);
        var formed = Clip(formedAt);

        if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pdf = GisMtExpiredReportPdf.Build(title, formed, organization, group, lines, cancellationToken);
            if (pdf.IsFailure)
                return BadRequest(pdf.Error);

            return File(pdf.Value, "application/pdf", "gismt-expired.pdf");
        }

        var csv = GisMtExpiredReportFile.Csv(title, formed, organization, group, lines);
        return File(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(csv), "text/csv", "gismt-expired.csv");
    }

    private static string Clip(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= 200 ? text : text[..200];
    }

    private static OkObjectResult EmptyRows<T>() =>
        new(new GisMtRowsPage<T> { Rows = [] });

    private static async Task<Result<List<T>>> SearchMany<T>(
        OrganizationWindow window,
        string requested,
        Func<string, Task<Result<List<T>>>> search)
    {
        if (window.Unrestricted)
            return await search(requested);

        var rows = new List<T>();
        foreach (var inn in window.Ids)
        {
            var part = await search(inn);
            if (part.IsFailure)
                return part;

            rows.AddRange(part.Value);
        }

        return Result.Success(rows);
    }

    private async Task<Result<List<GisMtMarkEntity>>> ExpiredRows(IReadOnlyList<string> inns, string productGroup)
    {
        var rows = new List<GisMtMarkEntity>();
        foreach (var inn in inns)
        {
            var part = await marks.ExpiredReportGroup(inn, productGroup, DateTime.UtcNow);
            if (part.IsFailure)
                return part;

            rows.AddRange(part.Value);
        }

        return Result.Success(rows);
    }

    private async Task<Result<GisMtRowsPage<GisMtRequestEntity>>> RequestPages(
        IReadOnlyList<string> inns,
        int skip,
        int limit)
    {
        var merged = new List<GisMtRequestEntity>();
        var width = Math.Max(0, skip) + Math.Max(1, limit);
        foreach (var inn in inns)
        {
            var part = await requests.Page(new GisMtRequestQuery
            {
                OrganizationId = inn,
                Skip = 0,
                Limit = width
            });
            if (part.IsFailure)
                return Result.Failure<GisMtRowsPage<GisMtRequestEntity>>(part.Error);

            merged.AddRange(part.Value.Rows);
        }

        var page = merged
            .OrderByDescending(item => item.CreatedAt)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, limit) + 1)
            .ToList();
        var hasMore = page.Count > limit;
        if (hasMore)
            page.RemoveAt(page.Count - 1);

        return Result.Success(new GisMtRowsPage<GisMtRequestEntity>
        {
            Rows = page,
            Skip = Math.Max(0, skip),
            HasMore = hasMore
        });
    }

    /// <summary>
    /// Остатки организации. Продолжение — закладка предыдущей страницы. Название приходит соединением с каталогом.
    /// </summary>
    [HttpGet("marks")]
    public async Task<IActionResult> Marks(
        [FromQuery] string? organizationInn,
        [FromQuery] string? productGroup,
        [FromQuery] string? search,
        [FromQuery] string? expired,
        [FromQuery] string? introduced,
        [FromQuery] string? bookmark,
        [FromQuery] int limit = PageSize)
    {
        var now = DateTime.UtcNow;
        var markInn = organizationInn ?? string.Empty;
        var markWindow = await visible.Inns(markInn);
        if (markWindow.None)
            return EmptyRows<GisMtMarkRow>();

        var page = await marks.List(
            markWindow.Unrestricted ? markInn : markWindow.Ids.Count == 1 ? markWindow.Ids[0] : string.Empty,
            productGroup ?? string.Empty,
            search ?? string.Empty,
            bookmark,
            limit,
            expired,
            introduced,
            now,
            markWindow.Unrestricted || markWindow.Ids.Count <= 1 ? null : markWindow.Ids);

        if (page.IsFailure)
            return BadRequest(page.Error);

        var rows = page.Value.Rows
            .Select(mark => new GisMtMarkRow
            {
                Id = mark.Id,
                Cis = mark.Cis,
                SGtin = mark.SGtin,
                Gtin = mark.Gtin,
                Name = mark.ProductName,
                ProductGroup = mark.ProductGroup,
                Status = mark.Status,
                Sold = mark.Sold,
                ExpireDate = mark.ExpireDate,
                InfoLoadedAt = mark.InfoLoadedAt,
                Expired = mark.ExpireDate.HasValue && mark.ExpireDate.Value < now,
                OrganisationInn = mark.OrganisationInn
            })
            .ToList();

        return Ok(new GisMtRowsPage<GisMtMarkRow>
        {
            Rows = rows,
            Bookmark = page.Value.Bookmark,
            HasMore = page.Value.HasMore
        });
    }

    /// <summary>
    /// Страница каталога GTIN с отбором по коду и товарной группе.
    /// </summary>
    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog(
        [FromQuery] string? gtin,
        [FromQuery] string? productGroup,
        [FromQuery] int skip = 0,
        [FromQuery] int limit = PageSize)
    {
        var page = await catalog.Search(
            gtin ?? string.Empty,
            productGroup ?? string.Empty,
            skip,
            limit);

        return page.IsSuccess ? Ok(page.Value) : BadRequest(page.Error);
    }

    /// <summary>
    /// Страница журнала вызовов True API: как журнал Ветис и ЭТрН — по skip/limit.
    /// </summary>
    [HttpGet("requests")]
    public async Task<IActionResult> RequestList(
        [FromQuery] string? organizationInn,
        [FromQuery] int skip = 0,
        [FromQuery] int limit = 50)
    {
        var requestInn = organizationInn ?? string.Empty;
        var requestWindow = await visible.Inns(requestInn);
        if (requestWindow.None)
            return EmptyRows<GisMtRequestRow>();

        var result = requestWindow.Unrestricted || requestWindow.Ids.Count == 1
            ? await requests.Page(new GisMtRequestQuery
            {
                OrganizationId = requestWindow.Unrestricted ? requestInn : requestWindow.Ids[0],
                Skip = skip,
                Limit = limit
            })
            : await RequestPages(requestWindow.Ids, skip, limit);

        if (result.IsFailure)
            return BadRequest(result.Error);

        return Ok(new GisMtRowsPage<GisMtRequestRow>
        {
            Skip = result.Value.Skip,
            HasMore = result.Value.HasMore,
            Rows = result.Value.Rows
                .Select(request => new GisMtRequestRow
                {
                    Id = request.Id,
                    Method = request.Method,
                    Parameters = request.Parameters,
                    OrganisationInn = request.OrganizationId,
                    Completed = request.Completed,
                    Error = request.Error,
                    HasResponse = request.HasResponse,
                    CreatedAt = request.CreatedAt
                })
                .ToList()
        });
    }

    /// <summary>
    /// Тела запроса и ответа одной записи журнала.
    /// </summary>
    [HttpGet("requests/{id}")]
    public async Task<IActionResult> RequestCard(string id)
    {
        var result = await requests.Get(id);
        if (result.IsFailure)
            return BadRequest(result.Error);

        var request = result.Value;
        if (request is null || !await visible.AllowsInn(request.OrganizationId))
            return NotFound();

        return Ok(new
        {
            request.Id,
            request.Method,
            request.Parameters,
            organisationInn = request.OrganizationId,
            request.Completed,
            request.Error,
            request.RequestBody,
            request.ResponseBody,
            request.CreatedAt
        });
    }

    /// <summary>
    /// Строки фоновых задач: последняя запись на организацию и вид работы. Состояние — готовый текст
    /// («Выполняется с 12:47: …»), фаза нужна экрану для подсветки строки.
    /// </summary>
    [HttpGet("jobs")]
    public async Task<IActionResult> JobList()
    {
        var jobWindow = await visible.Inns("");
        var rows = jobs.Current()
            .Where(line => jobWindow.Unrestricted || jobWindow.Ids.Contains(line.Inn))
            .Select(line => new
            {
                line.Inn,
                line.Kind,
                line.Title,
                Phase = line.Phase.ToString(),
                line.State,
                line.Note,
                line.Error,
                line.At,
                line.StartedAt,
                line.NextAt,
                line.IsRunning,
                line.IsSuccess
            })
            .ToList();

        return Ok(rows);
    }

    private sealed class GisMtReceiptCard
    {
        public string Id { get; init; } = string.Empty;

        public string OrganisationInn { get; init; } = string.Empty;

        public string ProductGroup { get; init; } = string.Empty;

        /// <summary>
        /// Название группы для показа: в акте хранится имя API, на экране — русское.
        /// </summary>
        public string ProductGroupName => TrueApiProductGroupCatalog.TitleByName(ProductGroup);

        public string Status { get; init; } = string.Empty;

        public string StatusLabel { get; init; } = string.Empty;

        public string GisMtDocumentId { get; init; } = string.Empty;

        public string GisMtStatus { get; init; } = string.Empty;

        public string GisMtStatusLabel { get; init; } = string.Empty;

        public string GisMtStatusText { get; init; } = string.Empty;

        public DateTime? GisMtStatusCheckedAt { get; init; }

        public string Error { get; init; } = string.Empty;

        public DateTime CreatedAt { get; init; }

        /// <summary>
        /// Дата последней сверки строк акта с остатками: по ней видно, что черновик обработан фоном.
        /// </summary>
        public DateTime? UpdatedAt { get; init; }

        public List<GisMtReceiptLineCard> Lines { get; init; } = [];
    }

    /// <summary>
    /// Строка акта для экрана: название товара, код идентификации и срок годности.
    /// sGTIN и GTIN не показываются: они повторяют КИ и место в таблице занимают.
    /// </summary>
    private sealed class GisMtReceiptLineCard
    {
        public string Name { get; init; } = string.Empty;

        public string Cis { get; init; } = string.Empty;

        public DateTime? ExpireDate { get; init; }
    }

    private sealed class GisMtMarkRow
    {
        public string Id { get; init; } = string.Empty;

        public string Cis { get; init; } = string.Empty;

        public string SGtin { get; init; } = string.Empty;

        public string Gtin { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public string ProductGroup { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public bool Sold { get; init; }

        public DateTime? ExpireDate { get; init; }

        public DateTime InfoLoadedAt { get; init; }

        public bool Expired { get; init; }

        public string OrganisationInn { get; init; } = string.Empty;
    }

    private sealed class GisMtRequestRow
    {
        public string Id { get; init; } = string.Empty;

        public string Method { get; init; } = string.Empty;

        public string Parameters { get; init; } = string.Empty;

        public string OrganisationInn { get; init; } = string.Empty;

        public bool Completed { get; init; }

        public string Error { get; init; } = string.Empty;

        public bool HasResponse { get; init; }

        public long CreatedAt { get; init; }
    }
}
