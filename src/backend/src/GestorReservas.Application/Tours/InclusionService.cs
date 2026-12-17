using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Tours;

public sealed record InclusionItemRequest(string Name);

/// <summary>ToursUsing: cuántos tours lo incluyen, para avisar antes de quitarlo.</summary>
public sealed record InclusionItemDto(Guid InclusionItemId, Guid CompanyId, string Name, int ToursUsing);

/// <summary>
/// Bloque 10: la lista de lo que pueden incluir los tours de una operadora (Guía, Entradas, Binoculares...).
/// Solo la maneja el administrador de la empresa (permiso tour.includes).
/// </summary>
public sealed class InclusionService(IAppDbContext db, ICurrentUser user)
{
    public const int MaxItems = 100;

    public async Task<IReadOnlyList<InclusionItemDto>> ListAsync(Guid companyId, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        return await db.InclusionItems.Where(i => i.CompanyId == companyId)
            .OrderBy(i => i.Name)
            .Select(i => new InclusionItemDto(i.InclusionItemId, i.CompanyId, i.Name,
                db.TourInclusions.Count(t => t.InclusionItemId == i.InclusionItemId)))
            .ToListAsync(ct);
    }

    public async Task<InclusionItemDto> CreateAsync(Guid companyId, InclusionItemRequest r, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        var name = Validate(r);
        var type = await db.Companies.Where(c => c.CompanyId == companyId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Company");
        if (type != Codes.CompanyType.Operator)
            throw new BusinessRuleException("not_an_operator", "Only tour operator companies have tours.");
        if (await db.InclusionItems.CountAsync(i => i.CompanyId == companyId, ct) >= MaxItems)
            throw new BusinessRuleException("too_many_items", $"A company can have at most {MaxItems} items.");
        await EnsureUniqueAsync(companyId, name, null, ct);

        var item = new InclusionItem { InclusionItemId = Guid.CreateVersion7(), CompanyId = companyId, Name = name };
        db.InclusionItems.Add(item);
        await db.SaveChangesAsync(ct);
        return new InclusionItemDto(item.InclusionItemId, companyId, name, 0);
    }

    /// <summary>Cambiar el nombre lo cambia en todos los tours que lo incluyen.</summary>
    public async Task<InclusionItemDto> RenameAsync(Guid id, InclusionItemRequest r, CancellationToken ct)
    {
        var name = Validate(r);
        var item = await LoadOwnAsync(id, ct);
        await EnsureUniqueAsync(item.CompanyId, name, id, ct);
        item.Name = name;
        await db.SaveChangesAsync(ct);
        return new InclusionItemDto(item.InclusionItemId, item.CompanyId, name, await db.TourInclusions.CountAsync(t => t.InclusionItemId == id, ct));
    }

    /// <summary>Se quita de la lista y de los tours que lo incluían.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var item = await LoadOwnAsync(id, ct);
        foreach (var used in await db.TourInclusions.Where(t => t.InclusionItemId == id).ToListAsync(ct))
            db.TourInclusions.Remove(used);
        db.InclusionItems.Remove(item);
        await db.SaveChangesAsync(ct);
    }

    private async Task<InclusionItem> LoadOwnAsync(Guid id, CancellationToken ct)
    {
        var item = await db.InclusionItems.FirstOrDefaultAsync(i => i.InclusionItemId == id, ct) ?? throw new NotFoundException("Item");
        user.EnsureCompany(item.CompanyId);
        return item;
    }

    private static string Validate(InclusionItemRequest r)
    {
        new Validator().Required(r.Name?.Trim(), "name", 100).ThrowIfInvalid();
        return r.Name.Trim();
    }

    private async Task EnsureUniqueAsync(Guid companyId, string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.InclusionItems.AnyAsync(i => i.CompanyId == companyId && i.Name == name && i.InclusionItemId != exceptId, ct))
            throw new ConflictException("duplicate_name", $"'{name}' is already on the list.");
    }
}
