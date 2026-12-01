using CSharpFunctionalExtensions;
using Domain.Authentication.Dto;

namespace Domain.Authentication.Interfaces
{
    public interface ITokenService
    {
        string GenerateToken(string login);
        Result<TokenPair> GenerateTokenPair(string login);
        Result<TokenPair> GenerateTokenPair(string login, string role) => GenerateTokenPair(login);
        Result<TokenPair> RefreshAccessToken(string refreshToken);
        Result<TokenPair> RefreshAccessToken(string refreshToken, string role) => RefreshAccessToken(refreshToken);
        bool ValidateRefreshToken(string refreshToken);
        AgentAccessToken GenerateAgentToken(string instanceId);
    }
}
