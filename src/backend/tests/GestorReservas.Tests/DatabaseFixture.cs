using System.Text.RegularExpressions;
using GestorReservas.Application.Abstractions;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Auth;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithEnvironment("MSSQL_PID", "Express")
        .Build();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public string ConnectionString { get; private set; } = "";

    public TestData Data { get; } = new();
    public TestClock Clock { get; } = new();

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
        var scripts = Directory.GetFiles(Path.Combine(root, "database", "schema"), "*.sql")
                .Where(f => !Path.GetFileName(f).StartsWith("99", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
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
            b.ConfigureServices(services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(Clock);
            });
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

    /// <summary>Inicia sesión y devuelve un cliente con el token puesto.</summary>
    public async Task<HttpClient> ClientAsync(string email, string password = Password)
    {
        var client = Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResult>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Tokens.AccessToken);
        return client;
    }

    /// <summary>
    /// Datos de prueba creados por la API, como lo haría un usuario real:
    /// operadora A con un tour, reservante B aliada con A, y reservante C sin alianza.
    /// </summary>
    private async Task SeedTestDataAsync()
    {
        var sa = await ClientAsync(SuperAdminEmail);

        async Task<Guid> Company(string code, string type) =>
            (await PostAsync<CompanyDto>(sa, "/api/companies", new CompanyRequest(code, code + " S.A.", code, type, null,
                code.ToLower() + "@test.local", null, "Oficina " + code + ", San José", "CR", "USD", "America/Costa_Rica"))).CompanyId;
        async Task<Guid> Branch(Guid companyId, string code) =>
            (await PostAsync<BranchDto>(sa, $"/api/companies/{companyId}/branches", new BranchRequest(code, "Sucursal " + code,
                code.ToLower() + "@test.local", null, "Hotel " + code + ", Tamarindo", "CR", "America/Costa_Rica"))).BranchId;
        async Task<Guid> NewUser(string email, string role, Guid? company, Guid? branch) =>
            (await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company, branch, role, "Test", role, email, null, Password))).UserId;

        Data.CompanyA = await Company("OPERADORA-A", Codes.CompanyType.Operator);
        Data.CompanyB = await Company("RESERVANTE-B", Codes.CompanyType.Reservant);
        Data.CompanyC = await Company("RESERVANTE-C", Codes.CompanyType.Reservant);
        Data.BranchA1 = await Branch(Data.CompanyA, "A1");
        Data.BranchB1 = await Branch(Data.CompanyB, "B1");
        Data.BranchC1 = await Branch(Data.CompanyC, "C1");

        await NewUser("admin.a@test.local", Codes.Role.CompanyAdmin, Data.CompanyA, null);
        await NewUser("operator.a@test.local", Codes.Role.Operator, Data.CompanyA, Data.BranchA1);
        await NewUser("admin.b@test.local", Codes.Role.CompanyAdmin, Data.CompanyB, null);
        await NewUser("agent.b@test.local", Codes.Role.ReservantAgent, Data.CompanyB, Data.BranchB1);
        await NewUser("agent.c@test.local", Codes.Role.ReservantAgent, Data.CompanyC, Data.BranchC1);
        var denied = await NewUser("denied.a@test.local", Codes.Role.CompanyAdmin, Data.CompanyA, null);
        await PutAsync<UserPermissionsDto>(sa, $"/api/users/{denied}/permissions/{Permissions.CompanyView}",
            new PermissionExceptionRequest(false, null, "test deny"));

        // La operadora A crea la alianza con B: 10 % de comisión, vigente 60 días.
        var adminA = await ClientAsync("admin.a@test.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var alliance = await PostAsync<AllianceDto>(adminA, "/api/alliances", new AllianceRequest(
            null, Data.CompanyB, "PERCENTAGE", 10m, "USD", today, today.AddDays(60), null));
        Data.AllianceAB = alliance.AllianceId;
        await AcceptAsync(await ClientAsync("admin.b@test.local"), alliance);

        // El operador crea y publica un tour.
        var op = await ClientAsync("operator.a@test.local");
        Data.TourId = (await PostAsync<TourDto>(op, "/api/tours", new TourRequest(null, "VOLCAN", "Tour al volcán", null, 240, null, null))).TourId;
        await PostAsync<TourDto>(op, $"/api/tours/{Data.TourId}/status", new StatusRequest(Codes.Status.Active));
    }

    public static readonly ScheduleDays EveryDay = new(true, true, true, true, true, true, true);

    /// <summary>Un horario nuevo para cada prueba, así los cupos de una no afectan a otra.</summary>
    public async Task<ScheduleDto> NewScheduleAsync(int capacity, decimal price = 50m, ScheduleDays? days = null, string start = "09:00")
    {
        var op = await ClientAsync("operator.a@test.local");
        return await PostAsync<ScheduleDto>(op, $"/api/tours/{Data.TourId}/schedules",
            new ScheduleRequest(start, capacity, price, "USD", days ?? EveryDay));
    }

    /// <summary>El administrador de la reservante acepta la alianza con las condiciones que ve.</summary>
    public static Task<AllianceDto> AcceptAsync(HttpClient reservantAdmin, AllianceDto alliance) =>
        PostAsync<AllianceDto>(reservantAdmin, $"/api/alliances/{alliance.AllianceId}/accept", new AcceptAllianceRequest(alliance.TermsToken));

    public static async Task<T> PostAsync<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"POST {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    public static async Task<T> PutAsync<T>(HttpClient client, string url, object body)
    {
        var response = await client.PutAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"PUT {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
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
    public Guid CompanyC { get; set; }
    public Guid BranchA1 { get; set; }
    public Guid BranchB1 { get; set; }
    public Guid BranchC1 { get; set; }
    public Guid AllianceAB { get; set; }
    public Guid TourId { get; set; }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "database";
}
