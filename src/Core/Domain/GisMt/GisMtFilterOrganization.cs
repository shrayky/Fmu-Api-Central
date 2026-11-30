using Domain.GisMt.Models;

namespace Domain.GisMt;

/// <summary>
/// Организация в отборах раздела «ГИС МТ». Ключ отбора — ИНН: в документах, остатках и актах
/// Честного знака лежит только он. Товарные группы нужны отбору остатков и каталога.
/// </summary>
public sealed class GisMtFilterOrganization
{
    public string Inn { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public List<GisMtConnectedProductGroup> ProductGroups { get; init; } = [];
}
