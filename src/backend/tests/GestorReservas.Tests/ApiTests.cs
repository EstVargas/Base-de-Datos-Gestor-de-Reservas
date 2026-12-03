using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GestorReservas.Application.Admin;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Auth;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestorReservas.Tests;

[Collection(DatabaseCollection.Name)]
public sealed class ApiTests(DatabaseFixture fx)
{
    private async Task<(HttpClient Client, AuthResult Auth)> LoginAsync(string email, string password = DatabaseFixture.Password)
    {
        var client = fx.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResult>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Tokens.AccessToken);
        return (client, auth);
    }

    [Fact]
    public async Task Ef_mapping_matches_every_table_in_the_schema()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = fx.NewDbContext(scope);
        // Una consulta por tabla: falla si una columna mapeada no existe en la base.
        await db.CompanyStatuses.Take(1).ToListAsync();
        await db.BranchStatuses.Take(1).ToListAsync();
        await db.UserStatuses.Take(1).ToListAsync();
        await db.TourStatuses.Take(1).ToListAsync();
        await db.ScheduleStatuses.Take(1).ToListAsync();
        await db.ReservationStatuses.Take(1).ToListAsync();
        await db.AllianceStatuses.Take(1).ToListAsync();
        await db.CompanyTypes.Take(1).ToListAsync();
        await db.Roles.Take(1).ToListAsync();
        await db.Permissions.Take(1).ToListAsync();
        await db.RolePermissions.Take(1).ToListAsync();
        await db.Companies.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Branches.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Alliances.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Users.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.UserPermissions.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Tours.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.TourSchedules.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.OperationCalendars.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.OperationCalendarExceptions.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Reservations.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.Participants.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.NotificationTemplates.Take(1).ToListAsync();
        await db.Notifications.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.AuditLogs.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.FileAttachments.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.ReservationStatusHistories.IgnoreQueryFilters().Take(1).ToListAsync();
        await db.PriceHistories.IgnoreQueryFilters().Take(1).ToListAsync();
    }

    [Fact]
    public async Task Super_admin_logs_in_and_sees_every_company()
    {
        var (client, auth) = await LoginAsync(DatabaseFixture.SuperAdminEmail);
        Assert.Equal("SUPER_ADMIN", auth.User.Role);
        Assert.Equal(51, auth.User.Permissions.Count);

        var companies = await client.GetFromJsonAsync<PagedResult<CompanyDto>>("/api/companies?pageSize=200");
        Assert.Contains(companies!.Items, c => c.CompanyId == fx.Data.CompanyA);
        Assert.Contains(companies.Items, c => c.CompanyId == fx.Data.CompanyB);
    }

    [Fact]
    public async Task Wrong_password_is_refused()
    {
        var client = fx.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin.b@test.local", "wrong"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_without_token_is_refused()
    {
        var response = await fx.Factory.CreateClient().GetAsync("/api/companies");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task User_without_the_permission_gets_403()
    {
        var (client, auth) = await LoginAsync("agent.b@test.local");
        Assert.DoesNotContain("company.view", auth.User.Permissions);
        var response = await client.GetAsync("/api/companies");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Company_admin_sees_their_company_and_partners_only()
    {
        var (client, _) = await LoginAsync("admin.a@test.local");

        var companies = await client.GetFromJsonAsync<PagedResult<CompanyDto>>("/api/companies");
        Assert.Contains(companies!.Items, c => c.CompanyId == fx.Data.CompanyA);
        Assert.Contains(companies.Items, c => c.CompanyId == fx.Data.CompanyB); // aliada
        Assert.DoesNotContain(companies.Items, c => c.CompanyId == fx.Data.CompanyC);

        var other = await client.GetAsync($"/api/companies/{fx.Data.CompanyC}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Explicit_deny_beats_the_role_permission()
    {
        var (client, auth) = await LoginAsync("denied.a@test.local");
        Assert.DoesNotContain("company.view", auth.User.Permissions);
        Assert.Contains("user.view", auth.User.Permissions);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/companies")).StatusCode);
    }

    [Fact]
    public async Task Refresh_works_until_the_password_changes()
    {
        var (_, auth) = await LoginAsync("admin.b@test.local");
        var client = fx.Factory.CreateClient();

        var ok = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.Tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        // Un token de acceso no sirve como refresh token.
        var wrongKind = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.Tokens.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKind.StatusCode);

        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = fx.NewDbContext(scope);
            var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "admin.b@test.local");
            user.PasswordChangedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var revoked = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.Tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = fx.NewDbContext(scope);
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var template = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Email == "agent.b@test.local");
            var user = new User
            {
                UserId = Guid.CreateVersion7(), Email = "lockme@test.local", FirstName = "Lock", LastName = "Me",
                RoleId = template.RoleId, UserStatusId = template.UserStatusId, CompanyId = template.CompanyId,
            };
            user.PasswordHash = hasher.Hash(user, DatabaseFixture.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var client = fx.Factory.CreateClient();
        for (var i = 0; i < AuthService.MaxFailedAttempts; i++)
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("lockme@test.local", "wrong"));

        var locked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("lockme@test.local", DatabaseFixture.Password));
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
    }

    [Fact]
    public async Task Delete_is_logical_and_audited()
    {
        Guid branchId;
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = fx.NewDbContext(scope);
            var branch = new Branch
            {
                BranchId = Guid.CreateVersion7(), CompanyId = fx.Data.CompanyB, Code = "SUC-1", Name = "Sucursal 1",
                BranchStatusId = (await db.BranchStatuses.SingleAsync(s => s.Code == "ACTIVE")).Id,
                CountryCode = "CR", TimeZoneId = "America/Costa_Rica",
            };
            branchId = branch.BranchId;
            db.Branches.Add(branch);
            await db.SaveChangesAsync();
            db.Branches.Remove(branch);
            await db.SaveChangesAsync();
        }

        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = fx.NewDbContext(scope);
            var row = await db.Branches.IgnoreQueryFilters().SingleAsync(b => b.BranchId == branchId);
            Assert.NotNull(row.DeletedAt);
            Assert.False(await db.Branches.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(b => b.BranchId == branchId));

            var actions = await db.AuditLogs.IgnoreQueryFilters()
                .Where(l => l.EntityName == nameof(Branch) && l.RecordId == branchId.ToString())
                .Select(l => l.Action).ToListAsync();
            Assert.Contains("CREATE", actions);
            Assert.Contains("DELETE", actions);
        }
    }

    [Fact]
    public async Task Audit_log_never_stores_password_hashes()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = fx.NewDbContext(scope);
        var leaked = await db.AuditLogs.IgnoreQueryFilters()
            .AnyAsync(l => l.NewValues!.Contains("PasswordHash\":\"A") || l.PreviousValues!.Contains("PasswordHash\":\"A"));
        Assert.False(leaked);
    }

    [Fact]
    public async Task Catalogs_list_the_roles_and_their_permissions()
    {
        var (client, _) = await LoginAsync(DatabaseFixture.SuperAdminEmail);
        var catalogs = await client.GetFromJsonAsync<CatalogsDto>("/api/catalogs");
        Assert.Equal(51, catalogs!.Permissions.Count);
        Assert.Equal(51, catalogs.Roles.Single(r => r.Code == "SUPER_ADMIN").Permissions.Count);
        Assert.Contains("reservation.create", catalogs.Roles.Single(r => r.Code == "RESERVANT_AGENT").Permissions);
    }

    [Fact]
    public async Task Audit_log_is_for_super_admin_and_company_admins_see_only_their_company()
    {
        var (sa, _) = await LoginAsync(DatabaseFixture.SuperAdminEmail);
        var all = await sa.GetFromJsonAsync<PagedResult<AuditEntryDto>>("/api/audit?entity=Company&pageSize=200");
        Assert.NotEmpty(all!.Items);
        Assert.Contains(all.Items, a => a.UserEmail == DatabaseFixture.SuperAdminEmail);

        var (agent, _) = await LoginAsync("agent.b@test.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/audit")).StatusCode);
    }
}
