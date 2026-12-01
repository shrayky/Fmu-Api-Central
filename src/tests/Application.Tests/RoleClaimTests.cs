using System.IdentityModel.Tokens.Jwt;
using Authentication.Services;
using Domain.Authentication;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class RoleClaimTests
{
    /// <summary>
    /// Access-токен несёт роль, чтобы меню не ходило в базу отдельно.
    /// </summary>
    [Fact]
    public void GenerateTokenPair_кладёт_роль_в_access_token()
    {
        var issued = TokenService().GenerateTokenPair("cashier", UserRole.User);

        Assert.True(issued.IsSuccess);
        Assert.Equal(UserRole.User, Role(issued.Value.AccessToken));
    }

    /// <summary>
    /// При обновлении в новый access попадает роль, прочитанная из базы.
    /// </summary>
    [Fact]
    public void RefreshAccessToken_кладёт_переданную_роль()
    {
        var sut = TokenService();
        var issued = sut.GenerateTokenPair("lead", UserRole.SupportManager);

        var refreshed = sut.RefreshAccessToken(issued.Value.RefreshToken, UserRole.User);

        Assert.True(refreshed.IsSuccess);
        Assert.Equal(UserRole.User, Role(refreshed.Value.AccessToken));
    }

    private static string Role(string accessToken)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        return jwt.Claims.Single(claim => claim.Type == UserRole.Claim).Value;
    }

    private static JwtTokenService TokenService()
    {
        var cache = new RefreshTokenService(
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<RefreshTokenService>.Instance);

        return new JwtTokenService(
            new JwtSettings
            {
                Issuer = "test",
                Audience = "api",
                Key = Convert.ToBase64String(new byte[64]),
                LifetimeMinutes = 60,
                RefreshTokenLifetimeDays = 30
            },
            cache);
    }
}
