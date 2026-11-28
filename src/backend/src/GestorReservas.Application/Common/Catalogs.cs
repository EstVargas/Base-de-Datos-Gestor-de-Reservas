using System.Collections.Concurrent;
using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Common;

/// <summary>Traduce códigos de catálogo (ACTIVE, REQUESTED...) a Id y viceversa. Los catálogos no cambian en operación, así que se guardan en memoria.</summary>
public sealed class Catalogs(IAppDbContext db)
{
    private static readonly ConcurrentDictionary<(Type, string), Guid> Ids = new();
    private static readonly ConcurrentDictionary<(Type, Guid), string> CodesById = new();

    public async Task<Guid> IdAsync<T>(string code, CancellationToken ct = default) where T : CatalogEntity
    {
        if (Ids.TryGetValue((typeof(T), code), out var id))
            return id;
        id = await db.Set<T>().Where(x => x.Code == code).Select(x => x.Id).FirstOrDefaultAsync(ct);
        if (id == Guid.Empty)
            throw new InvalidOperationException($"Catalog {typeof(T).Name} has no code '{code}'. Run database/seed/01_Catalogos.sql.");
        Ids[(typeof(T), code)] = id;
        CodesById[(typeof(T), id)] = code;
        return id;
    }

    public async Task<string> CodeAsync<T>(Guid id, CancellationToken ct = default) where T : CatalogEntity
    {
        if (CodesById.TryGetValue((typeof(T), id), out var code))
            return code;
        code = await db.Set<T>().Where(x => x.Id == id).Select(x => x.Code).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Catalog {typeof(T).Name} has no id {id}.");
        CodesById[(typeof(T), id)] = code;
        Ids[(typeof(T), code)] = id;
        return code;
    }

    public async Task<Guid> RequireCodeAsync<T>(string? code, string field, IEnumerable<string> allowed, CancellationToken ct = default)
        where T : CatalogEntity
    {
        var upper = code?.Trim().ToUpperInvariant() ?? "";
        if (!allowed.Contains(upper))
            throw new ValidationException(new Dictionary<string, string[]> { [field] = [$"Use one of: {string.Join(", ", allowed)}."] });
        return await IdAsync<T>(upper, ct);
    }
}

/// <summary>Reglas de acceso por empresa para escrituras (las lecturas ya vienen filtradas).</summary>
public static class Access
{
    /// <summary>La empresa del usuario debe ser la indicada, salvo el Super Administrador.</summary>
    public static void EnsureCompany(this ICurrentUser user, Guid companyId)
    {
        if (!user.IsSuperAdmin && user.CompanyId != companyId)
            throw new ForbiddenException("This record belongs to another company.");
    }

    /// <summary>Empresa sobre la que actúa el usuario: la suya, o la que elija el Super Administrador.</summary>
    public static Guid ActingCompany(this ICurrentUser user, Guid? requested, string field = "companyId")
    {
        if (user.IsSuperAdmin)
            return requested ?? throw new ValidationException(new Dictionary<string, string[]> { [field] = ["Required for the Super Admin."] });
        var own = user.CompanyId ?? throw new ForbiddenException("Your user has no company.");
        if (requested is { } r && r != own)
            throw new ForbiddenException("You can only act on your own company.");
        return own;
    }

    public static void Require(this ICurrentUser user, string permission)
    {
        if (!user.HasPermission(permission))
            throw new ForbiddenException($"Missing permission {permission}.");
    }
}
