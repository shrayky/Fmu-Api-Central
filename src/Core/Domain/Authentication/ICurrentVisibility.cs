namespace Domain.Authentication;

/// <summary>
/// Видимость читается из учётки на каждый запрос, а не из токена:
/// правка списков применяется сразу, без повторного входа.
/// </summary>
public interface ICurrentVisibility
{
    Task<VisibilityScope> Current();
}

/// <summary>
/// Фоновая работа и запрос без учётки ничего не скрывают.
/// </summary>
public sealed class UnrestrictedVisibility : ICurrentVisibility
{
    public static readonly UnrestrictedVisibility Instance = new();

    public Task<VisibilityScope> Current() => Task.FromResult(VisibilityScope.Unrestricted);
}
