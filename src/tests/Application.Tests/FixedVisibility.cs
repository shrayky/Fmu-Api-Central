using Domain.Authentication;

namespace Application.Tests;

public sealed class FixedVisibility : ICurrentVisibility
{
    private readonly VisibilityScope _scope;

    public FixedVisibility(VisibilityScope scope) => _scope = scope;

    public Task<VisibilityScope> Current() => Task.FromResult(_scope);
}
