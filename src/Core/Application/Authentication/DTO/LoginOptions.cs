namespace Application.Authentication.DTO;

/// <summary>
/// Публичные сведения для формы входа: чужие серверы и адрес этого Central.
/// </summary>
public record LoginOptions
{
    public bool AllowDifferentServersAuth { get; init; }
    public string PublicAddress { get; init; } = string.Empty;
}
