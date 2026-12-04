using Domain.Authentication;
using Domain.Entitys.Instance;
using Domain.Entitys.Instance.Dto;

namespace Domain.Tests;

public class VisibilityScopeTests
{
    /// <summary>
    /// Пустые списки у старой учётки оставляют полную видимость, в том числе инстанс без группы.
    /// </summary>
    [Fact]
    public void Пустые_списки_ничего_не_скрывают()
    {
        var scope = VisibilityScope.From([], []);

        Assert.True(scope.AllOrganizations);
        Assert.True(scope.AllGroups);
        Assert.True(scope.AllowsOrganization("org-1"));
        Assert.True(scope.AllowsGroup(""));
        Assert.True(scope.AllowsGroup("group-1"));
        Assert.True(scope.Organizations("").Unrestricted);
    }

    /// <summary>
    /// Заполненный список организаций отдаёт только выбранные.
    /// </summary>
    [Fact]
    public void Список_организаций_прячет_остальные()
    {
        var scope = VisibilityScope.From([" org-1 ", ""], null);

        Assert.False(scope.AllOrganizations);
        Assert.True(scope.AllowsOrganization("org-1"));
        Assert.False(scope.AllowsOrganization("org-2"));
        Assert.False(scope.AllowsOrganization(""));

        var chosen = scope.Organizations("org-1");
        Assert.False(chosen.Unrestricted);
        Assert.Equal("org-1", Assert.Single(chosen.Ids));
        Assert.True(scope.Organizations("org-2").None);
        Assert.Equal("org-1", Assert.Single(scope.Organizations("").Ids));
    }

    /// <summary>
    /// Заполненный список групп прячет чужие группы и инстанс без группы.
    /// </summary>
    [Fact]
    public void Список_групп_прячет_инстанс_без_группы()
    {
        var scope = VisibilityScope.From(null, ["group-1"]);

        Assert.True(scope.AllowsGroup("group-1"));
        Assert.False(scope.AllowsGroup("group-2"));
        Assert.False(scope.AllowsGroup(null));
        Assert.False(scope.AllowsGroup("  "));
    }
}

public class InstanceListMatchTests
{
    /// <summary>
    /// Отбор по имени остаётся, когда страница собрана из нескольких групп в памяти.
    /// </summary>
    [Fact]
    public void Имя_отсекает_чужой_инстанс()
    {
        var filter = new InstanceListFilter { Name = "касс" };
        Assert.True(InstanceListMatch.Fits(new InstanceEntity { Name = "Касса 1" }, filter));
        Assert.False(InstanceListMatch.Fits(new InstanceEntity { Name = "Склад" }, filter));
    }
}
