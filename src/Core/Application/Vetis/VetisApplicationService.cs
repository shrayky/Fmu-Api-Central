using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.Authentication;
using Domain.Entitys.Organization.Interfaces;
using Domain.Vetis;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Vetis;

[AutoRegisterService(ServiceLifetime.Scoped)]
public sealed class VetisApplicationService
{
    private readonly IVetisApplicationRepository _applications;
    private readonly IOrganizationRepository _organizations;
    private readonly ICurrentVisibility _visibility;

    public VetisApplicationService(
        IVetisApplicationRepository applications,
        IOrganizationRepository organizations,
        ICurrentVisibility? visibility = null)
    {
        _applications = applications;
        _organizations = organizations;
        _visibility = visibility ?? UnrestrictedVisibility.Instance;
    }

    public async Task<Result<VetisRowsPage<VetisApplicationRow>>> ListAsync(
        string organizationId,
        string enterpriseGuid,
        int skip,
        int limit)
    {
        var offset = VetisPaging.Skip(skip);
        var size = VetisPaging.Limit(limit);
        var filter = new VetisApplicationFilter
        {
            OrganizationId = organizationId ?? "",
            EnterpriseGuid = enterpriseGuid ?? ""
        };
        var window = (await _visibility.Current()).Organizations(organizationId);
        var fetched = await VisibleRead.Page(
            window,
            offset,
            size + 1,
            (organization, skipRows, limit) => _applications.List(
                organization is null
                    ? filter
                    : new VetisApplicationFilter
                    {
                        OrganizationId = organization,
                        EnterpriseGuid = filter.EnterpriseGuid
                    },
                skipRows,
                limit),
            item => item.CreatedAt,
            item => item.Id);
        if (fetched.IsFailure)
            return Result.Failure<VetisRowsPage<VetisApplicationRow>>(fetched.Error);

        var directory = new VetisDirectory(await _organizations.All());
        var rows = fetched.Value.Select(item => ToRow(item, directory)).ToList();
        return Result.Success(VetisPaging.Page(rows, offset, size));
    }

    public async Task<Result<VetisApplicationView>> GetAsync(string id)
    {
        var found = await _applications.Find(id);
        if (found.IsFailure)
            return Result.Failure<VetisApplicationView>(found.Error);

        if (found.Value == null)
            return Result.Failure<VetisApplicationView>("Заявка не найдена.");

        if (!(await _visibility.Current()).AllowsOrganization(found.Value.OrganizationId))
            return Result.Failure<VetisApplicationView>("Заявка не найдена.");

        var directory = new VetisDirectory(await _organizations.All());
        var view = new VetisApplicationView
        {
            RequestXml = VetisXmlFormat.Pretty(found.Value.RequestXml),
            ResponseXml = VetisXmlFormat.Pretty(found.Value.ResponseXml)
        };
        Fill(view, found.Value, directory);
        return Result.Success(view);
    }

    private static VetisApplicationRow ToRow(VetisApplicationEntity application, VetisDirectory directory)
    {
        var row = new VetisApplicationRow();
        Fill(row, application, directory);
        return row;
    }

    private static void Fill(VetisApplicationRow row, VetisApplicationEntity application, VetisDirectory directory)
    {
        row.Id = application.Id;
        row.CreatedAt = application.CreatedAt;
        row.Operation = application.Operation;
        row.ApplicationId = application.ApplicationId;
        row.Status = application.Status;
        row.Completed = application.Completed;
        row.HasResponse = application.HasResponse;
        row.Error = application.Error;
        row.Parameters = application.Parameters;
        row.OrganizationId = application.OrganizationId;
        row.OrganizationName = directory.OrganizationName(application.OrganizationId);
        row.EnterpriseGuid = application.EnterpriseGuid;
        row.EnterpriseName = directory.EnterpriseName(application.OrganizationId, application.EnterpriseGuid);
    }
}
