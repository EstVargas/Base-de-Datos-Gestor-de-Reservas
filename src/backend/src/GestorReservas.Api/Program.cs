using GestorReservas.Api.Endpoints;
using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Abstractions;
using GestorReservas.Infrastructure;
using GestorReservas.Infrastructure.Persistence;
using GestorReservas.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// En producción los logs salen en JSON, con el CorrelationId de cada petición, para poder buscarlos.
if (builder.Environment.IsProduction())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.UseUtcTimestamp = true;
        o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });
}

// Detrás de Caddy: la IP y el esquema reales vienen en X-Forwarded-For / X-Forwarded-Proto.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IRequestInfo, HttpRequestInfo>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecurityTransformer>());

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = JwtTokenService.AccessValidation(jwt);
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(WebsiteEndpoints.ConfigureRateLimit);

// Envío de avisos pendientes (en las pruebas se envían a mano para poder revisar el estado PENDING).
if (!builder.Environment.IsEnvironment("Testing") && builder.Configuration.GetValue("Notifications:Enabled", true))
    builder.Services.AddHostedService<NotificationWorker>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(HttpRequestInfo.Middleware);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Documentación y página de prueba de la API en /scalar (solo en Development).
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(o => o.WithTitle("Gestor de Reservas API").AddPreferredSecuritySchemes("Bearer"));
}

app.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503))
    .AllowAnonymous();

app.MapAuthEndpoints();
app.MapOrganizationEndpoints();
app.MapUserEndpoints();
app.MapTourEndpoints();
app.MapReservationEndpoints();
app.MapAdminEndpoints();
app.MapSettlementEndpoints();
app.MapReportEndpoints();
app.MapWebsiteEndpoints();

// Primer Super Admin, solo si se configuró y todavía no existe.
using (var scope = app.Services.CreateScope())
{
    var bootstrap = app.Configuration.GetSection("Bootstrap");
    await scope.ServiceProvider.GetRequiredService<SuperAdminBootstrapper>()
        .EnsureAsync(bootstrap["SuperAdminEmail"], bootstrap["SuperAdminPassword"]);
}

app.Run();

public partial class Program;
