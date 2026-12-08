using GestorReservas.Api.Endpoints;
using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Abstractions;
using GestorReservas.Infrastructure;
using GestorReservas.Infrastructure.Persistence;
using GestorReservas.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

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

var app = builder.Build();

app.UseExceptionHandler();
app.Use(HttpRequestInfo.Middleware);
app.UseAuthentication();
app.UseAuthorization();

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

// Primer Super Admin, solo si se configuró y todavía no existe.
using (var scope = app.Services.CreateScope())
{
    var bootstrap = app.Configuration.GetSection("Bootstrap");
    await scope.ServiceProvider.GetRequiredService<SuperAdminBootstrapper>()
        .EnsureAsync(bootstrap["SuperAdminEmail"], bootstrap["SuperAdminPassword"]);
}

app.Run();

public partial class Program;
