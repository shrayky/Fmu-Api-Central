using CSharpFunctionalExtensions;
using System.Security.Claims;

namespace Domain.Authentication;

/// <summary>
/// Роль пользователя. Пустое значение в старом документе — администратор.
/// </summary>
public static class UserRole
{
    public const string Claim = "role";
    public const string Administrator = "Administrator";
    public const string User = "User";
    public const string SupportManager = "SupportManager";

    public static string Normalize(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return Administrator;

        return IsKnown(role) ? role : User;
    }

    public static bool IsAdministrator(string? role) => Normalize(role) == Administrator;

    public static string From(ClaimsPrincipal principal)
    {
        var value = principal.FindFirst(Claim)?.Value
            ?? principal.FindFirst(ClaimTypes.Role)?.Value;
        return Normalize(value);
    }

    public static Result<string> ForCreate(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return Result.Success(User);

        if (!IsKnown(role))
            return Result.Failure<string>("Неизвестная роль");

        return Result.Success(role);
    }

    /// <summary>
    /// Пустая роль в запросе правки не затирает уже сохранённую.
    /// </summary>
    public static Result<string> ForUpdate(string? incoming, string? stored)
    {
        if (string.IsNullOrWhiteSpace(incoming))
            return Result.Success(Normalize(stored));

        if (!IsKnown(incoming))
            return Result.Failure<string>("Неизвестная роль");

        return Result.Success(incoming);
    }

    private static bool IsKnown(string role)
        => role is Administrator or User or SupportManager;
}
