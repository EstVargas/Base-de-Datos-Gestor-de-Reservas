using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using GestorReservas.Infrastructure.Security;

namespace GestorReservas.Api.Infrastructure;

/// <summary>Lee el usuario actual desde los claims del token de acceso.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal? Principal =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } p ? p : null;

    private Guid? ReadGuid(string type) =>
        Guid.TryParse(Principal?.FindFirst(type)?.Value, out var id) ? id : null;

    public Guid? UserId => ReadGuid(AppClaims.UserId);
    public Guid? CompanyId => ReadGuid(AppClaims.CompanyId);
    public Guid? BranchId => ReadGuid(AppClaims.BranchId);
    public bool IsSuperAdmin => Principal?.FindFirst(AppClaims.Role)?.Value == Codes.Role.SuperAdmin;
    public bool IsIntegration => Principal?.HasClaim(c => c.Type == AppClaims.Integration) == true;
    public bool HasPermission(string permissionCode) => Principal?.HasClaim(AppClaims.Permission, permissionCode) == true;
}

/// <summary>Identidad de una web conectada durante una petición. No tiene permisos ni rol: solo sirve para recibir reservas.</summary>
public static class IntegrationIdentity
{
    public static System.Security.Claims.ClaimsPrincipal For(Guid userId, Guid companyId, Guid branchId) => new(
        new System.Security.Claims.ClaimsIdentity(
        [
            new(AppClaims.UserId, userId.ToString()),
            new(AppClaims.CompanyId, companyId.ToString()),
            new(AppClaims.BranchId, branchId.ToString()),
            new(AppClaims.Integration, "1"),
        ], "WebsiteConnection"));
}

/// <summary>Identificador de correlación por petición (cabecera X-Correlation-Id), IP y navegador para la auditoría.</summary>
public sealed class HttpRequestInfo(IHttpContextAccessor accessor) : IRequestInfo
{
    public const string Header = "X-Correlation-Id";
    private const string ItemKey = "CorrelationId";
    private readonly Guid _fallback = Guid.NewGuid();

    public Guid CorrelationId => accessor.HttpContext?.Items[ItemKey] as Guid? ?? _fallback;
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public string? UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString();

    public static async Task Middleware(HttpContext context, Func<Task> next)
    {
        var id = Guid.TryParse(context.Request.Headers[Header], out var incoming) ? incoming : Guid.NewGuid();
        context.Items[ItemKey] = id;
        context.Response.Headers[Header] = id.ToString();
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GestorReservas.Request");
        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
            await next();
    }
}

public static class PermissionExtensions
{
    /// <summary>Exige un permiso del catálogo (spec 3.2). La empresa se valida aparte con los filtros de datos.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(p => p.RequireAuthenticatedUser().RequireClaim(AppClaims.Permission, permission));
}
