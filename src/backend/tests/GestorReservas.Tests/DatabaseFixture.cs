using System.Text.RegularExpressions;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Auth;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace GestorReservas.Tests;

/// <summary>
/// Levanta SQL Server Express en Docker, corre los scripts reales de database/schema y database/seed,
/// y arranca la API contra esa base. Así las pruebas validan el esquema tal como está en el repositorio.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public const string SuperAdminEmail = "admin@test.local";
    public const string Password = "Test123!pass";

    private readonly MsSqlContainer _sql = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .WithEnvironment("MSSQL_PID", "Express")
        .Build();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public string ConnectionString { get; private set; } = "";

    public TestData Data { get; } = new();

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        var builder = new SqlConnectionStringBuilder(_sql.GetConnectionString()) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(builder.ConnectionString))
        {
            await master.OpenAsync();
            await new SqlCommand("CREATE DATABASE GestorReservas", master).ExecuteNonQueryAsync();
        }
        builder.InitialCatalog = "GestorReservas";
        ConnectionString = builder.ConnectionString;

        var root = RepoRoot();
        var scripts = Directory.GetFiles(Path.Combine(root, "database", "schema"), "0*.sql").Order()
            .Concat(Directory.GetFiles(Path.Combine(root, "database", "seed"), "*.sql").Order());
        await using (var conn = new SqlConnection(ConnectionString))
        {
            await conn.OpenAsync();
            foreach (var file in scripts)
                foreach (var batch in SplitBatches(await File.ReadAllTextAsync(file)))
                    await new SqlCommand(batch, conn).ExecuteNonQueryAsync();
        }

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:GestorReservas", ConnectionString);
            b.UseSetting("Jwt:SigningKey", "test-signing-key-0123456789-0123456789");
            b.UseSetting("Bootstrap:SuperAdminEmail", SuperAdminEmail);
            b.UseSetting("Bootstrap:SuperAdminPassword", Password);
        });
        _ = Factory.CreateClient(); // arranca la app y crea el Super Admin

        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _sql.DisposeAsync();
    }

    public AppDbContext NewDbContext(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<AppDbContext>();

    /// <summary>Una operadora (A) y una reservante (B), cada una con un administrador, más un agente en B.</summary>
    private async Task SeedTestDataAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = NewDbContext(scope);
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        Guid Id<T>(IQueryable<T> q, string code) where T : CatalogEntity => q.Single(x => x.Code == code).Id;
        var activeCompany = Id(db.CompanyStatuses, Codes.Status.Active);
        var activeUser = Id(db.UserStatuses, Codes.Status.Active);

        Company NewCompany(string code, string type) => new()
        {
            CompanyId = Guid.CreateVersion7(), Code = code, LegalName = code + " S.A.", CommercialName = code,
            CompanyTypeId = Id(db.CompanyTypes, type), CompanyStatusId = activeCompany,
            CountryCode = "CR", CurrencyCode = "USD", TimeZoneId = "America/Costa_Rica",
        };
        User NewUser(string email, string role, Guid? companyId)
        {
            var u = new User
            {
                UserId = Guid.CreateVersion7(), Email = email, FirstName = "Test", LastName = role,
                RoleId = Id(db.Roles, role), UserStatusId = activeUser, CompanyId = companyId,
            };
            u.PasswordHash = hasher.Hash(u, Password);
            return u;
        }

        var a = NewCompany("OPERADORA-A", Codes.CompanyType.Operator);
        var b = NewCompany("RESERVANTE-B", Codes.CompanyType.Reservant);
        db.Companies.AddRange(a, b);
        var adminA = NewUser("admin.a@test.local", Codes.Role.CompanyAdmin, a.CompanyId);
        var adminB = NewUser("admin.b@test.local", Codes.Role.CompanyAdmin, b.CompanyId);
        var agentB = NewUser("agent.b@test.local", Codes.Role.ReservantAgent, b.CompanyId);
        var deniedAdmin = NewUser("denied.a@test.local", Codes.Role.CompanyAdmin, a.CompanyId);
        db.Users.AddRange(adminA, adminB, agentB, deniedAdmin);
        db.UserPermissions.Add(new UserPermission
        {
            UserPermissionId = Guid.CreateVersion7(), UserId = deniedAdmin.UserId,
            PermissionId = db.Permissions.Single(p => p.Code == Permissions.CompanyView).PermissionId,
            IsGranted = false, Reason = "test deny", GrantedBy = AppDbContext.SystemUserId, GrantedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        Data.CompanyA = a.CompanyId;
        Data.CompanyB = b.CompanyId;
    }

    private static IEnumerable<string> SplitBatches(string script) =>
        Regex.Split(script, @"^\s*GO\s*;?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Where(b => !string.IsNullOrWhiteSpace(b));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "database", "schema")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not find database/schema above the test folder.");
    }
}

public sealed class TestData
{
    public Guid CompanyA { get; set; }
    public Guid CompanyB { get; set; }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "database";
}
