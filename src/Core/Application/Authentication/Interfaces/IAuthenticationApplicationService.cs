using Application.Authentication.DTO;
using CSharpFunctionalExtensions;

namespace Application.Authentication.Interfaces
{
    public interface IAuthenticationApplicationService
    {
        Task<LoginOptions> LoginOptions();
        Task<Result<AuthenticationResult>> Authenticate(string login, string password);
        Task<Result<AuthenticationResult>> RefreshToken(string refreshToken);
        Task<Result> ChangePassword(string login, string currentPassword, string newPassword);
        Result Logout(string refreshToken);
    }
}