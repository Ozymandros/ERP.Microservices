using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using MyApp.Auth.Domain.Entities;
using MyApp.Shared.Infrastructure.Extensions;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace MyApp.Auth.Infrastructure.Services;

/// <summary>
/// Defines the contract for generating and validating JWT access tokens and refresh tokens.
/// </summary>
public interface IJwtTokenProvider
{
    /// <summary>
    /// Generates a signed JWT access token for the specified user, embedding the given roles and claims.
    /// </summary>
    /// <param name="user">The user for whom the token is generated.</param>
    /// <param name="roles">Optional list of role names to embed as role claims.</param>
    /// <param name="claims">Optional list of additional claims to embed in the token.</param>
    /// <returns>A signed JWT access token string.</returns>
    Task<string> GenerateAccessTokenAsync(ApplicationUser user, IList<string>? roles = null, IList<Claim>? claims = null);

    /// <summary>
    /// Generates a cryptographically random refresh token string.
    /// </summary>
    /// <returns>A Base64-encoded refresh token string.</returns>
    string GenerateRefreshToken();

    /// <summary>
    /// Validates a JWT access token, checking signature, issuer, audience, and lifetime.
    /// </summary>
    /// <param name="token">The JWT token string to validate.</param>
    /// <returns>The <see cref="ClaimsPrincipal"/> from the token if valid; otherwise, <c>null</c>.</returns>
    ClaimsPrincipal? ValidateAccessToken(string token);

    /// <summary>
    /// Extracts the claims principal from an expired JWT token without validating the lifetime.
    /// </summary>
    /// <param name="token">The expired JWT token string.</param>
    /// <returns>The <see cref="ClaimsPrincipal"/> from the token if the signature is valid; otherwise, <c>null</c>.</returns>
    ClaimsPrincipal? GetPrincipalFromExpiredToken(string token);
}

/// <summary>
/// Generates and validates JWT access tokens and refresh tokens using HMAC-SHA256 signing.
/// </summary>
public class JwtTokenProvider : IJwtTokenProvider
{
    private readonly string _secretKey;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _accessTokenExpirationMinutes;

    /// <summary>
    /// Initializes a new instance of the JwtTokenProvider class.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="configuration"/> is <c>null</c>, or when required configuration values are missing.</exception>
    public JwtTokenProvider(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        _secretKey = JwtSecretResolver.GetRequiredSecretKey();
        _issuer = configuration["Jwt:Issuer"] ?? throw new ArgumentNullException("Jwt:Issuer");
        _audience = configuration["Jwt:Audience"] ?? throw new ArgumentNullException("Jwt:Audience");
        _accessTokenExpirationMinutes = int.Parse(configuration["Jwt:AccessTokenExpirationMinutes"] ?? "15");
    }

    /// <inheritdoc />
    public Task<string> GenerateAccessTokenAsync(ApplicationUser user, IList<string>? roles = null, IList<Claim>? claims = null)
    {
        var resultClaims = BuildAccessTokenClaims(user, roles, claims);
        var token = CreateJwtSecurityToken(resultClaims, CreateSigningCredentials());
        return Task.FromResult(new JwtSecurityTokenHandler().WriteToken(token));
    }

    /// <inheritdoc />
    public string GenerateRefreshToken()
    {
        var randomNumber = new byte[32];
        using var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);
        return Convert.ToBase64String(randomNumber);
    }

    /// <inheritdoc />
    public ClaimsPrincipal? ValidateAccessToken(string token) =>
        ValidateToken(token, CreateAccessTokenValidationParameters(), mapInboundClaims: false);

    /// <inheritdoc />
    public ClaimsPrincipal? GetPrincipalFromExpiredToken(string token) =>
        ValidateToken(token, CreateExpiredTokenValidationParameters(), mapInboundClaims: true);

    private SigningCredentials CreateSigningCredentials()
    {
        var securityKey = CreateSymmetricSecurityKey();
        return new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
    }

    private SymmetricSecurityKey CreateSymmetricSecurityKey() =>
        new(Encoding.UTF8.GetBytes(_secretKey));

    private JwtSecurityToken CreateJwtSecurityToken(IEnumerable<Claim> claims, SigningCredentials credentials) =>
        new(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_accessTokenExpirationMinutes),
            signingCredentials: credentials);

    private static List<Claim> BuildAccessTokenClaims(
        ApplicationUser user,
        IList<string>? roles,
        IList<Claim>? extraClaims)
    {
        var resultClaims = CreateStandardUserClaims(user);
        AppendUserRoleIdClaims(resultClaims, user.UserRoles);
        AppendRoleNameClaims(resultClaims, roles);
        AppendIdentityUserClaims(resultClaims, user.UserClaims);
        AppendAdditionalClaims(resultClaims, extraClaims);
        return resultClaims;
    }

    private static List<Claim> CreateStandardUserClaims(ApplicationUser user) =>
    [
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Email, user.Email ?? string.Empty),
        new(ClaimTypes.Name, user.UserName ?? string.Empty),
        new("FirstName", user.FirstName ?? string.Empty),
        new("LastName", user.LastName ?? string.Empty),
        new("EmailConfirmed", user.EmailConfirmed.ToString()),
        new("IsExternalLogin", user.IsExternalLogin.ToString()),
        new("ExternalProvider", user.ExternalProvider ?? string.Empty),
    ];

    private static void AppendUserRoleIdClaims(List<Claim> target, ICollection<ApplicationUserRole>? userRoles)
    {
        if (userRoles is null)
            return;

        foreach (var role in userRoles)
            target.Add(new Claim(ClaimTypes.Role, role.RoleId.ToString()));
    }

    private static void AppendRoleNameClaims(List<Claim> target, IList<string>? roles)
    {
        if (roles is null)
            return;

        foreach (var role in roles)
            target.Add(new Claim(ClaimTypes.Role, role));
    }

    private static void AppendIdentityUserClaims(List<Claim> target, ICollection<IdentityUserClaim<Guid>>? userClaims)
    {
        if (userClaims is null)
            return;

        foreach (var claim in userClaims)
        {
            if (IsClaimPairEmpty(claim.ClaimType, claim.ClaimValue))
                continue;

            target.Add(new Claim(claim.ClaimType!, claim.ClaimValue!));
        }
    }

    private static void AppendAdditionalClaims(List<Claim> target, IList<Claim>? claims)
    {
        if (claims is null)
            return;

        foreach (var claim in claims)
        {
            if (IsClaimPairEmpty(claim.Type, claim.Value))
                continue;

            target.Add(new Claim(claim.Type, claim.Value));
        }
    }

    private static bool IsClaimPairEmpty(string? claimType, string? claimValue) =>
        string.IsNullOrWhiteSpace(claimType) || string.IsNullOrWhiteSpace(claimValue);

    private TokenValidationParameters CreateAccessTokenValidationParameters() =>
        new()
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = CreateSymmetricSecurityKey(),
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = true,
            ValidAudience = _audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role,
        };

    private TokenValidationParameters CreateExpiredTokenValidationParameters() =>
        new()
        {
            ValidateAudience = false,
            ValidateIssuer = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = CreateSymmetricSecurityKey(),
            ValidateLifetime = false,
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role,
        };

    private ClaimsPrincipal? ValidateToken(
        string token,
        TokenValidationParameters validationParameters,
        bool mapInboundClaims)
    {
        try
        {
            var tokenHandler = new JwtSecurityTokenHandler { MapInboundClaims = mapInboundClaims };
            var principal = tokenHandler.ValidateToken(token, validationParameters, out var securityToken);
            return IsHmacSha256Token(securityToken) ? principal : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsHmacSha256Token(SecurityToken securityToken) =>
        securityToken is JwtSecurityToken jwtSecurityToken
        && jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase);
}