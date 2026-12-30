using System.Security.Claims;
using System.Text;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GestorReservas.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "GestorReservas";
    public string Audience { get; set; } = "GestorReservas";
    /// <summary>Clave secreta de al menos 32 caracteres. Va en variables de entorno, nunca en el repositorio.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public string RefreshAudience => Audience + ":refresh";

    public SymmetricSecurityKey Key()
    {
        if (string.IsNullOrWhiteSpace(SigningKey) || SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be set and be at least 32 characters long.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

/// <summary>Nombres de los claims del token de acceso.</summary>
public static class AppClaims
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string CompanyId = "cid";
    public const string BranchId = "bid";
    public const string Role = "role";
    public const string Permission = "perm";
    public const string PasswordStamp = "pst";
    /// <summary>Nunca va en un token: lo pone la API al recibir una reserva de una web conectada.</summary>
    public const string Integration = "int";
}

/// <summary>
/// Token de acceso corto (15 min) con rol, empresa y permisos efectivos.
/// Refresh token firmado (7 días) con un sello de la contraseña: no hay tabla para guardarlos,
/// así que cambiar la contraseña invalida todas las sesiones del usuario.
/// </summary>
public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _o = options.Value;
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public TokenPair Issue(TokenSubject s)
    {
        var now = clock.UtcNow;
        var credentials = new SigningCredentials(_o.Key(), SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(AppClaims.UserId, s.UserId.ToString()),
            new(AppClaims.Email, s.Email),
            new(AppClaims.Role, s.RoleCode),
        };
        if (s.CompanyId is { } cid) claims.Add(new(AppClaims.CompanyId, cid.ToString()));
        if (s.BranchId is { } bid) claims.Add(new(AppClaims.BranchId, bid.ToString()));
        claims.AddRange(s.Permissions.Select(p => new Claim(AppClaims.Permission, p)));

        var accessExpires = now.AddMinutes(_o.AccessTokenMinutes);
        var access = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _o.Issuer,
            Audience = _o.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = accessExpires,
            SigningCredentials = credentials,
        });

        var refreshExpires = now.AddDays(_o.RefreshTokenDays);
        var refresh = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _o.Issuer,
            Audience = _o.RefreshAudience,
            Subject = new ClaimsIdentity([
                new Claim(AppClaims.UserId, s.UserId.ToString()),
                new Claim(AppClaims.PasswordStamp, s.PasswordStamp.ToString()),
                new Claim("jti", Guid.NewGuid().ToString()),
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = refreshExpires,
            SigningCredentials = credentials,
        });

        return new TokenPair(access, accessExpires, refresh, refreshExpires);
    }

    public async Task<RefreshTokenData?> ReadRefreshTokenAsync(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return null;

        var result = await _handler.ValidateTokenAsync(refreshToken, new TokenValidationParameters
        {
            ValidIssuer = _o.Issuer,
            ValidAudience = _o.RefreshAudience,
            IssuerSigningKey = _o.Key(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            LifetimeValidator = (nbf, exp, _, _) => exp is null || exp > clock.UtcNow,
        });
        if (!result.IsValid)
            return null;

        var sub = result.ClaimsIdentity.FindFirst(AppClaims.UserId)?.Value;
        var pst = result.ClaimsIdentity.FindFirst(AppClaims.PasswordStamp)?.Value;
        return Guid.TryParse(sub, out var id) && long.TryParse(pst, out var stamp)
            ? new RefreshTokenData(id, stamp)
            : null;
    }

    /// <summary>Parámetros que usa el middleware JwtBearer para validar el token de acceso.</summary>
    public static TokenValidationParameters AccessValidation(JwtOptions o) => new()
    {
        ValidIssuer = o.Issuer,
        ValidAudience = o.Audience,
        IssuerSigningKey = o.Key(),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = AppClaims.Email,
        RoleClaimType = AppClaims.Role,
    };
}
