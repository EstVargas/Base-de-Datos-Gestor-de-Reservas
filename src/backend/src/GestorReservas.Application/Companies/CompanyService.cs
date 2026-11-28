using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Companies;

public sealed record CompanyRequest(
    string Code, string LegalName, string CommercialName, string? Type, string? TaxIdentification,
    string? Email, string? Phone, string? Address, string CountryCode, string CurrencyCode, string TimeZoneId);

public sealed record CompanyDto(
    Guid CompanyId, string Code, string LegalName, string CommercialName, string Type, string Status,
    string? TaxIdentification, string? Email, string? Phone, string? Address,
    string CountryCode, string CurrencyCode, string TimeZoneId);

/// <summary>Lo mínimo para elegir una empresa (por ejemplo, al crear una alianza).</summary>
public sealed record CompanyOption(Guid CompanyId, string CommercialName, string Type);

public sealed record BranchRequest(
    string Code, string Name, string? Email, string? Phone, string? Address, string CountryCode, string TimeZoneId);

public sealed record BranchDto(
    Guid BranchId, Guid CompanyId, string Code, string Name, string Status,
    string? Email, string? Phone, string? Address, string CountryCode, string TimeZoneId);


/// <summary>Empresas y sucursales (spec 2.1, 2.2, 4.2, 4.3).</summary>
public sealed class CompanyService(IAppDbContext db, ICurrentUser user, Catalogs catalogs)
{
    private static readonly string[] CompanyTypes = [Codes.CompanyType.Operator, Codes.CompanyType.Reservant];
    private static readonly string[] CompanyStatuses = [Codes.Status.Active, Codes.Status.Suspended, Codes.Status.Inactive];
    private static readonly string[] BranchStatuses = [Codes.Status.Active, Codes.Status.Inactive];

    private IQueryable<CompanyDto> Project(IQueryable<Company> q) => q.Select(c => new CompanyDto(
        c.CompanyId, c.Code, c.LegalName, c.CommercialName, c.CompanyType!.Code, c.CompanyStatus!.Code,
        c.TaxIdentification, c.Email, c.Phone, c.Address, c.CountryCode, c.CurrencyCode, c.TimeZoneId));

    /// <summary>Empresas visibles: la propia y las que tienen una alianza con ella (todas para el Super Admin).</summary>
    public async Task<PagedResult<CompanyDto>> ListAsync(string? type, string? search, PageQuery page, CancellationToken ct)
    {
        var q = db.Companies.AsQueryable();
        if (!string.IsNullOrWhiteSpace(type)) q = q.Where(c => c.CompanyType!.Code == type.ToUpper());
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(c => c.CommercialName.Contains(search) || c.Code.Contains(search));
        var total = await q.CountAsync(ct);
        var items = await Project(q.OrderBy(c => c.CommercialName)).Skip(page.Skip).Take(page.SafeSize).ToListAsync(ct);
        return new(items, total, page.SafePage, page.SafeSize);
    }

    public async Task<CompanyDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.Companies.Where(c => c.CompanyId == id)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Company");

    /// <summary>
    /// Directorio de empresas activas de un tipo, para buscar con quién crear una alianza.
    /// Solo nombre y tipo: no expone datos de contacto de empresas sin relación.
    /// </summary>
    public async Task<IReadOnlyList<CompanyOption>> DirectoryAsync(string type, CancellationToken ct) =>
        await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyType!.Code == type.ToUpper() && c.CompanyStatus!.Code == Codes.Status.Active)
            .OrderBy(c => c.CommercialName)
            .Select(c => new CompanyOption(c.CompanyId, c.CommercialName, c.CompanyType!.Code))
            .ToListAsync(ct);

    public async Task<CompanyDto> CreateAsync(CompanyRequest r, CancellationToken ct)
    {
        Validate(r);
        var typeId = await catalogs.RequireCodeAsync<CompanyType>(r.Type, "type", CompanyTypes, ct);
        await EnsureUniqueCodeAsync(r.Code.Trim(), null, ct);

        var company = new Company
        {
            CompanyId = Guid.CreateVersion7(),
            CompanyTypeId = typeId,
            CompanyStatusId = await catalogs.IdAsync<CompanyStatus>(Codes.Status.Active, ct),
        };
        Apply(company, r);
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);
        return await GetAsync(company.CompanyId, ct);
    }

    /// <summary>El tipo de empresa no cambia después de creada: tours, alianzas y roles dependen de él.</summary>
    public async Task<CompanyDto> UpdateAsync(Guid id, CompanyRequest r, CancellationToken ct)
    {
        user.EnsureCompany(id);
        Validate(r);
        var company = await db.Companies.FirstOrDefaultAsync(c => c.CompanyId == id, ct) ?? throw new NotFoundException("Company");
        await EnsureUniqueCodeAsync(r.Code.Trim(), id, ct);
        Apply(company, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<CompanyDto> SetStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        user.EnsureCompany(id);
        if (!user.IsSuperAdmin)
            throw new ForbiddenException("Only the Super Admin can change a company's status.");
        var company = await db.Companies.FirstOrDefaultAsync(c => c.CompanyId == id, ct) ?? throw new NotFoundException("Company");
        company.CompanyStatusId = await catalogs.RequireCodeAsync<CompanyStatus>(r.Status, "status", CompanyStatuses, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---------- Sucursales ----------

    private static IQueryable<BranchDto> Project(IQueryable<Branch> q) => q.Select(b => new BranchDto(
        b.BranchId, b.CompanyId, b.Code, b.Name, b.BranchStatus!.Code, b.Email, b.Phone, b.Address, b.CountryCode, b.TimeZoneId));

    public async Task<IReadOnlyList<BranchDto>> ListBranchesAsync(Guid companyId, CancellationToken ct) =>
        await Project(db.Branches.Where(b => b.CompanyId == companyId).OrderBy(b => b.Name)).ToListAsync(ct);

    public async Task<BranchDto> GetBranchAsync(Guid id, CancellationToken ct) =>
        await Project(db.Branches.Where(b => b.BranchId == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Branch");

    public async Task<BranchDto> CreateBranchAsync(Guid companyId, BranchRequest r, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        Validate(r);
        if (!await db.Companies.AnyAsync(c => c.CompanyId == companyId, ct))
            throw new NotFoundException("Company");
        await EnsureUniqueBranchCodeAsync(companyId, r.Code.Trim(), null, ct);

        var branch = new Branch
        {
            BranchId = Guid.CreateVersion7(),
            CompanyId = companyId,
            BranchStatusId = await catalogs.IdAsync<BranchStatus>(Codes.Status.Active, ct),
        };
        Apply(branch, r);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        return await GetBranchAsync(branch.BranchId, ct);
    }

    public async Task<BranchDto> UpdateBranchAsync(Guid id, BranchRequest r, CancellationToken ct)
    {
        Validate(r);
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.BranchId == id, ct) ?? throw new NotFoundException("Branch");
        user.EnsureCompany(branch.CompanyId);
        await EnsureUniqueBranchCodeAsync(branch.CompanyId, r.Code.Trim(), id, ct);
        Apply(branch, r);
        await db.SaveChangesAsync(ct);
        return await GetBranchAsync(id, ct);
    }

    public async Task<BranchDto> SetBranchStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.BranchId == id, ct) ?? throw new NotFoundException("Branch");
        user.EnsureCompany(branch.CompanyId);
        branch.BranchStatusId = await catalogs.RequireCodeAsync<BranchStatus>(r.Status, "status", BranchStatuses, ct);
        await db.SaveChangesAsync(ct);
        return await GetBranchAsync(id, ct);
    }

    public async Task DeleteBranchAsync(Guid id, CancellationToken ct)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.BranchId == id, ct) ?? throw new NotFoundException("Branch");
        user.EnsureCompany(branch.CompanyId);
        if (await db.Users.AnyAsync(u => u.BranchId == id, ct))
            throw new ConflictException("branch_in_use", "Move this branch's users to another branch first.");
        db.Branches.Remove(branch);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Ayudantes ----------

    private static void Validate(CompanyRequest r) => new Validator()
        .Required(r.Code, "code", 100)
        .Required(r.LegalName, "legalName", 255)
        .Required(r.CommercialName, "commercialName", 255)
        .MaxLength(r.TaxIdentification, "taxIdentification", 50)
        .Email(r.Email, "email")
        .MaxLength(r.Phone, "phone", 50)
        .MaxLength(r.Address, "address", 500)
        .Country(r.CountryCode, "countryCode")
        .Currency(r.CurrencyCode, "currencyCode")
        .Check(OperationRules.IsValidTimeZone(r.TimeZoneId), "timeZoneId", "Unknown time zone. Use an IANA id, like America/Costa_Rica.")
        .ThrowIfInvalid();

    private static void Validate(BranchRequest r) => new Validator()
        .Required(r.Code, "code", 100)
        .Required(r.Name, "name", 100)
        .Email(r.Email, "email")
        .MaxLength(r.Phone, "phone", 50)
        .MaxLength(r.Address, "address", 500)
        .Country(r.CountryCode, "countryCode")
        .Check(OperationRules.IsValidTimeZone(r.TimeZoneId), "timeZoneId", "Unknown time zone. Use an IANA id, like America/Costa_Rica.")
        .ThrowIfInvalid();

    private static void Apply(Company c, CompanyRequest r)
    {
        c.Code = r.Code.Trim();
        c.LegalName = r.LegalName.Trim();
        c.CommercialName = r.CommercialName.Trim();
        c.TaxIdentification = r.TaxIdentification?.Trim();
        c.Email = r.Email?.Trim();
        c.Phone = r.Phone?.Trim();
        c.Address = r.Address?.Trim();
        c.CountryCode = r.CountryCode;
        c.CurrencyCode = r.CurrencyCode;
        c.TimeZoneId = r.TimeZoneId;
    }

    private static void Apply(Branch b, BranchRequest r)
    {
        b.Code = r.Code.Trim();
        b.Name = r.Name.Trim();
        b.Email = r.Email?.Trim();
        b.Phone = r.Phone?.Trim();
        b.Address = r.Address?.Trim();
        b.CountryCode = r.CountryCode;
        b.TimeZoneId = r.TimeZoneId;
    }

    // Los índices únicos incluyen filas eliminadas lógicamente, así que se revisan todas.
    private async Task EnsureUniqueCodeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Companies.IgnoreQueryFilters().AnyAsync(c => c.Code == code && c.CompanyId != exceptId, ct))
            throw new ConflictException("duplicate_code", $"A company with code '{code}' already exists.");
    }

    private async Task EnsureUniqueBranchCodeAsync(Guid companyId, string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Branches.IgnoreQueryFilters().AnyAsync(b => b.CompanyId == companyId && b.Code == code && b.BranchId != exceptId, ct))
            throw new ConflictException("duplicate_code", $"This company already has a branch with code '{code}'.");
    }
}
