using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace AccountSystem.IntegrationTests.Api;

internal class DevelopmentJwtTestTokens
{
    private const string Issuer = "dotnet-user-jwts";
    private const string Audience = "http://localhost:5248";
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    internal void Configure(JwtBearerOptions options)
    {
        options.TokenValidationParameters.IssuerSigningKey = null;
        options.TokenValidationParameters.IssuerSigningKeys = new[] { new SymmetricSecurityKey(_key) };
    }

    internal string Create(string role, string? userId, bool expired = false, bool invalidSignature = false,
        string? issuer = null, string? audience = null, string? secondUserId = null)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim> { new Claim("role", role) };
        if (userId is not null)
        {
            claims.Add(new Claim("accountsystem_user_id", userId));
        }
        if (secondUserId is not null)
        {
            claims.Add(new Claim("accountsystem_user_id", secondUserId));
        }

        var key = new SymmetricSecurityKey(invalidSignature ? RandomNumberGenerator.GetBytes(32) : _key);
        var token = new JwtSecurityToken(issuer ?? Issuer, audience ?? Audience, claims, now.AddHours(-2),
            expired ? now.AddHours(-1) : now.AddMinutes(5), new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
