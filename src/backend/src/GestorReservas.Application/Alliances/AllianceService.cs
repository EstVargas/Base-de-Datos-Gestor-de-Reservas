using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Alliances;

public sealed record AllianceRequest(
    Guid? OperatorCompanyId, Guid ReservantCompanyId, string CommissionType, decimal CommissionValue,
    string CurrencyCode, DateOnly StartDate, DateOnly EndDate, string? Notes);

public sealed record AllianceDto(
    Guid AllianceId, Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName,
    string Status, string CommissionType, decimal CommissionValue, string CurrencyCode,
    DateOnly StartDate, DateOnly EndDate, string? Notes);

/// <summary>
/// Alianzas comerciales (spec 2.13, 4.5). Las crea la operadora (o el Super Admin) con una reservante.
/// Cambiar la comisión no afecta reservas existentes: cada reserva guarda su propia copia.
/// </summary>
public sealed class AllianceService(IAppDbContext db, ICurrentUser user, Catalogs catalogs)
{
    private static readonly string[] Statuses = [Codes.Status.Active, Codes.Status.Suspended, Codes.Status.Finished];
    private static readonly string[] CommissionTypes = ["PERCENTAGE", "FIXED"];

    private static IQueryable<AllianceDto> Project(IQueryable<Alliance> q) => q.Select(a => new AllianceDto(
        a.AllianceId, a.OperatorCompanyId, a.OperatorCompany!.CommercialName, a.ReservantCompanyId, a.ReservantCompany!.CommercialName,
        a.AllianceStatus!.Code, a.CommissionType, a.CommissionValue, a.CurrencyCode, a.StartDate, a.EndDate, a.Notes));

    public async Task<IReadOnlyList<AllianceDto>> ListAsync(string? status, CancellationToken ct)
    {
        var q = db.Alliances.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(a => a.AllianceStatus!.Code == status.ToUpper());
        return await Project(q.OrderByDescending(a => a.StartDate)).ToListAsync(ct);
    }

    public async Task<AllianceDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.Alliances.Where(a => a.AllianceId == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Alliance");

    public async Task<AllianceDto> CreateAsync(AllianceRequest r, CancellationToken ct)
    {
        Validate(r);
        var operatorId = user.ActingCompany(r.OperatorCompanyId, "operatorCompanyId");
        await EnsureTypeAsync(operatorId, Codes.CompanyType.Operator, "operatorCompanyId", ct);
        await EnsureTypeAsync(r.ReservantCompanyId, Codes.CompanyType.Reservant, "reservantCompanyId", ct);
        if (operatorId == r.ReservantCompanyId)
            throw new BusinessRuleException("self_alliance", "A company can't create an alliance with itself.");

        var active = await catalogs.IdAsync<AllianceStatus>(Codes.Status.Active, ct);
        await EnsureNoOverlapAsync(operatorId, r.ReservantCompanyId, r.StartDate, r.EndDate, null, active, ct);

        var alliance = new Alliance
        {
            AllianceId = Guid.CreateVersion7(),
            OperatorCompanyId = operatorId,
            ReservantCompanyId = r.ReservantCompanyId,
            AllianceStatusId = active,
        };
        Apply(alliance, r);
        db.Alliances.Add(alliance);
        await db.SaveChangesAsync(ct);
        return await GetAsync(alliance.AllianceId, ct);
    }

    public async Task<AllianceDto> UpdateAsync(Guid id, AllianceRequest r, CancellationToken ct)
    {
        Validate(r);
        var alliance = await LoadForOperatorAsync(id, ct);
        var active = await catalogs.IdAsync<AllianceStatus>(Codes.Status.Active, ct);
        if (alliance.AllianceStatusId == active)
            await EnsureNoOverlapAsync(alliance.OperatorCompanyId, alliance.ReservantCompanyId, r.StartDate, r.EndDate, id, active, ct);
        Apply(alliance, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Solo las alianzas activas permiten reservas nuevas. Las reservas ya hechas siguen igual.</summary>
    public async Task<AllianceDto> SetStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var alliance = await LoadForOperatorAsync(id, ct);
        var statusId = await catalogs.RequireCodeAsync<AllianceStatus>(r.Status, "status", Statuses, ct);
        var active = await catalogs.IdAsync<AllianceStatus>(Codes.Status.Active, ct);
        if (statusId == active)
            await EnsureNoOverlapAsync(alliance.OperatorCompanyId, alliance.ReservantCompanyId, alliance.StartDate, alliance.EndDate, id, active, ct);
        alliance.AllianceStatusId = statusId;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<Alliance> LoadForOperatorAsync(Guid id, CancellationToken ct)
    {
        var alliance = await db.Alliances.FirstOrDefaultAsync(a => a.AllianceId == id, ct) ?? throw new NotFoundException("Alliance");
        if (!user.IsSuperAdmin && user.CompanyId != alliance.OperatorCompanyId)
            throw new ForbiddenException("Only the operator company manages this alliance.");
        return alliance;
    }

    private static void Validate(AllianceRequest r)
    {
        var type = r.CommissionType?.Trim().ToUpperInvariant();
        new Validator()
            .Check(CommissionTypes.Contains(type), "commissionType", "Use PERCENTAGE or FIXED.")
            .Check(r.CommissionValue >= 0, "commissionValue", "Can't be negative.")
            .Check(type != "PERCENTAGE" || r.CommissionValue <= 100, "commissionValue", "A percentage can't be over 100.")
            .Currency(r.CurrencyCode, "currencyCode")
            .Check(r.StartDate <= r.EndDate, "endDate", "Must be on or after the start date.")
            .MaxLength(r.Notes, "notes", 1000)
            .ThrowIfInvalid();
    }

    private static void Apply(Alliance a, AllianceRequest r)
    {
        a.CommissionType = r.CommissionType.Trim().ToUpperInvariant();
        a.CommissionValue = r.CommissionValue;
        a.CurrencyCode = r.CurrencyCode;
        a.StartDate = r.StartDate;
        a.EndDate = r.EndDate;
        a.Notes = r.Notes?.Trim();
    }

    private async Task EnsureTypeAsync(Guid companyId, string type, string field, CancellationToken ct)
    {
        var actual = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == companyId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct);
        if (actual is null)
            throw new ValidationException(new Dictionary<string, string[]> { [field] = ["Company not found."] });
        if (actual != type)
            throw new BusinessRuleException("wrong_company_type", $"The company in {field} must be of type {type}.");
    }

    /// <summary>Spec 7.4: una sola alianza activa por par operadora-reservante en un mismo periodo.</summary>
    private async Task EnsureNoOverlapAsync(Guid operatorId, Guid reservantId, DateOnly start, DateOnly end, Guid? exceptId, Guid activeId, CancellationToken ct)
    {
        var overlaps = await db.Alliances.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(a =>
            a.OperatorCompanyId == operatorId && a.ReservantCompanyId == reservantId && a.AllianceStatusId == activeId
            && a.AllianceId != exceptId && a.StartDate <= end && start <= a.EndDate, ct);
        if (overlaps)
            throw new ConflictException("alliance_overlap", "These companies already have an active alliance for those dates.");
    }
}
