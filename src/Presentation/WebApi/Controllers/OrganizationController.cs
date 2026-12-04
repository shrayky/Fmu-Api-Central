using Application.Dadata;
using Application.Etrn;
using Application.GisMt.Services;
using Application.SalePoints;
using Application.Vetis;
using Domain.Etrn;
using Domain.Entitys.Organization.Dto;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Domain.Vetis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;

namespace WebApi.Controllers;

[ApiController]
[Route("/api/[controller]")]
[Authorize]
[RequireVisibleOrganization]
public class OrganizationController : ControllerBase
{
    private readonly IOrganizationManagerService _manager;
    private readonly VetisProbeService _vetis;
    private readonly EtrnProbeService _etrn;
    private readonly ISalePointUsage _salePoints;
    private readonly DadataAddressService _dadata;
    private readonly GisMtProductGroupsRefreshService _productGroups;
    private readonly GisMtModSyncService _mods;
    private readonly GisMtDocumentsSyncService _gisMtDocuments;
    private readonly GisMtStockLoadService _gisMtStock;
    private readonly GisMtJobStatus _gisMtJobs;
    private readonly IOrganizationRepository _organizations;

    public OrganizationController(
        IOrganizationManagerService manager,
        VetisProbeService vetis,
        EtrnProbeService etrn,
        ISalePointUsage salePoints,
        DadataAddressService dadata,
        GisMtProductGroupsRefreshService productGroups,
        GisMtModSyncService mods,
        GisMtDocumentsSyncService gisMtDocuments,
        GisMtStockLoadService gisMtStock,
        GisMtJobStatus gisMtJobs,
        IOrganizationRepository organizations)
    {
        _manager = manager;
        _vetis = vetis;
        _etrn = etrn;
        _salePoints = salePoints;
        _dadata = dadata;
        _productGroups = productGroups;
        _mods = mods;
        _gisMtDocuments = gisMtDocuments;
        _gisMtStock = gisMtStock;
        _gisMtJobs = gisMtJobs;
        _organizations = organizations;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await _manager.List(page, pageSize));

    [HttpPost]
    [RequireOrganizationChange]
    public async Task<IActionResult> Post([FromBody] OrganizationView data)
    {
        var createResult = await _manager.Create(data);
        return createResult.IsSuccess ? Ok() : BadRequest(createResult.Error);
    }

    [HttpPut]
    [RequireOrganizationChange]
    public async Task<IActionResult> Put([FromBody] OrganizationView data)
    {
        var updateResult = await _manager.Update(data);
        return updateResult.IsSuccess ? Ok() : BadRequest(updateResult.Error);
    }

    [HttpDelete("{id}")]
    [RequireOrganizationChange]
    public async Task<IActionResult> Delete(string id)
    {
        var deleteResult = await _manager.Delete(id);
        return deleteResult.IsSuccess ? Ok() : BadRequest(deleteResult.Error);
    }

    /// <summary>
    /// Запрашивает открытые товарные группы ГИС МТ сразу, не дожидаясь интервала цикла.
    /// </summary>
    [HttpPost("{id}/gismt/product-groups")]
    public async Task<IActionResult> ProductGroups(string id, CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetById(id);
        if (organization.IsFailure)
            return BadRequest(organization.Error);

        _gisMtJobs.Begin(organization.Value.Inn, GisMtJobKinds.ProductGroups, DateTimeOffset.Now);
        var result = await _productGroups.Refresh(organization.Value, cancellationToken);
        _gisMtJobs.Finish(            organization.Value.Inn,
            GisMtJobKinds.ProductGroups,
            DateTimeOffset.Now,
            string.Empty,
            result.IsFailure ? result.Error : string.Empty);

        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }

    /// <summary>
    /// Добавляет МОД по ФИАС торговых точек на каждую товарную группу. True API этого не умеет:
    /// запросы идут на сайт Честного знака.
    /// </summary>
    [HttpPost("{id}/gismt/mods")]
    public async Task<IActionResult> Mods(string id, CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetById(id);
        if (organization.IsFailure)
            return BadRequest(organization.Error);

        var result = await _mods.Sync(organization.Value, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Загружает входящие УПД и акты ГИС МТ сразу, не дожидаясь интервала цикла.
    /// </summary>
    [HttpPost("{id}/gismt/documents")]
    public async Task<IActionResult> Documents(string id, CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetById(id);
        if (organization.IsFailure)
            return BadRequest(organization.Error);

        _gisMtJobs.Begin(organization.Value.Inn, GisMtJobKinds.Documents, DateTimeOffset.Now);
        var result = await _gisMtDocuments.Sync(
            organization.Value,
            DateTime.UtcNow,
            cancellationToken: cancellationToken);
        var error = result.IsFailure ? result.Error : result.Value.Error;
        _gisMtJobs.Finish(
            organization.Value.Inn,
            GisMtJobKinds.Documents,
            DateTimeOffset.Now,
            result.IsSuccess ? GisMtJobStatusText.Summary(GisMtJobKinds.Documents, result.Value) : string.Empty,
            error);

        return string.IsNullOrWhiteSpace(error) ? Ok() : BadRequest(error);
    }

    /// <summary>
    /// Загружает остатки марок ГИС МТ сразу, не дожидаясь интервала цикла.
    /// </summary>
    [HttpPost("{id}/gismt/stock")]
    public async Task<IActionResult> Stock(string id, CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetById(id);
        if (organization.IsFailure)
            return BadRequest(organization.Error);

        _gisMtJobs.Begin(organization.Value.Inn, GisMtJobKinds.Stock, DateTimeOffset.Now);
        var result = await _gisMtStock.Load(organization.Value, cancellationToken: cancellationToken);
        var error = result.IsFailure ? result.Error : result.Value.Error;
        _gisMtJobs.Finish(
            organization.Value.Inn,
            GisMtJobKinds.Stock,
            DateTimeOffset.Now,
            result.IsSuccess ? GisMtJobStatusText.Summary(GisMtJobKinds.Stock, result.Value) : string.Empty,
            error);

        return string.IsNullOrWhiteSpace(error) ? Ok() : BadRequest(error);
    }

    /// <summary>
    /// Ссылаются ли входящие документы на точку: по этому ответу кнопка удаления предлагает закрыть точку.
    /// </summary>
    [HttpGet("{id}/sale-points/{uid}/usage")]
    public async Task<IActionResult> SalePointUsage(string id, string uid)
    {
        var result = await _salePoints.UsedAsync(id, uid);
        return result.IsSuccess
            ? Ok(new SalePointUsageView { Used = result.Value })
            : BadRequest(result.Error);
    }

    /// <summary>
    /// Дома по адресу из окна торговой точки. Ключи DaData в ответ не попадают.
    /// </summary>
    [HttpPost("dadata-address")]
    public async Task<IActionResult> DadataAddress(
        [FromBody] DadataAddressRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _dadata.Suggest(request?.Address ?? "", cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Разбор письма Россельхознадзора с реквизитами Ветис.API.
    /// </summary>
    [HttpPost("vetis/letter")]
    public IActionResult ParseLetter([FromBody] VetisLetterText? request)
        => Ok(VetisAccessLetter.Parse(request?.Text));

    /// <summary>
    /// Проверка выбранного подключения ЭТрН по полям карточки. Пустой секрет берётся из сохранённого подключения.
    /// </summary>
    [HttpPost("{id}/etrn/check")]
    public async Task<IActionResult> CheckEtrn(string id, [FromBody] EtrnProbeRequest? request, CancellationToken cancellationToken)
    {
        var result = await _etrn.CheckAsync(id, request ?? new EtrnProbeRequest(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Проверка GetBusinessEntityUser по полям вкладки. Адрес берётся из настроек сервера.
    /// </summary>
    [HttpPost("{id}/vetis/check")]
    public async Task<IActionResult> CheckVetis(string id, [FromBody] VetisProbeRequest? request, CancellationToken cancellationToken)
    {
        var result = await _vetis.CheckAsync(id, request ?? new VetisProbeRequest(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Список площадок. Уже отмеченные площадки и их даты сохраняются.
    /// </summary>
    [HttpPost("{id}/vetis/enterprises")]
    public async Task<IActionResult> VetisEnterprises(string id, [FromBody] VetisProbeRequest? request, CancellationToken cancellationToken)
    {
        var result = await _vetis.ListEnterprisesAsync(id, request ?? new VetisProbeRequest(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }
}
