using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Websites;

/// <param name="PaymentMode">Operadora: FULL_AT_TOUR o PAID_ONLINE. Reservante: FULL_AT_TOUR, COMMISSION_PREPAID o CREDIT.</param>
/// <param name="DateOrder">DMY o MDY.</param>
/// <param name="FieldMap">Dato (product, date, people...) → nombre del campo en la web. Null deja el que tiene.</param>
public sealed record WebsiteRequest(
    string Name, string? Url, Guid BranchId, string PaymentMode, string? DateOrder = null, bool IsActive = true,
    IReadOnlyDictionary<string, string>? FieldMap = null);

public sealed record WebsiteProductRequest(string ExternalProduct, Guid TourId, Guid? TourScheduleId);

public sealed record WebsiteProductDto(Guid WebsiteProductId, string ExternalProduct, Guid TourId, string TourName, Guid? TourScheduleId, string? StartTime);

/// <param name="LastFields">Campos de la última reserva recibida, para elegir cuál es cada dato.</param>
public sealed record WebsiteDto(
    Guid WebsiteConnectionId, Guid CompanyId, string Name, string? Url, Guid BranchId, string BranchName, string PaymentMode, string DateOrder,
    bool IsActive, IReadOnlyDictionary<string, string> FieldMap, IReadOnlyList<WebsiteProductDto> Products,
    DateTime? LastReceivedAt, int Received, IReadOnlyDictionary<string, string> LastFields);

/// <summary>Key es la clave de la dirección privada. Solo se devuelve aquí; después no hay forma de verla.</summary>
public sealed record WebsiteKeyDto(WebsiteDto Website, string Key);

/// <summary>Las webs conectadas de una empresa (bloque 12). Las maneja su administrador (settings.integrations).</summary>
public sealed class WebsiteService(IAppDbContext db, ICurrentUser user)
{
    public const int MaxWebsites = 20;

    public async Task<IReadOnlyList<WebsiteDto>> ListAsync(Guid companyId, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        var ids = await db.WebsiteConnections.Where(c => c.CompanyId == companyId).OrderBy(c => c.Name).Select(c => c.WebsiteConnectionId).ToListAsync(ct);
        var result = new List<WebsiteDto>();
        foreach (var id in ids) result.Add(await GetAsync(id, ct));
        return result;
    }

    public async Task<WebsiteKeyDto> CreateAsync(Guid companyId, WebsiteRequest r, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        if (await db.WebsiteConnections.CountAsync(c => c.CompanyId == companyId, ct) >= MaxWebsites)
            throw new BusinessRuleException("too_many_websites", $"A company can connect at most {MaxWebsites} websites.");
        var key = NewKey();
        var c = new WebsiteConnection { WebsiteConnectionId = Guid.CreateVersion7(), CompanyId = companyId, KeyHash = WebOrderReader.Hash(key) };
        await ApplyAsync(c, r, ct);
        db.WebsiteConnections.Add(c);
        await db.SaveChangesAsync(ct);
        return new(await GetAsync(c.WebsiteConnectionId, ct), key);
    }

    public async Task<WebsiteDto> UpdateAsync(Guid id, WebsiteRequest r, CancellationToken ct)
    {
        var c = await LoadAsync(id, ct);
        await ApplyAsync(c, r, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>La dirección anterior deja de funcionar de inmediato.</summary>
    public async Task<WebsiteKeyDto> NewKeyAsync(Guid id, CancellationToken ct)
    {
        var c = await LoadAsync(id, ct);
        var key = NewKey();
        c.KeyHash = WebOrderReader.Hash(key);
        await db.SaveChangesAsync(ct);
        return new(await GetAsync(id, ct), key);
    }

    /// <summary>Deja de recibir. Las reservas ya creadas y las que están por revisar no cambian.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        db.WebsiteConnections.Remove(await LoadAsync(id, ct));
        await db.SaveChangesAsync(ct);
    }

    public async Task<WebsiteDto> SetProductAsync(Guid id, WebsiteProductRequest r, CancellationToken ct)
    {
        var c = await LoadAsync(id, ct);
        var name = r.ExternalProduct?.Trim() ?? "";
        new Validator().Required(name, "externalProduct", 200).ThrowIfInvalid();
        // El filtro de empresa solo deja ver tours propios o de operadoras aliadas.
        if (!await db.Tours.AnyAsync(t => t.TourId == r.TourId, ct))
            throw new ValidationException(new Dictionary<string, string[]> { ["tourId"] = ["Tour not found."] });
        if (r.TourScheduleId is { } sid && !await db.TourSchedules.AnyAsync(s => s.TourScheduleId == sid && s.TourId == r.TourId, ct))
            throw new ValidationException(new Dictionary<string, string[]> { ["tourScheduleId"] = ["This schedule isn't of that tour."] });

        var p = await db.WebsiteProducts.FirstOrDefaultAsync(x => x.WebsiteConnectionId == c.WebsiteConnectionId && x.ExternalProduct == name, ct);
        if (p is null)
            db.WebsiteProducts.Add(p = new WebsiteProduct { WebsiteProductId = Guid.CreateVersion7(), WebsiteConnectionId = c.WebsiteConnectionId, ExternalProduct = name });
        p.TourId = r.TourId;
        p.TourScheduleId = r.TourScheduleId;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<WebsiteDto> RemoveProductAsync(Guid id, Guid productId, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        var p = await db.WebsiteProducts.FirstOrDefaultAsync(x => x.WebsiteProductId == productId && x.WebsiteConnectionId == id, ct)
            ?? throw new NotFoundException("Product");
        db.WebsiteProducts.Remove(p);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<WebsiteDto> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await db.WebsiteConnections.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.WebsiteConnectionId == id, ct)
            ?? throw new NotFoundException("Website");
        var products = await db.WebsiteProducts.AsNoTracking().Where(p => p.WebsiteConnectionId == id).OrderBy(p => p.ExternalProduct)
            .Select(p => new
            {
                p.WebsiteProductId, p.ExternalProduct, p.TourId, p.TourScheduleId,
                TourName = db.Tours.Where(t => t.TourId == p.TourId).Select(t => t.Name).FirstOrDefault(),
                Start = db.TourSchedules.Where(s => s.TourScheduleId == p.TourScheduleId).Select(s => (TimeOnly?)s.StartTime).FirstOrDefault(),
            }).ToListAsync(ct);
        var received = await db.WebsiteBookings.CountAsync(b => b.WebsiteConnectionId == id, ct);
        var last = await db.WebsiteBookings.Where(b => b.WebsiteConnectionId == id).OrderByDescending(b => b.ReceivedAt)
            .Select(b => new { b.ReceivedAt, b.Payload }).FirstOrDefaultAsync(ct);
        return new WebsiteDto(c.WebsiteConnectionId, c.CompanyId, c.Name, c.Url, c.BranchId, c.Branch?.Name ?? "", c.PaymentMode, c.DateOrder,
            c.IsActive, MapOf(c),
            products.Select(p => new WebsiteProductDto(p.WebsiteProductId, p.ExternalProduct, p.TourId, p.TourName ?? "", p.TourScheduleId, p.Start?.ToString("HH:mm"))).ToList(),
            last?.ReceivedAt, received, WebOrderReader.FromStored(last?.Payload));
    }

    public static Dictionary<string, string> MapOf(WebsiteConnection c) => WebOrderReader.FromStored(c.FieldMap);

    private async Task<WebsiteConnection> LoadAsync(Guid id, CancellationToken ct) =>
        await db.WebsiteConnections.FirstOrDefaultAsync(c => c.WebsiteConnectionId == id, ct) ?? throw new NotFoundException("Website");

    private async Task ApplyAsync(WebsiteConnection c, WebsiteRequest r, CancellationToken ct)
    {
        var type = await db.Companies.Where(x => x.CompanyId == c.CompanyId).Select(x => x.CompanyType!.Code).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Company");
        var modes = type == Codes.CompanyType.Operator ? Codes.WebsitePayment.ForOperator : Codes.WebsitePayment.ForReservant;
        var mode = r.PaymentMode?.Trim().ToUpperInvariant() ?? "";
        var order = string.IsNullOrWhiteSpace(r.DateOrder) ? "DMY" : r.DateOrder.Trim().ToUpperInvariant();
        var url = string.IsNullOrWhiteSpace(r.Url) ? null : r.Url.Trim();
        var map = r.FieldMap?.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value.Trim());
        new Validator()
            .Required(r.Name?.Trim(), "name", 100)
            .MaxLength(url, "url", 500)
            .Check(url is null || Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https", "url", "Write the full address, like https://www.example.com.")
            .Check(modes.Contains(mode), "paymentMode", $"Use one of: {string.Join(", ", modes)}.")
            .Check(order is "DMY" or "MDY", "dateOrder", "Use DMY or MDY.")
            .Check(await db.Branches.AnyAsync(b => b.BranchId == r.BranchId && b.CompanyId == c.CompanyId, ct), "branchId", "Pick a branch of this company.")
            .Check(map is null || map.All(x => WebOrderReader.FieldNames.Contains(x.Key) && x.Value.Length <= 200), "fieldMap", "Unknown field.")
            .ThrowIfInvalid();
        c.Name = r.Name!.Trim();
        c.Url = url;
        c.BranchId = r.BranchId;
        c.PaymentMode = mode;
        c.DateOrder = order;
        c.IsActive = r.IsActive;
        if (map is not null)
            c.FieldMap = map.Count == 0 ? null : JsonSerializer.Serialize(map);
    }

    private static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
